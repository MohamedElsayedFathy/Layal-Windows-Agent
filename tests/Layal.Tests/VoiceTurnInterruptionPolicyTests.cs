using Layal.SpeechLanguage;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class VoiceTurnInterruptionPolicyTests
{
    [TestMethod]
    public void InterruptionRequiresActiveAssistantSpeechAndResponseCancellation()
    {
        Assert.IsTrue(VoiceTurnInterruptionPolicy.ShouldInterruptAssistantSpeech(
            assistantSpeechActive: true,
            responseCancellationAvailable: true,
            privacyShieldEnabled: false));

        Assert.IsFalse(VoiceTurnInterruptionPolicy.ShouldInterruptAssistantSpeech(
            assistantSpeechActive: false,
            responseCancellationAvailable: true,
            privacyShieldEnabled: false));
        Assert.IsFalse(VoiceTurnInterruptionPolicy.ShouldInterruptAssistantSpeech(
            assistantSpeechActive: true,
            responseCancellationAvailable: false,
            privacyShieldEnabled: false));
        Assert.IsFalse(VoiceTurnInterruptionPolicy.ShouldInterruptAssistantSpeech(
            assistantSpeechActive: true,
            responseCancellationAvailable: true,
            privacyShieldEnabled: true));
    }

    [TestMethod]
    public void InterruptedReplyStartsOnlyTheFreshConsentFlowRequestedByTheUser()
    {
        Assert.IsTrue(VoiceTurnInterruptionPolicy.ShouldStartConsentFlowAfterCancellation(
            userRequestedInterruption: true,
            windowVisible: true,
            applicationExiting: false,
            privacyShieldEnabled: false));

        Assert.IsFalse(VoiceTurnInterruptionPolicy.ShouldStartConsentFlowAfterCancellation(
            userRequestedInterruption: false,
            windowVisible: true,
            applicationExiting: false,
            privacyShieldEnabled: false));
        Assert.IsFalse(VoiceTurnInterruptionPolicy.ShouldStartConsentFlowAfterCancellation(
            userRequestedInterruption: true,
            windowVisible: false,
            applicationExiting: false,
            privacyShieldEnabled: false));
        Assert.IsFalse(VoiceTurnInterruptionPolicy.ShouldStartConsentFlowAfterCancellation(
            userRequestedInterruption: true,
            windowVisible: true,
            applicationExiting: true,
            privacyShieldEnabled: false));
        Assert.IsFalse(VoiceTurnInterruptionPolicy.ShouldStartConsentFlowAfterCancellation(
            userRequestedInterruption: true,
            windowVisible: true,
            applicationExiting: false,
            privacyShieldEnabled: true));
    }
    [TestMethod]
    public void ContinuousSessionResumesOnlyWhileTheConsentedSessionAndWindowRemainActive()
    {
        Assert.IsTrue(VoiceConversationSessionPolicy.ShouldResumeAfterTurn(
            sessionActive: true, windowVisible: true, applicationExiting: false, privacyShieldEnabled: false));
        Assert.IsFalse(VoiceConversationSessionPolicy.ShouldResumeAfterTurn(
            sessionActive: false, windowVisible: true, applicationExiting: false, privacyShieldEnabled: false));
        Assert.IsFalse(VoiceConversationSessionPolicy.ShouldResumeAfterTurn(
            sessionActive: true, windowVisible: false, applicationExiting: false, privacyShieldEnabled: false));
        Assert.IsFalse(VoiceConversationSessionPolicy.ShouldResumeAfterTurn(
            sessionActive: true, windowVisible: true, applicationExiting: true, privacyShieldEnabled: false));
        Assert.IsFalse(VoiceConversationSessionPolicy.ShouldResumeAfterTurn(
            sessionActive: true, windowVisible: true, applicationExiting: false, privacyShieldEnabled: true));
    }

}
