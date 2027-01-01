using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using CouponORama.Core.Models;
using CouponORama.Core.Savings;
using CouponORama.Core.Services;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace CouponORama.Core.Meijer;

/// <summary>
/// Talks to Meijer's website mPerks API (see docs/adr/0001-use-meijer-website-api.md).
/// Not thread-safe: use one instance from one caller at a time.
/// </summary>
public sealed class MeijerClient(HttpClient http, MeijerSession session, TimeProvider? time = null) : IMperksAccount
{
    private const string TokenUrl = "https://www.meijer.com/api/auth/get-access-token";
    private const string BuyAgainUrl = "https://www.meijer.com/shopping/buy-again";
    private const string GraphQlUrl = "https://digital.meijer.com/graphql";
    private const int ProductsPerRequest = 20;
    private const string ProductsQuery =
        "query ProductsMultiUpc($upcs: [String!]!, $storeId: Int!) { productsMultiUpc(upcs: $upcs) { upc productName } }";
    private const string ReceiptsBase = "https://api.meijer.com/digital/receipts/v1/";
    private const string ReceiptListType = "application/vnd.meijer.digital.receipts.receiptcollection+json;version=1";
    private const string ReceiptImageUrlType = "application/vnd.meijer.digital.receipts.receiptimageurl+json;version=1";
    private const string ApiBase = "https://api.meijer.com/loyalty/mperks/";
    private const string OffersPath = "api/offers";
    private const string ClipPath = "api/offers/Clip";
    private const string UnclipPath = "api/offers/Unclip";
    private const string OffersType = "application/vnd.meijer.digitalmperks.offers-v1.0+json";
    private const string ClipType = "application/vnd.meijer.digitalmperks.clip-v1.0+json";
    private const string UnclipType = "application/vnd.meijer.digitalmperks.unclip-v1.0+json";
    /// <summary>Environment variable that overrides the API subscription key saved with the session.</summary>
    public const string ApimKeyVariable = "MEIJER_APIM_KEY";
    private const string UserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/141.0.0.0 Safari/537.36 Edg/141.0.0.0";
    private const string ExpiredMessage = "Your Meijer sign-in has expired. Run \"coupon-o-rama login\".";
    private const int PageSize = 48;
    private const int MaxPages = 50;
    private static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(5);

    // Web defaults: camelCase, case-insensitive, numbers readable from strings, unknown fields ignored.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private string? _accessToken;
    private DateTimeOffset _accessTokenExpiresAt;

    public async Task<IReadOnlyList<Coupon>> GetCouponsAsync(CancellationToken ct = default)
    {
        var seen = new HashSet<long>();
        var items = new List<OfferItem>();

        for (var page = 1; page <= MaxPages; page++)
        {
            var request = JsonSerializer.Serialize(new
            {
                storeId = session.StoreId,
                pageSize = PageSize,
                currentPage = page,
                sortType = 0,
                showClippedCoupons = true,
            });
            var body = await PostApiAsync(OffersPath, OffersType, request, ct);
            var response = Deserialize<OffersResponse>(body, OffersPath);

            if (response.ResponseCode != 0)
                throw new MeijerApiException(
                    $"Meijer API refused {OffersPath} (code {response.ResponseCode}): {response.ResponseMessage}");

            var list = response.ListOfCoupons ?? [];
            if (list.Count == 0) break;

            foreach (var item in list)
                if (seen.Add(item.Offer.MeijerOfferId)) items.Add(item);

            if (response.CouponCount > 0 && seen.Count >= response.CouponCount) break;
        }

        return items.Select(OfferMapper.ToCoupon).OfType<Coupon>().ToList();
    }

    /// <summary>
    /// Reads the owner's Past purchases from the Buy Again page (read-only): the UPC list from the page, then
    /// product names from GraphQL. Never logs the page body (it holds the customer id).
    /// </summary>
    public async Task<IReadOnlyList<PastPurchase>> GetPastPurchasesAsync(CancellationToken ct = default) =>
        await LookUpProductsAsync(await GetBuyAgainUpcsAsync(ct), ct);

