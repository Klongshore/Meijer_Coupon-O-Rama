using System.Security.Cryptography;
using System.Text.Json;
using CouponORama.Core.Storage;

namespace CouponORama.Core.Meijer;

/// <summary>Saves the signed-in <see cref="MeijerSession"/> to an encrypted file.</summary>
public sealed class MeijerSessionStore(string path, ISecretProtector protector)
{
    /// <summary>The saved session, or null when there is none or it can't be decrypted or read.</summary>
    public MeijerSession? Load()
    {
        if (!File.Exists(path))
            return null;
        try
        {
            var json = protector.Unprotect(File.ReadAllBytes(path));
            var session = JsonSerializer.Deserialize<MeijerSession>(json, JsonStore.Options);
            return session is { Cookies: not null, SubscriptionKey: not null } ? session : null;
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException)
        {
            return null;
        }
    }

    public void Save(MeijerSession session)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(session, JsonStore.Options);
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, protector.Protect(json));
        File.Move(temp, path, overwrite: true);
    }

    public void Delete()
    {
        if (File.Exists(path))
            File.Delete(path);
    }

    /// <summary>session.bin lives in the same directory as the coupon data file.</summary>
    public static string DefaultPathFor(string couponDataPath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(couponDataPath))!, "session.bin");
}
