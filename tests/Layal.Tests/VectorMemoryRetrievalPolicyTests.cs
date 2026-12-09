using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class VectorMemoryRetrievalPolicyTests
{
    [TestMethod]
    public void AllowsConfiguredOrdinaryLocalTextChatOnlyAfterExplicitOptIn()
    {
        Assert.IsTrue(VectorMemoryRetrievalPolicy.CanUseLocalTextContext(
            localChatModelConfigured: true,
            voiceChannel: false,
            incognitoMode: false,
            privateChatActive: false,
            retrievalOptedIn: true));
    }

    [DataTestMethod]
    [DataRow(false, false, false, false, true)]
    [DataRow(true, true, false, false, true)]
    [DataRow(true, false, true, false, true)]
    [DataRow(true, false, false, true, true)]
    [DataRow(true, false, false, false, false)]
    public void RejectsUnavailablePrivateVoiceOrNonOptedInContexts(
        bool localChatModelConfigured,
        bool voiceChannel,
        bool incognitoMode,
        bool privateChatActive,
        bool retrievalOptedIn)
    {
        Assert.IsFalse(VectorMemoryRetrievalPolicy.CanUseLocalTextContext(
            localChatModelConfigured,
            voiceChannel,
            incognitoMode,
            privateChatActive,
            retrievalOptedIn));
    }
}
