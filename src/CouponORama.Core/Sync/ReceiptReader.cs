using CouponORama.Core.Meijer;
using CouponORama.Core.Rules;
using CouponORama.Core.Savings;
using CouponORama.Core.Services;
using CouponORama.Core.Storage;

namespace CouponORama.Core.Sync;

/// <summary>Reads Receipts and records their mPerks savings and items.</summary>
public sealed class ReceiptReader(IMperksAccount account, DataFiles files, SyncEnvironment env)
{
    private const int ReceiptWindowDays = 45;
    /// <summary>At most MeijerClient's UPCs per request, so each batch is one request with a pause before it.</summary>
    private const int NamesPerLookup = 20;

    /// <summary>Reads each new Receipt from the last 45 days once, recording its mPerks savings and items.</summary>
    public async Task<ReceiptCheck> ReadReceiptsAsync(ClipSettings settings, List<string> warnings, CancellationToken ct)
    {
        var count = 0;
        var total = 0m;
        try
        {
            var existing = ReceiptLogStore.Load(files.Receipts);
            var known = existing.Select(r => r.ReceiptId).ToHashSet(StringComparer.Ordinal);
            var alreadyMatched = existing.SelectMany(r => r.ProbableCouponIds).ToHashSet(StringComparer.Ordinal);
            var itemsSaved = PurchaseLogStore.Load(files.Purchases).Select(p => p.ReceiptId).ToHashSet(StringComparer.Ordinal);
            var newIds = (await account.ListReceiptIdsAsync(env.Today.AddDays(-ReceiptWindowDays), ct))
                .Where(id => !known.Contains(id))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToList();

            var fetched = new List<Receipt>();
            try
            {
                foreach (var id in newIds)
                {
                    if (fetched.Count > 0) await env.Delay(ClipPacing.From(settings).Pause(env.Random()), ct);
                    fetched.Add(await account.GetReceiptAsync(id, ct));
                }
            }
            finally
            {
                // Keep what was read even if a later Receipt fails, so each is read only once.
                var clipLog = fetched.Count > 0 ? ClipLogStore.Load(files.ClipLog) : [];
                foreach (var receipt in fetched.OrderBy(r => r.Date).ThenBy(r => r.Id, StringComparer.Ordinal))
                {
                    total += Save(receipt, clipLog, alreadyMatched, itemsSaved);
                    count++;
                }
            }
        }
        catch (Exception ex) when (ex is MeijerApiException or HttpRequestException)
        {
            warnings.Add($"Couldn't read your receipts ({ex.Message}); savings may be incomplete.");
        }
        return new ReceiptCheck(count, total);
    }

    /// <summary>
    /// Fills in the full product names still pending in purchases.csv. A UPC already looked up is never
    /// looked up again; if a request fails, the rest stay pending for next time.
    /// </summary>
    public async Task LookUpNamesAsync(ClipSettings settings, List<string> warnings, CancellationToken ct)
    {
        var purchases = PurchaseLogStore.Load(files.Purchases).ToList();
        if (!purchases.Any(IsPending)) return;

        var settled = new Dictionary<string, PurchaseRecord>(StringComparer.Ordinal);
        foreach (var purchase in purchases.Where(p => !IsPending(p) && p.Upc.Length > 0)) settled.TryAdd(purchase.Upc, purchase);
        if (purchases.Any(p => IsPending(p) && settled.ContainsKey(p.Upc)))
            FillInAndSave(upc => settled.TryGetValue(upc, out var known) ? (known.ProductName, known.Lookup) : null);

        var upcs = purchases.Where(IsPending).Select(p => p.Upc).Distinct(StringComparer.Ordinal).ToList();
        try
        {
            foreach (var batch in upcs.Chunk(NamesPerLookup))
            {
                await env.Delay(ClipPacing.From(settings).Pause(env.Random()), ct);
                var names = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var product in await account.LookUpProductsAsync(batch, ct)) names.TryAdd(product.Upc, product.Name);
                // Saved after each batch, so finished batches survive a later failure.
                FillInAndSave(upc => !batch.Contains(upc) ? null
                    : names.TryGetValue(upc, out var name) ? (name, ProductLookup.Found) : ("", ProductLookup.Unknown));
            }
        }
        catch (Exception ex) when (ex is MeijerApiException or HttpRequestException)
        {
            warnings.Add($"Couldn't look up product names ({ex.Message}); will try again next time.");
        }

        static bool IsPending(PurchaseRecord purchase) => purchase.Lookup == ProductLookup.Pending;

        // Applies the result for each pending UPC that has one (null = still pending), then saves.
        void FillInAndSave(Func<string, (string Name, ProductLookup Lookup)?> resultFor)
        {
            purchases = purchases
                .Select(p => IsPending(p) && resultFor(p.Upc) is { } result ? p with { ProductName = result.Name, Lookup = result.Lookup } : p)
                .ToList();
            PurchaseLogStore.ReplaceAll(files.Purchases, purchases);
        }
    }

    /// <summary>Records one Receipt and its items, and returns its total mPerks savings.</summary>
    private decimal Save(Receipt receipt, IReadOnlyList<ClipLogEntry> clipLog, HashSet<string> alreadyMatched, HashSet<string> itemsSaved)
    {
        // Items first: a crash before the Receipt is recorded then only means reading it again, never losing its items.
        if (itemsSaved.Add(receipt.Id)) PurchaseLogStore.Append(files.Purchases, PurchasesOn(receipt));

        var sum = receipt.MperksSavings.Sum();
        var probable = RedemptionMatcher.Match(receipt, clipLog, alreadyMatched).OfType<string>().ToList();
        ReceiptLogStore.Append(files.Receipts,
            new ReceiptRecord(receipt.Id, receipt.Date, receipt.StoreNumber, sum, receipt.MperksSavings, probable));
        return sum;
    }

    /// <summary>
    /// One row per distinct UPC, or per distinct name for items with no UPC. A Receipt with no items gets one
    /// row with a blank UPC and name, which marks it as read.
    /// </summary>
    private static List<PurchaseRecord> PurchasesOn(Receipt receipt)
    {
        var rows = receipt.Items
            .Select(item => string.IsNullOrWhiteSpace(item.Upc)
                ? new PurchaseRecord(receipt.Id, receipt.Date, "", item.Name, "", ProductLookup.Unknown)
                : new PurchaseRecord(receipt.Id, receipt.Date, item.Upc, item.Name, "", ProductLookup.Pending))
            .DistinctBy(p => (p.Upc, Name: p.Upc.Length > 0 ? "" : p.ReceiptName))
            .ToList();
        return rows.Count > 0 ? rows : [new PurchaseRecord(receipt.Id, receipt.Date, "", "", "", ProductLookup.Unknown)];
    }
}
