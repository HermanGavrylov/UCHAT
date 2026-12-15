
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
}
