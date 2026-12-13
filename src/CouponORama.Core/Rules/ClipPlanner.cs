using CouponORama.Core.Meijer;
using CouponORama.Core.Models;

namespace CouponORama.Core.Rules;

public sealed record PlannedClip(Coupon Coupon, RuleMatch Match);

public sealed record ClipPlan(
    IReadOnlyList<PlannedClip> ToClip,   // ranked, best first
    int Blocked,                         // eligible Coupons rejected by a block Keyword
    int AlreadyClipped,                  // Coupons already clipped on the mPerks account
    int NotMatched,                      // eligible Coupons that matched no rule
    int OverBudget = 0);                 // ranked matches left out to stay within the Clip budget

public static class ClipPlanner
{
    /// <summary>Coupons currently clipped on the account; expired ones don't count against the Clip budget.</summary>
    public static int ClippedOnAccount(IEnumerable<Coupon> coupons, DateOnly today) =>
        coupons.Count(c => c.Clipped && !c.IsExpired(today));

    public static ClipPlan Plan(IEnumerable<Coupon> coupons, ClipRules rules, DateOnly today, int clipBudget = int.MaxValue,
        IReadOnlyList<PastPurchase>? pastPurchases = null)
    {
        var matcher = new ClipRuleMatcher(rules, pastPurchases);
        var toClip = new List<PlannedClip>();
        int blocked = 0, alreadyClipped = 0, notMatched = 0;

        foreach (var coupon in coupons)
        {
            if (coupon.Clipped)
            {
                alreadyClipped++;
                continue;
            }
            if (!coupon.Clippable || coupon.Hidden || coupon.IsExpired(today))
                continue;

            var match = matcher.Evaluate(coupon);
            if (match.Matched)
                toClip.Add(new PlannedClip(coupon, match));
            else if (match.Kind == MatchKind.BlockKeyword)
                blocked++;
            else
                notMatched++;
        }

        var ranked = toClip
            .OrderBy(p => p.Match.Tier)
            .ThenBy(p => p.Coupon.DiscountType == DiscountType.AmountOff ? 0 : 1)
            .ThenByDescending(p => p.Coupon.Value)
            .ThenBy(p => p.Coupon.ExpiresOn)
            .ThenBy(p => p.Coupon.Id, StringComparer.Ordinal)
            .ToList();

        var room = clipBudget == int.MaxValue ? int.MaxValue : Math.Max(0, clipBudget - ClippedOnAccount(coupons, today));
        var toClipRanked = ranked.Take(room).ToList();
        return new ClipPlan(toClipRanked, blocked, alreadyClipped, notMatched, ranked.Count - toClipRanked.Count);
    }
}
