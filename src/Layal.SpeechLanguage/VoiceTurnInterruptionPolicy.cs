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

/// <summary>
/// Determines whether an explicitly consented half-duplex voice session may reopen
/// the microphone after a turn. It never grants consent or starts capture by itself.
/// </summary>
public static class VoiceConversationSessionPolicy
{
    public static bool ShouldResumeAfterTurn(
        bool sessionActive,
        bool windowVisible,
        bool applicationExiting,
        bool privacyShieldEnabled) =>
        sessionActive && windowVisible && !applicationExiting && !privacyShieldEnabled;
}
