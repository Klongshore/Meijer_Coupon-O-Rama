using CouponORama.Core.Rules;
using CouponORama.Core.Services;

namespace CouponORama.Tests;

[TestClass]
public class ClipPacingTests
{
    [TestMethod]
    public void DefaultSettings_Pause_SpansThreeToTwentySevenSeconds()
    {
        var pacing = ClipPacing.From(new ClipSettings());

        Assert.AreEqual(TimeSpan.FromSeconds(3), pacing.Pause(0));
        Assert.AreEqual(TimeSpan.FromSeconds(27), pacing.Pause(1));
        Assert.AreEqual(TimeSpan.FromSeconds(15), pacing.Pause(0.5));
    }

    [TestMethod]
    public void CustomSettings_From_MapsAllFourValues()
    {
        var pacing = ClipPacing.From(new ClipSettings
        {
            MinPauseSeconds = 2, MaxPauseSeconds = 9, ClipMinutesBeforeBreak = 10, BreakMinutes = 4,
        });

        Assert.AreEqual(TimeSpan.FromSeconds(2), pacing.MinPause);
        Assert.AreEqual(TimeSpan.FromSeconds(9), pacing.MaxPause);
        Assert.AreEqual(TimeSpan.FromMinutes(10), pacing.ClipTimeBeforeBreak);
        Assert.AreEqual(TimeSpan.FromMinutes(4), pacing.Break);
    }

    [TestMethod]
    public void DefaultSettings_Estimate_105CouponsIs33MinutesAndFewerThanTwoIsZero()
    {
        var pacing = ClipPacing.From(new ClipSettings());

        Assert.AreEqual(TimeSpan.FromMinutes(33), pacing.Estimate(105));
        Assert.AreEqual(TimeSpan.Zero, pacing.Estimate(1));
        Assert.AreEqual(TimeSpan.Zero, pacing.Estimate(0));
    }

    [TestMethod]
    public void ShortRun_Estimate_HasNoBreak()
    {
        var pacing = new ClipPacing(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5));

        Assert.AreEqual(TimeSpan.FromSeconds(20), pacing.Estimate(3));
    }
}
