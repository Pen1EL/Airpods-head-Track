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
    public double Smooth = 0.55, Deadzone = 1.2;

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
        RollMax = 45, RollGain = 1.0, Smooth = 1.0, Deadzone = 0
    };
}

public sealed class Shaper : IDisposable
{
    private readonly UdpClient _in;
    private readonly UdpClient _out = new();
    private Thread? _thread;
    private volatile bool _run;

    public Profile Profile = Profile.Ets2;
    public bool InvertYaw, InvertPitch, InvertRoll;
    public bool AutoCenter = true;
    private volatile bool _recenter;
    public void Recenter() { _recenter = true; AutoCenter = true; }

    public double OutYaw { get; private set; }
    public double OutPitch { get; private set; }
    public double OutRoll { get; private set; }
    public double Hz { get; private set; }
    public long Packets { get; private set; }
    public bool Centered { get; private set; }

    public Shaper(int inPort = 4243)
    {
        _in = new UdpClient(new IPEndPoint(IPAddress.Loopback, inPort));
        try { _in.Client.ReceiveBufferSize = 1 << 20; } catch { }
    }

    public void Start()
    {
        _run = true;
        _thread = new Thread(Loop) { IsBackground = true };
        _thread.Start();
    }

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

    private void Loop()
    {
        var remote = new IPEndPoint(IPAddress.Loopback, 4242);
        double oy = 0, op = 0, orr = 0, cy = 0, cp = 0, cr = 0;
        int cn = 0;
        bool emaInit = false;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        long lastCount = 0;
        double lastT = 0;

        while (_run)
        {
            byte[] data;
            try { IPEndPoint? ep = null; data = _in.Receive(ref ep!); }
            catch { break; }
            if (data.Length != 48) continue;

            double yaw = BitConverter.ToDouble(data, 24);
            double pitch = BitConverter.ToDouble(data, 32);
            double roll = BitConverter.ToDouble(data, 40);
            if (InvertYaw) yaw = -yaw;
            if (InvertPitch) pitch = -pitch;
            if (InvertRoll) roll = -roll;

            if (_recenter) { _recenter = false; cn = 0; cy = cp = cr = 0; Centered = false; emaInit = false; }
            if (AutoCenter)
            {
                if (cn < 25)
                {
                    cy += yaw; cp += pitch; cr += roll; cn++;
                    if (cn == 25) { cy /= 25; cp /= 25; cr /= 25; Centered = true; }
                    continue;
                }
                yaw -= cy; pitch -= cp; roll -= cr;
            }

            double ty = Shape(yaw, Profile.YawGain, Profile.YawMax, Profile.Deadzone);
            double tp = Shape(pitch, Profile.PitchGain, Profile.PitchMax, Profile.Deadzone);
            double tr = Shape(roll, Profile.RollGain, Profile.RollMax, Profile.Deadzone);

            if (!emaInit) { oy = ty; op = tp; orr = tr; emaInit = true; }
            else
            {
                double s = Profile.Smooth;
                oy += (ty - oy) * s; op += (tp - op) * s; orr += (tr - orr) * s;
            }
            OutYaw = oy; OutPitch = op; OutRoll = orr;

            var buf = new byte[48];
            Buffer.BlockCopy(BitConverter.GetBytes(oy), 0, buf, 24, 8);
            Buffer.BlockCopy(BitConverter.GetBytes(op), 0, buf, 32, 8);
            Buffer.BlockCopy(BitConverter.GetBytes(orr), 0, buf, 40, 8);
            try { _out.Send(buf, 48, remote); } catch { }

            Packets++;
            double t = sw.Elapsed.TotalSeconds;
            if (t - lastT >= 1.0)
            {
                Hz = (Packets - lastCount) / (t - lastT);
                lastCount = Packets; lastT = t;
            }
        }
    }

    public void Dispose()
    {
        _run = false;
        try { _in.Dispose(); } catch { }
        try { _out.Dispose(); } catch { }
    }
}

