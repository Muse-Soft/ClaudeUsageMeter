using System;

namespace ClaudeUsageMeter;

public sealed record UsageWindow(double Percent, DateTimeOffset? ResetAt, TimeSpan Length)
{
    /// <summary>Phần thời gian đã trôi qua của khung (0..1), null nếu không biết giờ reset.</summary>
    public double? ElapsedFraction(DateTimeOffset now)
    {
        if (ResetAt is null) return null;
        var remaining = (ResetAt.Value - now).TotalSeconds;
        return Math.Clamp(1 - remaining / Length.TotalSeconds, 0, 1);
    }
}

public sealed record UsageSnapshot(UsageWindow? Session, UsageWindow? Week, DateTimeOffset FetchedAt);
