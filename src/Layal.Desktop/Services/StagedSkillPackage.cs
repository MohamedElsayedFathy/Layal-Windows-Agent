using System;
using System.IO;

namespace Layal.Services;

/// <summary>
/// A temporary, hash-verified and archive-validated skill package staged for read-only Sandbox mapping.
/// Dispose removes the host-side staging copy. The staged script is never executed by Layal on the host.
/// </summary>
public sealed class StagedSkillPackage : IDisposable
{
    private bool _disposed;

    public string DirectoryPath { get; }
    public string ScriptEntryPoint { get; }

    internal StagedSkillPackage(string directoryPath, string scriptEntryPoint)
    {
        DirectoryPath = Path.GetFullPath(directoryPath);
        ScriptEntryPoint = scriptEntryPoint ?? throw new ArgumentNullException(nameof(scriptEntryPoint));
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        if (!Directory.Exists(DirectoryPath))
            return;

        var attributes = File.GetAttributes(DirectoryPath);
        if ((attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("The staged skill directory became a reparse point; refusing recursive cleanup.");

        Directory.Delete(DirectoryPath, recursive: true);
    }
}
