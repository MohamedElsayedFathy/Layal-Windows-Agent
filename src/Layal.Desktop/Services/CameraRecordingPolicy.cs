using System;

namespace Layal.Services;

/// <summary>Explicit-consent and bounded-retention rules for local camera video recording.</summary>
public static class CameraRecordingPolicy
{
    public static readonly TimeSpan MaximumRecordingDuration = TimeSpan.FromMinutes(5);
    public const long MaximumRecordingBytes = 100L * 1024 * 1024;
    public const long MaximumTotalRecordingBytes = 500L * 1024 * 1024;

    public static bool CanStart(
        bool cameraReady,
        bool hasFrame,
        bool userConsented,
        bool privacyShieldEnabled,
        bool applicationExiting,
        bool windowClosing) =>
        cameraReady && hasFrame && userConsented && !privacyShieldEnabled && !applicationExiting && !windowClosing;

    public static bool HasReachedStorageLimit(long existingBytes, long activeRecordingBytes) =>
        existingBytes < 0 || activeRecordingBytes < 0 ||
        existingBytes >= MaximumTotalRecordingBytes ||
        activeRecordingBytes >= MaximumTotalRecordingBytes - existingBytes;

    public static bool ShouldStop(
        bool privacyShieldEnabled,
        bool applicationExiting,
        bool windowClosing,
        TimeSpan elapsed,
        long fileBytes) =>
        privacyShieldEnabled || applicationExiting || windowClosing ||
        elapsed >= MaximumRecordingDuration || fileBytes >= MaximumRecordingBytes;
}
