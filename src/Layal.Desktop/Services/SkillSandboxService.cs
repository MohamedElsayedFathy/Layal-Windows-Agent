using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace Layal.Services;

public sealed record SandboxCliResult(int ExitCode, string StandardOutput, string StandardError);

public interface ISkillSandboxCommandRunner
{
    Task<SandboxCliResult> ExecuteAsync(
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken);
}

/// <summary>Runs only the Windows Sandbox CLI. No PowerShell-on-host fallback exists.</summary>
public sealed class WindowsSandboxCommandRunner : ISkillSandboxCommandRunner
{
    private const int MaximumCliOutputCharacters = 16 * 1024;

    private const string TrustedSandboxPackageName = "WindowsSandbox";
    private const string TrustedSandboxPublisher =
        "CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US";

    /// <summary>
    /// Resolves the package-specific Windows Sandbox execution alias. The user-selectable
    /// WindowsApps\\wsb.exe alias is deliberately not trusted because Windows Settings can
    /// assign that generic alias to a different package.
    /// </summary>
    public static string ResolveExecutablePath(
        string? localAppDataDirectory = null,
        Func<string, bool>? fileExists = null,
        Func<string>? packageFamilyNameResolver = null,
        Func<string, FileAttributes>? getAttributes = null)
    {
        var root = localAppDataDirectory is null
            ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            : localAppDataDirectory;
        if (string.IsNullOrWhiteSpace(root))
            throw new FileNotFoundException(
                "The current user's Local AppData directory is unavailable; refusing generic alias or PATH resolution.",
                "wsb.exe");

        var packageFamilyName = (packageFamilyNameResolver ?? ResolveInstalledPackageFamilyName)();
        if (!IsTrustedPackageFamilyName(packageFamilyName))
            throw new InvalidOperationException(
                "The registered Windows Sandbox package identity is missing or is not a trusted Microsoft package.");

        var localRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var windowsAppsDirectory = Path.GetFullPath(Path.Combine(localRoot, "Microsoft", "WindowsApps"));
        var packageAliasDirectory = Path.GetFullPath(Path.Combine(windowsAppsDirectory, packageFamilyName));
        var expectedPrefix = windowsAppsDirectory + Path.DirectorySeparatorChar;
        if (!packageAliasDirectory.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The Windows Sandbox package alias resolved outside the current user's WindowsApps directory.");

        var executable = Path.GetFullPath(Path.Combine(packageAliasDirectory, "wsb.exe"));
        if (!executable.StartsWith(packageAliasDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The Windows Sandbox CLI path escaped its package-specific alias directory.");

        if (!(fileExists ?? File.Exists)(executable))
            throw new FileNotFoundException(
                "The trusted package-specific Windows Sandbox CLI alias is unavailable. Install or update the supported Windows Sandbox package; no generic alias or PATH fallback will be attempted.",
                executable);

        var attributes = (getAttributes ?? File.GetAttributes)(executable);
        if ((attributes & FileAttributes.ReparsePoint) == 0)
            throw new InvalidOperationException(
                "The package-specific Windows Sandbox path is not a Windows-managed App Execution Alias reparse point; refusing to launch a normal file.");

        return executable;
    }

    /// <summary>
    /// Reads the installed Windows Sandbox package identity from the current user's AppX
    /// registration using the inbox Windows PowerShell executable. This command only queries
    /// package metadata; it never runs the imported skill or any user-provided script on host.
    /// </summary>
    private static string ResolveInstalledPackageFamilyName()
    {
        var systemDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System);
        if (string.IsNullOrWhiteSpace(systemDirectory))
            throw new FileNotFoundException("The Windows system directory is unavailable.");

        var powershell = Path.GetFullPath(Path.Combine(
            systemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"));
        if (!File.Exists(powershell))
            throw new FileNotFoundException(
                "The inbox Windows PowerShell metadata query is unavailable; refusing generic alias resolution.",
                powershell);

        const string query =
            "$ErrorActionPreference='Stop'; " +
            "$p=@(Get-AppxPackage -Name 'WindowsSandbox' | Where-Object { " +
            "$_.Name -ceq 'WindowsSandbox' -and " +
            "$_.Publisher -ceq 'CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US' -and " +
            "$_.SignatureKind -in @('Store','System') }); " +
            "if ($p.Count -ne 1) { exit 31 }; " +
            "$p[0] | Select-Object Name,PackageFamilyName,Publisher,SignatureKind | ConvertTo-Json -Compress";
        var startInfo = new ProcessStartInfo
        {
            FileName = powershell,
            WorkingDirectory = systemDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        startInfo.ArgumentList.Add("-NoLogo");
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-NonInteractive");
        startInfo.ArgumentList.Add("-Command");
        startInfo.ArgumentList.Add(query);

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
                throw new InvalidOperationException("Windows Sandbox package metadata query did not start.");
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            throw new FileNotFoundException(
                "Could not start the inbox Windows PowerShell package metadata query. No generic wsb alias will be used.",
                powershell,
                exception);
        }

        if (!process.WaitForExit(5000))
        {
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
            throw new TimeoutException("Windows Sandbox package identity lookup exceeded five seconds.");
        }

        var output = process.StandardOutput.ReadToEnd();
        _ = process.StandardError.ReadToEnd();
        if (process.ExitCode != 0 || output.Length is < 2 or > 4096)
            throw new FileNotFoundException(
                "A uniquely registered, Microsoft-signed WindowsSandbox package was not found for this user. No generic alias or PATH fallback will be used.",
                "WindowsSandbox");

        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(output);
            var package = document.RootElement;
            if (package.ValueKind != System.Text.Json.JsonValueKind.Object ||
                !string.Equals(GetJsonString(package, "Name"), TrustedSandboxPackageName, StringComparison.Ordinal) ||
                !string.Equals(GetJsonString(package, "Publisher"), TrustedSandboxPublisher, StringComparison.Ordinal) ||
                GetJsonString(package, "SignatureKind") is not ("Store" or "System"))
                throw new InvalidOperationException("The installed AppX package identity is not trusted as Windows Sandbox.");

            var familyName = GetJsonString(package, "PackageFamilyName");
            if (!IsTrustedPackageFamilyName(familyName))
                throw new InvalidOperationException("Windows Sandbox returned an invalid package family name.");
            return familyName;
        }
        catch (System.Text.Json.JsonException exception)
        {
            throw new InvalidOperationException("Windows Sandbox package metadata could not be parsed; refusing alias resolution.", exception);
        }
    }

    private static string GetJsonString(System.Text.Json.JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == System.Text.Json.JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static bool IsTrustedPackageFamilyName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) ||
            !value.StartsWith(TrustedSandboxPackageName + "_", StringComparison.Ordinal) ||
            value.Length <= TrustedSandboxPackageName.Length + 1)
            return false;

        var publisherId = value[(TrustedSandboxPackageName.Length + 1)..];
        return publisherId.Length == 13 && publisherId.All(character =>
            character is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9');
    }

    public async Task<SandboxCliResult> ExecuteAsync(
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (arguments.Count == 0 || arguments.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("A Windows Sandbox CLI command is required.", nameof(arguments));
        if (timeout <= TimeSpan.Zero || timeout > TimeSpan.FromMinutes(2))
            throw new ArgumentOutOfRangeException(nameof(timeout));

        var startInfo = new ProcessStartInfo
        {
            // Resolve the per-user Windows app-execution alias explicitly. An unqualified
            // "wsb" would search PATH before the Sandbox boundary is established.
            FileName = ResolveExecutablePath(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)),
            WorkingDirectory = Environment.SystemDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
                throw new InvalidOperationException("Windows Sandbox CLI did not start.");
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            throw new FileNotFoundException(
                "Windows Sandbox CLI (wsb) is unavailable. Skills will not run outside an isolated Sandbox.",
                "wsb",
                exception);
        }

        var standardOutputTask = ReadCappedAsync(process.StandardOutput, MaximumCliOutputCharacters);
        var standardErrorTask = ReadCappedAsync(process.StandardError, MaximumCliOutputCharacters);
        using var timeoutSource = new CancellationTokenSource(timeout);
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, timeoutSource.Token);
        try
        {
            await process.WaitForExitAsync(linkedSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }

            try { await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false); }
            catch (InvalidOperationException) { }

            if (cancellationToken.IsCancellationRequested)
                throw new OperationCanceledException(cancellationToken);
            throw new TimeoutException("The Windows Sandbox CLI command exceeded its time limit.");
        }

        await Task.WhenAll(standardOutputTask, standardErrorTask).ConfigureAwait(false);
        return new SandboxCliResult(process.ExitCode, standardOutputTask.Result, standardErrorTask.Result);
    }

