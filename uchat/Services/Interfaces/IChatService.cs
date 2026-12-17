using uchat.Models;

namespace uchat.Services;

public interface IChatService
{
    event EventHandler<ChatMessage>? MessageReceived;
    event EventHandler<ChatChange>? MessageChanged;

    Task<IReadOnlyList<UserSummary>> SearchUsersAsync(string query);
    Task<IReadOnlyList<ConversationSummary>> ListConversationsAsync();
    Task<ConversationSummary> OpenConversationAsync(long userId);
    Task<ChatMessage> SendMessageAsync(long conversationId, string text);

    Task<IReadOnlyList<ChatChange>> GetHistoryAsync(
        long conversationId,
        long afterSeq);

    Task<ChatChange> EditMessageAsync(
        long conversationId,
        long messageId,
        string text);

    Task<ChatChange> DeleteMessageAsync(
        long conversationId,
        long messageId);

    Task<ChatChange> SetReactionAsync(
        long conversationId,
        long messageId,
        string emoji);
}