using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace CouponORama.Core.Meijer;

/// <summary>Encrypts with Windows DPAPI, so only the current Windows user can decrypt.</summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiProtector : ISecretProtector
{
    public byte[] Protect(byte[] plaintext) =>
        ProtectedData.Protect(plaintext, optionalEntropy: null, DataProtectionScope.CurrentUser);

    public byte[] Unprotect(byte[] ciphertext) =>
        ProtectedData.Unprotect(ciphertext, optionalEntropy: null, DataProtectionScope.CurrentUser);
}
