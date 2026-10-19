using System.Text.Json;

namespace CouponORama.Core.Meijer;

/// <summary>Reads the website's get-session response, which says whether sign-in has finished.</summary>
public static class MeijerSessionParser
{
    /// <summary>True when the body is a signed-in session with a numeric <c>user.storeId</c>.</summary>
    public static bool TryReadStoreId(string json, out int storeId)
    {
        storeId = 0;
        if (string.IsNullOrWhiteSpace(json))
            return false;
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("user", out var user)
                || user.ValueKind != JsonValueKind.Object
                || !user.TryGetProperty("storeId", out var id)
                || id.ValueKind != JsonValueKind.Number
                || !id.TryGetInt32(out var value))
                return false;
            storeId = value;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