    private static async Task<string> ReadCappedAsync(StreamReader reader, int maximumCharacters)
    {
        var output = new StringBuilder(Math.Min(maximumCharacters, 4096));
        var buffer = new char[2048];
        var full = false;
        while (true)
        {
            var read = await reader.ReadAsync(buffer.AsMemory()).ConfigureAwait(false);
            if (read == 0)
                break;
            if (full)
                continue;

            var remaining = maximumCharacters - output.Length;
            if (remaining > 0)
                output.Append(buffer, 0, Math.Min(read, remaining));
            full = read > remaining;
        }

        return output.ToString();
    }
}

public sealed record SkillSandboxApprovalRequest(
    string SkillName,
    string ScriptEntryPoint,
    string SandboxSummary);

public sealed record SkillSandboxRunResult(
    bool SandboxAvailable,
    bool Approved,
    bool Executed,
    int? ExitCode,
    string Message,
    bool SandboxStopped,
    string? SandboxId = null);

/// <summary>
/// Executes one imported PowerShell skill only inside Windows Sandbox. Network, vGPU, clipboard,
/// printer, microphone, and camera access are disabled. The only mapped host folder is read-only.
/// The current Windows Sandbox CLI exposes the guest exit code but not stdout/stderr.
/// </summary>
public sealed class SkillSandboxService
{
    private readonly SkillPackageService _packages;
    private readonly ISkillSandboxCommandRunner _runner;

