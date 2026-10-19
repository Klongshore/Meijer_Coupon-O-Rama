using System.Text.RegularExpressions;
using CouponORama.Core.Models;

namespace CouponORama.Core.Rules;

public enum MatchKind { None, Department, AllowKeyword, BlockKeyword }

/// <summary>Why a Coupon did or didn't match. Reason is shown in the Preview's "Why" column.</summary>
public sealed record RuleMatch(MatchKind Kind, string Reason)
{
    public bool Matched => Kind is MatchKind.Department or MatchKind.AllowKeyword;
}

public sealed class ClipRuleMatcher(ClipRules rules)
{
    private readonly string[] _departments = rules.Departments
        .Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d.Trim()).ToArray();

    private readonly (string Keyword, Regex Pattern)[] _block = BuildPatterns(rules.BlockKeywords);
    private readonly (string Keyword, Regex Pattern)[] _allow = BuildPatterns(rules.AllowKeywords);

    private static (string, Regex)[] BuildPatterns(IEnumerable<string> keywords) => keywords
        .Where(k => !string.IsNullOrWhiteSpace(k))
        .Select(k => (k.Trim(), KeywordRegex(k)))
        .ToArray();

    private static Regex KeywordRegex(string keyword)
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
        foreach (var department in coupon.Departments)
        {
            if (_departments.Contains(department.Trim(), StringComparer.OrdinalIgnoreCase))
                return new RuleMatch(MatchKind.Department, $"dept {department.Trim()}");
        }
        foreach (var (keyword, pattern) in _allow)
        {
            if (pattern.IsMatch(text))
                return new RuleMatch(MatchKind.AllowKeyword, $"allow \"{keyword}\"");
        }
        return new RuleMatch(MatchKind.None, "");
    }
}
