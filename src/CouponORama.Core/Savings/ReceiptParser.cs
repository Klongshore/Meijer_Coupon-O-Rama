using System.Globalization;
using System.Text.RegularExpressions;
using CouponORama.Core.Meijer;

namespace CouponORama.Core.Savings;

/// <summary>Reads the text of a digital Receipt PDF: date, store, items and mPerks Offer savings.</summary>
public static partial class ReceiptParser
{
    [GeneratedRegex(@"^\s*(\d{2})/(\d{2})/(\d{2})\b")]
    private static partial Regex DateLine();

    [GeneratedRegex(@"\bSt:(\d+)\b")]
    private static partial Regex StoreStamp();

    [GeneratedRegex(@"#(\d+)")]
    private static partial Regex StoreHash();

    [GeneratedRegex(@"^\s*\*?(\d{6,14})\s{2,}(\S.*?)(?:\s{2,}|\s*$)")]
    private static partial Regex ItemLine();

    [GeneratedRegex(@"^\s*mPerks Offer\s*$")]
    private static partial Regex OfferHeader();

    [GeneratedRegex(@"^\s*=>\s*(\d+\.\d{2})\s+off\b")]
    private static partial Regex OfferAmount();

    public static Receipt Parse(string id, string text)
    {
        var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).ToArray();

        DateOnly? date = null;
        foreach (var line in lines)
        {
            var m = DateLine().Match(line);
            if (!m.Success) continue;
            var yy = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
            if (DateOnly.TryParseExact($"{m.Groups[1].Value}/{m.Groups[2].Value}/{2000 + yy}", "MM/dd/yyyy",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                date = parsed;
                break;
            }
        }
        if (date is null) throw new FormatException($"Receipt {id}: no date found.");

        var store = 0;
        var stamp = StoreStamp().Match(text);
        if (stamp.Success) store = ParseInt(stamp.Groups[1].Value);
        else
        {
            var hashLine = lines.FirstOrDefault(l => l.Contains(" - #", StringComparison.Ordinal));
            if (hashLine is not null && StoreHash().Match(hashLine) is { Success: true } h) store = ParseInt(h.Groups[1].Value);
        }

        var items = new List<ReceiptItem>();
        var savings = new List<decimal>();
        for (var i = 0; i < lines.Length; i++)
        {
            if (OfferHeader().IsMatch(lines[i]))
            {
                if (i + 1 < lines.Length && OfferAmount().Match(lines[i + 1]) is { Success: true } a)
                    savings.Add(decimal.Parse(a.Groups[1].Value, NumberStyles.Number, CultureInfo.InvariantCulture));
                continue;
            }

            if (ItemLine().Match(lines[i]) is { Success: true } item)
                items.Add(new ReceiptItem(item.Groups[1].Value, item.Groups[2].Value.Trim()));
        }

        return new Receipt(id, date.Value, store, items, savings);
    }

    private static int ParseInt(string s) =>
        int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
}
