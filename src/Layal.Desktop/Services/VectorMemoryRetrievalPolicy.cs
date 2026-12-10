namespace Layal.Services;

/// <summary>
/// Centralizes the privacy and channel boundary for semantic memory retrieval.
/// Only an explicitly configured local chat model may receive retrieved context,
/// and only for ordinary non-private text conversations after the user opts in.
/// </summary>
public static class VectorMemoryRetrievalPolicy
{
    public static bool CanUseLocalTextContext(
        bool localChatModelConfigured,
        bool voiceChannel,
        bool incognitoMode,
        bool privateChatActive,
        bool retrievalOptedIn) =>
        localChatModelConfigured &&
        !voiceChannel &&
        !incognitoMode &&
        !privateChatActive &&
        retrievalOptedIn;
}
