using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;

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
    public static Profile Msfs => new() { Key="flight", Label="X-Plane / MSFS / DCS", YawMax=180, YawGain=1.6, PitchMax=85, PitchGain=1.5, RollMax=45, RollGain=-1.0, Smooth=0.82, Deadzone=0 };
    public static Profile Raw => new() { Key="raw", Label="raw (no shaping)", YawMax=180, YawGain=1.0, PitchMax=85, PitchGain=1.0, RollMax=45, RollGain=-1.0, Smooth=1.0, Deadzone=0 };
}

public sealed class Shaper : IDisposable
{
    private struct S { public double T, Y, P, R; }
    private readonly UdpClient _in;      // 4243 binary (fallback)
    private UdpClient? _json;            // 4244 quaternion
    private readonly UdpClient _out = new();
    private readonly object _lock = new();
    private readonly S[] _buf = new S[16];
    private int _bufCount;
    private readonly Stopwatch _sw = Stopwatch.StartNew();
    private volatile bool _run;
    private long _lastJsonMs = -100000;
    private double _qw = 1, _qx, _qy, _qz;
    private bool _qInit;

    private volatile bool _collect;
    private int _cn;
    private double _sy, _sp, _sr, _tOffY, _tOffP, _tOffR, _offY, _offP, _offR;

    public Profile Profile = Profile.Ets2;
    public bool InvertYaw, InvertPitch, InvertRoll;
    public bool AutoCenter = true;
    public double JitterBufferMs = 80;
    public double OutHz = 100;
    public bool UsingQuaternion => Environment.TickCount64 - _lastJsonMs < 500;
    public string Source => UsingQuaternion ? "quaternion" : "euler";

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
        try
        {
            _json = new UdpClient(new IPEndPoint(IPAddress.Loopback, inPort + 1));
            _json.Client.ReceiveBufferSize = 1 << 20;
        }
        catch { _json = null; }
        _collect = AutoCenter;
    }

    public void Recenter() { _cn = 0; _sy = _sp = _sr = 0; _collect = true; AutoCenter = true; }

    public void Start()
    {
        _run = true;
        new Thread(RecvBinary) { IsBackground = true }.Start();
        if (_json != null) new Thread(RecvJson) { IsBackground = true }.Start();
        new Thread(Out) { IsBackground = true }.Start();
    }

    private void Push(double y, double p, double r)
    {
        if (InvertYaw) y = -y;
        if (InvertPitch) p = -p;
        if (InvertRoll) r = -r;
        lock (_lock)
        {
            if (_bufCount == _buf.Length) { Array.Copy(_buf, 1, _buf, 0, _buf.Length - 1); _bufCount--; }
            _buf[_bufCount++] = new S { T = _sw.Elapsed.TotalSeconds, Y = y, P = p, R = r };
        }
        if (_collect)
        {
            _sy += y; _sp += p; _sr += r;
            if (++_cn >= 25) { _tOffY = _sy/25; _tOffP = _sp/25; _tOffR = _sr/25; _collect = false; }
        }
    }

    private void RecvBinary()
    {
        while (_run)
        {
            byte[] d;
            try { IPEndPoint? ep = null; d = _in.Receive(ref ep!); } catch { break; }
            if (d.Length != 48) continue;
            if (UsingQuaternion) continue;   // quaternion stream is live, ignore euler
            Push(BitConverter.ToDouble(d, 24), BitConverter.ToDouble(d, 32), BitConverter.ToDouble(d, 40));
        }
    }

    private void RecvJson()
    {
        while (_run)
        {
            byte[] d;
            try { IPEndPoint? ep = null; d = _json!.Receive(ref ep!); } catch { break; }
            var text = Encoding.UTF8.GetString(d);
            var q = ParseQuat(text);
            if (q == null) continue;
            _lastJsonMs = Environment.TickCount64;
            var (w, x, y, z) = q.Value;
            double n = Math.Sqrt(w*w + x*x + y*y + z*z);
            if (n < 1e-6) continue;
            w /= n; x /= n; y /= n; z /= n;

            if (!_qInit) { _qw = w; _qx = x; _qy = y; _qz = z; _qInit = true; }
            else
            {
                double dot = w*_qw + x*_qx + y*_qy + z*_qz;
                double sg = dot < 0 ? -1.0 : 1.0;
                const double A = 0.18;
                _qw += (w*sg - _qw) * A;
                _qx += (x*sg - _qx) * A;
                _qy += (y*sg - _qy) * A;
                _qz += (z*sg - _qz) * A;
                double m = Math.Sqrt(_qw*_qw + _qx*_qx + _qy*_qy + _qz*_qz);
                if (m > 1e-9) { _qw /= m; _qx /= m; _qy /= m; _qz /= m; }
            }

            double yaw = Math.Atan2(2*(_qw*_qz + _qx*_qy), 1 - 2*(_qy*_qy + _qz*_qz)) * 180/Math.PI;
            double pitch = Math.Asin(Math.Clamp(2*(_qw*_qy - _qz*_qx), -1, 1)) * 180/Math.PI;
            double roll = Math.Atan2(2*(_qw*_qx + _qy*_qz), 1 - 2*(_qx*_qx + _qy*_qy)) * 180/Math.PI;
            Push(yaw, pitch, -roll);        }
    }

    private static (double, double, double, double)? ParseQuat(string s)
    {
        int i = s.IndexOf("\"quaternion\"", StringComparison.Ordinal);
        if (i < 0) return null;
        i = s.IndexOf('[', i);
        if (i < 0) return null;
        int j = s.IndexOf(']', i);
        if (j < 0) return null;
        var parts = s.Substring(i + 1, j - i - 1).Split(',');
        if (parts.Length < 4) return null;
        if (!double.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var w)) return null;
        if (!double.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x)) return null;
        if (!double.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var y)) return null;
        if (!double.TryParse(parts[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var z)) return null;
        return (w, x, y, z);
    }

    private void Out()
    {
        var remote = new IPEndPoint(IPAddress.Loopback, 4242);
        var sw = Stopwatch.StartNew();
        long lastCount = 0; double lastT = 0;
        var buf = new byte[48];

        while (_run)
        {
            double rt = _sw.Elapsed.TotalSeconds - JitterBufferMs / 1000.0;
            double y, p, r;
            lock (_lock)
            {
                if (_bufCount == 0) { Thread.Sleep(2); continue; }
                if (_bufCount == 1) { var a = _buf[0]; y = a.Y; p = a.P; r = a.R; }
                else
                {
                    int i = _bufCount - 2;
                    while (i > 0 && _buf[i].T > rt) i--;
                    var s0 = _buf[i];
                    var s1 = _buf[Math.Min(i + 1, _bufCount - 1)];
                    if (rt > _buf[_bufCount - 1].T) { s0 = _buf[_bufCount - 1]; s1 = s0; }
                    double span = s1.T - s0.T;
                    double f = span > 1e-6 ? Math.Clamp((rt - s0.T) / span, 0, 1) : 1;
                    y = s0.Y + (s1.Y - s0.Y) * f;
                    p = s0.P + (s1.P - s0.P) * f;
                    r = s0.R + (s1.R - s0.R) * f;
                }
            }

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
            if (t - lastT >= 1.0) { Hz = (Packets - lastCount) / (t - lastT); lastCount = Packets; lastT = t; }
            Thread.Sleep(6);
        }
    }

    private static double Wrap(double d) { while (d > 180) d -= 360; while (d < -180) d += 360; return d; }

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
        try { _json?.Dispose(); } catch { }
        try { _out.Dispose(); } catch { }
    }
}