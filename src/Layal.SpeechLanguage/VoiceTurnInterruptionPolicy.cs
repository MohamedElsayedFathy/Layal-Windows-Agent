namespace Layal.SpeechLanguage;

/// <summary>
/// Keeps voice interruption explicitly user-initiated. This policy never starts microphone
/// capture by itself; it only authorizes the UI to request a new consented recording turn.
/// </summary>
public static class VoiceTurnInterruptionPolicy
{
    public static bool ShouldInterruptAssistantSpeech(
        bool assistantSpeechActive,
        bool responseCancellationAvailable,
        bool privacyShieldEnabled) =>
        assistantSpeechActive && responseCancellationAvailable && !privacyShieldEnabled;

    public static bool ShouldStartConsentFlowAfterCancellation(
        bool userRequestedInterruption,
        bool windowVisible,
        bool applicationExiting,
        bool privacyShieldEnabled) =>
        userRequestedInterruption && windowVisible && !applicationExiting && !privacyShieldEnabled;
}
