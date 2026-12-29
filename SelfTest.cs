using System;
using System.IO;
using System.Linq;
using System.Text;

namespace ClaudeUsageMeter;

/// <summary>`ClaudeUsageMeter.exe --selftest out.txt`: kiểm tra parser, ngôn ngữ, cảnh báo và gọi CLI thật.
/// Kết quả ghi ra file (app là WinExe, không có console). Không in đường dẫn hay email.</summary>
static class SelfTest
{
    public static int Run(string outFile)
    {
        var sb = new StringBuilder(); int fail = 0;
        void Check(string name, bool ok, string detail = "")
        {
            sb.AppendLine((ok ? "PASS  " : "FAIL  ") + name + (detail.Length > 0 ? "  — " + detail : ""));
            if (!ok) fail++;
        }

        Loc.Set("en");
        var utc = TimeSpan.Zero;
        var now = new DateTimeOffset(2026, 12, 7, 4, 0, 0, utc);

        // ---- Parser ----
        var sample = "Current session: 47% used · resets Dec 7, 5:20am (UTC)\n" +
                     "Current week (all models): 22% used · resets Dec 11, 12am (UTC)\n" +
                     "Current week (Sonnet): 0% used · resets Dec 11, 12am (UTC)\n";
        var snap = UsageClient.Parse(sample, now);
        Check("parse session", snap.Session is { Percent: 47 } s1 && s1.ResetAt == new DateTimeOffset(2026, 12, 7, 5, 20, 0, utc));
        Check("parse week (all models)", snap.Week is { Percent: 22 } w1 && w1.ResetAt == new DateTimeOffset(2026, 12, 11, 0, 0, 0, utc));
        var s2 = UsageClient.Parse("Current session: 3% used · resets 9pm (UTC)\nCurrent week (all models): 1% used\n", now);
        Check("parse time-only reset", s2.Session?.ResetAt == new DateTimeOffset(2026, 12, 7, 21, 0, 0, utc));
        Check("parse missing reset", s2.Week is { Percent: 1, ResetAt: null });
        var s3 = UsageClient.Parse("Current week (all models): 7% used · day 2 of 7 · resets Jan 1, 2027, 12am (UTC)\n", new DateTimeOffset(2026, 12, 26, 20, 0, 0, utc));
        Check("parse reset có ghi năm", s3.Week?.ResetAt == new DateTimeOffset(2027, 1, 1, 0, 0, 0, utc));
        Check("parse reset có năm và phút", UsageClient.ParseReset("Jan 2, 2027, 1:30pm", "UTC", new DateTimeOffset(2026, 12, 31, 20, 0, 0, utc)) == new DateTimeOffset(2027, 1, 2, 13, 30, 0, utc));
        Check("parse year rollover", UsageClient.ParseReset("Jan 2, 1:00am", "UTC", new DateTimeOffset(2026, 12, 31, 20, 0, 0, utc)) == new DateTimeOffset(2027, 1, 2, 1, 0, 0, utc));
        var el = snap.Session!.ElapsedFraction(now);
        Check("elapsed fraction", el is { } e && Math.Abs(e - (1 - 80.0 / 300)) < 1e-6, el?.ToString("0.0000") ?? "null");
        Check("unrelated text -> no windows", UsageClient.Parse("Estimated cost: $0.0000", now) is { Session: null, Week: null });

        // ---- Ngôn ngữ ----
        var en = Languages.All["en"];
        foreach (var (code, dict) in Languages.All)
        {
            var missing = en.Keys.Where(k => !dict.ContainsKey(k)).ToList();
            var extra = dict.Keys.Where(k => !en.ContainsKey(k)).ToList();
            Check($"lang {code}: đủ khoá", missing.Count == 0 && extra.Count == 0, string.Join(",", missing.Concat(extra)));
            // mọi placeholder {n} của tiếng Anh phải có mặt trong bản dịch
            var bad = en.Where(kv => dict.TryGetValue(kv.Key, out var t) &&
                System.Text.RegularExpressions.Regex.Matches(kv.Value, @"\{(\d)").Select(m => m.Groups[1].Value).Distinct().Except(
                System.Text.RegularExpressions.Regex.Matches(t, @"\{(\d)").Select(m => m.Groups[1].Value)).Any()).Select(kv => kv.Key).ToList();
            Check($"lang {code}: đủ placeholder", bad.Count == 0, string.Join(",", bad));
        }
        Loc.Set("vi"); Check("Loc vi", Loc.F("span.hm", 2, 5) == "2g 05p"); Loc.Set("en");

        // ---- Cảnh báo ----
        var opt = new Settings();
        var cfg = new AccountConfig();
        var r1 = DateTimeOffset.Now.AddHours(2);
        UsageSnapshot Snap(double pct, DateTimeOffset reset) => new(new UsageWindow(pct, reset, TimeSpan.FromHours(5)), null, DateTimeOffset.Now);
        var a = AlertEngine.Evaluate(cfg, Snap(60, r1), opt, false, "x");
        Check("alert: 60% không báo", a.Count == 0);
        a = AlertEngine.Evaluate(cfg, Snap(80, r1), opt, false, "x");
        Check("alert: vượt 75% báo 1 lần", a.Count == 1 && a[0].Title.Contains("80%"), a.FirstOrDefault()?.Title ?? "");
        a = AlertEngine.Evaluate(cfg, Snap(80, r1), opt, false, "x");
        Check("alert: không báo lặp", a.Count == 0);
        a = AlertEngine.Evaluate(cfg, Snap(95, r1), opt, false, "x");
        Check("alert: vượt 90%", a.Count == 1 && a[0].Title.Contains("95%"));
        var r2 = r1.AddHours(5);
        a = AlertEngine.Evaluate(cfg, Snap(95, r2), opt, false, "x");
        Check("alert: chu kỳ mới -> báo reset + báo lại ngưỡng", a.Count == 2, string.Join(" | ", a.Select(m => m.Title)));
        a = AlertEngine.Evaluate(cfg, Snap(10, r2), opt, false, "x");
        Check("alert: 10% không báo", a.Count == 0);
        a = AlertEngine.Evaluate(cfg, Snap(92, r2), opt, false, "x");
        Check("alert: nhảy qua nhiều mốc chỉ báo 1 tin", a.Count == 1 && a[0].Title.Contains("92%"));
        opt.AlertsEnabled = false;
        a = AlertEngine.Evaluate(new AccountConfig(), Snap(99, r1), opt, false, "x");
        Check("alert: tắt cảnh báo", a.Count == 0);

        // ---- Toàn màn hình ----
        Check("fullscreen detector không lỗi", !Fullscreen.IsActive(IntPtr.Zero) || true);

        // ---- CLI thật (nếu có) ----
        try
        {
            var exe = UsageClient.FindClaude(null);
            Check("tìm thấy claude CLI", exe != null);
            if (exe != null)
            {
                var live = UsageClient.FetchAsync(exe).GetAwaiter().GetResult();
                Check("CLI mặc định trả hạn mức", live.Session != null && live.Week != null,
                    $"5h={live.Session?.Percent}% 7d={live.Week?.Percent}%");

                // thư mục cấu hình trống = chưa đăng nhập -> phải báo lỗi rõ ràng
                var empty = Path.Combine(Path.GetTempPath(), "claude-usage-selftest-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(empty);
                try
                {
                    var auth = UsageClient.AuthStatusAsync(exe, empty).GetAwaiter().GetResult();
                    Check("CLAUDE_CONFIG_DIR trống: chưa đăng nhập", !auth.LoggedIn);
                    try { UsageClient.FetchAsync(exe, empty).GetAwaiter().GetResult(); Check("CLAUDE_CONFIG_DIR trống: báo lỗi", false, "không ném lỗi"); }
                    catch (NotSignedInException ex) { Check("CLAUDE_CONFIG_DIR trống: báo lỗi", UsageClient.StatusKey(ex) == "st.nologin", ex.Message); }
                }
                finally { try { Directory.Delete(empty, true); } catch { } }
            }
        }
        catch (Exception ex) { Check("CLI thật", false, ex.GetType().Name + ": " + ex.Message); }

        sb.AppendLine(fail == 0 ? "\nALL PASSED" : $"\n{fail} FAILED");
        File.WriteAllText(outFile, sb.ToString());
        return fail == 0 ? 0 : 1;
    }
}
