using CouponORama.Core.Rules;

namespace CouponORama.Core.Services;

/// <summary>How a Sync paces its Clips: random pauses between them, and a break after a stretch of clipping.</summary>
public sealed record ClipPacing(TimeSpan MinPause, TimeSpan MaxPause, TimeSpan ClipTimeBeforeBreak, TimeSpan Break)
{
    public static ClipPacing From(ClipSettings s) => new(
        TimeSpan.FromSeconds(s.MinPauseSeconds), TimeSpan.FromSeconds(s.MaxPauseSeconds),
        TimeSpan.FromMinutes(s.ClipMinutesBeforeBreak), TimeSpan.FromMinutes(s.BreakMinutes));

    /// <summary>The pause for a random number r in [0, 1]: MinPause + r × (MaxPause − MinPause).</summary>
    public TimeSpan Pause(double r) => MinPause + (MaxPause - MinPause) * r;

    /// <summary>Rough time to clip n Coupons, ignoring Meijer's response time.</summary>
    public TimeSpan Estimate(int clips)
    {
        if (clips <= 1) return TimeSpan.Zero;
        var pauses = Pause(0.5) * (clips - 1);
        var breaks = (int)(pauses / ClipTimeBeforeBreak);
        return pauses + Break * breaks;
    }
}

public enum WaitKind { Pause, Break }

public sealed record ClipWait(WaitKind Kind, TimeSpan Length);
