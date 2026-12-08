namespace Layal.Services;

/// <summary>
/// Decides whether an asynchronous local motion result still belongs to the active,
/// consented camera session. Keeping this policy pure makes source-switch races testable.
/// </summary>
public static class LocalMotionTrackingResultPolicy
{
    public static bool ShouldPublish(
        object? sourceAtStart,
        object? activeSource,
        bool captureReady,
        bool trackingEnabled,
        bool isClosing,
        bool privacyAllowed)
    {
        return sourceAtStart is not null &&
               ReferenceEquals(sourceAtStart, activeSource) &&
               captureReady &&
               trackingEnabled &&
               !isClosing &&
               privacyAllowed;
    }
}
