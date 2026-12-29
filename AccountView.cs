using System;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ClaudeUsageMeter;

internal static class Ui
{
    public static SolidColorBrush Brush(string hex) => new((Color)ColorConverter.ConvertFromString(hex));

    public static TextBlock Text(double size, bool semi, string color) => new()
    {
        FontFamily = new FontFamily("Segoe UI"), FontSize = size, FontWeight = semi ? FontWeights.SemiBold : FontWeights.Normal,
        Foreground = Brush(color),
        HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
    };
}

/// <summary>Khối hiển thị của một tài khoản: tên (khi có nhiều tài khoản), 2 bộ vòng 5h/7 ngày, dòng thanh toán.</summary>
public sealed class AccountView
{
    sealed class Col
    {
        public readonly StackPanel Root = new() { Width = 112, Margin = new Thickness(2, 0, 2, 0), Background = Brushes.Transparent };
        public readonly RingMeter Ring = new() { HorizontalAlignment = HorizontalAlignment.Center };
        public readonly TextBlock Remain = Ui.Text(12.5, true, "#E8ECF4");
        public readonly TextBlock Pace = Ui.Text(11.5, true, "#A0A8B8");
        public Col()
        {
            Root.Children.Add(Ring);
            Remain.Margin = new Thickness(0, 3, 0, 0);
            Root.Children.Add(Remain); Root.Children.Add(Pace);
        }
    }

    public readonly AccountConfig Config;
    public readonly StackPanel Root = new() { Margin = new Thickness(4, 0, 4, 0) };
    readonly TextBlock _name = Ui.Text(11.5, true, "#A0A8B8");
    readonly TextBlock _billing = Ui.Text(10.5, false, "#8A93A6");
    readonly Col _session = new(), _week = new();

    public UsageSnapshot? Snap;
    public string? Error;
    public string ErrorKey = "st.err";

    public AccountView(AccountConfig cfg)
    {
        Config = cfg; Snap = cfg.Last;
        _name.Margin = new Thickness(0, 0, 0, 4);
        _name.TextTrimming = TextTrimming.CharacterEllipsis; _name.TextWrapping = TextWrapping.NoWrap;
        var cols = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        cols.Children.Add(_session.Root); cols.Children.Add(_week.Root);
        _billing.Margin = new Thickness(0, 6, 0, 0);
        Root.Children.Add(_name); Root.Children.Add(cols); Root.Children.Add(_billing);
    }

    public string DisplayName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Config.Name)) return Config.Name!;
            if (!string.IsNullOrWhiteSpace(Config.Email)) { var e = Config.Email!; var at = e.IndexOf('@'); return at > 0 ? e[..at] : e; }
            return Loc.T("acct.def");
        }
    }

    public void Render(DateTimeOffset now, bool multi)
    {
        _name.Text = (Error is null ? "" : "⚠ ") + DisplayName;
        _name.Foreground = Ui.Brush(Error is null ? "#A0A8B8" : "#FF8A8E");
        _name.ToolTip = Error ?? Config.Email;
        _name.Visibility = multi ? Visibility.Visible : Visibility.Collapsed;
        Show(_session, Snap?.Session, now, true);
        Show(_week, Snap?.Week, now, false);
        UpdateBilling(now);
    }

    static void Show(Col col, UsageWindow? w, DateTimeOffset now, bool isSession)
    {
        if (w is null) { col.Ring.Clear(); col.Remain.Text = Loc.T("nodata"); col.Pace.Text = ""; col.Root.ToolTip = null; return; }

        double usage = w.Percent / 100;
        double? el = w.ElapsedFraction(now);
        var color = Palette.ForPace(usage, el);
        col.Ring.Set(usage, el, color, $"{w.Percent:0}%", Loc.T(isSession ? "w5" : "w7"));
        col.Pace.Foreground = new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B));

        var tip = new StringBuilder();
        tip.Append(Loc.T(isSession ? "tip.s" : "tip.w"));
        tip.Append('\n').Append(Loc.F("tip.used", Math.Round(w.Percent)));
        if (el is { } e) tip.Append(Loc.F("tip.elapsed", Math.Round(e * 100)));

        if (w.ResetAt is { } r)
        {
            var rem = r - now; if (rem < TimeSpan.Zero) rem = TimeSpan.Zero;
            col.Remain.Text = Loc.F("remain", FormatSpan(rem));
            tip.Append('\n').Append(Loc.F("tip.remain", AlertEngine.FormatLong(rem), r.ToLocalTime().ToString("HH:mm dd/MM")));
        }
        else col.Remain.Text = Loc.T("remain.unk");

        var d = Palette.Diff(usage, el);
        col.Pace.Text = d switch
        {
            null => "",
            > 2 => Loc.F("pace.fast", Math.Round(d.Value)),
            < -2 => Loc.F("pace.slow", Math.Round(-d.Value)),
            _ => Loc.T("pace.even"),
        };
        if (d is { } dd)
            tip.Append('\n').Append(dd > 2 ? Loc.F("tip.fast", Math.Round(dd)) : dd < -2 ? Loc.F("tip.slow", Math.Round(-dd)) : Loc.T("tip.even"));
        if (el is >= 0.03)
            tip.Append('\n').Append(Loc.F("tip.proj", Math.Round(usage / el.Value * 100)));
        tip.Append('\n').Append(Loc.T("tip.legend"));
        col.Root.ToolTip = tip.ToString();
    }

    static string FormatSpan(TimeSpan t)
    {
        if (t.TotalHours >= 24) return Loc.F("span.dh", (int)t.TotalDays, t.Hours);
        if (t.TotalMinutes >= 60) return Loc.F("span.hm", (int)t.TotalHours, t.Minutes);
        return Loc.F("span.m", Math.Max(0, (int)Math.Ceiling(t.TotalMinutes)));
    }

    void UpdateBilling(DateTimeOffset now)
    {
        if (Config.BillingDay is not { } bd || bd < 1 || bd > 31) { _billing.Visibility = Visibility.Collapsed; return; }
        var today = now.LocalDateTime.Date;
        DateTime Due(int y, int m) => new(y, m, Math.Min(bd, DateTime.DaysInMonth(y, m)));
        var due = Due(today.Year, today.Month);
        if (due < today) { var n = today.AddMonths(1); due = Due(n.Year, n.Month); }
        int days = (due - today).Days;
        _billing.Visibility = Visibility.Visible;
        _billing.Text = days == 0 ? Loc.F("bill.today", due.ToString("dd/MM")) : Loc.F("bill.days", due.ToString("dd/MM"), days);
        _billing.Foreground = Ui.Brush(days <= 3 ? "#FFB020" : "#8A93A6");
    }
}
