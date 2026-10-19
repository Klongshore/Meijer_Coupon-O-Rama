using CouponORama.Core.Meijer;
using Microsoft.Playwright;

namespace CouponORama.Cli.Login;

/// <summary>
/// Opens the owner's installed Microsoft Edge, waits for them to sign in to Meijer by hand, and
/// captures the session. Needs a real browser and a person, so it is not unit-tested; the logic
/// worth testing lives in <see cref="MeijerSessionParser"/> and <see cref="MeijerCookieFilter"/>.
/// </summary>
public static class EdgeLogin
{
    private const string CouponsUrl = "https://www.meijer.com/shopping/coupons";
    private const string GetSessionUrl = "https://www.meijer.com/api/auth/get-session";
    private const string ApimKeyVariable = "MEIJER_APIM_KEY";
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan KeyWait = TimeSpan.FromSeconds(30);

    public static Task<MeijerSession> RunAsync() => RunAsync(TimeSpan.FromMinutes(5));

    public static async Task<MeijerSession> RunAsync(TimeSpan timeout)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await LaunchEdgeAsync(playwright);
        var context = await browser.NewContextAsync();

        string? subscriptionKey = null;
        context.Request += (_, request) =>
        {
            if (!IsApiHost(request.Url))
                return;
            if (request.Headers.TryGetValue("ocp-apim-subscription-key", out var key) && !string.IsNullOrWhiteSpace(key))
                subscriptionKey = key;
        };

        var page = await context.NewPageAsync();
        await page.GotoAsync(CouponsUrl, new() { WaitUntil = WaitUntilState.Commit });
        Console.WriteLine("Sign in to Meijer in the Edge window that just opened. Waiting for you to finish…");

        var storeId = await WaitForSignInAsync(context, timeout);

        var key = subscriptionKey ?? EnvironmentKey();
        if (key is null)
        {
            await page.GotoAsync(CouponsUrl, new() { WaitUntil = WaitUntilState.Commit });
            key = await WaitForKeyAsync(() => subscriptionKey);
        }
        key ??= EnvironmentKey()
            ?? throw new InvalidOperationException(
                $"Signed in, but couldn't find Meijer's API key. Set {ApimKeyVariable} and try again.");

        var cookies = (await context.CookiesAsync())
            .Select(c => new SessionCookie(c.Name, c.Value, c.Domain, c.Path));
        return new MeijerSession
        {
            Cookies = MeijerCookieFilter.KeepMeijerCookies(cookies),
            SubscriptionKey = key,
            StoreId = storeId,
            CreatedAt = DateTimeOffset.Now,
        };
    }

    private static async Task<IBrowser> LaunchEdgeAsync(IPlaywright playwright)
    {
        try
        {
            return await playwright.Chromium.LaunchAsync(new() { Channel = "msedge", Headless = false });
        }
        catch (PlaywrightException ex) when (ex.Message.Contains("msedge", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Microsoft Edge is required for login.", ex);
        }
    }

    private static async Task<int> WaitForSignInAsync(IBrowserContext context, TimeSpan timeout)
    {
        var deadline = DateTimeOffset.UtcNow + timeout;
        while (true)
        {
            if (await TryReadStoreIdAsync(context) is { } storeId)
                return storeId;
            if (DateTimeOffset.UtcNow + PollInterval > deadline)
                throw new System.TimeoutException("Timed out waiting for Meijer sign-in.");
            await Task.Delay(PollInterval);
        }
    }

    private static async Task<int?> TryReadStoreIdAsync(IBrowserContext context)
    {
        try
        {
            var response = await context.APIRequest.GetAsync(GetSessionUrl);
            if (response.Status == 200 && MeijerSessionParser.TryReadStoreId(await response.TextAsync(), out var storeId))
                return storeId;
        }
        catch (PlaywrightException)
        {
            // Mid-redirect or offline for a moment: treat as not signed in yet and keep polling.
        }
        return null;
    }

    private static async Task<string?> WaitForKeyAsync(Func<string?> current)
    {
        var deadline = DateTimeOffset.UtcNow + KeyWait;
        while (current() is null && DateTimeOffset.UtcNow < deadline)
            await Task.Delay(TimeSpan.FromMilliseconds(250));
        return current();
    }

    private static bool IsApiHost(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.Host.Equals("api.meijer.com", StringComparison.OrdinalIgnoreCase);

    private static string? EnvironmentKey()
    {
        var value = Environment.GetEnvironmentVariable(ApimKeyVariable);
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}
