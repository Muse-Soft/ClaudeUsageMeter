using System;
using System.Collections.Generic;
using System.Linq;

namespace ClaudeUsageMeter;

public sealed record AlertMessage(string Title, string Body);

/// <summary>Quyết định khi nào cần báo: vượt mốc % (mỗi mốc 1 lần/chu kỳ) và khi khung được reset.</summary>
public static class AlertEngine
{
    public static List<AlertMessage> Evaluate(AccountConfig acct, UsageSnapshot snap, Settings opt, bool multi, string accountName)
    {
        var list = new List<AlertMessage>();
        var prefix = multi ? accountName + " · " : "";
        Process(list, snap.Session, acct.Alert.Session, prefix + Loc.T("w5"), opt);
        Process(list, snap.Week, acct.Alert.Week, prefix + Loc.T("w7"), opt);
        return list;
    }

    static void Process(List<AlertMessage> list, UsageWindow? w, WindowAlertState st, string label, Settings opt)
    {
        if (w is null) return;

        // Chu kỳ mới: giờ reset nhảy tới hơn nửa độ dài khung so với lần trước.
        bool newCycle = st.Reset is { } prev && w.ResetAt is { } cur && cur - prev > w.Length / 2;
        if (newCycle)
        {
            if (opt.AlertOnReset)
                list.Add(new AlertMessage(Loc.F("a.rtitle", label), Loc.F("a.rbody", Math.Round(w.Percent))));
            st.Fired.Clear();
        }
        if (w.ResetAt is { } r) st.Reset = r;

        // Mức dùng tụt xuống dưới mốc (reset không rõ giờ) -> cho phép báo lại.
        st.Fired.RemoveAll(t => w.Percent < t);

        if (!opt.AlertsEnabled) return;
        var crossed = opt.AlertThresholds.Where(t => w.Percent >= t && !st.Fired.Contains(t)).OrderBy(t => t).ToList();
        if (crossed.Count == 0) return;
        st.Fired.AddRange(crossed);
        var remain = w.ResetAt is { } ra ? FormatLong(ra - DateTimeOffset.Now) : "—";
        var when = w.ResetAt is { } rb ? rb.ToLocalTime().ToString("HH:mm dd/MM") : "—";
        list.Add(new AlertMessage(Loc.F("a.title", label, Math.Round(w.Percent)), Loc.F("a.body", remain, when)));
    }

    public static string FormatLong(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        if (t.TotalHours >= 24) return Loc.F("span.dhL", (int)t.TotalDays, t.Hours);
        if (t.TotalMinutes >= 60) return Loc.F("span.hmL", (int)t.TotalHours, t.Minutes);
        return Loc.F("span.mL", Math.Max(0, (int)Math.Ceiling(t.TotalMinutes)));
    }
}
