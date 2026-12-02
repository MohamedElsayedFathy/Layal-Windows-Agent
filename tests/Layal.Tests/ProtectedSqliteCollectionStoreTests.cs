using System.Text;
using Layal.Models;
using Layal.Services;

namespace Layal.Tests;

[TestClass]
public sealed class ProtectedSqliteCollectionStoreTests
{
    [TestMethod]
    public void LegacyDpapiJsonMigratesToPerRecordEncryptedSqliteAndRetainsItsSourceCopy()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("SQLite record payloads are protected with Windows DPAPI.");

        using var temp = new TestTempDirectory();
        var legacyPath = Path.Combine(temp.Path, "memory.dpapi");
        var note = new MemoryNote
        {
            Id = Guid.NewGuid().ToString("N"),
            Title = "Migration marker 4B719C",
            Content = "This private migration payload must remain encrypted."
        };
        new ProtectedJsonStore<List<MemoryNote>>(legacyPath).Save(new List<MemoryNote> { note });
        var legacyBytes = File.ReadAllBytes(legacyPath);

        var store = new ProtectedSqliteCollectionStore<MemoryNote>(
            legacyPath, "test-memory", item => item.Id);
        var migrated = store.Load(new List<MemoryNote>());

        Assert.AreEqual(1, migrated.Count);
        Assert.AreEqual(note.Id, migrated[0].Id);
        Assert.AreEqual(note.Title, migrated[0].Title);
        Assert.IsTrue(File.Exists(store.DatabasePath));
        Assert.IsTrue(File.Exists(store.MigrationMarkerPath),
            "A successful migration must leave a durable marker that prevents stale legacy re-import.");
        CollectionAssert.AreEqual(legacyBytes, File.ReadAllBytes(legacyPath),
            "The encrypted legacy snapshot must remain unchanged after migration.");

        var databaseBytes = File.ReadAllBytes(store.DatabasePath);
        var databaseText = Encoding.Latin1.GetString(databaseBytes);
        Assert.IsTrue(databaseText.StartsWith("SQLite format 3", StringComparison.Ordinal));
        Assert.IsFalse(databaseText.Contains(note.Title, StringComparison.Ordinal));
        Assert.IsFalse(databaseText.Contains(note.Content, StringComparison.Ordinal));