    public SkillSandboxService(SkillPackageService packages)
        : this(packages, new WindowsSandboxCommandRunner())
    {
    }

    public SkillSandboxService(SkillPackageService packages, ISkillSandboxCommandRunner runner)
    {
        _packages = packages ?? throw new ArgumentNullException(nameof(packages));
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
    }

    public async Task<SkillSandboxRunResult> RunAsync(
        Layal.Models.SkillRecord skill,
        Func<SkillSandboxApprovalRequest, CancellationToken, Task<bool>> requestApproval,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(skill);
        ArgumentNullException.ThrowIfNull(requestApproval);

        if (!OperatingSystem.IsWindows())
            return Unavailable("Skill execution requires Windows Sandbox on Windows. No host execution fallback is available.");

        StagedSkillPackage staged;
        try
        {
            staged = _packages.StageForSandbox(skill);
        }
        catch (Exception exception) when (
            exception is IOException or InvalidOperationException or UnauthorizedAccessException or
            System.Security.Cryptography.CryptographicException)
        {
            return new SkillSandboxRunResult(
                false, false, false, null,
                "The skill package could not be verified and staged. No script was executed: " + exception.Message,
                true);
        }

        using (staged)
        {
            SandboxCliResult help;
            try
            {
                help = await _runner.ExecuteAsync(
                    new[] { "--help" }, TimeSpan.FromSeconds(8), cancellationToken).ConfigureAwait(false);
            }
            catch (FileNotFoundException)
            {
                return Unavailable("The trusted WindowsSandbox package alias is not installed or available for this user. The skill was not executed; no PATH or generic alias fallback was attempted.");
            }
            catch (TimeoutException)
            {
                return Unavailable("Windows Sandbox CLI did not respond to its availability check. The skill was not executed.");
            }

            if (help.ExitCode != 0)
                return Unavailable("Windows Sandbox CLI is present but did not pass its availability check. The skill was not executed.");

            var approval = new SkillSandboxApprovalRequest(
                skill.Name,
                staged.ScriptEntryPoint,
                "A new disposable Windows Sandbox will run one PowerShell entry point as SYSTEM inside the guest. " +
                "Networking, vGPU, clipboard, printer, microphone, and camera access are disabled. " +
                "Only the imported skill folder is mounted read-only. No host PowerShell fallback is permitted. " +
                "The Sandbox CLI returns an exit code only; script stdout/stderr are not available to Layal.");

            if (!await requestApproval(approval, cancellationToken).ConfigureAwait(false))
                return new SkillSandboxRunResult(
                    true, false, false, null,
                    "Approval was declined. No Sandbox was started and the skill was not executed.",
                    true);

            // Assign the session ID ourselves. Every later exec/stop operation is bound to this
            // exact GUID, so a concurrent or pre-existing Sandbox session is never stopped.
            var sandboxId = Guid.NewGuid().ToString("D");
            var configuration = CreateSandboxConfiguration(staged.DirectoryPath);
            SandboxCliResult start;
            try
            {
                start = await _runner.ExecuteAsync(
                    new[] { "start", "--raw", "--id", sandboxId, "--config", configuration },
                    TimeSpan.FromSeconds(35),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                var stopped = await StopSandboxAsync(sandboxId).ConfigureAwait(false);
                return new SkillSandboxRunResult(
                    true, true, false, null,
                    "Windows Sandbox startup exceeded its time limit. The skill was not executed." +
                    (stopped
                        ? " The session created for this invocation was stopped."
                        : " Layal could not confirm that the requested session stopped; inspect Windows Sandbox before retrying."),
                    stopped,
                    sandboxId);
            }
            catch (OperationCanceledException)
            {
                _ = await StopSandboxAsync(sandboxId).ConfigureAwait(false);
                throw;
            }
            catch (FileNotFoundException)
            {
                return Unavailable("Windows Sandbox CLI became unavailable before creating the isolated session. The skill was not executed.");
            }

            if (start.ExitCode != 0)
            {
                var stopped = await StopSandboxAsync(sandboxId).ConfigureAwait(false);
                return new SkillSandboxRunResult(
                    true, true, false, null,
                    "Windows Sandbox could not be started with the required isolated configuration. The skill was not executed." +
                    (stopped ? string.Empty : " Layal could not confirm cleanup of the requested session ID."),
                    stopped,
                    sandboxId);
            }

            var sessionConfirmed =
                start.StandardOutput.Contains(sandboxId, StringComparison.OrdinalIgnoreCase) ||
                start.StandardError.Contains(sandboxId, StringComparison.OrdinalIgnoreCase);

            if (!sessionConfirmed)
            {
                try
                {
                    var current = await _runner.ExecuteAsync(
                        new[] { "list", "--raw" },
                        TimeSpan.FromSeconds(8),
                        cancellationToken).ConfigureAwait(false);
                    sessionConfirmed = current.ExitCode == 0 &&
                        (current.StandardOutput.Contains(sandboxId, StringComparison.OrdinalIgnoreCase) ||
                         current.StandardError.Contains(sandboxId, StringComparison.OrdinalIgnoreCase));
                }
                catch (Exception exception) when (exception is TimeoutException or FileNotFoundException)
                {
                    // Do not execute a command if the exact session ID cannot be verified.
                }
            }

            if (!sessionConfirmed)
            {
                var stopped = await StopSandboxAsync(sandboxId).ConfigureAwait(false);
                return new SkillSandboxRunResult(
                    true, true, false, null,
                    "Windows Sandbox returned success but the exact session ID could not be verified. The skill was not executed." +
                    (stopped ? string.Empty : " Inspect Windows Sandbox before retrying; cleanup could not be confirmed."),
                    stopped,
                    sandboxId);
            }

            var encodedCommand = BuildPowerShellCommand(staged.ScriptEntryPoint);
            SkillSandboxRunResult executionResult;
            bool sandboxStopped;
            try
            {
                try
                {
                    var execution = await _runner.ExecuteAsync(
                        new[]
                        {
                            "exec", "--id", sandboxId,
                            "--command", encodedCommand,
                            "--run-as", "System",
                            "--working-directory", @"C:\Layal\input"
                        },
                        TimeSpan.FromSeconds(45),
                        cancellationToken).ConfigureAwait(false);

                    executionResult = new SkillSandboxRunResult(
                        true, true, true, execution.ExitCode,
                        execution.ExitCode == 0
                            ? "The skill completed inside Windows Sandbox (exit code 0). The Sandbox CLI does not expose script stdout/stderr."
                            : $"The skill ran inside Windows Sandbox and returned exit code {execution.ExitCode}. The Sandbox CLI does not expose script stdout/stderr.",
                        false,
                        sandboxId);
                }
                catch (TimeoutException)
                {
                    executionResult = new SkillSandboxRunResult(
                        true, true, true, null,
                        "The Sandbox execution exceeded 45 seconds. The isolated session will be stopped; no host execution fallback was attempted.",
                        false,
                        sandboxId);
                }
                catch (FileNotFoundException)
                {
                    executionResult = new SkillSandboxRunResult(
                        true, true, false, null,
                        "Windows Sandbox CLI became unavailable before execution. No host execution fallback was attempted.",
                        false,
                        sandboxId);
                }
            }
            finally
            {
                // The stop command is bound to the GUID generated for this invocation only.
                sandboxStopped = await StopSandboxAsync(sandboxId).ConfigureAwait(false);
            }

            return executionResult with
            {
                SandboxStopped = sandboxStopped,
                Message = sandboxStopped
                    ? executionResult.Message
                    : executionResult.Message + " Warning: the Sandbox session could not be stopped automatically; close it from Windows Sandbox."
            };
        }
    }

    public static string CreateSandboxConfiguration(string hostInputDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hostInputDirectory);
        var fullPath = Path.GetFullPath(hostInputDirectory);
        var attributes = File.GetAttributes(fullPath);
        if ((attributes & FileAttributes.Directory) == 0 ||
            (attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("The Sandbox input mapping must be an existing non-reparse directory.");

        var configuration = new XElement("Configuration",
            new XElement("VGpu", "Disable"),
            new XElement("Networking", "Disabled"),
            new XElement("ClipboardRedirection", "Disable"),
            new XElement("PrinterRedirection", "Disable"),
            new XElement("AudioInput", "Disable"),
            new XElement("VideoInput", "Disable"),
            new XElement("ProtectedClient", "Enable"),
            new XElement("MemoryInMB", "2048"),
            new XElement("MappedFolders",
                new XElement("MappedFolder",
                    new XElement("HostFolder", fullPath),
                    new XElement("SandboxFolder", @"C:\Layal\input"),
                    new XElement("ReadOnly", "true"))));
        return configuration.ToString(SaveOptions.DisableFormatting);
    }

    public static string BuildPowerShellCommand(string scriptEntryPoint)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scriptEntryPoint);
        var normalizedEntryPoint = scriptEntryPoint.Replace('\\', '/');
        var pathSegments = normalizedEntryPoint.Split('/');
        if (Path.IsPathRooted(scriptEntryPoint) ||
            normalizedEntryPoint.StartsWith("/", StringComparison.Ordinal) ||
            scriptEntryPoint.Contains(':') ||
            pathSegments.Any(part => part.Length == 0 || part is "." or ".." || part.Contains('\0')))
            throw new ArgumentException("The skill script entry point must be a validated relative ZIP path.", nameof(scriptEntryPoint));

        var guestPath = @"C:\Layal\input\" + normalizedEntryPoint.Replace('/', '\\');
        var escapedPath = guestPath.Replace("'", "''", StringComparison.Ordinal);
        var script = "$ErrorActionPreference = 'Stop'\n" +
                     "& '" + escapedPath + "'\n" +
                     "$layalScriptSucceeded = $?\n" +
                     "$layalNativeExitCode = $LASTEXITCODE\n" +
                     "if ($null -ne $layalNativeExitCode) { exit [int]$layalNativeExitCode }\n" +
                     "if ($layalScriptSucceeded) { exit 0 } else { exit 1 }";
        var bytes = Encoding.Unicode.GetBytes(script);
        try
        {
            var base64 = Convert.ToBase64String(bytes);
            return "powershell.exe -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + base64;
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private async Task<bool> StopSandboxAsync(string sandboxId)
    {
        try
        {
            var result = await _runner.ExecuteAsync(
                new[] { "stop", "--id", sandboxId },
                TimeSpan.FromSeconds(15),
                CancellationToken.None).ConfigureAwait(false);
            return result.ExitCode == 0;
        }
        catch (Exception exception) when (
            exception is TimeoutException or FileNotFoundException or InvalidOperationException or
            System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static SkillSandboxRunResult Unavailable(string message) =>
        new(false, false, false, null, message, true);

}
