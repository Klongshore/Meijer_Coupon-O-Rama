using System.Text.Json;

namespace CouponORama.Core.Meijer;

/// <summary>Reads what <c>login</c> needs from the signed-in website: the store id and the API subscription key.</summary>
public static class MeijerSessionParser
{
    /// <summary>True when <paramref name="json"/> is a signed-in session with a numeric <c>user.storeId</c>.</summary>
    public static bool TryReadStoreId(string json, out int storeId)
    {
        storeId = 0;
        if (string.IsNullOrWhiteSpace(json))
            return false;
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("user", out var user)
                && user.ValueKind == JsonValueKind.Object
                && user.TryGetProperty("storeId", out var id)
                && id.ValueKind == JsonValueKind.Number
                && id.TryGetInt32(out storeId);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// True when a browser request to <c>api.meijer.com</c> carries a non-blank
    /// <c>ocp-apim-subscription-key</c> header. Header names must be lowercase, as Playwright gives them.
    /// </summary>
    public static bool TryReadSubscriptionKey(string url, IReadOnlyDictionary<string, string> headers, out string key)
    {
        key = "";
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || !uri.Host.Equals("api.meijer.com", StringComparison.OrdinalIgnoreCase)
            || !headers.TryGetValue("ocp-apim-subscription-key", out var value)
            || string.IsNullOrWhiteSpace(value))
            return false;
        key = value.Trim();
        return true;
    }
}
