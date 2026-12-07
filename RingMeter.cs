using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace ClaudeUsageMeter;

/// <summary>Hai vòng tròn tiến độ lồng nhau: ngoài = % đã dùng, trong = % thời gian đã trôi.</summary>
public sealed class RingMeter : FrameworkElement
{
    double _usage; double? _elapsed; Color _color = Colors.Gray; string _center = "—"; string _sub = "";

    public RingMeter() { Width = 104; Height = 104; }

    public void Set(double usage, double? elapsed, (byte R, byte G, byte B) color, string center, string sub)
    {
        _usage = Math.Clamp(usage, 0, 1); _elapsed = elapsed;
        _color = Color.FromRgb(color.R, color.G, color.B); _center = center; _sub = sub;
        InvalidateVisual();
    }

    public void Clear() { _usage = 0; _elapsed = null; _color = Colors.Gray; _center = "—"; _sub = ""; InvalidateVisual(); }

    protected override void OnRender(DrawingContext dc)
    {
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        double k = ActualWidth / 156;
        double outerR = 68 * k, outerW = 13 * k, innerR = 49 * k, innerW = 9 * k;
        var track = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));

        dc.DrawEllipse(null, new Pen(track, outerW), c, outerR, outerR);
        dc.DrawEllipse(null, new Pen(track, innerW), c, innerR, innerR);

        DrawArc(dc, c, outerR, _usage, new Pen(new SolidColorBrush(_color), outerW) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        if (_elapsed is { } e)
        {
            var tc = Color.FromRgb(Palette.Time.R, Palette.Time.G, Palette.Time.B);
            DrawArc(dc, c, innerR, e, new Pen(new SolidColorBrush(tc), innerW) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });

            // vạch trắng trên vòng ngoài tại vị trí "nhịp đều"
            var a = -Math.PI / 2 + e * 2 * Math.PI;
            var r0 = outerR - outerW / 2 - 1.5; var r1 = outerR + outerW / 2 + 1.5;
            dc.DrawLine(new Pen(Brushes.White, 1.6),
                new Point(c.X + r0 * Math.Cos(a), c.Y + r0 * Math.Sin(a)),
                new Point(c.X + r1 * Math.Cos(a), c.Y + r1 * Math.Sin(a)));
        }

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var big = new FormattedText(_center, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI Semibold"), 30 * k, Brushes.White, dpi);
        dc.DrawText(big, new Point(c.X - big.Width / 2, c.Y - big.Height / 2 - (_sub.Length > 0 ? 5 * k : 0)));
        if (_sub.Length > 0)
        {
            var small = new FormattedText(_sub, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 15 * k, new SolidColorBrush(Color.FromRgb(0xA0, 0xA8, 0xB8)), dpi);
            dc.DrawText(small, new Point(c.X - small.Width / 2, c.Y + 11 * k));
        }
    }

    static void DrawArc(DrawingContext dc, Point c, double r, double frac, Pen pen)
    {
        frac = Math.Clamp(frac, 0, 1);
        if (frac <= 0.0005) return;
        if (frac >= 0.9995) { dc.DrawEllipse(null, pen, c, r, r); return; }
        double a0 = -Math.PI / 2, a1 = a0 + frac * 2 * Math.PI;
        var p0 = new Point(c.X + r * Math.Cos(a0), c.Y + r * Math.Sin(a0));
        var p1 = new Point(c.X + r * Math.Cos(a1), c.Y + r * Math.Sin(a1));
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(p0, false, false);
            ctx.ArcTo(p1, new Size(r, r), 0, frac > 0.5, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
        dc.DrawGeometry(null, pen, g);
    }
}
