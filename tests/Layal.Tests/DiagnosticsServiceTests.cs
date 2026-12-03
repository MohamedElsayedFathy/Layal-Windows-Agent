using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Security.Cryptography;
using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class DiagnosticsServiceTests
{
    [TestMethod]
    public void RedactRemovesCredentialsBearerTokensQuerySecretsEmailsAndUserProfileNames()
    {
        var input = "api_key=super-secret password='pass phrase' Authorization: Bearer abc.def.123 " +
                    "https://example.test/path?token=query-secret&view=1 " +
                    "mohamed@example.test C:\\Users\\mohamed\\AppData\\Local\\temp\\log.txt";

        var redacted = DiagnosticsService.Redact(input);

        Assert.IsFalse(redacted.Contains("super-secret", StringComparison.Ordinal));
        Assert.IsFalse(redacted.Contains("pass phrase", StringComparison.Ordinal));
        Assert.IsFalse(redacted.Contains("abc.def.123", StringComparison.Ordinal));
        Assert.IsFalse(redacted.Contains("query-secret", StringComparison.Ordinal));
        Assert.IsFalse(redacted.Contains("mohamed@example.test", StringComparison.Ordinal));
        Assert.IsFalse(redacted.Contains("C:\\Users\\mohamed", StringComparison.OrdinalIgnoreCase));
        StringAssert.Contains(redacted, "[REDACTED]");
        StringAssert.Contains(redacted, "<EMAIL>");
        StringAssert.Contains(redacted, "<USER>");
    }

    [TestMethod]
    public void RedactRemovesQuotedJsonCredentialProperties()
    {
        var redacted = DiagnosticsService.Redact(
            "{\"api_key\":\"json-secret\",\"refresh_token\":\"refresh-secret\",\"status\":\"ok\"}");

        Assert.IsFalse(redacted.Contains("json-secret", StringComparison.Ordinal));
        Assert.IsFalse(redacted.Contains("refresh-secret", StringComparison.Ordinal));
        StringAssert.Contains(redacted, "status");
        StringAssert.Contains(redacted, "ok");
    }

    [TestMethod]
    public void RecordDropsSensitiveMetadataKeysAndRedactsValuesBeforePersisting()
    {
        using var temp = new TestTempDirectory();
        var service = new DiagnosticsService(temp.Path);
        service.Record(
            "provider",
            "connection_test_failed",
            DiagnosticSeverity.Warning,
            new Dictionary<string, string>
            {
                ["provider_name"] = "Local Ollama",
                ["api_key"] = "should-never-be-written",
                ["details"] = "Authorization: Bearer bearer-secret https://example.test/?token=query-secret",
                ["contact"] = "user@example.test"
            });

        var report = service.CreateReportJson();
        var persisted = File.ReadAllText(Path.Combine(temp.Path, "diagnostics.jsonl"));
        Assert.IsTrue(report.Contains("Local Ollama", StringComparison.Ordinal));
        Assert.IsFalse(report.Contains("should-never-be-written", StringComparison.Ordinal));
        Assert.IsFalse(report.Contains("bearer-secret", StringComparison.Ordinal));
        Assert.IsFalse(report.Contains("query-secret", StringComparison.Ordinal));
        Assert.IsFalse(report.Contains("user@example.test", StringComparison.Ordinal));
        Assert.IsFalse(persisted.Contains("should-never-be-written", StringComparison.Ordinal));
        Assert.IsFalse(persisted.Contains("bearer-secret", StringComparison.Ordinal));
        Assert.IsFalse(persisted.Contains("query-secret", StringComparison.Ordinal));
    }

    [TestMethod]
    public void RecordExceptionNeverPersistsExceptionMessageOrData()
    {
        using var temp = new TestTempDirectory();
        var service = new DiagnosticsService(temp.Path);
        var exception = new InvalidOperationException("password=exception-secret; payload=private user text");
        exception.Data["api_key"] = "exception-data-secret";

        service.RecordException("browser_request_failed", exception, "browser");
        var report = service.CreateReportJson();

        Assert.IsTrue(report.Contains("InvalidOperationException", StringComparison.Ordinal));
        Assert.IsFalse(report.Contains("exception-secret", StringComparison.Ordinal));
        Assert.IsFalse(report.Contains("private user text", StringComparison.Ordinal));
        Assert.IsFalse(report.Contains("exception-data-secret", StringComparison.Ordinal));
    }

    [TestMethod]
    public void RecentEventBufferRetainsOnlyTheLatestFiveHundredEntries()
    {
        using var temp = new TestTempDirectory();
        var service = new DiagnosticsService(temp.Path);

        for (var i = 0; i < 550; i++)
        {
            service.Record(
                "test",
                "sample",
                metadata: new Dictionary<string, string> { ["sequence"] = i.ToString() });
        }

        var recent = service.GetRecent(500);
        Assert.AreEqual(500, recent.Count);
        Assert.AreEqual("50", recent.First().Metadata["sequence"]);
        Assert.AreEqual("549", recent.Last().Metadata["sequence"]);
    }

    [TestMethod]
    public void ReportExportCreatesJsonAndRecordsOnlyTheExportMetadata()
    {
        using var temp = new TestTempDirectory();
        var service = new DiagnosticsService(Path.Combine(temp.Path, "logs"));
        service.Record(
            "tools",
            "tool_execution_finished",
            metadata: new Dictionary<string, string>
            {
                ["tool_name"] = "list_workspace_files",
                ["argument_bytes"] = "24"
            },
            duration: TimeSpan.FromMilliseconds(52.5));

        var destination = Path.Combine(temp.Path, "exports", "layal-diagnostics.json");
        service.ExportReport(destination);

        Assert.IsTrue(File.Exists(destination));
        var report = File.ReadAllText(destination);
        StringAssert.Contains(report, "tool_execution_finished");
        StringAssert.Contains(report, "list_workspace_files");
        StringAssert.Contains(report, "GeneratedAtUtc");
        Assert.IsTrue(service.GetRecent().Any(entry => entry.EventName == "report_exported"));
    }

    [TestMethod]
    public void PersistedDiagnosticEventsAreEncryptedForTheCurrentWindowsUser()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("Windows DPAPI is available only on Windows.");

        using var temp = new TestTempDirectory();
        var service = new DiagnosticsService(temp.Path);
        service.Record("security", "dpapi_encryption_probe",
            metadata: new Dictionary<string, string> { ["status_code"] = "200" });

        var logPath = Path.Combine(temp.Path, "diagnostics.jsonl");
        var line = File.ReadLines(logPath).Single();
        Assert.IsTrue(line.StartsWith("DPAPI1:", StringComparison.Ordinal));
        Assert.IsFalse(line.Contains("dpapi_encryption_probe", StringComparison.Ordinal));

        var decrypted = UnprotectDiagnosticLine(line);
        try
        {
            var json = Encoding.UTF8.GetString(decrypted);
            StringAssert.Contains(json, "dpapi_encryption_probe");
            StringAssert.Contains(json, "status_code");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(decrypted);
        }
    }

    [TestMethod]
    public void LegacyPlaintextMainAndRotatedLogsAreMigratedBeforeNewWrites()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("Windows DPAPI is available only on Windows.");

        using var temp = new TestTempDirectory();
        var logPath = Path.Combine(temp.Path, "diagnostics.jsonl");
        var oldPath = logPath + ".old";
        File.WriteAllText(logPath, "{\"EventName\":\"legacy-current-marker\"}" + Environment.NewLine);
        File.WriteAllText(oldPath, "{\"EventName\":\"legacy-rotated-marker\"}" + Environment.NewLine);

        var service = new DiagnosticsService(temp.Path);
        service.Record("migration", "new_event");

        foreach (var path in new[] { logPath, oldPath })
        {
            var lines = File.ReadAllLines(path);
            Assert.IsTrue(lines.Length > 0);
            foreach (var persisted in lines)
            {
                Assert.IsTrue(persisted.StartsWith("DPAPI1:", StringComparison.Ordinal));
                var decrypted = UnprotectDiagnosticLine(persisted);
                try
                {
                    var json = Encoding.UTF8.GetString(decrypted);
                    Assert.IsTrue(json.Contains("legacy-current-marker", StringComparison.Ordinal) ||
                                  json.Contains("legacy-rotated-marker", StringComparison.Ordinal) ||
                                  json.Contains("new_event", StringComparison.Ordinal));
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(decrypted);
                }
            }
        }

        Assert.IsFalse(File.ReadAllText(logPath).Contains("legacy-current-marker", StringComparison.Ordinal));
        Assert.IsFalse(File.ReadAllText(oldPath).Contains("legacy-rotated-marker", StringComparison.Ordinal));
    }

    private static byte[] UnprotectDiagnosticLine(string line)
    {
        var assembly = typeof(DiagnosticsService).Assembly;
        var protectorType = assembly.GetType("Layal.Services.DpapiByteProtector", throwOnError: true)!;
        var method = protectorType.GetMethod("Unprotect", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;
        var entropy = (byte[])typeof(DiagnosticsService)
            .GetField("LogEntropy", BindingFlags.NonPublic | BindingFlags.Static)!
            .GetValue(null)!;
        return (byte[])method.Invoke(null, new object[]
        {
            Convert.FromBase64String(line["DPAPI1:".Length..]),
            entropy
        })!;
    }

    [TestMethod]
    public void MetadataWithSensitiveFieldNamesIsOmittedEvenWhenValueLooksHarmless()
    {
        using var temp = new TestTempDirectory();
        var service = new DiagnosticsService(temp.Path);
        service.Record(
            "security",
            "diagnostic_probe",
            metadata: new Dictionary<string, string>
            {
                ["authorization_header"] = "none",
                ["refresh_token_present"] = "false",
                ["status_code"] = "503"
            });

        var report = service.CreateReportJson();
        Assert.IsFalse(report.Contains("authorization_header", StringComparison.Ordinal));
        Assert.IsFalse(report.Contains("refresh_token_present", StringComparison.Ordinal));
        Assert.IsTrue(report.Contains("status_code", StringComparison.Ordinal));
    }
}
