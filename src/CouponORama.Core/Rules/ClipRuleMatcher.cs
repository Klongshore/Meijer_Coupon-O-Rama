using System.Text.RegularExpressions;
using CouponORama.Core.Meijer;
using CouponORama.Core.Models;

namespace CouponORama.Core.Rules;

public enum MatchKind { None, Department, AllowKeyword, BlockKeyword, BoughtBrand, StoreBrand }

/// <summary>
/// Why a Coupon did or didn't match. Reason is shown in the Preview's "Why" column.
/// Department is the matched Department for a <see cref="MatchKind.Department"/> match, else null.
/// </summary>
public sealed record RuleMatch(MatchKind Kind, string Reason, string? Department = null)
{
    public bool Matched => Kind is MatchKind.Department or MatchKind.AllowKeyword or MatchKind.BoughtBrand or MatchKind.StoreBrand;

    /// <summary>1 = bought brand, 2 = Store brand related to a Past purchase, 3 = Department or allow Keyword, 0 = not matched.</summary>
    public int Tier => Kind switch
    {
        MatchKind.BoughtBrand => 1,
        MatchKind.StoreBrand => 2,
        MatchKind.Department or MatchKind.AllowKeyword => 3,
        _ => 0,
    };
}

public sealed class ClipRuleMatcher(ClipRules rules, IReadOnlyList<PastPurchase>? pastPurchases = null)
{
    private readonly string[] _departments = rules.Departments
        .Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d.Trim()).ToArray();

    private readonly (string Keyword, Regex Pattern)[] _block = BuildPatterns(rules.BlockKeywords);
    private readonly (string Keyword, Regex Pattern)[] _allow = BuildPatterns(rules.AllowKeywords);

    private readonly (string Keyword, Regex Pattern)[] _bought = BuildBoughtBrands(rules, pastPurchases);
    private readonly (string Brand, Regex Pattern)[] _storeBrands = BuildPatterns(rules.StoreBrandsOrDefault);
    private readonly (string Word, Regex Pattern)[] _relatedWords = BuildRelatedWords(pastPurchases);

    /// <summary>
    /// Words of 4+ letters from each Past purchase's name, other than its brand word (the first), in list then
    /// left-to-right order. Words containing digits are ignored.
    /// </summary>
    private static (string, Regex)[] BuildRelatedWords(IReadOnlyList<PastPurchase>? purchases)
    {
        if (purchases is null) return [];
        var words = new List<string>();
        foreach (var purchase in purchases)
        {
            var parts = Regex.Split(purchase.Name.Trim(), @"[^\p{L}\p{N}]+").Where(w => w.Length > 0).Skip(1);
            foreach (var word in parts)
            {
                if (word.Length < 4 || word.Any(char.IsDigit)) continue;
                var lower = word.ToLowerInvariant();
                if (!words.Contains(lower)) words.Add(lower);
            }
        }
        return words.Select(w => (w, KeywordRegex(w))).ToArray();
    }

    /// <summary>
    /// The first word of each Past purchase's name (trailing , . : trimmed), skipping products that start with
    /// a Store brand, deduplicated ignoring case. Buy Again has no brand field (#17).
    /// </summary>
    private static (string, Regex)[] BuildBoughtBrands(ClipRules rules, IReadOnlyList<PastPurchase>? purchases)
    {
        var storeBrands = rules.StoreBrandsOrDefault.Select(b => (Regex?)StartsWithRegex(b)).OfType<Regex>().ToArray();
        var brands = new List<string>();
        foreach (var brand in rules.Brands)
        {
            var trimmed = brand.Trim();
            if (trimmed.Length > 0 && !storeBrands.Any(r => r.IsMatch(trimmed))
                && !brands.Contains(trimmed, StringComparer.OrdinalIgnoreCase)) brands.Add(trimmed);
        }
        foreach (var purchase in purchases ?? [])
        {
            var name = purchase.Name.Trim();
            if (name.Length == 0 || storeBrands.Any(r => r.IsMatch(name))) continue;
            var first = name.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries)[0].TrimEnd(',', '.', ':');
            if (first.Length > 0 && !brands.Contains(first, StringComparer.OrdinalIgnoreCase)) brands.Add(first);
        }
        return brands.Select(b => (b, KeywordRegex(b))).ToArray();
    }

    private static Regex? StartsWithRegex(string phrase)
    {
        var words = phrase.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape).ToArray();
        if (words.Length == 0) return null;
        return new Regex(@"^" + string.Join(@"\s+", words) + @"(?![\p{L}\p{N}])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static (string, Regex)[] BuildPatterns(IEnumerable<string> keywords) => keywords
        .Where(k => !string.IsNullOrWhiteSpace(k))
        .Select(k => (k.Trim(), KeywordRegex(k)))
        .ToArray();

    internal static Regex KeywordRegex(string keyword)
    {
        var words = keyword.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape);
        var pattern = @"(?<![\p{L}\p{N}])" + string.Join(@"\s+", words) + @"(?![\p{L}\p{N}])";
        return new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    public RuleMatch Evaluate(Coupon coupon)
    {
        var text = coupon.Title + " " + coupon.Description;
        foreach (var (keyword, pattern) in _block)
        {
            if (pattern.IsMatch(text))
                return new RuleMatch(MatchKind.BlockKeyword, $"block \"{keyword}\"");
        }
        foreach (var (brand, pattern) in _bought)
        {
            if (pattern.IsMatch(text))
                return new RuleMatch(MatchKind.BoughtBrand, $"bought \"{brand}\"");
        }
        foreach (var (_, brandPattern) in _storeBrands)
        {
            if (!brandPattern.IsMatch(text)) continue;
            foreach (var (word, wordPattern) in _relatedWords)
            {
                if (wordPattern.IsMatch(text))
                    return new RuleMatch(MatchKind.StoreBrand, $"store brand ({word})");
            }
            break;
        }
        foreach (var department in coupon.Departments)
        {
            if (_departments.Contains(department.Trim(), StringComparer.OrdinalIgnoreCase))
                return new RuleMatch(MatchKind.Department, $"dept {department.Trim()}", department.Trim());
        }
        foreach (var (keyword, pattern) in _allow)
        {
            if (pattern.IsMatch(text))
                return new RuleMatch(MatchKind.AllowKeyword, $"allow \"{keyword}\"");
        }
        return new RuleMatch(MatchKind.None, "");
    }
}
