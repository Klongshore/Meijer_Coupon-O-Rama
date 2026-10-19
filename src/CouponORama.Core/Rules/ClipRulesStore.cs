using System.Text.Json;
using CouponORama.Core.Storage;

namespace CouponORama.Core.Rules;

/// <summary>Reads the hand-edited rules.json.</summary>
public static class ClipRulesStore
{
    private static readonly JsonSerializerOptions Options = new(JsonStore.Options)
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Returns null when the file doesn't exist.</summary>
    public static ClipRules? Load(string path)
    {
        if (!File.Exists(path))
            return null;
        try
        {
            using var stream = File.OpenRead(path);
            return JsonSerializer.Deserialize<ClipRules>(stream, Options);
        }
        catch (JsonException ex)
        {
            throw new FormatException($"Could not read clip rules at {path}: {ex.Message}", ex);
        }
    }

    /// <summary>rules.json lives in the same directory as the coupon data file.</summary>
    public static string DefaultPathFor(string couponDataPath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(couponDataPath))!, "rules.json");
}
