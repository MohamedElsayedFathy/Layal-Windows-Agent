using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class SkillSandboxServiceTests
{
    [TestMethod]
    public void SandboxCliResolutionUsesThePackageSpecificAliasNotTheUserSelectableAlias()
    {
        using var temp = new TestTempDirectory();
        const string packageFamilyName = "WindowsSandbox_8wekyb3d8bbwe";
        var expected = Path.GetFullPath(Path.Combine(
            temp.Path, "Microsoft", "WindowsApps", packageFamilyName, "wsb.exe"));
        var checkedPath = string.Empty;

        var resolved = WindowsSandboxCommandRunner.ResolveExecutablePath(
            temp.Path,
            path =>
            {
                checkedPath = path;
                return true;
            },
            () => packageFamilyName,
            _ => FileAttributes.ReparsePoint);

        Assert.AreEqual(expected, checkedPath);
        Assert.AreEqual(expected, resolved);
        Assert.AreEqual(packageFamilyName, Path.GetFileName(Path.GetDirectoryName(resolved)));
    }

    [TestMethod]
    public void SandboxCliResolutionRejectsAnUntrustedOrMalformedPackageFamilyName()
    {
        using var temp = new TestTempDirectory();
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            WindowsSandboxCommandRunner.ResolveExecutablePath(
                temp.Path, _ => true, () => "OtherApp_8wekyb3d8bbwe"));
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            WindowsSandboxCommandRunner.ResolveExecutablePath(
                temp.Path, _ => true, () => "WindowsSandbox_../../../../", _ => FileAttributes.ReparsePoint));
    }

    [TestMethod]
    public void SandboxCliResolutionRejectsANormalExecutableInsteadOfAnAppExecutionAlias()
    {
        using var temp = new TestTempDirectory();

        Assert.ThrowsExactly<InvalidOperationException>(() =>
            WindowsSandboxCommandRunner.ResolveExecutablePath(
                temp.Path,
                _ => true,
                () => "WindowsSandbox_8wekyb3d8bbwe",
                _ => FileAttributes.Normal));
    }

    [TestMethod]
    public void SandboxCliResolutionFailsClosedWhenTheAliasIsMissing()
    {
        using var temp = new TestTempDirectory();

        var exception = Assert.ThrowsExactly<FileNotFoundException>(() =>
            WindowsSandboxCommandRunner.ResolveExecutablePath(
                temp.Path,
                _ => false,
                () => "WindowsSandbox_8wekyb3d8bbwe"));

        StringAssert.Contains(exception.FileName ?? string.Empty, "WindowsSandbox");
        StringAssert.Contains(exception.Message, "no generic alias or PATH fallback");
    }

    [TestMethod]
    public void SandboxCliResolutionRejectsAnUnavailableLocalAppDataRoot()
    {
        Assert.ThrowsExactly<FileNotFoundException>(() =>
            WindowsSandboxCommandRunner.ResolveExecutablePath(" ", _ => true));
    }

    [TestMethod]
    public void SandboxConfigurationDisablesNetworkAndHostDeviceRedirectionAndMapsInputReadOnly()
    {
        using var temp = new TestTempDirectory();
        var input = Path.Combine(temp.Path, "input");
        Directory.CreateDirectory(input);

        var xml = SkillSandboxService.CreateSandboxConfiguration(input);
        var configuration = XDocument.Parse(xml).Root!;

        Assert.AreEqual("Disabled", configuration.Element("Networking")?.Value);
        Assert.AreEqual("Disable", configuration.Element("VGpu")?.Value);
        Assert.AreEqual("Disable", configuration.Element("ClipboardRedirection")?.Value);
        Assert.AreEqual("Disable", configuration.Element("PrinterRedirection")?.Value);
        Assert.AreEqual("Disable", configuration.Element("AudioInput")?.Value);
        Assert.AreEqual("Disable", configuration.Element("VideoInput")?.Value);
        Assert.AreEqual("Enable", configuration.Element("ProtectedClient")?.Value);
        Assert.AreEqual("2048", configuration.Element("MemoryInMB")?.Value);

        var mappedFolder = configuration.Element("MappedFolders")?.Element("MappedFolder");
        Assert.IsNotNull(mappedFolder);
        Assert.AreEqual(Path.GetFullPath(input), mappedFolder.Element("HostFolder")?.Value);
        Assert.AreEqual(@"C:\Layal\input", mappedFolder.Element("SandboxFolder")?.Value);
        Assert.AreEqual("true", mappedFolder.Element("ReadOnly")?.Value);
        Assert.AreEqual(1, configuration.Element("MappedFolders")!.Elements("MappedFolder").Count(),
            "Only the read-only skill package is mapped. No writable host folder is exposed.");
    }

    [TestMethod]
    public void PowerShellEntryPointIsEncodedAndRejectsTraversalOrRootedPaths()
    {
        var command = SkillSandboxService.BuildPowerShellCommand(@"nested\run.ps1");
        StringAssert.Contains(command, "-EncodedCommand ");
        var encoded = command[(command.LastIndexOf(' ') + 1)..];
        var decoded = Encoding.Unicode.GetString(Convert.FromBase64String(encoded));

        StringAssert.Contains(decoded, @"C:\Layal\input\nested\run.ps1");
        Assert.ThrowsExactly<ArgumentException>(() => SkillSandboxService.BuildPowerShellCommand("../outside.ps1"));
        Assert.ThrowsExactly<ArgumentException>(() => SkillSandboxService.BuildPowerShellCommand(@"..\outside.ps1"));
        Assert.ThrowsExactly<ArgumentException>(() => SkillSandboxService.BuildPowerShellCommand(@"C:\outside.ps1"));
    }

    [TestMethod]
    public async Task UnavailableSandboxCliNeverInvokesApprovalOrStartsHostPowerShell()
    {
        using var temp = new TestTempDirectory();
        var skill = ImportScriptSkill(temp.Path);
        var runner = new FakeSandboxRunner((arguments, _) =>
            arguments[0] == "--help"
                ? new SandboxCliResult(9009, string.Empty, "wsb unavailable")
                : throw new AssertFailedException("No other command should be attempted when the Sandbox CLI is unavailable."));
        var service = new SkillSandboxService(new SkillPackageService(Path.Combine(temp.Path, "installed")), runner);
        var approvalCalled = false;

        var result = await service.RunAsync(
            skill,
            (_, _) => { approvalCalled = true; return Task.FromResult(true); });

        Assert.IsFalse(result.SandboxAvailable);
        Assert.IsFalse(result.Executed);
        Assert.IsFalse(approvalCalled);
        Assert.AreEqual(1, runner.Commands.Count);
        Assert.AreEqual("--help", runner.Commands[0][0]);
    }

    [TestMethod]
    public async Task DeclinedApprovalDoesNotStartSandboxOrExecuteSkill()
    {
        using var temp = new TestTempDirectory();
        var skill = ImportScriptSkill(temp.Path);
        var runner = new FakeSandboxRunner((arguments, _) => arguments[0] switch
        {
            "--help" => new SandboxCliResult(0, "Windows Sandbox CLI", string.Empty),
            _ => throw new AssertFailedException("Start/exec must not be called after declined approval.")
        });
        var service = new SkillSandboxService(new SkillPackageService(Path.Combine(temp.Path, "installed")), runner);

        var result = await service.RunAsync(skill, (_, _) => Task.FromResult(false));

        Assert.IsTrue(result.SandboxAvailable);
        Assert.IsFalse(result.Approved);
        Assert.IsFalse(result.Executed);
        Assert.IsFalse(runner.Commands.Any(command => command[0] is "start" or "exec" or "stop"));
    }

    [TestMethod]
    public async Task ApprovedSkillRunsOnlyInsideSandboxAndTheCreatedSessionIsStopped()
    {
        using var temp = new TestTempDirectory();
        var skill = ImportScriptSkill(temp.Path);
        string? requestedSandboxId = null;
        string? configurationXml = null;
        var runner = new FakeSandboxRunner((arguments, _) =>
        {
            if (arguments[0] == "--help")
                return new SandboxCliResult(0, "Windows Sandbox CLI", string.Empty);
            if (arguments[0] == "start")
            {
                Assert.AreEqual("--id", arguments[2]);
                requestedSandboxId = arguments[3];
                Assert.IsTrue(Guid.TryParse(requestedSandboxId, out var parsedSandboxId));
                Assert.AreNotEqual(Guid.Empty, parsedSandboxId);
                Assert.AreEqual("--config", arguments[4]);
                configurationXml = arguments[5];
                return new SandboxCliResult(0, "{\"sandboxId\":\"" + arguments[3] + "\"}", string.Empty);
            }
            if (arguments[0] == "exec")
                return new SandboxCliResult(0, string.Empty, string.Empty);
            if (arguments[0] == "stop")
                return new SandboxCliResult(0, string.Empty, string.Empty);
            throw new AssertFailedException("Unexpected Sandbox CLI command: " + string.Join(" ", arguments));
        });
        var service = new SkillSandboxService(new SkillPackageService(Path.Combine(temp.Path, "installed")), runner);
        SkillSandboxApprovalRequest? observedApproval = null;

        var result = await service.RunAsync(
            skill,
            (approval, _) =>
            {
                observedApproval = approval;
                return Task.FromResult(true);
            });

        Assert.IsTrue(result.SandboxAvailable);
        Assert.IsTrue(result.Approved);
        Assert.IsTrue(result.Executed);
        Assert.AreEqual(0, result.ExitCode);
        Assert.IsTrue(result.SandboxStopped);
        Assert.AreEqual(requestedSandboxId, result.SandboxId);
        Assert.IsNotNull(observedApproval);
        Assert.AreEqual("sandbox-skill", observedApproval.SkillName);
        Assert.IsNotNull(configurationXml);
        var config = XDocument.Parse(configurationXml!).Root!;
        Assert.AreEqual("Disabled", config.Element("Networking")?.Value);
        Assert.AreEqual("true", config.Element("MappedFolders")?.Element("MappedFolder")?.Element("ReadOnly")?.Value);
        Assert.IsTrue(runner.Commands.Any(command => command[0] == "exec" &&
            command.Contains("--run-as") && command.Contains("System")));
        Assert.IsTrue(runner.Commands.Any(command => command[0] == "stop" &&
            command.Contains(requestedSandboxId!)));
    }

    [TestMethod]
    public async Task FailedSandboxStartStopsOnlyTheInvocationOwnedGuidAndNeverExecutes()
    {
        using var temp = new TestTempDirectory();
        var skill = ImportScriptSkill(temp.Path);
        string? requestedSandboxId = null;
        var runner = new FakeSandboxRunner((arguments, _) =>
        {
            if (arguments[0] == "--help")
                return new SandboxCliResult(0, "Windows Sandbox CLI", string.Empty);
            if (arguments[0] == "start")
            {
                requestedSandboxId = arguments[3];
                return new SandboxCliResult(1, string.Empty, "Sandbox already running");
            }
            if (arguments[0] == "stop")
                return new SandboxCliResult(0, string.Empty, string.Empty);
            throw new AssertFailedException("No other session may be listed, executed, or stopped.");
        });
        var service = new SkillSandboxService(new SkillPackageService(Path.Combine(temp.Path, "installed")), runner);

        var result = await service.RunAsync(skill, (_, _) => Task.FromResult(true));

        Assert.IsFalse(result.Executed);
        Assert.IsTrue(result.SandboxStopped);
        Assert.AreEqual(requestedSandboxId, result.SandboxId);
        Assert.IsNotNull(requestedSandboxId);
        Assert.IsTrue(Guid.TryParse(requestedSandboxId, out _));
        Assert.IsTrue(runner.Commands.Any(command => command[0] == "stop" && command[2] == requestedSandboxId));
        Assert.IsFalse(runner.Commands.Any(command => command[0] == "exec"));
    }

    [TestMethod]
    public async Task SandboxStartupTimeoutStopsOnlyTheGeneratedSessionId()
    {
        using var temp = new TestTempDirectory();
        var skill = ImportScriptSkill(temp.Path);
        string? requestedSandboxId = null;
        var runner = new FakeSandboxRunner((arguments, _) =>
        {
            if (arguments[0] == "--help")
                return new SandboxCliResult(0, "Windows Sandbox CLI", string.Empty);
            if (arguments[0] == "start")
            {
                requestedSandboxId = arguments[3];
                throw new TimeoutException("start timed out");
            }
            if (arguments[0] == "stop")
                return new SandboxCliResult(0, string.Empty, string.Empty);
            throw new AssertFailedException("No unrelated sandbox session may be stopped.");
        });
        var service = new SkillSandboxService(new SkillPackageService(Path.Combine(temp.Path, "installed")), runner);

        var result = await service.RunAsync(skill, (_, _) => Task.FromResult(true));

        Assert.IsFalse(result.Executed);
        Assert.IsTrue(result.SandboxStopped);
        Assert.AreEqual(requestedSandboxId, result.SandboxId);
        Assert.IsTrue(runner.Commands.Any(command => command[0] == "stop" && command[2] == requestedSandboxId));
    }

    [TestMethod]
    public async Task TimedOutSandboxExecutionStillStopsTheCreatedSession()
    {
        using var temp = new TestTempDirectory();
        var skill = ImportScriptSkill(temp.Path);
        var runner = new FakeSandboxRunner((arguments, _) => arguments[0] switch
        {
            "--help" => new SandboxCliResult(0, "Windows Sandbox CLI", string.Empty),
            "start" => new SandboxCliResult(0, arguments[3], string.Empty),
            "exec" => throw new TimeoutException("execution timed out"),
            "stop" => new SandboxCliResult(0, string.Empty, string.Empty),
            _ => throw new AssertFailedException("Unexpected Sandbox command.")
        });
        var service = new SkillSandboxService(new SkillPackageService(Path.Combine(temp.Path, "installed")), runner);

        var result = await service.RunAsync(skill, (_, _) => Task.FromResult(true));

        Assert.IsTrue(result.Executed);
        Assert.IsNull(result.ExitCode);
        Assert.IsTrue(result.SandboxStopped);
        Assert.IsTrue(runner.Commands.Any(command => command[0] == "stop"));
    }

    private static Layal.Models.SkillRecord ImportScriptSkill(string root)
    {
        var installedRoot = Path.Combine(root, "installed");
        var zipPath = Path.Combine(root, "skill.zip");
        using (var file = File.Create(zipPath))
        using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
        {
            AddEntry(archive, "sandbox-skill/SKILL.md",
                "---\nname: sandbox-skill\ndescription: Sandbox test.\n---\nOnly run inside an isolated sandbox.");
            AddEntry(archive, "sandbox-skill/run.ps1", "Write-Output 'sandbox test'");
        }

        var packageService = new SkillPackageService(installedRoot);
        return packageService.ImportZip(zipPath, overwrite: false);
    }

    private static void AddEntry(ZipArchive archive, string name, string content)
    {
        var entry = archive.CreateEntry(name);
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write(content);
    }

    private sealed class FakeSandboxRunner : ISkillSandboxCommandRunner
    {
        private readonly Func<IReadOnlyList<string>, CancellationToken, SandboxCliResult> _respond;
        public List<IReadOnlyList<string>> Commands { get; } = new();

        public FakeSandboxRunner(Func<IReadOnlyList<string>, CancellationToken, SandboxCliResult> respond) =>
            _respond = respond;

        public Task<SandboxCliResult> ExecuteAsync(
            IReadOnlyList<string> arguments,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            var copy = arguments.ToArray();
            Commands.Add(copy);
            return Task.FromResult(_respond(copy, cancellationToken));
        }
    }
}
