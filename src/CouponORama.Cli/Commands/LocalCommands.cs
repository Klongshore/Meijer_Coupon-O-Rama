using CouponORama.Core.Models;
using CouponORama.Core.Services;

namespace CouponORama.Cli.Commands;

/// <summary>Commands that read the local cache only (no network).</summary>
public static class LocalCommands
{
    private const string EmptyCache =
        "No coupons yet. Run \"coupon-o-rama sync\" to fetch them from your mPerks account.";

    /// <summary><c>list [--clipped|--all]</c>: unexpired Coupons by expiry; --all includes expired ones.</summary>
    public static void List(CouponWallet wallet, string[] args, DateOnly today)
    {
        var coupons = args.Contains("--all") ? wallet.All.OrderBy(c => c.ExpiresOn) : wallet.Available(today);
        if (args.Contains("--clipped"))
        {
            var clipped = coupons.Where(c => c.Clipped).ToList();
            if (clipped.Count == 0 && wallet.All.Count > 0)
            {
                Console.WriteLine("No clipped coupons.");
                return;
            }
            coupons = clipped;
        }
        Print(coupons);
    }

    /// <summary><c>search &lt;term&gt;</c>.</summary>
    public static void Search(CouponWallet wallet, string term, DateOnly today) => Print(wallet.Search(term, today));

    private static void Print(IEnumerable<Coupon> coupons)
    {
        var list = coupons.ToList();
        if (list.Count == 0)
        {
            Console.WriteLine(EmptyCache);
            return;
        }
        Console.WriteLine($"{"",2} {"ID",-12} {"Discount",-12} {"Ends",-5} {"Department",-14} Coupon");
        foreach (var c in list)
        {
            var department = c.Departments.FirstOrDefault() ?? "";
            Console.WriteLine($"{(c.Clipped ? "✂" : " "),2} {c.Id,-12} {c.DescribeDiscount(),-12} {c.ExpiresOn:MM/dd} {department,-14} {CliText.Truncate($"{c.Title} {c.Description}".Trim(), 60)}");
        }
    }
}
