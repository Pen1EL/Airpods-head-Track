using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;

namespace AirPodsTracker;

internal static class Program
{
    public const string OfficialZipUrl = "https://magicpods.app/utils/magicaap.zip";
    public const string OfficialZipSha = "E16A8F1C6052432A388D33FDD4AC6D4F3CA909CF4C3DD37A152DB0E9342B66C2";

    public static string BaseDir => AppContext.BaseDirectory;
    public static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "AirPodsTracker");

    public static string BridgeExe
    {
        get
        {
            var bundled = Path.Combine(BaseDir, "payload", "aap-headtracker.exe");
            if (File.Exists(bundled)) return bundled;
            var dev = @"F:\sht\aap\bin\Release\net9.0-windows10.0.19041.0\aap-headtracker.exe";
            return File.Exists(dev) ? dev : bundled;
        }
    }

    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--check")
        {
            Console.OutputEncoding = Encoding.UTF8;
            var t = CheckTestMode(); Console.WriteLine("testmode   : " + t.Ok + "  " + t.Detail);
            var d = CheckDevice();  Console.WriteLine("driver     : " + d.Ok + "  " + d.Detail);
            var i = CheckInterface(); Console.WriteLine("interface  : " + i.Ok + "  " + i.Detail);
            Console.WriteLine("bridge exe : " + BridgeExe);
            Console.WriteLine("__RC=" + ((t.Ok && d.Ok && i.Ok) ? 0 : 1));
            return;
        }
        if (args.Length > 0 && args[0] == "--start-nogui")
        {
            int secs = args.Length > 1 && int.TryParse(args[1], out var s1) ? s1 : 15;
            var lg = Path.Combine(DataDir, "nogui.log");
            Directory.CreateDirectory(DataDir);
            void L(string m) { try { File.AppendAllText(lg, DateTime.Now.ToString("HH:mm:ss.fff") + " " + m + Environment.NewLine); } catch { } }
            try
            {
                L("warmup start");
                WarmUp(L);
                L("warmup done");
                int hop = GetFreeUdpPort(); L("hop port " + hop); var br = StartBridge(hop.ToString(), L);
                L("bridge up pid " + br.Id);
                Thread.Sleep(1500);
                L("creating shaper");
                var sh = new Shaper(hop) { Profile = Profile.Ets2 };
                L("shaper created, starting");
                sh.Start();
                for (int i = 0; i < secs; i++)
                {
                    Thread.Sleep(1000);
                    L(string.Format("t={0}s hz={1:0.0} yaw={2:0.0} pitch={3:0.0} roll={4:0.0} pkts={5}", i + 1, sh.Hz, sh.OutYaw, sh.OutPitch, sh.OutRoll, sh.Packets));
                }
                L("stopping");
                try { br.Kill(true); } catch { }
                L("__RC=0");
            }
            catch (Exception ex) { L("EXCEPTION " + ex); }
            return;
        }
        if (args.Length > 0 && args[0] == "--install-driver")
        {
            int rc = InstallDriver(Console.WriteLine);
            Console.WriteLine("__RC=" + rc);
            return;
        }
        AppDomain.CurrentDomain.UnhandledException += (_, e) => CrashLog("AppDomain", e.ExceptionObject as Exception);
        Application.ThreadException += (_, e) => CrashLog("UI", e.Exception);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }

    public sealed record RunResult(int ExitCode, string Output);

    public static RunResult Run(string exe, string args, int timeoutMs = 60000)
    {
        try
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            using var p = Process.Start(psi)!;
            var sb = new StringBuilder();
            p.OutputDataReceived += (_, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
            p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            if (!p.WaitForExit(timeoutMs)) { try { p.Kill(true); } catch { } return new RunResult(-1, "timeout"); }
            p.WaitForExit();
            return new RunResult(p.ExitCode, sb.ToString());
        }
        catch (Exception ex) { return new RunResult(-1, "error: " + ex.Message); }
    }

    public sealed record CheckResult(bool Ok, string Detail);

    public static CheckResult CheckTestMode()
    {
        var r = Run("bcdedit.exe", "/enum {current}");
        bool yes = r.Output.Contains("testsigning") && r.Output.Contains("Yes");
        if (yes) return new CheckResult(true, "on (reboot already done)");
        var d = CheckDevice();
        if (d.Ok) return new CheckResult(true, "on (inferred: unsigned MagicAAP driver is loaded)");
        return new CheckResult(false, "off or unknown -> press [Install driver]");
    }
    public static CheckResult CheckDevice()
    {
        var r = RunPs("$d=Get-PnpDevice -ErrorAction SilentlyContinue|Where-Object{$_.InstanceId -match '74ec2172'}|Select-Object -First 1;if($d){'{0}|{1}'-f $d.Status,$d.Problem}else{'NONE'}");
        var o = r.Output.Trim().Replace("\r", "").Replace("\n", "");
        if (o.Contains("CM_PROB_NONE")) return new CheckResult(true, "MagicAAP OK (" + o.Split('|')[0] + ")");
        if (o.Length == 0 || o == "NONE") return new CheckResult(false, "AAP device not found (AirPods not connected?)");
        if (o.Contains("CM_PROB_UNSIGNED_DRIVER")) return new CheckResult(false, "driver blocked by signing policy -> reboot into test mode");
        if (o.Contains("CM_PROB_DRIVER_FAILED_LOAD")) return new CheckResult(false, "driver failed to load (Code 39) -> test mode + reboot");
        return new CheckResult(false, "device problem: " + o);
    }

    public static CheckResult CheckInterface()
    {
        if (!File.Exists(BridgeExe)) return new CheckResult(false, "payload\\aap-headtracker.exe missing");
        var r = Run(BridgeExe, "list", 30000);
        bool ok = r.Output.Contains("openable");
        return new CheckResult(ok, ok ? "AAP interface openable" : "interface not usable (driver inactive)");
    }

    public static RunResult RunPs(string script, int timeoutMs = 60000)
    {
        var tmp = Path.Combine(Path.GetTempPath(), "apt_" + Guid.NewGuid().ToString("N") + ".ps1");
        File.WriteAllText(tmp, script, new UTF8Encoding(true));
        var r = Run("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + tmp + "\"", timeoutMs);
        try { File.Delete(tmp); } catch { }
        return r;
    }

    public static int InstallDriver(Action<string> log)
    {
        try
        {
            Directory.CreateDirectory(DataDir);

            if (!CheckTestMode().Ok)
            {
                log("[1/5] enabling Windows test mode ...");
                var b = Run("bcdedit.exe", "/set testsigning on");
                log("      " + b.Output.Trim());
            }
            else log("[1/5] test mode already on");

            var zip = Path.Combine(DataDir, "magicaap.zip");
            bool need = true;
            if (File.Exists(zip) && string.Equals(Sha256(zip), OfficialZipSha, StringComparison.OrdinalIgnoreCase))
            {
                need = false;
                log("[2/5] driver package cached, sha256 ok");
            }
            if (need)
            {
                log("[2/5] downloading MagicAAP driver from magicpods.app ...");
                using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
                http.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0");
                var bytes = http.GetByteArrayAsync(OfficialZipUrl).GetAwaiter().GetResult();
                File.WriteAllBytes(zip, bytes);
                var h = Sha256(zip);
                if (!string.Equals(h, OfficialZipSha, StringComparison.OrdinalIgnoreCase))
                {
                    log("      SHA256 MISMATCH, aborted. got " + h);
                    return 3;
                }
                log("      sha256 ok (" + h.Substring(0, 16) + "...)");
            }

            var exDir = Path.Combine(DataDir, "driver");
            if (Directory.Exists(exDir)) Directory.Delete(exDir, true);
            System.IO.Compression.ZipFile.ExtractToDirectory(zip, exDir);
            var inf = Directory.GetFiles(exDir, "MagicAAP.inf", SearchOption.AllDirectories).FirstOrDefault();
            if (inf == null) { log("      MagicAAP.inf not found in package"); return 4; }
            var dir = Path.GetDirectoryName(inf)!;
            var cat = Directory.GetFiles(dir, "*.cat").FirstOrDefault() ?? "";
            var cer = Path.Combine(dir, "signer.cer");

            log("[3/5] trusting the test-signing certificate ...");
            RunPs("$s=Get-AuthenticodeSignature '" + cat + "';" +
                  "if($s.SignerCertificate){Export-Certificate -Cert $s.SignerCertificate -FilePath '" + cer + "' -Force|Out-Null;" +
                  "Import-Certificate -FilePath '" + cer + "' -CertStoreLocation Cert:\\LocalMachine\\Root|Out-Null;" +
                  "Import-Certificate -FilePath '" + cer + "' -CertStoreLocation Cert:\\LocalMachine\\TrustedPublisher|Out-Null;'ok'}else{'nocert'}");

            log("[4/5] installing driver ...");
            var add = Run("pnputil.exe", "/add-driver \"" + inf + "\" /install");
            log("      " + add.Output.Replace("\r", " ").Replace("\n", " ").Trim());
            Run("pnputil.exe", "/scan-devices");
            Thread.Sleep(1500);

            var dev = CheckDevice();
            log("[5/5] device: " + dev.Detail);
            return dev.Ok ? 0 : 5;
        }
        catch (Exception ex)
        {
            log("install error: " + ex.Message);
            return 9;
        }
    }

    public static int GetFreeUdpPort()
    {
        var c = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
        int port = ((System.Net.IPEndPoint)c.Client.LocalEndPoint!).Port;
        c.Dispose();
        return port;
    }

    public static void CrashLog(string where, Exception? ex)
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            File.AppendAllText(Path.Combine(DataDir, "crash.log"),
                DateTime.Now.ToString("s") + " [" + where + "] " + ex + Environment.NewLine + Environment.NewLine);
        }
        catch { }
    }

    public static string Sha256(string path)
    {
        using var s = File.OpenRead(path);
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(s));
    }

    public static Process? StartBridge(string port, Action<string> log)
    {
        var psi = new ProcessStartInfo(BridgeExe, "bridge --start-format devmotion6 --head-mode 1 --port " + port)
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        var p = Process.Start(psi)!;
        log("[bridge] started pid " + p.Id);
        return p;
    }

    public static void WarmUp(Action<string> log)
    {
        foreach (var fmt in new[] { "legacy", "alternate" })
        {
            log("warm-up " + fmt + " (4s, enables head tracking) ...");
            var r = Run(BridgeExe, "probe --seconds 4 --start-format " + fmt + " --head-mode 1", 30000);
            var line = r.Output.Split('\n').FirstOrDefault(l => l.Contains("Probe summary"))?.Trim();
            if (line != null) log("  " + line);
        }
    }
}








