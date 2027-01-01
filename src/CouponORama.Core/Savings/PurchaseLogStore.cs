using System.Globalization;
using System.Text;

namespace CouponORama.Core.Savings;

/// <summary>
/// Pending: not looked up yet, or the request failed. Found: Meijer returned a name.
/// Unknown: Meijer doesn't know the UPC, or the item has none.
/// </summary>
public enum ProductLookup { Pending, Found, Unknown }

/// <summary>One item on a Receipt, as recorded in purchases.csv. Never show the ReceiptId.</summary>
public sealed record PurchaseRecord(string ReceiptId, DateOnly Date, string Upc, string ReceiptName,
    string ProductName, ProductLookup Lookup);

/// <summary>The items on each Receipt read (purchases.csv). Rewritten only to fill in product names.</summary>
public static class PurchaseLogStore
{
    public const string Header = "receiptId,date,upc,receiptName,productName,lookup";
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    public static IReadOnlyList<PurchaseRecord> Load(string path)
    {
        if (!File.Exists(path)) return [];
        var rows = Csv.Parse(File.ReadAllText(path, Utf8NoBom));
        return rows.Skip(1).Select((row, i) => ToRecord(row, path, i + 2)).ToList();
    }

    public static void Append(string path, IReadOnlyList<PurchaseRecord> records)
    {
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(path, Header + "\n", Utf8NoBom);
        }
        File.AppendAllText(path, Lines(records), Utf8NoBom);
    }

    public static void ReplaceAll(string path, IReadOnlyList<PurchaseRecord> records)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, Header + "\n" + Lines(records), Utf8NoBom);
        File.Move(temp, path, overwrite: true);
    }

    private static string Lines(IReadOnlyList<PurchaseRecord> records) =>
        string.Concat(records.Select(r => Csv.Line(ToFields(r)) + "\n"));

    private static string[] ToFields(PurchaseRecord r) =>
    [
        r.ReceiptId,
        r.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        r.Upc,
        r.ReceiptName,
        r.ProductName,
        r.Lookup switch
        {
            ProductLookup.Pending => "pending",
            ProductLookup.Found => "found",
            ProductLookup.Unknown => "unknown",
            _ => throw new ArgumentOutOfRangeException(nameof(r), r.Lookup, "Not a product lookup state."),
        },
    ];

    private static PurchaseRecord ToRecord(string[] f, string path, int line)
    {
        if (f.Length != 6) throw Bad(path, $"line {line} has {f.Length} fields, expected 6");
        if (!DateOnly.TryParseExact(f[1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            throw Bad(path, $"line {line} has an invalid date '{f[1]}'");
        var lookup = f[5] switch
        {
            "pending" => ProductLookup.Pending,
            "found" => ProductLookup.Found,
            "unknown" => ProductLookup.Unknown,
            _ => throw Bad(path, $"line {line} has an invalid lookup '{f[5]}'"),
        };
        return new PurchaseRecord(f[0], date, f[2], f[3], f[4], lookup);
    }

    private static FormatException Bad(string path, string reason) =>
        new($"Could not read the purchases log at {path}: {reason}");
}
