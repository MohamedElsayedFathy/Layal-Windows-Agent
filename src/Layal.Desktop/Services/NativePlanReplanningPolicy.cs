using System;
using System.Collections.Generic;

namespace Layal.Services;

/// <summary>
/// Conservative policy for one local replanning attempt. Recovery is allowed only
/// after a failed read-only step and before any completed or attempted side effect.
/// </summary>
public static class NativePlanReplanningPolicy
{
    public const int MaximumReplanAttempts = 1;

    private static readonly HashSet<string> ReadOnlyTools = new(StringComparer.Ordinal)
    {
        "get_current_time",
        "get_system_info",
        "get_workspace_info",
        "list_workspace_files",
        "read_text_file",
        "web_search",
        "browser_read_page",
        "get_open_window_titles",
        "inspect_window_controls"
    };

    public static bool IsReadOnlyTool(string? toolName) =>
        !string.IsNullOrWhiteSpace(toolName) && ReadOnlyTools.Contains(toolName);

    public static bool IsRecoverableFailure(Exception exception) =>
        exception is InvalidOperationException or
            System.IO.IOException or
            UnauthorizedAccessException or
            TimeoutException or
            System.Net.Http.HttpRequestException;

    public static bool CanReplanAfterFailure(
        string? failedToolName,
        int completedSideEffects,
        int previousReplanAttempts,
        bool localPlannerAvailable) =>
        localPlannerAvailable &&
        completedSideEffects == 0 &&
        previousReplanAttempts < MaximumReplanAttempts &&
        IsReadOnlyTool(failedToolName);
}
