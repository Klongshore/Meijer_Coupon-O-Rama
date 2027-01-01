namespace CouponORama.Core.Storage;

/// <summary>The owner's files, all in the folder that holds the coupon cache.</summary>
public sealed record DataFiles(string Coupons)
{
    public string Folder => Path.GetDirectoryName(Path.GetFullPath(Coupons))!;
    public string Rules => Path.Combine(Folder, "rules.json");
    public string Settings => Path.Combine(Folder, "settings.json");
    public string Session => Path.Combine(Folder, "session.bin");
    public string Receipts => Path.Combine(Folder, "receipts.csv");
    public string Purchases => Path.Combine(Folder, "purchases.csv");
    public string ClipLog => Path.Combine(Folder, "clip-log.csv");
}
