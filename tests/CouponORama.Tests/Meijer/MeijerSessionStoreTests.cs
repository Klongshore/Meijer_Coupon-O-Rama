using CouponORama.Core.Meijer;
using System.Security.Cryptography;
using System.Text;
using Moq;

namespace CouponORama.Tests.Meijer;

[TestClass]
public class MeijerSessionStoreTests
{
    private string _dir = "";
    private string _path = "";

    [TestInitialize]
    public void CreateTempDir()
    {
        _dir = Path.Combine(Path.GetTempPath(), $"session-{Guid.NewGuid():N}");
        _path = Path.Combine(_dir, "session.bin");
    }

    [TestCleanup]
    public void DeleteTempDir()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    /// <summary>A stand-in for DPAPI that reverses the bytes, so ciphertext differs from plaintext.</summary>
    private static ISecretProtector ReversingProtector()
    {
        var protector = new Mock<ISecretProtector>();
        protector.Setup(p => p.Protect(It.IsAny<byte[]>())).Returns((byte[] b) => b.Reverse().ToArray());
        protector.Setup(p => p.Unprotect(It.IsAny<byte[]>())).Returns((byte[] b) => b.Reverse().ToArray());
        return protector.Object;
    }

    private static MeijerSession SampleSession() => new()
    {
        Cookies =
        [
            new SessionCookie("session-token", "abc123", ".meijer.com", "/"),
            new SessionCookie("store", "147", "www.meijer.com", "/shopping"),
        ],
        SubscriptionKey = "key-0123456789",
        StoreId = 147,
        CreatedAt = new DateTimeOffset(2026, 12, 9, 8, 30, 0, TimeSpan.FromHours(-5)),
    };

    [TestMethod]
    public void SavedSession_Loaded_RoundTripsEveryField()
    {
        var store = new MeijerSessionStore(_path, ReversingProtector());
        var original = SampleSession();

        store.Save(original);
        var loaded = store.Load();

        Assert.IsNotNull(loaded);
        Assert.AreEqual(original with { Cookies = [] }, loaded with { Cookies = [] });
        CollectionAssert.AreEqual(original.Cookies.ToList(), loaded.Cookies.ToList());
    }

    [TestMethod]
    public void MissingFile_Loaded_ReturnsNull()
    {
        Assert.IsNull(new MeijerSessionStore(_path, ReversingProtector()).Load());
    }

    [TestMethod]
    public void FileThatCannotBeDecrypted_Loaded_ReturnsNull()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllBytes(_path, [1, 2, 3]);
        var protector = new Mock<ISecretProtector>();
        protector.Setup(p => p.Unprotect(It.IsAny<byte[]>())).Throws(new CryptographicException("The data is invalid."));

        Assert.IsNull(new MeijerSessionStore(_path, protector.Object).Load());
    }

    [TestMethod]
    [DataRow("not json at all", DisplayName = "not JSON")]
    [DataRow("", DisplayName = "empty")]
    [DataRow("null", DisplayName = "null")]
    [DataRow("{}", DisplayName = "missing required fields")]
    [DataRow("""{"cookies":[],"subscriptionKey":"k","storeId":"x"}""", DisplayName = "wrong field type")]
    [DataRow("""{"cookies":null,"subscriptionKey":null,"storeId":147}""", DisplayName = "null required fields")]
    public void FileThatDecryptsToBadJson_Loaded_ReturnsNull(string plaintext)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllBytes(_path, Encoding.UTF8.GetBytes(plaintext).Reverse().ToArray());

        Assert.IsNull(new MeijerSessionStore(_path, ReversingProtector()).Load());
    }

    [TestMethod]
    public void SavedSession_WrittenToFile_IsNotPlainText()
    {
        new MeijerSessionStore(_path, ReversingProtector()).Save(SampleSession());

        Assert.DoesNotContain("key-0123456789", Encoding.UTF8.GetString(File.ReadAllBytes(_path)));
    }

    [TestMethod]
    public void MissingDirectory_SessionSaved_DirectoryIsCreated()
    {
        Assert.IsFalse(Directory.Exists(_dir));

        new MeijerSessionStore(_path, ReversingProtector()).Save(SampleSession());

        Assert.IsTrue(File.Exists(_path));
    }

    [TestMethod]
    public void SavedSession_SavedAgainWithNewStore_LoadReturnsTheNewOne()
    {
        var store = new MeijerSessionStore(_path, ReversingProtector());
        store.Save(SampleSession());

        store.Save(SampleSession() with { StoreId = 999 });

        Assert.AreEqual(999, store.Load()?.StoreId);
    }

    [TestMethod]
    public void SavedSession_Saved_LeavesNoTempFileBehind()
    {
        new MeijerSessionStore(_path, ReversingProtector()).Save(SampleSession());

        Assert.IsTrue(File.Exists(_path));
        Assert.IsFalse(File.Exists(_path + ".tmp"));
    }

    [TestMethod]
    public void SavedSession_Deleted_LoadsAsNull()
    {
        var store = new MeijerSessionStore(_path, ReversingProtector());
        store.Save(SampleSession());

        store.Delete();

        Assert.IsNull(store.Load());
    }

    [TestMethod]
    public void MissingFile_Deleted_StillLoadsAsNull()
    {
        var store = new MeijerSessionStore(_path, ReversingProtector());

        store.Delete();

        Assert.IsNull(store.Load());
    }

    [TestMethod]
    public void CouponDataPath_DefaultPathFor_IsSessionBinBesideIt()
    {
        var sessionPath = MeijerSessionStore.DefaultPathFor(Path.Combine(_dir, "coupons.json"));

        Assert.AreEqual(Path.Combine(_dir, "session.bin"), sessionPath);
    }
}
