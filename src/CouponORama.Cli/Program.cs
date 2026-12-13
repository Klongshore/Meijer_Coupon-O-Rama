using System.Globalization;
using System.Text;
using CouponORama.Cli.Commands;
using CouponORama.Core.Meijer;
using CouponORama.Core.Savings;
using CouponORama.Core.Services;
using CouponORama.Core.Storage;

CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
Console.OutputEncoding = Encoding.UTF8;

var dataPath = Environment.GetEnvironmentVariable("COUPON_O_RAMA_DATA")
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".coupon-o-rama", "coupons.json");
var argList = args.ToList();
var dataIndex = argList.IndexOf("--data");
if (dataIndex >= 0 && dataIndex + 1 < argList.Count)
{
    dataPath = argList[dataIndex + 1];
    argList.RemoveRange(dataIndex, 2);
}

var sessionPath = new DataFiles(dataPath).Session;
var today = DateOnly.FromDateTime(DateTime.Today);
CouponWallet LoadWallet() => new(JsonStore.LoadCoupons(dataPath));
var command = argList.FirstOrDefault()?.ToLowerInvariant() ?? "help";
var rest = argList.Skip(1).ToArray();

try
{
    switch (command)
    {
        case "list":
            LocalCommands.List(LoadWallet(), rest, today);
            return 0;
        case "search":
            LocalCommands.Search(LoadWallet(), Require(rest, 0, "search term"), today);
            return 0;
        case "sync":
            return await MeijerCommands.SyncAsync(dataPath, sessionPath, rest.Contains("--yes"), today);
        case "clip":
            return await MeijerCommands.ClipAsync(dataPath, sessionPath, Require(rest, 0, "coupon id"), clip: true);
        case "unclip":
            return await MeijerCommands.ClipAsync(dataPath, sessionPath, Require(rest, 0, "coupon id"), clip: false);
        case "savings":
            Console.WriteLine(SavingsReport.Render(SavingsReport.Build(new DataFiles(dataPath), today)));
            return 0;
        case "login":
            return await SessionCommands.LoginAsync(sessionPath);
        default:
            PrintHelp();
            return 0;
    }
}
catch (Exception ex) when (ex is ArgumentException or HttpRequestException or TimeoutException or OperationCanceledException or System.Text.Json.JsonException or InvalidOperationException or KeyNotFoundException or FileNotFoundException or FormatException)
{
    Console.Error.WriteLine($"Error: {ex.Message}");
    return 1;
}

static string Require(string[] values, int index, string name) =>
    index < values.Length ? values[index] : throw new ArgumentException($"Missing {name}.");

static void PrintHelp() => Console.WriteLine("""
    Meijer Coupon-O-Rama

    Usage: coupon-o-rama [--data <file>] <command> [args]

    Commands:
      login                    Sign in to Meijer in Microsoft Edge (Windows; about once a week)
      sync [--yes]             Fetch Coupons and your past purchases, Preview the ones to clip, then clip them
                               (exit code 2: nothing clipped because input was redirected and --yes was not given)
      list [--clipped|--all]   Show cached Coupons (--clipped: only clipped; --all: include expired). ✂ = clipped
      search <term>            Find cached Coupons by title, description, or Department
      clip <id>                Clip a Coupon to your mPerks account
      unclip <id>              Unclip a Coupon from your mPerks account
      savings                  Show Potential savings (Clip log) and Redeemed savings (Receipts)
      help                     Show this help

    Coupons are cached in ~/.coupon-o-rama/coupons.json unless --data or
    COUPON_O_RAMA_DATA is set. Clip rules are read from rules.json, optional
    settings (such as the Clip budget) from settings.json, and the Meijer session
    (encrypted for your Windows account) from session.bin, all in the same folder.
    """);