    /// <summary>Looks up full product names from GraphQL, 20 UPCs at a time. UPCs Meijer doesn't know are left out.</summary>
    public async Task<IReadOnlyList<PastPurchase>> LookUpProductsAsync(IReadOnlyList<string> upcs, CancellationToken ct = default)
    {
        var purchases = new List<PastPurchase>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var batch in upcs.Chunk(ProductsPerRequest))
        {
            var request = JsonSerializer.Serialize(new
            {
                operationName = "ProductsMultiUpc",
                variables = new { upcs = batch, storeId = session.StoreId },
                query = ProductsQuery,
            });
            var body = await PostGraphQlAsync(request, ct);
            var response = Deserialize<ProductsResponse>(body, "graphql");
            if (response.Errors is { Count: > 0 })
                throw new MeijerApiException("Meijer GraphQL refused the product lookup.");

            foreach (var product in response.Data?.ProductsMultiUpc ?? [])
            {
                var name = product.ProductName?.Trim();
                var upc = product.Upc?.Trim();
                if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(upc)) continue;
                if (seen.Add(upc)) purchases.Add(new PastPurchase(name, upc));
            }
        }

        return purchases;
    }

    /// <summary>
    /// Lists the ids of Receipts dated on or after <paramref name="since"/>. Ids identify the customer:
    /// they are never logged, and errors never include them.
    /// </summary>
    public async Task<IReadOnlyList<string>> ListReceiptIdsAsync(DateOnly since, CancellationToken ct = default)
    {
        var path = $"receipts?after={since:yyyy-MM-dd}T00:00:00.000Z&maxResults=100";
        var body = await GetReceiptsApiAsync(path, ReceiptListType, "receipts", ct);
        var items = Deserialize<List<ReceiptListItem>>(body, "receipts");

        return items
            .Where(r => !string.IsNullOrEmpty(r.ReceiptId))
            .Where(r => r.TransactionDate is null || DateOnly.FromDateTime(r.TransactionDate.Value.DateTime) >= since)
            .Select(r => r.ReceiptId!)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Fetches one Receipt: the signed PDF address, the PDF itself (no credentials), then its text.</summary>
    public async Task<Receipt> GetReceiptAsync(string id, CancellationToken ct = default)
    {
        var path = $"receipts/{Uri.EscapeDataString(id)}/imageUrl?receiptFormat=pdf";
        var body = await GetReceiptsApiAsync(path, ReceiptImageUrlType, "receipt image", ct);
        var url = Deserialize<ReceiptImageUrl>(body, "receipt image").ReceiptUrl;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var pdfUri) || pdfUri.Scheme != Uri.UriSchemeHttps)
            throw new MeijerApiException("Meijer API returned no receipt address.");

        byte[] pdf;
        using (var request = new HttpRequestMessage(HttpMethod.Get, pdfUri))
        {
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                throw new MeijerApiException($"Meijer API {(int)response.StatusCode} for receipt download.");
            pdf = await response.Content.ReadAsByteArrayAsync(ct);
        }

        string text;
        try
        {
            using var document = PdfDocument.Open(pdf);
            text = string.Join("\n", document.GetPages().Select(p => ContentOrderTextExtractor.GetText(p)));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new MeijerApiException("Receipt PDF could not be read.");
        }

        try { return ReceiptParser.Parse(id, text); }
        catch (FormatException) { throw new MeijerApiException("Receipt PDF had no date."); }
    }

    /// <summary>GETs from the receipts API, retrying once with a fresh token after a 401.</summary>
    private async Task<string> GetReceiptsApiAsync(string path, string accept, string what, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            var token = await GetAccessTokenAsync(ct);

            using var request = new HttpRequestMessage(HttpMethod.Get, ReceiptsBase + path);
            AddCommonHeaders(request);
            request.Headers.TryAddWithoutValidation("Ocp-Apim-Subscription-Key", SubscriptionKey());
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.TryAddWithoutValidation("Accept", accept);
            request.Headers.TryAddWithoutValidation("x-meijer-app-name", "web");

            using var response = await http.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                _accessToken = null;
                if (attempt == 1) continue;
                throw new MeijerAuthException(ExpiredMessage);
            }

            // Never echo the body or URL: both can hold the customer-identifying receipt id.
            if (!response.IsSuccessStatusCode)
                throw new MeijerApiException($"Meijer API {(int)response.StatusCode} for {what}.");

            return body;
        }
    }

    private async Task<IReadOnlyList<string>> GetBuyAgainUpcsAsync(CancellationToken ct)
    {
        const string NotRecognised = "Buy Again page format not recognised.";
        using var request = new HttpRequestMessage(HttpMethod.Get, BuyAgainUrl);
        AddCommonHeaders(request);
        request.Headers.TryAddWithoutValidation("rsc", "1");
        AddWebsiteCookies(request);

        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode) throw new MeijerApiException(NotRecognised);
        var body = await response.Content.ReadAsStringAsync(ct);

        foreach (var line in body.Split('\n'))
        {
            var colon = line.IndexOf(':');
            if (colon < 0) continue;
            var payload = line[(colon + 1)..];
            if (!payload.Contains("\"upcs\"", StringComparison.Ordinal)) continue;

            JsonDocument doc;
            try { doc = JsonDocument.Parse(payload); }
            catch (JsonException) { continue; }

            using (doc)
            {
                var upcs = FindBuyAgainUpcs(doc.RootElement);
                if (upcs is not null) return upcs;
            }
        }
        throw new MeijerApiException(NotRecognised);
    }

    /// <summary>Walks the JSON for the React Query entry keyed ["recommendationSource","buy-again",…,"upcs"].</summary>
    private static List<string>? FindBuyAgainUpcs(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (element.TryGetProperty("queryKey", out var key) && IsBuyAgainKey(key)
                    && element.TryGetProperty("state", out var state) && state.ValueKind == JsonValueKind.Object
                    && state.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object
                    && data.TryGetProperty("upcs", out var upcs) && upcs.ValueKind == JsonValueKind.Array)
                {
                    return upcs.EnumerateArray()
                        .Where(u => u.ValueKind == JsonValueKind.String)
                        .Select(u => u.GetString()!.Trim())
                        .Where(u => u.Length > 0)
                        .Distinct(StringComparer.Ordinal)
                        .ToList();
                }
                foreach (var property in element.EnumerateObject())
                    if (FindBuyAgainUpcs(property.Value) is { } found) return found;
                return null;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                    if (FindBuyAgainUpcs(item) is { } found) return found;
                return null;
            default:
                return null;
        }
    }

    private static bool IsBuyAgainKey(JsonElement key)
    {
        if (key.ValueKind != JsonValueKind.Array || key.GetArrayLength() < 3) return false;
        var parts = key.EnumerateArray().Select(p => p.ValueKind == JsonValueKind.String ? p.GetString() : null).ToList();
        return parts[0] == "recommendationSource" && parts[1] == "buy-again" && parts[^1] == "upcs";
    }

    /// <summary>POSTs to Meijer's GraphQL endpoint, retrying once with a fresh token after a 401.</summary>
    private async Task<string> PostGraphQlAsync(string json, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            var token = await GetAccessTokenAsync(ct);

            using var request = new HttpRequestMessage(HttpMethod.Post, GraphQlUrl);
            AddCommonHeaders(request);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.TryAddWithoutValidation("Accept", "application/graphql-response+json, application/json");
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");

            using var response = await http.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                _accessToken = null;
                if (attempt == 1) continue;
                throw new MeijerAuthException(ExpiredMessage);
            }

            if (!response.IsSuccessStatusCode)
                throw new MeijerApiException($"Meijer API {(int)response.StatusCode} for graphql: {Truncate(body)}");

            return body;
        }
    }

    public Task<ClipResult> ClipAsync(string couponId, CancellationToken ct = default) =>
        SendClipAsync(ClipPath, ClipType, couponId, ct);

    public Task<ClipResult> UnclipAsync(string couponId, CancellationToken ct = default) =>
        SendClipAsync(UnclipPath, UnclipType, couponId, ct);

    private async Task<ClipResult> SendClipAsync(string path, string vendorType, string couponId, CancellationToken ct)
    {
        if (!long.TryParse(couponId, NumberStyles.None, CultureInfo.InvariantCulture, out var offerId))
            throw new ArgumentException("Coupon id must be a Meijer offer number.", nameof(couponId));

        var body = await PostApiAsync(path, vendorType, JsonSerializer.Serialize(new { meijerOfferId = offerId }), ct);
        var response = Deserialize<ClipResponse>(body, path);
        return new ClipResult(response.Code == 0, response.Code, response.Result ?? "");
    }

    /// <summary>POSTs to the mPerks API, retrying once with a fresh token after a 401.</summary>
    private async Task<string> PostApiAsync(string path, string vendorType, string json, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            var token = await GetAccessTokenAsync(ct);

            using var request = new HttpRequestMessage(HttpMethod.Post, ApiBase + path);
            AddCommonHeaders(request);
            request.Headers.TryAddWithoutValidation("Ocp-Apim-Subscription-Key", SubscriptionKey());
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.TryAddWithoutValidation("Accept", vendorType);
            var content = new StringContent(json, Encoding.UTF8);
            content.Headers.ContentType = MediaTypeHeaderValue.Parse(vendorType);
            request.Content = content;

            using var response = await http.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                _accessToken = null;
                if (attempt == 1) continue;
                throw new MeijerAuthException(ExpiredMessage);
            }

            if (!response.IsSuccessStatusCode)
                throw new MeijerApiException($"Meijer API {(int)response.StatusCode} for {path}: {Truncate(body)}");

            return body;
        }
    }

    private async Task<string> GetAccessTokenAsync(CancellationToken ct)
    {
        if (_accessToken is not null && _time.GetUtcNow() < _accessTokenExpiresAt - RefreshMargin)
            return _accessToken;

        using var request = new HttpRequestMessage(HttpMethod.Post, TokenUrl);
        AddCommonHeaders(request);
        AddWebsiteCookies(request);
        request.Content = new StringContent("""{"providerId":"okta"}""", Encoding.UTF8, "application/json");

        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new MeijerAuthException(ExpiredMessage);
        if (!response.IsSuccessStatusCode)
            throw new MeijerApiException($"Meijer API {(int)response.StatusCode} for get-access-token: {Truncate(body)}");

        var token = Deserialize<TokenResponse>(body, "get-access-token");
        if (string.IsNullOrEmpty(token.AccessToken)) throw new MeijerAuthException(ExpiredMessage);

        _accessToken = token.AccessToken;
        _accessTokenExpiresAt = token.AccessTokenExpiresAt ?? _time.GetUtcNow();
        return _accessToken;
    }

    private void AddWebsiteCookies(HttpRequestMessage request)
    {
        var cookies = string.Join("; ", session.Cookies.Where(IsWebsiteCookie).Select(c => $"{c.Name}={c.Value}"));
        if (cookies.Length > 0) request.Headers.TryAddWithoutValidation("Cookie", cookies);
    }

    private string SubscriptionKey()
    {
        var overrideKey = Environment.GetEnvironmentVariable(ApimKeyVariable);
        return string.IsNullOrWhiteSpace(overrideKey) ? session.SubscriptionKey : overrideKey;
    }

    private static bool IsWebsiteCookie(SessionCookie cookie)
    {
        var domain = cookie.Domain.TrimStart('.');
        return domain.Equals("meijer.com", StringComparison.OrdinalIgnoreCase)
            || domain.Equals("www.meijer.com", StringComparison.OrdinalIgnoreCase);
    }

    private static void AddCommonHeaders(HttpRequestMessage request)
    {
        request.Headers.TryAddWithoutValidation("Origin", "https://www.meijer.com");
        request.Headers.TryAddWithoutValidation("Referer", "https://www.meijer.com/");
        request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
    }

    private static T Deserialize<T>(string body, string path)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(body, Json)
                ?? throw new MeijerApiException($"Meijer API returned an empty response for {path}.");
        }
        catch (JsonException ex)
        {
            throw new MeijerApiException($"Meijer API returned unreadable JSON for {path}: {ex.Message}");
        }
    }

    private static string Truncate(string body) => body.Length > 300 ? body[..300] : body;

    private sealed record TokenResponse
    {
        public string? AccessToken { get; init; }
        public DateTimeOffset? AccessTokenExpiresAt { get; init; }
    }

    private sealed record OffersResponse
    {
        public int CouponCount { get; init; }
        public List<OfferItem>? ListOfCoupons { get; init; }
        public int ResponseCode { get; init; }
        public string? ResponseMessage { get; init; }
    }

    private sealed record ProductsResponse
    {
        public ProductsData? Data { get; init; }
        public List<JsonElement>? Errors { get; init; }
    }

    private sealed record ProductsData
    {
        public List<ProductItem>? ProductsMultiUpc { get; init; }
    }

    private sealed record ProductItem
    {
        public string? Upc { get; init; }
        public string? ProductName { get; init; }
    }

    private sealed record ReceiptListItem
    {
        public string? ReceiptId { get; init; }
        public DateTimeOffset? TransactionDate { get; init; }
    }

    private sealed record ReceiptImageUrl
    {
        public string? ReceiptUrl { get; init; }
    }

    private sealed record ClipResponse
    {
        public int Code { get; init; }
        public string? Result { get; init; }
    }
}