        var restarted = new ProtectedSqliteCollectionStore<MemoryNote>(
            legacyPath, "test-memory", item => item.Id);
        Assert.AreEqual(note.Id, restarted.Load(new List<MemoryNote>()).Single().Id);
    }

    [TestMethod]
    public void CorruptSqliteDatabaseIsPreservedAndNeverReturnedAsEmptyFallback()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("SQLite record payloads are protected with Windows DPAPI.");

        using var temp = new TestTempDirectory();
        var legacyPath = Path.Combine(temp.Path, "memory.dpapi");
        var store = new ProtectedSqliteCollectionStore<MemoryNote>(
            legacyPath, "test-memory", item => item.Id);
        store.Save(new List<MemoryNote>
        {
            new() { Id = Guid.NewGuid().ToString("N"), Title = "Protected", Content = "Record" }
        });

        File.WriteAllBytes(store.DatabasePath, Encoding.UTF8.GetBytes("not a SQLite database"));
        var reloaded = new ProtectedSqliteCollectionStore<MemoryNote>(
            legacyPath, "test-memory", item => item.Id);

        Assert.ThrowsExactly<IOException>(() => reloaded.Load(new List<MemoryNote>()));
        Assert.IsTrue(Directory.GetFiles(temp.Path, "memory.dpapi.sqlite.unreadable-*").Length > 0,
            "An unreadable database must be copied before the load fails.");
        CollectionAssert.AreEqual(
            Encoding.UTF8.GetBytes("not a SQLite database"),
            File.ReadAllBytes(store.DatabasePath),
            "The unreadable original must remain untouched.");
    }

    [TestMethod]
    public void MissingDatabaseAfterMigrationDoesNotSilentlyRestoreTheStaleLegacySnapshot()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("SQLite record payloads are protected with Windows DPAPI.");

        using var temp = new TestTempDirectory();
        var legacyPath = Path.Combine(temp.Path, "memory.dpapi");
        var original = new MemoryNote
        {
            Id = Guid.NewGuid().ToString("N"),
            Title = "Original migration snapshot",
            Content = "This is only a pre-migration recovery copy."
        };
        new ProtectedJsonStore<List<MemoryNote>>(legacyPath).Save(new List<MemoryNote> { original });
        var legacyBytes = File.ReadAllBytes(legacyPath);

        var store = new ProtectedSqliteCollectionStore<MemoryNote>(
            legacyPath, "test-memory", item => item.Id);
        Assert.AreEqual(original.Id, store.Load(new List<MemoryNote>()).Single().Id);

        File.Delete(store.DatabasePath);
        var reloaded = new ProtectedSqliteCollectionStore<MemoryNote>(
            legacyPath, "test-memory", item => item.Id);

        var error = Assert.ThrowsExactly<IOException>(() => reloaded.Load(new List<MemoryNote>()));
        StringAssert.Contains(error.Message, "will not silently roll memory or task history back");
        Assert.IsFalse(File.Exists(store.DatabasePath), "A missing post-migration database must not be recreated from stale JSON.");
        Assert.IsTrue(File.Exists(store.MigrationMarkerPath));
        CollectionAssert.AreEqual(legacyBytes, File.ReadAllBytes(legacyPath),
            "The retained encrypted recovery snapshot must remain untouched.");
        Assert.ThrowsExactly<IOException>(() => reloaded.Save(new List<MemoryNote>()));
        Assert.IsFalse(File.Exists(store.DatabasePath), "A save must not silently create an empty/current database after data loss.");
    }

    [TestMethod]
    public void ExplicitDeleteRemovesTheMigrationMarkerAndTheLegacyRecoverySnapshot()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("SQLite record payloads are protected with Windows DPAPI.");

        using var temp = new TestTempDirectory();
        var legacyPath = Path.Combine(temp.Path, "memory.dpapi");
        new ProtectedJsonStore<List<MemoryNote>>(legacyPath).Save(new List<MemoryNote>
        {
            new() { Id = Guid.NewGuid().ToString("N"), Title = "Delete me", Content = "Sensitive" }
        });

        var store = new ProtectedSqliteCollectionStore<MemoryNote>(
            legacyPath, "test-memory", item => item.Id);
        _ = store.Load(new List<MemoryNote>());
        store.Delete();

        Assert.IsFalse(File.Exists(store.MigrationMarkerPath));
        Assert.IsFalse(File.Exists(store.MigrationBackupPath));
        Assert.AreEqual(0, store.Load(new List<MemoryNote>()).Count);
    }

    [TestMethod]
    public void UnreadableLegacyJsonBlocksSqliteMigrationAndPreservesOriginal()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("Legacy protected JSON uses Windows DPAPI.");

        using var temp = new TestTempDirectory();
        var legacyPath = Path.Combine(temp.Path, "tasks.dpapi");
        var original = Encoding.UTF8.GetBytes("not a DPAPI payload");
        File.WriteAllBytes(legacyPath, original);

        var store = new ProtectedSqliteCollectionStore<MemoryNote>(
            legacyPath, "test-memory", item => item.Id);

        Assert.ThrowsExactly<InvalidDataException>(() => store.Load(new List<MemoryNote>()));
        Assert.IsFalse(File.Exists(store.DatabasePath), "A corrupt legacy source must not produce an empty SQLite database.");
        CollectionAssert.AreEqual(original, File.ReadAllBytes(legacyPath));
        Assert.IsTrue(Directory.GetFiles(temp.Path, "tasks.dpapi.unreadable-*").Length > 0,
            "The legacy DPAPI source should be preserved for recovery.");
    }

    [TestMethod]
    public void SaveRejectsDuplicateRecordIdentifiersBeforeChangingStoredCollection()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("SQLite record payloads are protected with Windows DPAPI.");

        using var temp = new TestTempDirectory();
        var legacyPath = Path.Combine(temp.Path, "memory.dpapi");
        var store = new ProtectedSqliteCollectionStore<MemoryNote>(
            legacyPath, "test-memory", item => item.Id);
        var original = new MemoryNote
        {
            Id = Guid.NewGuid().ToString("N"),
            Title = "Original",
            Content = "Keep this record."
        };
        store.Save(new List<MemoryNote> { original });

        var duplicate = new List<MemoryNote>
        {
            original,
            new() { Id = original.Id, Title = "Duplicate", Content = "Must not replace the collection." }
        };
        Assert.ThrowsExactly<InvalidDataException>(() => store.Save(duplicate));

        var reloaded = new ProtectedSqliteCollectionStore<MemoryNote>(
            legacyPath, "test-memory", item => item.Id);
        Assert.AreEqual("Original", reloaded.Load(new List<MemoryNote>()).Single().Title);
    }
}
