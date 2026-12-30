using CouponORama.Core.Meijer;
using CouponORama.Core.Models;
using CouponORama.Core.Rules;
using CouponORama.Core.Services;
using CouponORama.Core.Sync;
using Microsoft.Extensions.Time.Testing;
using Moq;

namespace CouponORama.Tests.Sync;

[TestClass]
public class SyncRunnerTests
{
    private static readonly ClipResult Ok = new(true, 0, "Clipped");
    private static readonly ClipResult Refused = new(false, 7, "Not available");

    private readonly Mock<ICouponSource> _source = new(MockBehavior.Strict);
    private readonly List<string> _attempted = [];
    private readonly List<TimeSpan> _delays = [];

    private static ClipPlan Plan(int count) => new(
        Enumerable.Range(1, count)
            .Select(i => new PlannedClip(
                new Coupon { Id = i.ToString(), Title = $"Coupon {i}" },
                new RuleMatch(MatchKind.Department, "dept Dairy", "Dairy")))
            .ToList(),
        0, 0, 0);

    /// <summary>Clip responses in order; an Exception in the list is thrown for that attempt.</summary>
    private void Respond(params object[] responses)
    {
        var queue = new Queue<object>(responses);
        _source.Setup(s => s.ClipAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) =>
            {
                _attempted.Add(id);
                return queue.Dequeue() switch
                {
                    Exception ex => Task.FromException<ClipResult>(ex),
                    ClipResult r => Task.FromResult(r),
                    var other => throw new InvalidOperationException($"Bad response {other}"),
                };
            });
    }

    private static readonly ClipPacing OneSecond = new(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1), TimeSpan.FromHours(1), TimeSpan.Zero);

    private SyncRunner Runner(ClipPacing? pacing = null, params double[] randoms)
    {
        var next = 0;
        var env = new SyncEnvironment(TimeProvider.System, () => randoms.Length == 0 ? 0 : randoms[next++], (span, _) =>
        {
            _delays.Add(span);
            return Task.CompletedTask;
        });
        return new SyncRunner(_source.Object, pacing ?? OneSecond, env);
    }

    [TestMethod]
    public async Task AllClipsSucceed_Clipped_EveryCouponClippedInOrder()
    {
        Respond(Ok, Ok, Ok);

        var result = await Runner().ClipAsync(Plan(3));

        CollectionAssert.AreEqual(new[] { "1", "2", "3" }, _attempted);
        CollectionAssert.AreEqual(new[] { "1", "2", "3" }, result.Outcomes.Select(o => o.Planned.Coupon.Id).ToArray());
        Assert.IsTrue(result.Outcomes.All(o => o.Result.Success));
        Assert.IsFalse(result.StoppedAtLimit);
        Assert.AreEqual(0, result.NotAttempted);
    }

    [TestMethod]
    public async Task RefusalMentionsLimit_Clipped_RunContinues()
    {
        Respond(Refused, Ok, Refused, new ClipResult(false, 12, "Invalid coupon limit per household"), Ok, Ok);

        var result = await Runner().ClipAsync(Plan(6));

        Assert.HasCount(6, _attempted);
        Assert.IsFalse(result.StoppedAtLimit);
        Assert.AreEqual(0, result.NotAttempted);
    }

    [TestMethod]
    public async Task ApiErrorMentionsRateLimit_Clipped_RunContinues()
    {
        Respond(Ok, new MeijerApiException("Meijer API 429 for api/offers/Clip: rate limit exceeded"), Ok);

        var result = await Runner().ClipAsync(Plan(3));

        Assert.HasCount(3, _attempted);
        Assert.IsFalse(result.StoppedAtLimit);
    }

    [TestMethod]
    public async Task ThreeGenericRefusalsInARow_Clipped_StopsAsClipLimit()
    {
        Respond(Ok, Refused, Refused, Refused);

        var result = await Runner().ClipAsync(Plan(6));

        Assert.HasCount(4, _attempted);
        Assert.IsTrue(result.StoppedAtLimit);
        Assert.AreEqual(2, result.NotAttempted);
    }

    [TestMethod]
    public async Task SuccessBetweenRefusals_Clipped_ResetsCountAndDoesNotStop()
    {
        Respond(Refused, Ok, Refused, Refused, Ok);

        var result = await Runner().ClipAsync(Plan(5));

        Assert.HasCount(5, _attempted);
        Assert.IsFalse(result.StoppedAtLimit);
        Assert.AreEqual(0, result.NotAttempted);
    }

    [TestMethod]
    public async Task FourAttempts_Clipped_WaitsOnlyBetweenClips()
    {
        Respond(Ok, Ok, Ok, Ok);

        await Runner().ClipAsync(Plan(4));

        Assert.HasCount(3, _delays);
    }

    [TestMethod]
    public async Task RandomNumbers0_1_Half_Clipped_WaitsMinMaxAndMiddle()
    {
        Respond(Ok, Ok, Ok, Ok);
        var pacing = new ClipPacing(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(27), TimeSpan.FromHours(1), TimeSpan.Zero);

        await Runner(pacing, 0, 1, 0.5).ClipAsync(Plan(4));

        CollectionAssert.AreEqual(
            new[] { TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(27), TimeSpan.FromSeconds(15) }, _delays);
    }

    /// <summary>Each Clip takes 1 minute of fake time; each Delay advances the clock by its span.</summary>
    private SyncRunner TimedRunner(ClipPacing pacing, TimeSpan clipTime, Action? onRandom = null)
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero));
        _source.Setup(s => s.ClipAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(() => { time.Advance(clipTime); return Task.FromResult(Ok); });
        var env = new SyncEnvironment(time, () => { onRandom?.Invoke(); return 0; }, (span, _) =>
        {
            _delays.Add(span);
            time.Advance(span);
            return Task.CompletedTask;
        });
        return new SyncRunner(_source.Object, pacing, env);
    }

    [TestMethod]
    public async Task ThreeMinuteStretch_Clipped_BreaksBeforeFourthClip()
    {
        var pacing = new ClipPacing(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(7));
        var waits = new List<ClipWait>();

        await TimedRunner(pacing, TimeSpan.FromMinutes(1)).ClipAsync(Plan(6), onWait: waits.Add);

        CollectionAssert.AreEqual(
            new[] { WaitKind.Pause, WaitKind.Pause, WaitKind.Break, WaitKind.Pause, WaitKind.Pause },
            waits.Select(w => w.Kind).ToArray());
    }

    [TestMethod]
    public async Task ClockReachesLimitExactly_Clipped_Breaks()
    {
        var pacing = new ClipPacing(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(7));
        var waits = new List<ClipWait>();

        await TimedRunner(pacing, TimeSpan.FromMinutes(1)).ClipAsync(Plan(3), onWait: waits.Add);

        CollectionAssert.AreEqual(new[] { WaitKind.Pause, WaitKind.Break }, waits.Select(w => w.Kind).ToArray());
    }

    [TestMethod]
    public async Task Break_Clipped_HasBreakLengthAndDrawsNoRandomNumber()
    {
        var pacing = new ClipPacing(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(7));
        var waits = new List<ClipWait>();
        var randomCalls = 0;

        await TimedRunner(pacing, TimeSpan.FromMinutes(1), () => randomCalls++).ClipAsync(Plan(3), onWait: waits.Add);

        // Clip 1 takes 1 min, so both waits are breaks: no random draws at all.
        Assert.AreEqual(0, randomCalls);
        CollectionAssert.AreEqual(new[] { TimeSpan.FromMinutes(7), TimeSpan.FromMinutes(7) }, _delays);
        CollectionAssert.AreEqual(new[] { TimeSpan.FromMinutes(7), TimeSpan.FromMinutes(7) }, waits.Select(w => w.Length).ToArray());
        Assert.IsTrue(waits.All(w => w.Kind == WaitKind.Break));
    }

    [TestMethod]
    public async Task OneClip_Clipped_DoesNotWait()
    {
        Respond(Ok);

        await Runner().ClipAsync(Plan(1));

        Assert.IsEmpty(_delays);
    }

    [TestMethod]
    public async Task ThreeClips_Clipped_CallsOnWaitWithTheSameWaitGivenToDelay()
    {
        Respond(Ok, Ok, Ok);
        var pacing = new ClipPacing(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(27), TimeSpan.FromHours(1), TimeSpan.Zero);
        var waits = new List<ClipWait>();

        await Runner(pacing, 0, 1).ClipAsync(Plan(3), onWait: waits.Add);

        CollectionAssert.AreEqual(
            new[] { new ClipWait(WaitKind.Pause, TimeSpan.FromSeconds(3)), new ClipWait(WaitKind.Pause, TimeSpan.FromSeconds(27)) }, waits);
        CollectionAssert.AreEqual(waits.Select(w => w.Length).ToArray(), _delays);
    }

    [TestMethod]
    public async Task StoppedAtLimit_Clipped_DoesNotWaitAfterLastAttempt()
    {
        Respond(Ok, Refused, Refused, Refused);

        var result = await Runner().ClipAsync(Plan(5));

        Assert.IsTrue(result.StoppedAtLimit);
        Assert.HasCount(3, _delays);
    }

    [TestMethod]
    public async Task OneClipThrows_Clipped_RecordedAsRefusalWithCodeMinusOneAndRunContinues()
    {
        Respond(Ok, new MeijerApiException("Meijer API 500 for api/offers/Clip"), Ok);

        var result = await Runner().ClipAsync(Plan(3));

        Assert.AreEqual(new ClipResult(false, -1, "Meijer API 500 for api/offers/Clip"), result.Outcomes[1].Result);
        Assert.HasCount(3, result.Outcomes);
        Assert.IsFalse(result.StoppedAtLimit);
    }

    [TestMethod]
    public async Task TransportErrorsInARow_Clipped_AreNotReportedAsClipLimit()
    {
        Respond(Ok, new HttpRequestException("down"), new HttpRequestException("down"));

        var result = await Runner().ClipAsync(Plan(3));

        Assert.IsFalse(result.StoppedAtLimit);
        Assert.AreEqual(0, result.NotAttempted);
    }

    [TestMethod]
    public async Task ThreeTransportErrorsInARow_Clipped_StopsWithTheNetworkError()
    {
        Respond(Ok, new HttpRequestException("down"), new HttpRequestException("down"), new HttpRequestException("still down"), Ok);

        var ex = await Assert.ThrowsExactlyAsync<HttpRequestException>(() => Runner().ClipAsync(Plan(5)));

        Assert.AreEqual("still down", ex.Message);
        Assert.HasCount(4, _attempted);
    }

    [TestMethod]
    public async Task ThreeMeijerApiErrorsInARow_Clipped_StillStopAsClipLimit()
    {
        var api = new MeijerApiException("Meijer API 400 for api/offers/Clip");
        Respond(Ok, api, api, api);

        var result = await Runner().ClipAsync(Plan(6));

        Assert.IsTrue(result.StoppedAtLimit);
    }

    [TestMethod]
    public async Task SignInExpiredMidway_Clipped_MeijerAuthExceptionPropagates()
    {
        Respond(Ok, new MeijerAuthException("Your Meijer sign-in has expired."), Ok);

        await Assert.ThrowsExactlyAsync<MeijerAuthException>(() => Runner().ClipAsync(Plan(3)));
    }

    [TestMethod]
    public async Task ProgressCallback_Clipped_CalledAfterEachAttemptInOrder()
    {
        Respond(Ok, Refused);
        var seen = new List<string>();

        var result = await Runner().ClipAsync(Plan(2), o => seen.Add($"{o.Planned.Coupon.Id}:{o.Result.Success}"));

        CollectionAssert.AreEqual(new[] { "1:True", "2:False" }, seen);
    }

    [TestMethod]
    public async Task CancelledInsideWaitBeforeSecondClip_Clipped_StopsWithoutThrowing()
    {
        Respond(Ok);
        using var cts = new CancellationTokenSource();
        var env = new SyncEnvironment(TimeProvider.System, () => 0, (_, token) =>
        {
            cts.Cancel();
            return Task.FromCanceled(token);
        });

        var result = await new SyncRunner(_source.Object, OneSecond, env).ClipAsync(Plan(4), ct: cts.Token);

        Assert.IsTrue(result.Stopped);
        Assert.IsFalse(result.StoppedAtLimit);
        Assert.HasCount(1, result.Outcomes);
        Assert.AreEqual(3, result.NotAttempted);
    }

    [TestMethod]
    public async Task CancelledDuringSecondClip_Clipped_RecordsItThenStops()
    {
        using var cts = new CancellationTokenSource();
        var calls = 0;
        _source.Setup(s => s.ClipAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) =>
            {
                _attempted.Add(id);
                if (++calls == 2) cts.Cancel();
                return Task.FromResult(Ok);
            });

        var result = await Runner().ClipAsync(Plan(5), ct: cts.Token);

        Assert.IsTrue(result.Stopped);
        CollectionAssert.AreEqual(new[] { "1", "2" }, _attempted);
        Assert.HasCount(2, result.Outcomes);
        Assert.AreEqual(3, result.NotAttempted);
    }

    [TestMethod]
    public async Task AnyRun_Clipped_SendsClipWithNoneCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        var tokens = new List<CancellationToken>();
        _source.Setup(s => s.ClipAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string _, CancellationToken token) => { tokens.Add(token); return Task.FromResult(Ok); });

        await Runner().ClipAsync(Plan(2), ct: cts.Token);

        Assert.HasCount(2, tokens);
        Assert.IsTrue(tokens.All(t => t == CancellationToken.None));
    }

    [TestMethod]
    public async Task AlreadyCancelled_Clipped_AttemptsNothing()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = await Runner().ClipAsync(Plan(3), ct: cts.Token);

        Assert.IsTrue(result.Stopped);
        Assert.IsEmpty(result.Outcomes);
        Assert.AreEqual(3, result.NotAttempted);
        Assert.IsEmpty(_attempted);
    }
}
