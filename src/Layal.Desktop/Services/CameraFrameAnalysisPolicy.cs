namespace Layal.Desktop.Services;

/// <summary>
/// Central fail-closed policy for user-requested and periodic camera frame analysis.
/// Consent for camera preview, one-shot analysis, and periodic observation are separate decisions.
/// </summary>
public static class CameraFrameAnalysisPolicy
{
    public static bool CanAnalyzeManually(
        bool localVisionAvailable,
        bool captureReady,
        bool hasFrame,
        bool privacyShieldEnabled,
        bool appExiting,
        bool windowClosing) =>
        localVisionAvailable &&
        captureReady &&
        hasFrame &&
        !privacyShieldEnabled &&
        !appExiting &&
        !windowClosing;

    public static bool CanObserveAutomatically(
        bool localVisionAvailable,
        bool captureReady,
        bool hasFrame,
        bool privacyShieldEnabled,
        bool appExiting,
        bool windowClosing,
        bool explicitUserConsent) =>
        explicitUserConsent &&
        CanAnalyzeManually(
            localVisionAvailable,
            captureReady,
            hasFrame,
            privacyShieldEnabled,
            appExiting,
            windowClosing);
}
