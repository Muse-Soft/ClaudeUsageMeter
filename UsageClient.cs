using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ClaudeUsageMeter;

/// <summary>CLI chạy được nhưng chưa đăng nhập.</summary>
public sealed class NotSignedInException : Exception
{
    public NotSignedInException(string message) : base(message) { }
}

/// <summary>Gọi `claude -p "/usage"` và phân tích kết quả.</summary>
public static class UsageClient
{
    public static readonly TimeSpan SessionLength = TimeSpan.FromHours(5);
    public static readonly TimeSpan WeekLength = TimeSpan.FromDays(7);

    public const string EnvClaudePath = "CLAUDE_USAGE_CLAUDE_PATH";

    // ---------- Tìm claude CLI ----------
    public static string? FindClaude(string? overridePath)
    {
        // 0) Cấu hình tường minh: settings.json ("ClaudePath") rồi biến môi trường CLAUDE_USAGE_CLAUDE_PATH.
        //    Không có đường dẫn nào được ghi cứng trong mã nguồn.
        foreach (var configured in new[] { overridePath, Environment.GetEnvironmentVariable(EnvClaudePath) })
            if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured)) return configured;

        // 1) PATH
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                foreach (var name in new[] { "claude.exe", "claude.cmd" })
                {
                    var p = Path.Combine(dir.Trim(), name);
                    if (File.Exists(p)) return p;
                }
            }
            catch { }
        }

        // 2) cài đặt native
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var native = Path.Combine(home, ".local", "bin", "claude.exe");
        if (File.Exists(native)) return native;

        // 3) bản CLI đi kèm app Claude desktop: %LOCALAPPDATA%\Claude-Data\*\claude-code\<ver>\<hash>\claude.exe
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var best = new List<(Version v, DateTime t, string path)>();
        try
        {
            var root = Path.Combine(local, "Claude-Data");
            if (Directory.Exists(root))
            {
                foreach (var pkg in Directory.GetDirectories(root))
                {
                    var cc = Path.Combine(pkg, "claude-code");
                    if (!Directory.Exists(cc)) continue;
                    foreach (var verDir in Directory.GetDirectories(cc))
                    {
                        Version.TryParse(Path.GetFileName(verDir), out var v);
                        foreach (var exe in Directory.GetFiles(verDir, "claude.exe", SearchOption.AllDirectories))
                            best.Add((v ?? new Version(0, 0), File.GetLastWriteTime(exe), exe));
                    }
                }
            }
        }
        catch { }
        var pick = best.OrderByDescending(b => b.v).ThenByDescending(b => b.t).FirstOrDefault();
        if (pick.path != null) return pick.path;

        // 4) npm global
        var npm = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm", "claude.cmd");
        return File.Exists(npm) ? npm : null;
    }

    // ---------- Chạy CLI ----------
    static async Task<(string Out, string Err)> RunAsync(string exe, string? configDir, params string[] args)
    {
        var workDir = Path.Combine(Settings.Dir, "work");
        Directory.CreateDirectory(workDir);

        var psi = new ProcessStartInfo
        {
            WorkingDirectory = workDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        if (exe.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase))
        {
            psi.FileName = "cmd.exe";
            psi.ArgumentList.Add("/c"); psi.ArgumentList.Add(exe);
        }
        else psi.FileName = exe;
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.Environment["NO_COLOR"] = "1";
        if (!string.IsNullOrWhiteSpace(configDir)) psi.Environment["CLAUDE_CONFIG_DIR"] = configDir;

        Process? proc;
        try { proc = Process.Start(psi); }
        catch (Exception ex) { throw new InvalidOperationException(Loc.T("err.start") + ": " + ex.Message); }
        if (proc is null) throw new InvalidOperationException(Loc.T("err.start"));
        using (proc)
        {
            proc.StandardInput.Close();
            var outTask = proc.StandardOutput.ReadToEndAsync();
            var errTask = proc.StandardError.ReadToEndAsync();
            using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(90));
            try { await proc.WaitForExitAsync(cts.Token); }
            catch (OperationCanceledException)
            {
                try { proc.Kill(true); } catch { }
                throw new TimeoutException(Loc.T("err.timeout"));
            }
            return (await outTask, await errTask);
        }
    }

    public static async Task<UsageSnapshot> FetchAsync(string exe, string? configDir = null)
    {
        var (stdout, stderr) = await RunAsync(exe, configDir, "-p", "/usage", "--no-session-persistence");
        var snap = Parse(stdout, DateTimeOffset.Now);
        if (snap.Session is null && snap.Week is null)
        {
            // Thư mục chưa đăng nhập: /usage chỉ in "Estimated cost..." thay vì hạn mức.
            bool signedOut = false;
            try { signedOut = !(await AuthStatusAsync(exe, configDir)).LoggedIn; }
            catch { }
            if (signedOut) throw new NotSignedInException(Loc.T("err.nologin"));
            var msg = (stdout + "\n" + stderr).Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
            throw new InvalidDataException(Loc.T("err.parse") + (msg is null ? "" : ": " + msg));
        }
        return snap;
    }

    /// <summary>Khoá chuỗi ngắn cho dòng trạng thái; thông báo đầy đủ nằm ở tooltip.</summary>
    public static string StatusKey(Exception ex) => ex switch
    {
        NotSignedInException => "st.nologin",
        FileNotFoundException => "st.noclaude",
        TimeoutException => "st.timeout",
        InvalidDataException => "st.noread",
        _ => "st.err",
    };

    public sealed record AuthInfo(bool LoggedIn, string? Email);

    /// <summary>`claude auth status` (JSON): đã đăng nhập chưa và email của tài khoản.</summary>
    public static async Task<AuthInfo> AuthStatusAsync(string exe, string? configDir)
    {
        var (stdout, _) = await RunAsync(exe, configDir, "auth", "status");
        var i = stdout.IndexOf('{');
        if (i < 0) return new AuthInfo(false, null);
        using var doc = System.Text.Json.JsonDocument.Parse(stdout[i..]);
        var root = doc.RootElement;
        bool logged = root.TryGetProperty("loggedIn", out var l) && l.ValueKind == System.Text.Json.JsonValueKind.True;
        string? email = root.TryGetProperty("email", out var e) && e.ValueKind == System.Text.Json.JsonValueKind.String ? e.GetString() : null;
        return new AuthInfo(logged, email);
    }

    // ---------- Phân tích ----------
    public static UsageSnapshot Parse(string text, DateTimeOffset now)
    {
        var session = ParseLine(text, @"Current session", SessionLength, now);
        var week = ParseLine(text, @"Current week \(all models\)", WeekLength, now)
                   ?? ParseLine(text, @"Current week", WeekLength, now);
        return new UsageSnapshot(session, week, now);
    }

    static UsageWindow? ParseLine(string text, string label, TimeSpan length, DateTimeOffset now)
    {
        var m = Regex.Match(text,
            @"^[ \t]*" + label + @"[^:\r\n]*:[ \t]*(?<p>\d+(?:\.\d+)?)%[^\r\n]*?(?:resets[ \t]+(?<r>[^(\r\n]+?)[ \t]*(?:\((?<tz>[^)\r\n]+)\))?)?[ \t]*\r?$",
            RegexOptions.Multiline | RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        var pct = double.Parse(m.Groups["p"].Value, CultureInfo.InvariantCulture);
        DateTimeOffset? reset = null;
        if (m.Groups["r"].Success) reset = ParseReset(m.Groups["r"].Value.Trim(), m.Groups["tz"].Success ? m.Groups["tz"].Value : null, now);
        return new UsageWindow(pct, reset, length);
    }

    static readonly string[] Months = { "jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec" };

    /// <summary>Phân tích "Dec 7, 5:20am", "5:20am", "Dec 11, 12am", "Jan 1, 2027, 12am" (kèm tên múi giờ IANA).
    /// CLI chỉ ghi năm khi mốc reset rơi sang năm khác.</summary>
    public static DateTimeOffset? ParseReset(string s, string? tzName, DateTimeOffset now)
    {
        var m = Regex.Match(s, @"^(?:(?<mon>[A-Za-z]{3})[A-Za-z]*\.?[ \t]+(?<day>\d{1,2}),?[ \t]+(?:(?<y>\d{4}),?[ \t]+)?)?(?<h>\d{1,2})(?::(?<m>\d{2}))?[ \t]*(?<ap>am|pm)$", RegexOptions.IgnoreCase);
        if (!m.Success) return null;

        TimeZoneInfo tz = TimeZoneInfo.Local;
        if (!string.IsNullOrWhiteSpace(tzName))
        {
            try { tz = TimeZoneInfo.FindSystemTimeZoneById(tzName.Trim()); } catch { }
        }

        int h = int.Parse(m.Groups["h"].Value) % 12;
        if (m.Groups["ap"].Value.Equals("pm", StringComparison.OrdinalIgnoreCase)) h += 12;
        int min = m.Groups["m"].Success ? int.Parse(m.Groups["m"].Value) : 0;
        var nowTz = TimeZoneInfo.ConvertTime(now, tz).DateTime;

        DateTime dt;
        if (m.Groups["mon"].Success)
        {
            int mon = Array.IndexOf(Months, m.Groups["mon"].Value.ToLowerInvariant()) + 1;
            if (mon == 0) return null;
            int day = int.Parse(m.Groups["day"].Value);
            bool hasYear = m.Groups["y"].Success;
            int year = hasYear ? int.Parse(m.Groups["y"].Value) : nowTz.Year;
            if (year < 1 || year > 9999) return null;
            dt = new DateTime(year, mon, Math.Min(day, DateTime.DaysInMonth(year, mon)), h, min, 0);
            if (!hasYear && dt < nowTz.AddDays(-1)) dt = dt.AddYears(1);
        }
        else
        {
            dt = nowTz.Date.AddHours(h).AddMinutes(min);
            if (dt <= nowTz) dt = dt.AddDays(1);
        }
        return new DateTimeOffset(dt, tz.GetUtcOffset(dt));
    }
}
