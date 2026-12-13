using System.Text.RegularExpressions;
using CouponORama.Core.Meijer;
using CouponORama.Core.Models;
using CouponORama.Core.Rules;

namespace CouponORama.Core.Savings;

/// <summary>Guesses which clipped Coupon each mPerks saving on a Receipt came from. Only a guess, never confirmed.</summary>
public static class RedemptionMatcher
{
    private const int MinWordLength = 4;

    /// <summary>For each amount in receipt.MperksSavings, in order: a probable Coupon id, or null.</summary>
    public static IReadOnlyList<string?> Match(Receipt receipt, IReadOnlyList<ClipLogEntry> clipLog, ISet<string> alreadyMatched)
    {
        var words = ItemWords(receipt);
        var results = new List<string?>(receipt.MperksSavings.Count);
        foreach (var amount in receipt.MperksSavings)
        {
            var candidates = clipLog
                .Where(e => IsCandidate(e, amount, receipt.Date, words, alreadyMatched))
                .Select(e => e.CouponId)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            if (candidates.Count == 1)
            {
                alreadyMatched.Add(candidates[0]);
                results.Add(candidates[0]);
            }
            else
            {
                results.Add(null);
            }
        }
        return results;
    }

    private static bool IsCandidate(ClipLogEntry e, decimal amount, DateOnly date,
        IReadOnlyList<Regex> words, ISet<string> alreadyMatched)
    {
        if (e.DiscountType != DiscountType.AmountOff || e.Value != amount) return false;
        if (DateOnly.FromDateTime(e.ClippedAt.DateTime) > date || date > e.ExpiresOn) return false;
        if (alreadyMatched.Contains(e.CouponId)) return false;
        var text = e.Title + " " + e.Description;
        return words.Any(w => w.IsMatch(text));
    }

    private static List<Regex> ItemWords(Receipt receipt) => receipt.Items
        .SelectMany(i => Regex.Split(i.Name, @"[^\p{L}]+"))
        .Where(w => w.Length >= MinWordLength)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Select(ClipRuleMatcher.KeywordRegex)
        .ToList();
}
