using System.Globalization;
using System.Text;

namespace CouponORama.Core.Savings;

/// <summary>One Receipt read, as recorded in receipts.csv. The id is opaque; keep it out of any output.</summary>
public sealed record ReceiptRecord(string ReceiptId, DateOnly Date, int Store, decimal MperksSavings,
    IReadOnlyList<decimal> Lines, IReadOnlyList<string> ProbableCouponIds);

/// <summary>The append-only Receipt log (receipts.csv): each Receipt is listed once.</summary>
public static class ReceiptLogStore
{
    public const string Header = "receiptId,date,store,mperksSavings,lines,probableCouponIds";
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    public static IReadOnlyList<ReceiptRecord> Load(string path)
    {
        if (!File.Exists(path)) return [];
        var rows = Csv.Parse(File.ReadAllText(path, Utf8NoBom));
        return rows.Skip(1).Select((row, i) => ToRecord(row, path, i + 2)).ToList();
    }

    public static void Append(string path, ReceiptRecord record)
    {
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(path, Header + "\n", Utf8NoBom);
        }
        File.AppendAllText(path, Csv.Line(ToFields(record)) + "\n", Utf8NoBom);
    }

    private static string Money(decimal d) => d.ToString("0.00", CultureInfo.InvariantCulture);

    private static string[] ToFields(ReceiptRecord r) =>
    [
        r.ReceiptId,
        r.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        r.Store.ToString(CultureInfo.InvariantCulture),
        Money(r.MperksSavings),
        string.Join(';', r.Lines.Select(Money)),
        string.Join(';', r.ProbableCouponIds),
    ];

    private static ReceiptRecord ToRecord(string[] f, string path, int line)
    {
        var inv = CultureInfo.InvariantCulture;
        if (f.Length != 6) throw Bad(path, $"line {line} has {f.Length} fields, expected 6");
        if (!DateOnly.TryParseExact(f[1], "yyyy-MM-dd", inv, DateTimeStyles.None, out var date))
            throw Bad(path, $"line {line} has an invalid date '{f[1]}'");
        if (!int.TryParse(f[2], NumberStyles.None, inv, out var store))
            throw Bad(path, $"line {line} has an invalid store '{f[2]}'");
        if (!decimal.TryParse(f[3], NumberStyles.Number, inv, out var savings))
            throw Bad(path, $"line {line} has an invalid mperksSavings '{f[3]}'");

        var lines = new List<decimal>();
        foreach (var part in f[4].Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!decimal.TryParse(part, NumberStyles.Number, inv, out var amount))
                throw Bad(path, $"line {line} has an invalid lines amount '{part}'");
            lines.Add(amount);
        }

        return new ReceiptRecord(f[0], date, store, savings, lines, f[5].Split(';', StringSplitOptions.RemoveEmptyEntries));
    }

    private static FormatException Bad(string path, string reason) =>
        new($"Could not read the receipts log at {path}: {reason}");
}
