using System.Diagnostics;
using CouponORama.Core.Meijer;
using Microsoft.Playwright;

namespace CouponORama.Cli.Login;

/// <summary>
/// Opens Microsoft Edge so the owner can sign in to meijer.com by hand, then captures the
/// website session cookies, the API subscription key and the store id. Windows only; not unit-tested,
/// so the decisions it makes live in <see cref="MeijerSessionParser"/> and <see cref="MeijerCookies"/>.
/// </summary>
public static class EdgeLogin
{
    private const string CouponsUrl = "https://www.meijer.com/shopping/coupons";
    private const string GetSessionUrl = "https://www.meijer.com/api/auth/get-session";
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan KeyWait = TimeSpan.FromSeconds(30);

    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(5);

    public static async Task<MeijerSession> RunAsync(TimeSpan timeout)
    {
        using var playwright = await Playwright.CreateAsync();
        IBrowser browser;
        try
        {
            browser = await playwright.Chromium.LaunchAsync(new() { Channel = "msedge", Headless = false });
        }
        catch (PlaywrightException ex) when (ex.Message.Contains("msedge", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Microsoft Edge is required for login.", ex);
        }

        await using (browser)
        {
            try
            {
                return await SignInAsync(browser, timeout);
            }
            catch (PlaywrightException ex)
            {
                // For example, the coupons page failed to load or Edge closed mid-way.
                throw new InvalidOperationException($"Login failed in Edge: {ex.Message}", ex);
            }
        }
    }

    private static async Task<MeijerSession> SignInAsync(IBrowser browser, TimeSpan timeout)
    {
        var context = await browser.NewContextAsync();

        var keySeen = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Request += (_, request) =>
        {
            if (MeijerSessionParser.TryReadSubscriptionKey(request.Url, request.Headers, out var key))
                keySeen.TrySetResult(key);
        };

        var page = await context.NewPageAsync();
        // Don't wait for the full load: a slow page shouldn't end login before the owner can sign in.
        await page.GotoAsync(CouponsUrl, new() { WaitUntil = WaitUntilState.Commit });
        Console.WriteLine("Sign in to Meijer in the Edge window that just opened. Waiting for you to finish…");

        var storeId = await WaitForStoreIdAsync(page, timeout);

        if (!keySeen.Task.IsCompleted)
        {
            var keyWait = Task.Delay(KeyWait);
            await page.GotoAsync(CouponsUrl, new() { WaitUntil = WaitUntilState.Commit, Timeout = (float)KeyWait.TotalMilliseconds });
            await Task.WhenAny(keySeen.Task, keyWait);
        }
        var subscriptionKey = keySeen.Task.IsCompleted
            ? keySeen.Task.Result
            : Environment.GetEnvironmentVariable(MeijerClient.ApimKeyVariable)?.Trim() is { Length: > 0 } fromEnv
                ? fromEnv
                : throw new InvalidOperationException(
                    $"Signed in, but couldn't find Meijer's API key. Set {MeijerClient.ApimKeyVariable} and try again.");

        var cookies = (await context.CookiesAsync())
            .Where(c => MeijerCookies.IsMeijerDomain(c.Domain))
            .Select(c => new SessionCookie(c.Name, c.Value, c.Domain, c.Path))
            .ToList();

        return new MeijerSession
        {
            Cookies = cookies,
            SubscriptionKey = subscriptionKey,
            StoreId = storeId,
            CreatedAt = DateTimeOffset.Now,
        };
    }

    /// <summary>Polls get-session (which shares the browser's cookies) until it shows a signed-in user.</summary>
    /// <remarks>A poll that fails (a network blip, say) counts as "not yet", unless the window was closed.</remarks>
    private static async Task<int> WaitForStoreIdAsync(IPage page, TimeSpan timeout)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < timeout)
        {
            if (page.IsClosed)
                throw new InvalidOperationException("The Edge window was closed before sign-in finished.");
            try
            {
                await using var response = await page.Context.APIRequest.GetAsync(GetSessionUrl);
                if (response.Status == 200 && MeijerSessionParser.TryReadStoreId(await response.TextAsync(), out var storeId))
                    return storeId;
            }
            catch (PlaywrightException) when (!page.IsClosed)
            {
                // Not signed in yet as far as we can tell; try again.
            }
            await Task.Delay(PollInterval);
        }
        throw new TimeoutException("Timed out waiting for Meijer sign-in.");
    }
}
