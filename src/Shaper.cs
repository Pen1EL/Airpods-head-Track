using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace AirPodsTracker;

public sealed class Profile
{
    public string Key = "ets2";
    public string Label = "ETS2 / ATS (truck)";
    public double YawMax = 85, YawGain = 1.35;
    public double PitchMax = 25, PitchGain = 0.80;
    public double RollMax = 0, RollGain = 0;
    public double Smooth = 0.60, Deadzone = 0;

    public override string ToString() => Label;

    public static Profile Ets2 => new();
    public static Profile Msfs => new()
    {
        Key = "flight", Label = "X-Plane / MSFS / DCS",
        YawMax = 180, YawGain = 1.6, PitchMax = 85, PitchGain = 1.5,
        RollMax = 45, RollGain = 1.0, Smooth = 0.75, Deadzone = 0.8
    };
    public static Profile Raw => new()
    {
        Key = "raw", Label = "raw (no shaping)",
        YawMax = 180, YawGain = 1.0, PitchMax = 85, PitchGain = 1.0,
        RollMax = 45, RollGain = -1.0, Smooth = 1.0, Deadzone = 0
    };
}

public sealed class Shaper : IDisposable
{
    private struct S { public double T, Y, P, R; }

    private readonly UdpClient _in;
    private readonly UdpClient _out = new();
    private readonly object _lock = new();
    private readonly S[] _buf = new S[8];
    private int _bufCount;
    private readonly Stopwatch _sw = Stopwatch.StartNew();
    private volatile bool _run;

    private volatile bool _collect;
    private int _cn;
    private double _sy, _sp, _sr;
    private double _tOffY, _tOffP, _tOffR;
    private double _offY, _offP, _offR;

    public Profile Profile = Profile.Ets2;
    public bool InvertYaw, InvertPitch, InvertRoll;
    public bool AutoCenter = true;
    public double JitterBufferMs = 80;
    public double OutHz = 100;

    public double OutYaw { get; private set; }
    public double OutPitch { get; private set; }
    public double OutRoll { get; private set; }
    public double Hz { get; private set; }
    public long Packets { get; private set; }
    public bool Centered => !_collect;

    public Shaper(int inPort = 4243)
    {
        _in = new UdpClient(new IPEndPoint(IPAddress.Loopback, inPort));
        try { _in.Client.ReceiveBufferSize = 1 << 20; } catch { }
        _collect = AutoCenter;
    }

    public void Recenter()
    {
        _cn = 0; _sy = _sp = _sr = 0; _collect = true; AutoCenter = true;
    }

    public void Start()
    {
        _run = true;
        new Thread(Recv) { IsBackground = true }.Start();
        new Thread(Out) { IsBackground = true }.Start();
    }

    private void Recv()
    {
        while (_run)
        {
            byte[] d;
            try { IPEndPoint? ep = null; d = _in.Receive(ref ep!); }
            catch { break; }
            if (d.Length != 48) continue;
            double y = BitConverter.ToDouble(d, 24);
            double p = BitConverter.ToDouble(d, 32);
            double r = BitConverter.ToDouble(d, 40);
            if (InvertYaw) y = -y;
            if (InvertPitch) p = -p;
            if (InvertRoll) r = -r;

            lock (_lock)
            {
                if (_bufCount == _buf.Length)
                {
                    Array.Copy(_buf, 1, _buf, 0, _buf.Length - 1);
                    _bufCount--;
                }
                _buf[_bufCount++] = new S { T = _sw.Elapsed.TotalSeconds, Y = y, P = p, R = r };
            }

            if (_collect)
            {
                _sy += y; _sp += p; _sr += r;
                if (++_cn >= 25)
                {
                    _tOffY = _sy / 25; _tOffP = _sp / 25; _tOffR = _sr / 25;
                    _collect = false;
                }
            }
        }
    }

