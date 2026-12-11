using System.Globalization;
using System.Text;
using CouponORama.Core.Models;

namespace CouponORama.Core.Savings;

/// <summary>One Coupon the tool clipped, as recorded in the Clip log.</summary>
public sealed record ClipLogEntry(
    DateTimeOffset ClippedAt, string CouponId, string Title, string Description,
    DiscountType DiscountType, decimal Value, DateOnly ExpiresOn, string Source);   // Source: "sync" or "manual"

/// <summary>The append-only Clip log (clip-log.csv): every Coupon clipped, each listed once.</summary>
public static class ClipLogStore
{
    public const string Header = "clippedAt,couponId,title,description,discountType,value,expiresOn,source";
    private const string TimeFormat = "yyyy-MM-ddTHH:mm:sszzz";
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    public static IReadOnlyList<ClipLogEntry> Load(string path)
    {
        if (!File.Exists(path)) return [];
        var rows = Csv.Parse(File.ReadAllText(path, Utf8NoBom));
        return rows.Skip(1).Select((row, i) => ToEntry(row, path, i + 2)).ToList();
    }

    /// <summary>Appends unless the CouponId is already logged. Returns true when added.</summary>
    public static bool Append(string path, ClipLogEntry entry)
    {
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(path, Header + "\n", Utf8NoBom);
        }
        else if (Load(path).Any(e => string.Equals(e.CouponId, entry.CouponId, StringComparison.Ordinal)))
        {
            return false;
        }

        File.AppendAllText(path, Csv.Line(ToFields(entry)) + "\n", Utf8NoBom);
        return true;
    }

    public static ClipLogEntry EntryFor(Coupon coupon, DateTimeOffset clippedAt, string source) =>
        new(clippedAt, coupon.Id, coupon.Title, coupon.Description, coupon.DiscountType, coupon.Value, coupon.ExpiresOn, source);

    private static string[] ToFields(ClipLogEntry e) =>
    [
        e.ClippedAt.ToString(TimeFormat, CultureInfo.InvariantCulture),
        e.CouponId,
        e.Title,
        e.Description,
        e.DiscountType.ToString(),
        e.Value.ToString("0.00", CultureInfo.InvariantCulture),
        e.ExpiresOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        e.Source,
    ];

    private static ClipLogEntry ToEntry(string[] f, string path, int line)
    {
        if (f.Length != 8) throw Bad(path, $"line {line} has {f.Length} fields, expected 8");
        var inv = CultureInfo.InvariantCulture;
        if (!DateTimeOffset.TryParseExact(f[0], TimeFormat, inv, DateTimeStyles.None, out var clippedAt))
            throw Bad(path, $"line {line} has an invalid clippedAt '{f[0]}'");
        if (!Enum.TryParse<DiscountType>(f[4], out var type) || !Enum.IsDefined(type))
            throw Bad(path, $"line {line} has an invalid discountType '{f[4]}'");
        if (!decimal.TryParse(f[5], NumberStyles.Number, inv, out var value))
            throw Bad(path, $"line {line} has an invalid value '{f[5]}'");
        if (!DateOnly.TryParseExact(f[6], "yyyy-MM-dd", inv, DateTimeStyles.None, out var expires))
            throw Bad(path, $"line {line} has an invalid expiresOn '{f[6]}'");
        return new ClipLogEntry(clippedAt, f[1], f[2], f[3], type, value, expires, f[7]);
    }

    private static FormatException Bad(string path, string reason) =>
        new($"Could not read the clip log at {path}: {reason}");
}
