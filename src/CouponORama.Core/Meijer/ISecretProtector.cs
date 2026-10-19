namespace CouponORama.Core.Meijer;

/// <summary>Encrypts the saved session at rest.</summary>
public interface ISecretProtector
{
    byte[] Protect(byte[] plaintext);
    byte[] Unprotect(byte[] ciphertext);
}
