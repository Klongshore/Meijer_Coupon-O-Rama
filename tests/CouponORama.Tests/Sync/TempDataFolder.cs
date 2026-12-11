using CouponORama.Core.Storage;

namespace CouponORama.Tests.Sync;

public sealed class TempDataFolder : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "coupon-o-rama-" + Guid.NewGuid().ToString("N"));

    public TempDataFolder()
    {
        Directory.CreateDirectory(_folder);
        Files = new DataFiles(Path.Combine(_folder, "coupons.json"));
    }

    public DataFiles Files { get; }

    public void WriteRules(string json) => File.WriteAllText(Files.Rules, json);

    public void WriteSettings(string json) => File.WriteAllText(Files.Settings, json);

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }
}
