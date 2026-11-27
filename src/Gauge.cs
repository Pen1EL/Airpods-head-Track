namespace AirPodsTracker;

/// <summary>Live yaw/pitch/roll bars built from plain Panels (no custom painting).</summary>
public sealed class Gauge : Panel
{
    private sealed class Row
    {
        public Label Name = new(), Value = new();
        public Panel Track = new(), Fill = new(), Tick = new();
        public double Max;
    }

    private readonly Row[] _rows = { new(), new(), new() };
    private readonly Label _foot = new();

    public Gauge()
    {
        DoubleBuffered = true;
        BackColor = Color.FromArgb(252, 252, 254);
        Build("yaw", 0, Color.FromArgb(46, 134, 171));
        Build("pitch", 1, Color.FromArgb(224, 142, 69));
        Build("roll", 2, Color.FromArgb(142, 125, 190));
        _foot.SetBounds(10, 108, 880, 20);
        _foot.Font = new Font("Consolas", 9f);
        _foot.ForeColor = Color.FromArgb(110, 110, 120);
        Controls.Add(_foot);
    }

    private void Build(string name, int i, Color color)
    {
        var r = _rows[i];
        int y = 6 + i * 34;
        r.Name.Text = name;
        r.Name.Font = new Font("Consolas", 9f, FontStyle.Bold);
        r.Name.ForeColor = Color.FromArgb(70, 70, 80);
        r.Name.SetBounds(10, y + 2, 56, 18);

        r.Track.SetBounds(70, y + 3, 740, 18);
        r.Track.BackColor = Color.FromArgb(232, 234, 240);
        r.Track.BorderStyle = BorderStyle.FixedSingle;

        r.Fill.BackColor = color;
        r.Fill.SetBounds(0, 0, 0, 16);
        r.Track.Controls.Add(r.Fill);

        r.Tick.BackColor = Color.FromArgb(150, 154, 164);
        r.Tick.SetBounds(368, 0, 2, 16);
        r.Track.Controls.Add(r.Tick);

        r.Value.Font = new Font("Consolas", 9f, FontStyle.Bold);
        r.Value.ForeColor = color;
        r.Value.TextAlign = ContentAlignment.MiddleRight;
        r.Value.SetBounds(816, y, 80, 20);

        Controls.Add(r.Name);
        Controls.Add(r.Track);
        Controls.Add(r.Value);
    }

    public void SetScale(double yaw, double pitch, double roll)
    {
        _rows[0].Max = yaw; _rows[1].Max = pitch; _rows[2].Max = roll;
    }

    public void SetValues(double yaw, double pitch, double roll, double hz, string state)
    {
        Apply(_rows[0], yaw);
        Apply(_rows[1], pitch);
        Apply(_rows[2], roll);
        _foot.Text = string.Format("{0:0.0} Hz   {1}", hz, state);
    }

    private static void Apply(Row r, double v)
    {
        int w = r.Track.ClientSize.Width;
        if (w <= 4) w = 738;
        int half = w / 2;
        if (r.Max <= 0.01)
        {
            r.Fill.SetBounds(0, 0, 0, 16);
            r.Value.Text = "off";
            return;
        }
        double frac = Math.Clamp(v / r.Max, -1.0, 1.0);
        int len = (int)Math.Round(Math.Abs(frac) * half);
        if (len < 1) { r.Fill.SetBounds(half, 0, 1, 16); }
        else if (frac >= 0) r.Fill.SetBounds(half, 0, len, 16);
        else r.Fill.SetBounds(half - len, 0, len, 16);
        r.Value.Text = v.ToString("0.0");
    }
}