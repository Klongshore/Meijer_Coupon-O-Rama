using CouponORama.Core.Models;

namespace CouponORama.Core.Rules;

public sealed record PlannedClip(Coupon Coupon, RuleMatch Match);

public sealed record ClipPlan(
    IReadOnlyList<PlannedClip> ToClip,   // ranked, best first
    int Blocked,                         // eligible Coupons rejected by a block Keyword
    int AlreadyClipped,                  // Coupons already clipped on the mPerks account
    int NotMatched);                     // eligible Coupons that matched no rule

public static class ClipPlanner
{
    public static ClipPlan Plan(IEnumerable<Coupon> coupons, ClipRules rules, DateOnly today)
    {
        var matcher = new ClipRuleMatcher(rules);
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
            .OrderBy(p => p.Coupon.DiscountType == DiscountType.AmountOff ? 0 : 1)
            .ThenByDescending(p => p.Coupon.Value)
            .ThenBy(p => p.Coupon.ExpiresOn)
            .ThenBy(p => p.Coupon.Id, StringComparer.Ordinal)
            .ToList();
        return new ClipPlan(ranked, blocked, alreadyClipped, notMatched);
    }
}
