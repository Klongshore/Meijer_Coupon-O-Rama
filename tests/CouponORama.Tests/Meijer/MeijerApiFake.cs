using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using CouponORama.Core.Meijer;
using Moq;
using Moq.Protected;

namespace CouponORama.Tests.Meijer;

/// <summary>A request the client sent, captured before the HttpRequestMessage is disposed.</summary>
public sealed record RecordedRequest(
    HttpMethod Method, Uri Uri, IReadOnlyDictionary<string, string> Headers, string Body)
{
    public string? Header(string name) => Headers.TryGetValue(name, out var value) ? value : null;

    public JsonElement Json => JsonDocument.Parse(Body).RootElement;
}

/// <summary>
/// Stands in for meijer.com and api.meijer.com with a Moq-mocked HttpMessageHandler.
/// Responses are queued per endpoint; the last queued response for an endpoint is reused once the queue
/// would otherwise run dry, so a single token response serves any number of token requests.
/// </summary>
public sealed class MeijerApiFake
{
    public const string TokenPath = "/api/auth/get-access-token";
    public const string BuyAgainPath = "/shopping/buy-again";
    public const string GraphQlPath = "/graphql";
    public const string OffersPath = "/loyalty/mperks/api/offers";
    public const string ClipPath = "/loyalty/mperks/api/offers/Clip";
    public const string UnclipPath = "/loyalty/mperks/api/offers/Unclip";

    public const string OffersType = "application/vnd.meijer.digitalmperks.offers-v1.0+json";
    public const string ClipType = "application/vnd.meijer.digitalmperks.clip-v1.0+json";
    public const string UnclipType = "application/vnd.meijer.digitalmperks.unclip-v1.0+json";

    public static readonly DateTimeOffset TokenExpiresAt = new(2026, 10, 20, 16, 17, 23, TimeSpan.Zero);

    private readonly Dictionary<string, Queue<(HttpStatusCode Status, string Body)>> _responses =
        new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> _bytes = new(StringComparer.Ordinal);
    private readonly Mock<HttpMessageHandler> _handler = new();

    public List<RecordedRequest> Requests { get; } = [];

    public MeijerApiFake()
    {
        _handler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .Returns(async (HttpRequestMessage request, CancellationToken ct) =>
            {
                var recorded = await Record(request, ct);
                Requests.Add(recorded);
                return NextResponse(recorded.Uri.AbsolutePath);
            });
    }

    public static MeijerSession Session { get; } = new()
    {
        Cookies =
        [
            new SessionCookie("session", "abc", ".meijer.com", "/"),
            new SessionCookie("okta", "xyz", "www.meijer.com", "/"),
            new SessionCookie("tracker", "nope", ".example.com", "/"),
        ],
        SubscriptionKey = "test-key",
        StoreId = 147,
    };

    public IEnumerable<RecordedRequest> To(string path) => Requests.Where(r => r.Uri.AbsolutePath == path);

    public MeijerApiFake Respond(string path, HttpStatusCode status, string body)
    {
        if (!_responses.TryGetValue(path, out var queue)) _responses[path] = queue = new();
        queue.Enqueue((status, body));
        return this;
    }

    public MeijerApiFake RespondBytes(string path, byte[] body)
    {
        _bytes[path] = body;
        return this;
    }

    public MeijerApiFake RespondJson(string path, string body) => Respond(path, HttpStatusCode.OK, body);

    public MeijerApiFake WithToken(string token = "token-1") =>
        RespondJson(TokenPath, TokenJson(token, TokenExpiresAt));

    public MeijerClient CreateClient(TimeProvider? time = null) =>
        new(new HttpClient(_handler.Object), Session, time);

    public static string TokenJson(string token, DateTimeOffset expiresAt) => JsonSerializer.Serialize(new
    {
        accessToken = token,
        accessTokenExpiresAt = expiresAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
        scopes = new[] { "openid", "offline_access" },
        idToken = "id-token",
    });

    public static string FixtureOffersPage() =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "offers-page.json"));

    /// <summary>An offers page holding dollar-off Coupons with the given ids.</summary>
    public static string OffersPage(int couponCount, params long[] ids) => JsonSerializer.Serialize(new
    {
        couponCount,
        availableCouponCount = couponCount,
        listOfCoupons = ids.Select(id => new
        {
            offer = new
            {
                meijerOfferId = id,
                title = $"$$1.00 off {id}",
                description = "Something",
                departments = new[] { new { categoryName = "Grocery" } },
                isMeijerBuck = false,
                manufacturerCoupon = false,
                redemptionStartDate = "2026-10-01T00:00:00",
                redemptionEndDate = "2026-10-31T23:59:59",
                redeemAmount = 1,
                discountTypeId = 1,
            },
            isClipped = false,
            isClippable = true,
            isHidden = false,
        }),
        responseCode = 0,
        responseMessage = (string?)null,
    });

    private HttpResponseMessage NextResponse(string path)
    {
        if (_bytes.TryGetValue(path, out var bytes))
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        if (!_responses.TryGetValue(path, out var queue) || queue.Count == 0)
            throw new InvalidOperationException($"No fake response queued for {path}.");

        var (status, body) = queue.Count > 1 ? queue.Dequeue() : queue.Peek();
        return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }

    private static async Task<RecordedRequest> Record(HttpRequestMessage request, CancellationToken ct)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, values) in request.Headers) headers[name] = string.Join(", ", values);
        if (request.Content is not null)
            foreach (var (name, values) in request.Content.Headers) headers[name] = string.Join(", ", values);

        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
        return new RecordedRequest(request.Method, request.RequestUri!, headers, body);
    }
}
