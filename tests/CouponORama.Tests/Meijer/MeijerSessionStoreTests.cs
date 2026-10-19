using System.Security.Cryptography;
using System.Text;
using CouponORama.Core.Meijer;
using Moq;

namespace CouponORama.Tests.Meijer;

/// <summary>
/// The saved sign-in on disk. The protector is a Moq stand-in that reverses the bytes, so these
/// run on Linux; no test touches DPAPI.
/// </summary>
[TestClass]
public class MeijerSessionStoreTests
{
    private string _directory = "";
    private string _path = "";

    [TestInitialize]
    public void CreateTempPath()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"session-{Guid.NewGuid():N}");
        _path = Path.Combine(_directory, "session.bin");
    }

    [TestCleanup]
    public void DeleteTempDirectory()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private static Mock<ISecretProtector> ReversingProtector()
    {
        var protector = new Mock<ISecretProtector>();
        protector.Setup(p => p.Protect(It.IsAny<byte[]>())).Returns((byte[] bytes) => bytes.Reverse().ToArray());
        protector.Setup(p => p.Unprotect(It.IsAny<byte[]>())).Returns((byte[] bytes) => bytes.Reverse().ToArray());
        return protector;
    }

    private MeijerSessionStore StoreWith(Mock<ISecretProtector> protector) => new(_path, protector.Object);

    private MeijerSessionStore Store() => StoreWith(ReversingProtector());

    private static MeijerSession SignedInSession() => new()
    {
        Cookies =
        [
            new SessionCookie("session", "abc", ".meijer.com", "/"),
            new SessionCookie("okta", "xyz", "www.meijer.com", "/shopping"),
        ],
        SubscriptionKey = "sub-key-123",
        StoreId = 147,
        CreatedAt = new DateTimeOffset(2026, 10, 19, 15, 26, 0, TimeSpan.FromHours(-4)),
    };

    [TestMethod]
    public void SavedSession_Loaded_RoundTripsKeyStoreIdAndCreatedAt()
    {
        var original = SignedInSession();
        var store = Store();

        store.Save(original);
        var loaded = store.Load();

        Assert.IsNotNull(loaded);
        Assert.AreEqual(original.SubscriptionKey, loaded.SubscriptionKey);
        Assert.AreEqual(original.StoreId, loaded.StoreId);
        Assert.AreEqual(original.CreatedAt, loaded.CreatedAt);
    }

    [TestMethod]
    public void SavedSession_Loaded_RoundTripsEveryCookieField()
    {
        var original = SignedInSession();
        var store = Store();

        store.Save(original);
        var loaded = store.Load();

        Assert.IsNotNull(loaded);
        CollectionAssert.AreEqual(original.Cookies.ToList(), loaded.Cookies.ToList());
    }

    [TestMethod]
    public void MissingFile_Loaded_ReturnsNull()
    {
        Assert.IsNull(Store().Load());
    }

    [TestMethod]
    public void SavedSession_FileReadFromDisk_DoesNotContainTheKeyAsPlainText()
    {
        Store().Save(SignedInSession());

        var onDisk = File.ReadAllBytes(_path);

        Assert.IsFalse(Encoding.UTF8.GetString(onDisk).Contains("sub-key-123"));
    }

    [TestMethod]
    public void SavedSession_FileReadFromDisk_IsTheProtectorsOutputForTheSessionJson()
    {
        var original = SignedInSession();
        var protector = ReversingProtector();
        StoreWith(protector).Save(original);

        var decrypted = protector.Object.Unprotect(File.ReadAllBytes(_path));

        StringAssert.Contains(Encoding.UTF8.GetString(decrypted), "\"subscriptionKey\"");
    }

    [TestMethod]
    public void GarbageBytesOnDisk_Loaded_ReturnsNull()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllBytes(_path, [0x00, 0xFF, 0x13, 0x37, 0x80, 0x7F]);

        Assert.IsNull(Store().Load());
    }

    [TestMethod]
    public void EmptyFileOnDisk_Loaded_ReturnsNull()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllBytes(_path, []);

        Assert.IsNull(Store().Load());
    }

    [TestMethod]
    public void ProtectorThatCannotDecrypt_Loaded_ReturnsNull()
    {
        var protector = ReversingProtector();
        protector.Setup(p => p.Unprotect(It.IsAny<byte[]>())).Throws<CryptographicException>();
        StoreWith(protector).Save(SignedInSession());

        Assert.IsNull(StoreWith(protector).Load());
    }

    [TestMethod]
    public void EncryptedJsonThatIsNotASession_Loaded_ReturnsNull()
    {
        var protector = ReversingProtector();
        Directory.CreateDirectory(_directory);
        File.WriteAllBytes(_path, protector.Object.Protect(Encoding.UTF8.GetBytes("{\"hello\":\"world\"}")));

        Assert.IsNull(StoreWith(protector).Load());
    }

    [TestMethod]
    public void EncryptedJsonNull_Loaded_ReturnsNull()
    {
        var protector = ReversingProtector();
        Directory.CreateDirectory(_directory);
        File.WriteAllBytes(_path, protector.Object.Protect(Encoding.UTF8.GetBytes("null")));

        Assert.IsNull(StoreWith(protector).Load());
    }

    [TestMethod]
    public void MissingDirectory_SessionSaved_DirectoryIsCreated()
    {
        Assert.IsFalse(Directory.Exists(_directory));

        Store().Save(SignedInSession());

        Assert.IsTrue(File.Exists(_path));
    }

    [TestMethod]
    public void SavedSession_SavedAgainWithNewStore_LoadReturnsTheNewOne()
    {
        var store = Store();
        store.Save(SignedInSession());

        store.Save(SignedInSession() with { StoreId = 999 });

        Assert.AreEqual(999, store.Load()?.StoreId);
    }

    [TestMethod]
    public void SavedSession_Saved_LeavesNoTempFileBehind()
    {
        Store().Save(SignedInSession());

        Assert.IsFalse(File.Exists(_path + ".tmp"));
    }

    [TestMethod]
    public void SavedSession_Deleted_LoadReturnsNull()
    {
        var store = Store();
        store.Save(SignedInSession());

        store.Delete();

        Assert.IsNull(store.Load());
    }

    [TestMethod]
    public void MissingFile_Deleted_DoesNotThrow()
    {
        Store().Delete();
    }
}
