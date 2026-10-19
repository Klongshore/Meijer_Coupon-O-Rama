using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace CouponORama.Core.Meijer;

/// <summary>Windows DPAPI, scoped to the current Windows user. Only callable on Windows.</summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiProtector : ISecretProtector
{
    public byte[] Protect(byte[] plaintext) =>
        ProtectedData.Protect(plaintext, optionalEntropy: null, DataProtectionScope.CurrentUser);

    public byte[] Unprotect(byte[] ciphertext) =>
        ProtectedData.Unprotect(ciphertext, optionalEntropy: null, DataProtectionScope.CurrentUser);
}
