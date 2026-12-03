using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Security.Cryptography;

namespace Layal.Services;

public enum DiagnosticSeverity
{
    Trace,
    Information,
    Warning,
    Error,
    Critical
}

public sealed record DiagnosticEntry(
    DateTimeOffset TimestampUtc,
    string Category,
    string EventName,
    DiagnosticSeverity Severity,
    string? CorrelationId,
    double? DurationMilliseconds,
    IReadOnlyDictionary<string, string> Metadata);

public sealed record DiagnosticReport(
    DateTimeOffset GeneratedAtUtc,
    string ProductVersion,
    string OperatingSystem,
    string Runtime,
    IReadOnlyList<DiagnosticEntry> Events);

/// <summary>
/// Bounded, structured local diagnostics. It deliberately has no API for logging chat text,
/// request bodies, microphone data, image bytes, or secret values.
/// </summary>
public sealed class DiagnosticsService
{
    private const int MaximumRecentEntries = 500;
    private const int MaximumMetadataEntries = 24;
    private const int MaximumFieldCharacters = 512;
    private const long MaximumLogBytes = 5L * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };
    private static readonly Regex SensitiveKeyPattern = new(
        @"(?i)(password|passwd|secret|token|api.?key|authorization|cookie|credential|refresh.?token|client.?secret|private.?key)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex AssignmentSecretPattern = new(
        @"(?i)[""']?\b(api[_-]?key|access[_-]?token|refresh[_-]?token|client[_-]?secret|password|passwd|secret|authorization|cookie)\b[""']?\s*[:=]\s*(?:""[^""]*""|'[^']*'|[^\s,;]+)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex BearerPattern = new(
        @"(?i)\b(bearer|basic)\s+[A-Za-z0-9._~+/=-]+",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex QuerySecretPattern = new(
        @"(?i)([?&](?:token|key|password|secret|code|auth|signature)=)[^&\s]+",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex UserProfilePathPattern = new(
        @"(?i)([A-Z]:\\Users\\)[^\\\s""']+",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex EmailPattern = new(
        @"\b[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private readonly object _sync = new();
    private static readonly byte[] LogEntropy = Encoding.UTF8.GetBytes("Layal.Diagnostics.Log.v1");
    private const string ProtectedLogDescription = "Layal local diagnostic event";
    private const string ProtectedLogFormatPrefix = "DPAPI1:";
    private readonly Queue<DiagnosticEntry> _recent = new();
    private readonly string _logPath;
    private readonly bool _logPersistenceReady;

    public DiagnosticsService(string logDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(logDirectory);
        Directory.CreateDirectory(logDirectory);
        _logPath = Path.Combine(Path.GetFullPath(logDirectory), "diagnostics.jsonl");
        try
        {
            // Protect previous plaintext JSONL logs and rotated copies before new writes.
            // If migration fails, disk persistence stays disabled rather than adding cleartext.
            ProtectExistingLogFile(_logPath);
            ProtectExistingLogFile(_logPath + ".old");
            _logPersistenceReady = true;
        }
        catch
        {
            _logPersistenceReady = false;
        }
    }

    public void Record(
        string category,
        string eventName,
        DiagnosticSeverity severity = DiagnosticSeverity.Information,
        IReadOnlyDictionary<string, string>? metadata = null,
        TimeSpan? duration = null,
        string? correlationId = null)
    {
        var safeCategory = SanitizeField(category, "general");
        var safeEvent = SanitizeField(eventName, "event");
        var safeMetadata = SanitizeMetadata(metadata);
        var safeCorrelationId = string.IsNullOrWhiteSpace(correlationId)
            ? null
            : SanitizeField(correlationId, string.Empty);
        double? durationMs = duration.HasValue && duration.Value >= TimeSpan.Zero
            ? Math.Min(duration.Value.TotalMilliseconds, 86_400_000)
            : null;

        var entry = new DiagnosticEntry(
            DateTimeOffset.UtcNow,
            safeCategory,
            safeEvent,
            severity,
            safeCorrelationId,
            durationMs,
            safeMetadata);

        lock (_sync)
        {
            _recent.Enqueue(entry);
            while (_recent.Count > MaximumRecentEntries)
                _recent.Dequeue();

            try { AppendBounded(entry); }
            catch { /* Diagnostics must never prevent the primary operation. */ }
        }
    }

    public void RecordException(
        string source,
        Exception exception,
        string category = "application",
        DiagnosticSeverity severity = DiagnosticSeverity.Error)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["exception_type"] = exception.GetType().FullName ?? exception.GetType().Name,
            ["hresult"] = "0x" + exception.HResult.ToString("X8", System.Globalization.CultureInfo.InvariantCulture)
        };

        var stack = exception.StackTrace;
        if (!string.IsNullOrWhiteSpace(stack))
            metadata["stack"] = stack.Length <= 1_500 ? stack : stack[..1_500];

        // Exception.Message and Exception.Data are intentionally excluded: they may contain
        // user text, file contents, URLs, credentials, or server-returned secrets.
        Record(category, source, severity, metadata);
    }

    public IReadOnlyList<DiagnosticEntry> GetRecent(int count = 100)
    {
        if (count is < 1 or > MaximumRecentEntries)
            throw new ArgumentOutOfRangeException(nameof(count));

        lock (_sync)
            return _recent.Reverse().Take(count).Reverse().ToArray();
    }

    public string CreateReportJson(int maximumEntries = MaximumRecentEntries)
    {
        var events = GetRecent(Math.Clamp(maximumEntries, 1, MaximumRecentEntries));
        var assembly = Assembly.GetEntryAssembly() ?? typeof(DiagnosticsService).Assembly;
        var report = new DiagnosticReport(
            DateTimeOffset.UtcNow,
            assembly.GetName().Version?.ToString() ?? "unknown",
            SanitizeField(Environment.OSVersion.VersionString, "Windows"),
            SanitizeField(System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription, ".NET"),
            events);
        return JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
    }

    public void ExportReport(string destinationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        var fullPath = Path.GetFullPath(destinationPath);
        var directory = Path.GetDirectoryName(fullPath);
        if (string.IsNullOrWhiteSpace(directory))
            throw new ArgumentException("A report destination directory is required.", nameof(destinationPath));
        Directory.CreateDirectory(directory);

        var content = CreateReportJson();
        var temporaryPath = fullPath + ".tmp";
        try
        {
            File.WriteAllText(temporaryPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            if (File.Exists(fullPath))
                File.Replace(temporaryPath, fullPath, null);
            else
                File.Move(temporaryPath, fullPath);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }

        Record("diagnostics", "report_exported", metadata: new Dictionary<string, string>
        {
            ["format"] = "json",
            ["entry_count"] = GetRecent().Count.ToString(System.Globalization.CultureInfo.InvariantCulture)
        });
    }

    public static string Redact(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;
        var redacted = BearerPattern.Replace(value, "$1 [REDACTED]");
        redacted = AssignmentSecretPattern.Replace(redacted, "$1=[REDACTED]");
        redacted = QuerySecretPattern.Replace(redacted, "$1[REDACTED]");
        redacted = UserProfilePathPattern.Replace(redacted, "$1<USER>");
        redacted = EmailPattern.Replace(redacted, "<EMAIL>");
        return redacted.Length <= MaximumFieldCharacters
            ? redacted
            : redacted[..MaximumFieldCharacters] + "…[truncated]";
    }

    private static IReadOnlyDictionary<string, string> SanitizeMetadata(
        IReadOnlyDictionary<string, string>? metadata)
    {
        var sanitized = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (metadata is null)
            return sanitized;

        foreach (var pair in metadata.Take(MaximumMetadataEntries))
        {
            var key = SanitizeField(pair.Key, string.Empty);
            if (key.Length == 0 || SensitiveKeyPattern.IsMatch(key))
                continue;
            sanitized[key] = Redact(pair.Value);
        }
        return sanitized;
    }

    private static string SanitizeField(string? value, string fallback)
    {
        var sanitized = Redact(value);
        sanitized = Regex.Replace(sanitized, @"[\r\n\t]+", " ", RegexOptions.CultureInvariant).Trim();
        return sanitized.Length == 0 ? fallback : sanitized;
    }

    private void AppendBounded(DiagnosticEntry entry)
    {
        if (!_logPersistenceReady)
            return;

        var plaintext = JsonSerializer.SerializeToUtf8Bytes(entry, JsonOptions);
        byte[]? ciphertext = null;
        try
        {
            ciphertext = DpapiByteProtector.Protect(plaintext, ProtectedLogDescription, LogEntropy);
            var line = ProtectedLogFormatPrefix + Convert.ToBase64String(ciphertext) + Environment.NewLine;
            var bytes = Encoding.UTF8.GetByteCount(line);
            if (File.Exists(_logPath) && new FileInfo(_logPath).Length + bytes > MaximumLogBytes)
            {
                var oldPath = _logPath + ".old";
                if (File.Exists(oldPath))
                    File.Delete(oldPath);
                File.Move(_logPath, oldPath);
            }

            File.AppendAllText(_logPath, line, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
            if (ciphertext is not null)
                CryptographicOperations.ZeroMemory(ciphertext);
        }
    }

    private static void ProtectExistingLogFile(string path)
    {
        if (!File.Exists(path))
            return;

        if (new FileInfo(path).Length > MaximumLogBytes)
            throw new IOException("The existing diagnostics log exceeds the migration size limit.");

        var lines = File.ReadAllLines(path);
        var protectedLines = new List<string>(lines.Length);
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;
            protectedLines.Add(HasProtectedLogPrefix(line) ? line : ProtectLegacyLine(line));
        }

        // DPAPI and base64 add storage overhead. Keep the newest complete records within the
        // same per-file bound used by normal appends; never write a single oversized record.
        long protectedBytes = protectedLines.Sum(line => (long)Encoding.UTF8.GetByteCount(line) + Environment.NewLine.Length);
        var firstRetained = 0;
        while (protectedBytes > MaximumLogBytes && firstRetained < protectedLines.Count)
        {
            protectedBytes -= Encoding.UTF8.GetByteCount(protectedLines[firstRetained]) + Environment.NewLine.Length;
            firstRetained++;
        }
        if (protectedBytes > MaximumLogBytes)
            throw new InvalidDataException("The protected diagnostics log cannot fit within the configured size limit.");
        if (firstRetained > 0)
            protectedLines = protectedLines.Skip(firstRetained).ToList();

        var temporaryPath = path + ".dpapi-migration.tmp";
        try
        {
            File.WriteAllLines(temporaryPath, protectedLines, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Replace(temporaryPath, path, null);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private static bool HasProtectedLogPrefix(string line) =>
        line.StartsWith(ProtectedLogFormatPrefix, StringComparison.Ordinal);

    private static string ProtectLegacyLine(string line)
    {
        var plaintext = Encoding.UTF8.GetBytes(line);
        byte[]? ciphertext = null;
        try
        {
            ciphertext = DpapiByteProtector.Protect(plaintext, ProtectedLogDescription, LogEntropy);
            return ProtectedLogFormatPrefix + Convert.ToBase64String(ciphertext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
            if (ciphertext is not null)
                CryptographicOperations.ZeroMemory(ciphertext);
        }
    }
}
