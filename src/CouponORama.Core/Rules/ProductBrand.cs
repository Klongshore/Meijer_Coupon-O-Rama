using System.Text.RegularExpressions;

namespace CouponORama.Core.Rules;

/// <summary>The brand at the start of a product's full name, and the rest of the name.</summary>
public sealed record ProductBrand(string Brand, bool IsStoreBrand, string Rest)
{
    /// <summary>
    /// The longest Store brand the name starts with, else its first word (trailing , . : trimmed).
    /// Null when the name is blank or has no usable first word.
    /// </summary>
    public static ProductBrand? Of(string productName, IReadOnlyList<string> storeBrands)
    {
        var name = productName.Trim();
        if (name.Length == 0) return null;

        foreach (var storeBrand in storeBrands.Select(b => b.Trim()).OrderByDescending(b => b.Length))
        {
            if (StartsWithRegex(storeBrand)?.Match(name) is { Success: true } match)
                return new ProductBrand(storeBrand, true, name[match.Length..].Trim());
        }

        var words = name.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
        var first = words[0].TrimEnd(',', '.', ':');
        return first.Length == 0 ? null : new ProductBrand(first, false, words.Length > 1 ? words[1].Trim() : "");
    }

    /// <summary>Matches text that starts with the phrase as whole words, ignoring case. Null when the phrase is blank.</summary>
    internal static Regex? StartsWithRegex(string phrase)
    {
        var words = phrase.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape).ToArray();
        if (words.Length == 0) return null;
        return new Regex(@"^" + string.Join(@"\s+", words) + @"(?![\p{L}\p{N}])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
