using System.Diagnostics;

namespace AirPodsTracker;

public sealed class MainForm : Form
{
    private static bool Zh = true;
    private static string S(string zh, string en) => Zh ? zh : en;

    private readonly Label _header = new();
    private readonly Label _lblChecks = new();
    private readonly Label _lblState = new();
    private readonly Gauge _gauge = new();
    private readonly TextBox _log = new();
    private readonly ComboBox _profile = new();
    private readonly CheckBox _invYaw = new();
    private readonly CheckBox _invPitch = new();
    private readonly CheckBox _autoCenter = new();
    private readonly CheckBox _invRoll = new();
    private readonly Button _btnCheck = new();
    private readonly Button _btnInstall = new();
    private readonly Button _btnStart = new();
    private readonly Button _btnStop = new();
    private readonly Button _btnHelp = new();
    private readonly Button _btnOtrk = new();
    private readonly Button _btnReboot = new();
    private readonly Button _btnLang = new();
    private readonly Button _btnCenter = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 500 };

    private Process? _bridge;
    private Shaper? _shaper;

    public MainForm()
    {
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Microsoft YaHei UI", 9);
        ClientSize = new Size(920, 700);
        MinimumSize = new Size(920, 700);
        StartPosition = FormStartPosition.CenterScreen;

        _header.SetBounds(0, 0, 920, 52);
        _header.Font = new Font("Microsoft YaHei UI", 13, FontStyle.Bold);
        _header.TextAlign = ContentAlignment.MiddleLeft;
        _header.Padding = new Padding(14, 0, 0, 0);

        _lblChecks.SetBounds(14, 52, 890, 86);
        _lblChecks.Font = new Font("Microsoft YaHei UI", 10f);

        _lblState.SetBounds(14, 146, 890, 22);
        _lblState.ForeColor = Color.DimGray;

        _gauge.SetBounds(4, 170, 912, 148);

        _log.Multiline = true;
        _log.ScrollBars = ScrollBars.Vertical;
        _log.ReadOnly = true;
        _log.Font = new Font("Consolas", 9);
        _log.SetBounds(0, 322, 920, 268);

        _profile.SetBounds(14, 602, 210, 26);
        _profile.DropDownStyle = ComboBoxStyle.DropDownList;
        _invYaw.SetBounds(238, 604, 100, 24);
        _invYaw.AutoSize = true;
        _invPitch.SetBounds(344, 604, 100, 24);
        _invPitch.AutoSize = true;
        _autoCenter.SetBounds(450, 604, 110, 24);
        _autoCenter.AutoSize = true;
        _autoCenter.Checked = true;
        _invRoll.SetBounds(556, 604, 100, 24);
        _invRoll.AutoSize = true;
        _invRoll.Checked = true;
        _btnLang.SetBounds(820, 598, 86, 30);

        _btnCheck.SetBounds(14, 646, 100, 32);
        _btnInstall.SetBounds(120, 646, 110, 32);
        _btnStart.SetBounds(236, 646, 110, 32);
        _btnStop.SetBounds(352, 646, 76, 32);
        _btnStop.Enabled = false;
        _btnHelp.SetBounds(434, 646, 146, 32);
        _btnOtrk.SetBounds(586, 646, 152, 32);
        _btnReboot.SetBounds(744, 646, 96, 32);
        _btnCenter.SetBounds(846, 646, 66, 32);

        Controls.AddRange(new Control[] { _header, _lblChecks, _lblState, _gauge, _log,
            _profile, _invYaw, _invPitch, _autoCenter, _invRoll, _btnLang,
            _btnCheck, _btnInstall, _btnStart, _btnStop, _btnHelp, _btnOtrk, _btnReboot, _btnCenter });

        _btnCheck.Click += (_, _) => RunChecks();
        _btnInstall.Click += (_, _) => InstallElevated();
        _btnStart.Click += (_, _) => StartTracking();
        _btnStop.Click += (_, _) => StopTracking();
        _btnHelp.Click += (_, _) => ShowHelp();
        _btnOtrk.Click += (_, _) => OpenUrl("https://github.com/opentrack/opentrack/releases/latest");
        _btnReboot.Click += (_, _) => Reboot();
        _btnCenter.Click += (_, _) => { _shaper?.Recenter(); Log(S("归中：朝正前方看 0.5 秒", "recenter: look straight ahead")); };
        _btnLang.Click += (_, _) => { Zh = !Zh; ApplyLanguage(); RunChecks(); };
        _invYaw.CheckedChanged += (_, _) => { if (_shaper != null) _shaper.InvertYaw = _invYaw.Checked; };
        _invPitch.CheckedChanged += (_, _) => { if (_shaper != null) _shaper.InvertPitch = _invPitch.Checked; };
        _profile.SelectedIndexChanged += (_, _) => ApplyScale();
        _invRoll.CheckedChanged += (_, _) => { if (_shaper != null) _shaper.InvertRoll = _invRoll.Checked; };

        _timer.Interval = 200;
        _timer.Tick += (_, _) => UpdateTelemetry();
        _timer.Start();
        ApplyLanguage();
        ApplyScale();
        _invYaw.Checked = true;
        RunChecks();
        FormClosing += (_, _) => StopTracking();
    }
    private void ApplyLanguage()
    {
        SuspendLayout();
        Text = S("AirPods 头瞄 for OpenTrack  v1.3", "AirPods Head Tracker for OpenTrack  v1.3");
        _header.Text = S("AirPods → OpenTrack   头瞄转发工具", "AirPods -> OpenTrack   head tracker bridge");
        _btnCheck.Text = S("一键检查", "Check");
        _btnInstall.Text = S("安装驱动", "Install driver");
        _btnStart.Text = S("开始跟踪", "Start tracking");
        _btnStop.Text = S("停止", "Stop");
        _btnHelp.Text = S("OpenTrack 设置", "OpenTrack setup");
        _btnOtrk.Text = S("下载 OpenTrack ↗", "Download OpenTrack ↗");
        _btnReboot.Text = S("重启电脑", "Reboot PC");
        _btnLang.Text = S("English", "中文");
        _btnCenter.Text = S("归中", "Center");
        _invYaw.Text = S("左右反转", "invert L/R");
        _invPitch.Text = S("上下反转", "invert U/D");
        _autoCenter.Text = S("自动归零", "auto center");
        _invRoll.Text = S("歪头反转", "invert roll");
        var sel = _profile.SelectedIndex;
        _profile.Items.Clear();
        var e2 = Profile.Ets2; e2.Label = S("欧卡/美卡（ETS2/ATS）", "ETS2 / ATS (truck)");
        var m2 = Profile.Msfs; m2.Label = S("X-Plane / MSFS / DCS", "X-Plane / MSFS / DCS");
        var r2 = Profile.Raw;  r2.Label = S("原始（不加工）", "raw (no shaping)");
        _profile.Items.Add(e2);
        _profile.Items.Add(m2);
        _profile.Items.Add(r2);
        _profile.SelectedIndex = sel < 0 ? 0 : sel;
        ResumeLayout(true);
        Refresh();
    }

    private void Log(string s)
    {
        if (InvokeRequired) { BeginInvoke(new Action<string>(Log), s); return; }
        _log.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + s + Environment.NewLine);
    }

    private void State(string s)
    {
        if (InvokeRequired) { BeginInvoke(new Action<string>(State), s); return; }
        _lblState.Text = s;
    }

    private static void SetRow(Label l, bool ok, string text)
    {
        l.Text = (ok ? "[OK]   " : "[FAIL] ") + text;
        l.ForeColor = ok ? Color.FromArgb(0, 120, 60) : Color.FromArgb(190, 40, 40);
    }

    private void RunChecks()
    {
        var test = Program.CheckTestMode();
        var dev = Program.CheckDevice();
        var iface = Program.CheckInterface();
        bool all = test.Ok && dev.Ok && iface.Ok;

        Log((test.Ok ? "[OK]   " : "[FAIL] ") + S("测试模式：", "test mode: ") + T(test.Detail));
        Log((dev.Ok ? "[OK]   " : "[FAIL] ") + S("MagicAAP 驱动：", "MagicAAP driver: ") + T(dev.Detail));
        Log((iface.Ok ? "[OK]   " : "[FAIL] ") + S("AAP 接口：", "AAP interface: ") + T(iface.Detail));

        _lblChecks.AutoSize = false;
        _lblChecks.ForeColor = all ? Color.FromArgb(0, 120, 60) : Color.FromArgb(190, 40, 40);
        _lblChecks.Text = S("自检：", "checks: ")
            + S("测试模式", "test mode") + (test.Ok ? " ✓" : " ✗") + "    "
            + S("MagicAAP 驱动", "MagicAAP driver") + (dev.Ok ? " ✓" : " ✗") + "    "
            + S("AAP 接口", "AAP interface") + (iface.Ok ? " ✓" : " ✗");

        if (!test.Ok || !dev.Ok || !iface.Ok)
        {
            Log(S("—— 缺东西的话，用这些地址 ——", "—— what to download ——"));
            Log(S("MagicAAP 驱动（点【安装驱动】可自动下载）：", "MagicAAP driver (or press [Install driver]): ") + "https://magicpods.app/magicaap/");
        }
        Log(S("OpenTrack（本工具只负责喂数据）：", "OpenTrack (install separately): ") + "https://github.com/opentrack/opentrack/releases/latest");
    }
    private static string T(string d)
    {
        if (!Zh) return d;
        if (d.StartsWith("on (inferred")) return "已开启（推断：未签名驱动已加载）";
        if (d.StartsWith("on (")) return "已开启";
        if (d.StartsWith("off or unknown")) return "未开启或未知 → 点【安装驱动】";
        if (d.StartsWith("MagicAAP OK")) return "正常，接口已就绪";
        if (d.Contains("not found")) return "找不到 AAP 设备（耳机没连上电脑？）";
        if (d.Contains("signing policy")) return "驱动被签名策略拦住 → 重启进测试模式";
        if (d.Contains("failed to load")) return "驱动加载失败 Code 39 → 需要测试模式 + 重启";
        if (d.Contains("openable")) return "可打开";
        if (d.Contains("not usable")) return "不可用（驱动没生效）";
        if (d.Contains("missing")) return "缺少 payload\\aap-headtracker.exe";
        return d;
    }

    private void ApplyScale()
    {
        if (_profile.SelectedItem is Profile pr) _gauge.SetScale(pr.YawMax, pr.PitchMax, pr.RollMax);
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show("open failed: " + ex.Message); }
    }

    private void InstallElevated()
    {
        try
        {
            Log(S("请求管理员权限，准备安装驱动……", "asking for administrator rights ..."));
            var psi = new ProcessStartInfo(Environment.ProcessPath!, "--install-driver")
            {
                Verb = "runas",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var pi = Process.Start(psi)!;
            pi.OutputDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data) && !e.Data.Contains("__RC=")) Log(e.Data!.Trim()); };
            pi.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) Log("! " + e.Data!.Trim()); };
            pi.BeginOutputReadLine();
            pi.BeginErrorReadLine();
            pi.WaitForExit();
            Log(S("安装进程结束，退出码 ", "installer exited with code ") + pi.ExitCode);
            RunChecks();
        }
        catch (Exception ex) { Log(S("提权被取消或失败：", "elevation cancelled or failed: ") + ex.Message); }
    }

    private void StartTracking()
    {
        if (_shaper != null) { Log(S("已经在跑了", "already running")); return; }
        if (!File.Exists(Program.BridgeExe)) { Log(S("缺少 payload\\aap-headtracker.exe", "payload\\aap-headtracker.exe missing")); return; }

        _btnStart.Enabled = false;
        _btnInstall.Enabled = false;
        Log("=== " + S("开始", "start") + " ===");

        var prof = (Profile)_profile.SelectedItem!;
        var invY = _invYaw.Checked;
        var invP = _invPitch.Checked;
        var ac = _autoCenter.Checked;

        var t = new Thread(() =>
        {
            try
            {
                State(S("预热中（legacy → alternate），请保持朝正前方……", "warming up (legacy -> alternate) ..."));
                Thread.Sleep(3000);
                Program.WarmUp(Log);
                State(S("正在启动桥接……", "starting bridge ..."));
                int hop = Program.GetFreeUdpPort();
                Log(S("桥接端口 ", "bridge port ") + hop);
                _bridge = Program.StartBridge(hop.ToString(), Log);
                Thread.Sleep(1500);
                _shaper = new Shaper(hop) { Profile = prof, InvertYaw = invY, InvertPitch = invP, InvertRoll = _invRoll.Checked, AutoCenter = ac };
                _shaper.Start();
                Log(S("运行中：", "running: ") + prof.Label);
                State(S("运行中（OpenTrack 监听 4242）—— 勾选反转可实时生效", "running -> 4242 (toggles apply live)"));
                BeginInvoke(new Action(() => { _btnStop.Enabled = true; }));
            }
            catch (Exception ex)
            {
                Log(S("启动失败：", "startup failed: ") + ex.Message);
                Program.CrashLog("StartTracking", ex);
                State(S("失败：", "failed: ") + ex.Message);
                BeginInvoke(new Action(() => { _btnStart.Enabled = true; _btnInstall.Enabled = true; }));
            }
        }) { IsBackground = true };
        t.Start();
    }

    private void StopTracking()
    {
        try { _shaper?.Dispose(); } catch { }
        _shaper = null;
        try { if (_bridge is { HasExited: false }) _bridge.Kill(true); } catch { }
        _bridge = null;
        if (!IsDisposed)
        {
            _btnStart.Enabled = true;
            _btnInstall.Enabled = true;
            _btnStop.Enabled = false;
            _gauge.SetValues(0, 0, 0, 0, S("已停止", "stopped"));
            State("");
        }
    }

    private void UpdateTelemetry()
    {
        if (_shaper == null) return;
        var s = _shaper;
        string state = (s.Packets == 0 && s.Hz < 0.5)
            ? S("没有数据：耳机戴了吗？连上了吗？iPhone 是否占着？", "no data - worn? connected?")
            : (s.Centered ? S("已标定", "centered") : S("标定中（朝正前方看）", "centering"));
        _gauge.SetValues(s.OutYaw, s.OutPitch, s.OutRoll, s.Hz, state + "  [" + s.Source + "]");
    }

    private void Reboot()
    {
        if (MessageBox.Show(S("15 秒后重启电脑？", "Reboot the PC in 15 seconds?"), S("确认", "Confirm"),
                MessageBoxButtons.YesNo) == DialogResult.Yes)
        {
            try { Process.Start("shutdown", "/r /t 15 /c \"AirPods Tracker\""); } catch { }
            Log(S("已安排重启", "reboot scheduled"));
        }
    }

    private void ShowHelp()
    {
        string help = S(
"OpenTrack 里设置一次：\n\n1) 打开 OpenTrack\n2) Input 选 UDP over network\n3) 端口填 4242\n4) 点 Start\n5) 回游戏里转头\n\n" +
"小技巧：\n- 方向反了：勾【左右反转】或【上下反转】，运行中勾选即时生效\n- 视角偏了：按 OpenTrack 的 Center 归零\n" +
"- 开车选 欧卡/美卡；飞行选 微软模拟飞行\n\n下载 OpenTrack：https://github.com/opentrack/opentrack/releases/latest",
"OpenTrack setup (once):\n\n1) open OpenTrack\n2) Input -> UDP over network\n3) port 4242\n4) press Start\n5) turn your head in-game\n\n" +
"Tips:\n- wrong direction: tick invert L/R or invert U/D, applies live\n- off-centre: press OpenTrack's Center hotkey\n" +
"- trucks: ETS2 profile; flight: MSFS profile\n\nDownload OpenTrack: https://github.com/opentrack/opentrack/releases/latest");
        MessageBox.Show(help, S("OpenTrack 设置", "OpenTrack setup"), MessageBoxButtons.OK, MessageBoxIcon.Information);
    }
}