using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Layal.Services;

/// <summary>
/// A transactional SQLite collection whose record payloads are individually protected by
/// Windows DPAPI for the current user. The legacy protected JSON remains as a recovery copy;
/// a durable sidecar marker prevents that stale snapshot from being silently re-imported
/// if the SQLite database is later lost.
/// </summary>
public sealed class ProtectedSqliteCollectionStore<TRecord> where TRecord : class
{
    private const int CurrentSchemaVersion = 1;
    private const int MaximumRecordsPerCollection = 10_000;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };

    private readonly string _legacyPath;
    private readonly string _databasePath;
    private readonly string _migrationMarkerPath;
    private readonly string _collection;
    private readonly Func<TRecord, string> _getRecordId;
    private readonly byte[] _entropy;
    private readonly object _sync = new();

    static ProtectedSqliteCollectionStore()
    {
        // One non-generic initializer protects provider setup when the memory and task
        // collection types are first touched concurrently on separate threads.
        SqliteNativeProviderInitializer.EnsureInitialized();
    }

    public ProtectedSqliteCollectionStore(
        string legacyProtectedJsonPath,
        string collection,
        Func<TRecord, string> getRecordId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(legacyProtectedJsonPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(collection);
        ArgumentNullException.ThrowIfNull(getRecordId);
        if (collection.Length > 64 ||
            collection.Any(character => !(char.IsAsciiLetterOrDigit(character) || character is '-' or '_')))
            throw new ArgumentException("The SQLite collection name must contain only ASCII letters, digits, dashes, or underscores.", nameof(collection));

        _legacyPath = Path.GetFullPath(legacyProtectedJsonPath);
        _databasePath = _legacyPath + ".sqlite";
        _migrationMarkerPath = _databasePath + ".migration-complete";
        _collection = collection;
        _getRecordId = getRecordId;
        _entropy = Encoding.UTF8.GetBytes($"Layal|ProtectedSqliteCollection|{_collection}|{_databasePath}");
        DatabasePath = _databasePath;
    }

    /// <summary>The SQLite database path; each record payload is protected by current-user DPAPI.</summary>
    public string DatabasePath { get; }

    /// <summary>The original protected JSON snapshot retained for manual recovery after migration.</summary>
    public string MigrationBackupPath => _legacyPath;

    /// <summary>A durable marker distinguishing an unmigrated legacy store from a lost SQLite database.</summary>
    public string MigrationMarkerPath => _migrationMarkerPath;

    public List<TRecord> Load(List<TRecord> fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        lock (_sync)
        {
            if (!File.Exists(_databasePath))
                return MigrateLegacyIfPresent(fallback);

            return ReadAllOrPreserve();
        }
    }

    public void Save(IReadOnlyCollection<TRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        lock (_sync)
        {
            if (File.Exists(_databasePath))
            {
                // A write must never replace a database whose existing records cannot be read.
                _ = ReadAllOrPreserve();
            }
            else
            {
                _ = MigrateLegacyIfPresent(new List<TRecord>());
            }

            WriteAll(records);
        }
    }

    public void Delete()
    {
        lock (_sync)
        {
            if (File.Exists(_databasePath))
            {
                _ = ReadAllOrPreserve();
                WriteAll(Array.Empty<TRecord>());
            }

            if (File.Exists(_legacyPath))
                new ProtectedJsonStore<List<TRecord>>(_legacyPath).Delete();

            if (File.Exists(_migrationMarkerPath))
                File.Delete(_migrationMarkerPath);
        }
    }

    private List<TRecord> MigrateLegacyIfPresent(List<TRecord> fallback)
    {
        if (File.Exists(_migrationMarkerPath))
        {
            var marker = File.ReadAllText(_migrationMarkerPath, Encoding.UTF8);
            if (!string.Equals(marker, MigrationMarkerContents, StringComparison.Ordinal))
                throw new InvalidDataException("The SQLite migration marker is invalid; refusing to restore legacy data automatically.");

            throw new IOException(
                $"The protected SQLite database is missing although migration previously completed. " +
                $"The old encrypted snapshot remains at '{_legacyPath}'. Restore from a verified backup explicitly; " +
                "Layal will not silently roll memory or task history back to that older snapshot.");
        }

        if (!File.Exists(_legacyPath))
            return fallback;

        // Strict loading differs from the normal fallback API: unreadable legacy state blocks
        // migration and is preserved by ProtectedJsonStore before any SQLite file is created.
        var legacy = new ProtectedJsonStore<List<TRecord>>(_legacyPath).LoadStrict(fallback);
        try
        {
            WriteAll(legacy);
            WriteMigrationMarker();
            return legacy;
        }
        catch
        {
            // The encrypted JSON source remains untouched. Remove only a newly created partial
            // SQLite target so the next launch can retry migration from the intact source.
            // If the marker was already committed, retain it: the next launch must fail closed
            // rather than silently importing an older snapshot.
            if (!File.Exists(_migrationMarkerPath))
                DeleteDatabaseFiles();
            throw;
        }
    }

    private const string MigrationMarkerContents = "Layal protected SQLite migration completed; schema=1";

    private void WriteMigrationMarker()
    {
        try
        {
            using var marker = new FileStream(
                _migrationMarkerPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4096,
                options: FileOptions.WriteThrough);
            var bytes = Encoding.UTF8.GetBytes(MigrationMarkerContents);
            try
            {
                marker.Write(bytes);
                marker.Flush(flushToDisk: true);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        }
        catch (IOException) when (File.Exists(_migrationMarkerPath))
        {
            var existing = File.ReadAllText(_migrationMarkerPath, Encoding.UTF8);
            if (!string.Equals(existing, MigrationMarkerContents, StringComparison.Ordinal))
                throw new InvalidDataException("An existing SQLite migration marker does not match the expected version.");
        }
    }

    private List<TRecord> ReadAllOrPreserve()
    {
        try
        {
            using var connection = OpenConnection();
            ValidateExistingSchema(connection);
            EnsureIntegrity(connection);

            var records = new List<TRecord>();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT payload FROM protected_records WHERE collection = $collection ORDER BY row_id;";
            command.Parameters.AddWithValue("$collection", _collection);

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var encrypted = (byte[])reader.GetValue(0);
                byte[]? plaintext = null;
                try
                {
                    plaintext = DpapiByteProtector.Unprotect(encrypted, _entropy);
                    var record = JsonSerializer.Deserialize<TRecord>(plaintext, JsonOptions)
                        ?? throw new InvalidDataException("A protected SQLite record deserialized to null.");
                    records.Add(record);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(encrypted);
                    if (plaintext is not null)
                        CryptographicOperations.ZeroMemory(plaintext);
                }
            }

            ValidateRecords(records);
            return records;
        }
        catch (Exception exception)
        {
            var recoveryPath = PreserveUnreadableDatabase();
            var detail = recoveryPath is null
                ? "The SQLite database could not be read and a recovery copy could not be created."
                : $"The SQLite database could not be read. Its encrypted recovery copy was saved to '{recoveryPath}'.";
            throw new IOException(detail + " Refusing to return an empty fallback or overwrite the original.", exception);
        }
    }

    private void WriteAll(IEnumerable<TRecord> source)
    {
        var records = source.ToList();
        ValidateRecords(records);

        var protectedRecords = new List<byte[]>(records.Count);
        try
        {
            foreach (var record in records)
            {
                var plaintext = JsonSerializer.SerializeToUtf8Bytes(record, JsonOptions);
                try
                {
                    protectedRecords.Add(DpapiByteProtector.Protect(
                        plaintext,
                        "Layal encrypted SQLite collection record",
                        _entropy));
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(plaintext);
                }
            }

            Directory.CreateDirectory(Path.GetDirectoryName(_databasePath)!);
            var databaseExistedBeforeOpen = File.Exists(_databasePath);
            using var connection = OpenConnection();
            if (databaseExistedBeforeOpen)
                ValidateExistingSchema(connection);
            else
                EnsureSchema(connection);
            EnsureIntegrity(connection);

            using var transaction = connection.BeginTransaction();
            using (var delete = connection.CreateCommand())
            {
                delete.Transaction = transaction;
                delete.CommandText = "DELETE FROM protected_records WHERE collection = $collection;";
                delete.Parameters.AddWithValue("$collection", _collection);
                delete.ExecuteNonQuery();
            }

            for (var index = 0; index < protectedRecords.Count; index++)
            {
                using var insert = connection.CreateCommand();
                insert.Transaction = transaction;
                insert.CommandText = "INSERT INTO protected_records(collection, payload) VALUES($collection, $payload);";
                insert.Parameters.AddWithValue("$collection", _collection);
                insert.Parameters.Add("$payload", SqliteType.Blob).Value = protectedRecords[index];
                insert.ExecuteNonQuery();
            }

            transaction.Commit();
        }
        finally
        {
            foreach (var payload in protectedRecords)
                CryptographicOperations.ZeroMemory(payload);
        }
    }

    private SqliteConnection OpenConnection()
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("The protected SQLite collection store is supported only on Windows.");

        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Private,
            Pooling = false,
            DefaultTimeout = 15
        }.ToString());

        try
        {
            connection.Open();
            using var pragmas = connection.CreateCommand();
            pragmas.CommandText = """
                PRAGMA journal_mode = DELETE;
                PRAGMA synchronous = FULL;
                PRAGMA secure_delete = ON;
                PRAGMA trusted_schema = OFF;
                """;
            pragmas.ExecuteNonQuery();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static void ValidateExistingSchema(SqliteConnection connection)
    {
        using var versionCommand = connection.CreateCommand();
        versionCommand.CommandText = "PRAGMA user_version;";
        var version = Convert.ToInt32(versionCommand.ExecuteScalar());
        if (version != CurrentSchemaVersion)
            throw new InvalidDataException(
                $"An existing SQLite database must declare schema version {CurrentSchemaVersion}; found {version}. Refusing to initialize an existing unknown database as empty state.");

        using var schemaCommand = connection.CreateCommand();
        schemaCommand.CommandText = """
            SELECT COUNT(*)
            FROM sqlite_master
            WHERE type = 'table'
              AND name IN ('schema_migrations', 'protected_records');
            """;
        var tableCount = Convert.ToInt32(schemaCommand.ExecuteScalar());
        if (tableCount != 2)
            throw new InvalidDataException("The existing SQLite database is missing one or more required protected collection tables.");

        using var migrationCommand = connection.CreateCommand();
        migrationCommand.CommandText = "SELECT COUNT(*) FROM schema_migrations WHERE version = $version;";
        migrationCommand.Parameters.AddWithValue("$version", CurrentSchemaVersion);
        if (Convert.ToInt32(migrationCommand.ExecuteScalar()) != 1)
            throw new InvalidDataException("The existing SQLite database is missing its applied schema migration record.");
    }

    private static void EnsureSchema(SqliteConnection connection)
    {
        using var versionCommand = connection.CreateCommand();
        versionCommand.CommandText = "PRAGMA user_version;";
        var version = Convert.ToInt32(versionCommand.ExecuteScalar());
        if (version > CurrentSchemaVersion)
            throw new InvalidDataException($"The protected SQLite database schema version {version} is newer than this Layal build supports.");

        if (version == CurrentSchemaVersion)
            return;

        using var transaction = connection.BeginTransaction();
        using var schema = connection.CreateCommand();
        schema.Transaction = transaction;
        schema.CommandText = """
            CREATE TABLE IF NOT EXISTS schema_migrations (
                version INTEGER PRIMARY KEY,
                applied_utc TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS protected_records (
                row_id INTEGER PRIMARY KEY AUTOINCREMENT,
                collection TEXT NOT NULL,
                payload BLOB NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_protected_records_collection
                ON protected_records(collection);
            INSERT OR IGNORE INTO schema_migrations(version, applied_utc)
                VALUES(1, $applied_utc);
            PRAGMA user_version = 1;
            """;
        schema.Parameters.AddWithValue("$applied_utc", DateTimeOffset.UtcNow.ToString("O"));
        schema.ExecuteNonQuery();
        transaction.Commit();
    }

    private static void EnsureIntegrity(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA quick_check(1);";
        var result = Convert.ToString(command.ExecuteScalar());
        if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("SQLite quick_check reported an invalid database: " + (result ?? "no result"));
    }

    private void ValidateRecords(IReadOnlyCollection<TRecord> records)
    {
        if (records.Count > MaximumRecordsPerCollection)
            throw new InvalidOperationException($"The SQLite collection exceeds the {MaximumRecordsPerCollection} record limit.");

        var identifiers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var record in records)
        {
            if (record is null)
                throw new InvalidDataException("The SQLite collection contains a null record.");

            var identifier = _getRecordId(record);
            if (string.IsNullOrWhiteSpace(identifier) || identifier.Length > 256 || !identifiers.Add(identifier))
                throw new InvalidDataException("The SQLite collection contains a missing, oversized, or duplicate record identifier.");
        }
    }

    private string? PreserveUnreadableDatabase()
    {
        if (!File.Exists(_databasePath))
            return null;

        var recoveryPath = _databasePath + ".unreadable-" +
                           DateTimeOffset.UtcNow.ToString("yyyyMMddTHHmmssfffZ") + "-" +
                           Guid.NewGuid().ToString("N");
        try
        {
            File.Copy(_databasePath, recoveryPath, overwrite: false);
            foreach (var suffix in new[] { "-wal", "-shm" })
            {
                var sidecar = _databasePath + suffix;
                if (File.Exists(sidecar))
                    File.Copy(sidecar, recoveryPath + suffix, overwrite: false);
            }
            return recoveryPath;
        }
        catch
        {
            return null;
        }
    }

    private void DeleteDatabaseFiles()
    {
        foreach (var path in new[] { _databasePath, _databasePath + "-wal", _databasePath + "-shm" })
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }
}