    private void Out()
    {
        var remote = new IPEndPoint(IPAddress.Loopback, 4242);
        var sw = Stopwatch.StartNew();
        long lastCount = 0;
        double lastT = 0, acc = 0;
        double period = 1.0 / Math.Max(30, OutHz);
        var buf = new byte[48];

        while (_run)
        {
            double now = _sw.Elapsed.TotalSeconds;
            double rt = now - JitterBufferMs / 1000.0;
            double y, p, r;
            lock (_lock)
            {
                if (_bufCount == 0) { Thread.Sleep(2); continue; }
                if (_bufCount == 1) { var a = _buf[_bufCount - 1]; y = a.Y; p = a.P; r = a.R; }
                else
                {
                    int i = _bufCount - 2;
                    while (i > 0 && _buf[i].T > rt) i--;
                    var s0 = _buf[i];
                    var s1 = _buf[Math.Min(i + 1, _bufCount - 1)];
                    double span = s1.T - s0.T;
                    double f = span > 1e-6 ? Math.Clamp((rt - s0.T) / span, 0, 1) : 1;
                    if (s0.T > rt) f = 0;
                    // if render time is past the newest sample, hold the newest (no wild extrapolation)
                    if (rt > _buf[_bufCount - 1].T) { s0 = _buf[_bufCount - 1]; s1 = s0; f = 0; }
                    y = s0.Y + (s1.Y - s0.Y) * f;
                    p = s0.P + (s1.P - s0.P) * f;
                    r = s0.R + (s1.R - s0.R) * f;
                }
            }

            // ramp the recenter offset so the view glides instead of jumping
            _offY += (_tOffY - _offY) * 0.12;
            _offP += (_tOffP - _offP) * 0.12;
            _offR += (_tOffR - _offR) * 0.12;
            y = Wrap(y - _offY); p = Wrap(p - _offP); r = Wrap(r - _offR);

            double ty = Shape(y, Profile.YawGain, Profile.YawMax, Profile.Deadzone);
            double tp = Shape(p, Profile.PitchGain, Profile.PitchMax, Profile.Deadzone);
            double tr = Shape(r, Profile.RollGain, Profile.RollMax, Profile.Deadzone);
            double sm = Math.Clamp(Profile.Smooth, 0.05, 1.0);
            OutYaw += (ty - OutYaw) * sm;
            OutPitch += (tp - OutPitch) * sm;
            OutRoll += (tr - OutRoll) * sm;

            Buffer.BlockCopy(BitConverter.GetBytes(OutYaw), 0, buf, 24, 8);
            Buffer.BlockCopy(BitConverter.GetBytes(OutPitch), 0, buf, 32, 8);
            Buffer.BlockCopy(BitConverter.GetBytes(OutRoll), 0, buf, 40, 8);
            try { _out.Send(buf, 48, remote); } catch { }

            Packets++;
            double t = sw.Elapsed.TotalSeconds;
            if (t - lastT >= 1.0)
            {
                Hz = (Packets - lastCount) / (t - lastT);
                lastCount = Packets; lastT = t;
            }

            acc += period;
            double next = _sw.Elapsed.TotalSeconds;
            double sleepMs = (_sw.Elapsed.TotalSeconds + period - next) * 1000;
            Thread.Sleep((int)Math.Clamp(sleepMs, 1, 20));
        }
    }

    private static double Wrap(double d){ while (d > 180) d -= 360; while (d < -180) d += 360; return d; }
    private static double Shape(double input, double gain, double maxAbs, double deadzone)
    {
        if (maxAbs <= 0) return 0;
        double a = Math.Abs(input);
        if (a <= deadzone) return 0;
        a -= deadzone;
        double mag = maxAbs * Math.Tanh(gain * a / maxAbs);
        if (mag > maxAbs * 0.999) mag = maxAbs * 0.999;
        return input < 0 ? -mag : mag;
    }

    public void Dispose()
    {
        _run = false;
        try { _in.Dispose(); } catch { }
        try { _out.Dispose(); } catch { }
    }
}