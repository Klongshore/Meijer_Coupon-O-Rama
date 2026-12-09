using System.Globalization;
using CouponORama.Cli.Commands;
using CouponORama.Core.Meijer;
using CouponORama.Core.Models;
using CouponORama.Core.Services;
using CouponORama.Core.Storage;

CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

var dataPath = Environment.GetEnvironmentVariable("COUPON_O_RAMA_DATA")
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".coupon-o-rama", "coupons.json");
var argList = args.ToList();
var dataIndex = argList.IndexOf("--data");
if (dataIndex >= 0 && dataIndex + 1 < argList.Count)
{
    dataPath = argList[dataIndex + 1];
    argList.RemoveRange(dataIndex, 2);
}

var sessionPath = MeijerSessionStore.DefaultPathFor(dataPath);
var today = DateOnly.FromDateTime(DateTime.Today);
var wallet = new CouponWallet(JsonStore.LoadCoupons(dataPath));
var command = argList.FirstOrDefault()?.ToLowerInvariant() ?? "help";
var rest = argList.Skip(1).ToArray();

try
{
    switch (command)
    {
        case "list":
            PrintCoupons(rest.Contains("--all") ? wallet.All.OrderBy(c => c.ExpiresOn) : wallet.Available(today));
            break;
        case "search":
            PrintCoupons(wallet.Search(Require(rest, 0, "search term"), today));
            break;
        case "clip":
            Console.WriteLine($"Clipped: {wallet.Clip(Require(rest, 0, "coupon id")).Title}");
            Save();
            break;
        case "unclip":
            Console.WriteLine($"Unclipped: {wallet.Unclip(Require(rest, 0, "coupon id")).Title}");
            Save();
            break;
        case "login":
            return await SessionCommands.LoginAsync(sessionPath);
        default:
            PrintHelp();
            break;
    }
    return 0;
}
catch (Exception ex) when (ex is ArgumentException or TimeoutException or InvalidOperationException or KeyNotFoundException or FileNotFoundException or FormatException)
{
    Console.Error.WriteLine($"Error: {ex.Message}");
    return 1;
}

void Save() => JsonStore.SaveCoupons(dataPath, wallet.All);

static string Require(string[] values, int index, string name) =>
    index < values.Length ? values[index] : throw new ArgumentException($"Missing {name}.");

static void PrintCoupons(IEnumerable<Coupon> coupons)
{
    var list = coupons.ToList();
    if (list.Count == 0)
    {
        Console.WriteLine("No coupons yet. Run \"coupon-o-rama sync\" to fetch them from your mPerks account.");
        return;
    }
    Console.WriteLine($"{"",2} {"ID",-12} {"Discount",-12} {"Ends",-5} {"Department",-14} Coupon");
    foreach (var c in list)
    {
        var department = c.Departments.FirstOrDefault() ?? "";
        Console.WriteLine($"{(c.Clipped ? "✂" : " "),2} {c.Id,-12} {c.DescribeDiscount(),-12} {c.ExpiresOn:MM/dd} {department,-14} {Truncate($"{c.Title} {c.Description}".Trim(), 60)}");
    }
}

static string Truncate(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";

static void PrintHelp() => Console.WriteLine("""
    Meijer Coupon-O-Rama

    Usage: coupon-o-rama [--data <file>] <command> [args]

    Commands:
      list [--all]            Show available coupons (--all includes expired). ✂ = clipped
      search <term>           Find coupons by title, description, or department
      clip <id>               Clip a coupon
      unclip <id>             Unclip a coupon
      login                   Sign in to Meijer in Microsoft Edge (Windows; about once a week)
      help                    Show this help

    Coupons are stored in ~/.coupon-o-rama/coupons.json unless --data or
    COUPON_O_RAMA_DATA is set. The Meijer session is saved, encrypted for your
    Windows account, as session.bin in the same folder.
    """);
