using System.Text.Json;
using System.Text.Json.Serialization;
using CouponORama.Core.Models;

namespace CouponORama.Core.Storage;

/// <summary>Reads and writes coupons as JSON files.</summary>
public static class JsonStore
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static List<Coupon> LoadCoupons(string path)
    {
        var coupons = Load<List<Coupon>>(path) ?? [];
        if (coupons.Any(c => c is null))
            throw new FormatException($"Could not read {path}: it contains an empty Coupon entry. Fix or delete the file.");
        return coupons;
    }

    public static void SaveCoupons(string path, IEnumerable<Coupon> coupons) =>
        Save(path, coupons.OrderBy(c => c.Id, StringComparer.OrdinalIgnoreCase).ToList());

    private static T? Load<T>(string path) where T : class
    {
        if (!File.Exists(path))
            return null;
        try
        {
            using var stream = File.OpenRead(path);
            return JsonSerializer.Deserialize<T>(stream, Options);
        }
        catch (JsonException ex)
        {
            throw new FormatException(
                $"Could not read {path}: it is not valid JSON ({ex.Message}). Fix or delete the file.", ex);
        }
    }

    private static void Save<T>(string path, T value)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(value, Options));
        File.Move(temp, path, overwrite: true);
    }
}
