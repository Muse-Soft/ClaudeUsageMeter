using System;

namespace ClaudeUsageMeter;

public static class Palette
{
    public static readonly (byte R, byte G, byte B) Green = (0x3D, 0xDC, 0x97);
    public static readonly (byte R, byte G, byte B) Amber = (0xFF, 0xB0, 0x20);
    public static readonly (byte R, byte G, byte B) Red = (0xFF, 0x5A, 0x5F);
    public static readonly (byte R, byte G, byte B) Time = (0x7F, 0xA8, 0xFF);

    /// <summary>Độ lệch (điểm %) giữa mức dùng và thời gian đã trôi: dương = dùng nhanh hơn nhịp đều.</summary>
    public static double? Diff(double usage, double? elapsed) => elapsed is null ? null : (usage - elapsed.Value) * 100;

    public static (byte R, byte G, byte B) ForPace(double usage, double? elapsed)
    {
        if (usage >= 0.9) return Red;
        var d = Diff(usage, elapsed);
        if (d is null || d <= 2) return Green;
        return d <= 15 ? Amber : Red;
    }
}
