using System.Security.Cryptography;
using System.Text.Json;
using CouponORama.Core.Storage;

namespace CouponORama.Core.Meijer;

/// <summary>The saved sign-in (`session.bin`): the session as JSON, encrypted by an <see cref="ISecretProtector"/>.</summary>
public sealed class MeijerSessionStore(string path, ISecretProtector protector)
{
    /// <summary>The saved session, or null if there is none or it can't be decrypted or parsed.</summary>
    public MeijerSession? Load()
    {
        if (!File.Exists(path))
            return null;
        try
        {
            var json = protector.Unprotect(File.ReadAllBytes(path));
            return JsonSerializer.Deserialize<MeijerSession>(json, JsonStore.Options);
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or ArgumentException)
        {
            return null;
        }
    }

    public void Save(MeijerSession session)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        var temp = path + ".tmp";
        var json = JsonSerializer.SerializeToUtf8Bytes(session, JsonStore.Options);
        File.WriteAllBytes(temp, protector.Protect(json));
        File.Move(temp, path, overwrite: true);
    }

    public void Delete() => File.Delete(path);
}
