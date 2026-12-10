using uchat.Models;

namespace uchat.Services;

public sealed class FakeChatService : IChatService
{
    private readonly AuthenticatedUser _me;
    private readonly List<UserSummary> _users = [new(2, "oleksii"), new(3, "anna"), new(4, "bot")];
    private readonly Dictionary<long, ConversationSummary> _byUserId = new();
    private readonly List<ChatMessage> _messages = [];
    private long _nextSeq;
    private long _nextConversationId;

    public FakeChatService(AuthenticatedUser me) => _me = me;

    public event EventHandler<ChatMessage>? MessageReceived;

    public Task<IReadOnlyList<UserSummary>> SearchUsersAsync(string query)
    {
        IReadOnlyList<UserSummary> found = _users
            .Where(u => u.Username.Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return Task.FromResult(found);
    }

    public Task<IReadOnlyList<ConversationSummary>> ListConversationsAsync() =>
        Task.FromResult<IReadOnlyList<ConversationSummary>>(_byUserId.Values.ToList());

    public Task<ConversationSummary> OpenConversationAsync(long userId)
    {
        if (!_byUserId.TryGetValue(userId, out ConversationSummary? conversation))
        {
            string title = _users.First(u => u.UserId == userId).Username;
            conversation = new ConversationSummary(++_nextConversationId, title);
            _byUserId[userId] = conversation;
        }
        return Task.FromResult(conversation);
    }

    public Task<ChatMessage> SendMessageAsync(long conversationId, string text)
    {
        ChatMessage message = Add(conversationId, _me.UserId, _me.Username, text);
        _ = ReplyLaterAsync(conversationId, text);
        return Task.FromResult(message);
    }

    public Task<IReadOnlyList<ChatMessage>> GetHistoryAsync(long conversationId, long afterSeq)
    {
        lock (_messages)
        {
            IReadOnlyList<ChatMessage> result = _messages
                .Where(m => m.ConversationId == conversationId && m.Seq > afterSeq)
                .ToList();
            return Task.FromResult(result);
        }
    }

    private ChatMessage Add(long conversationId, long senderId, string senderName, string text)
    {
        lock (_messages)
        {
            long seq = ++_nextSeq;
            var message = new ChatMessage(seq, seq, conversationId, senderId, senderName, text, DateTimeOffset.Now);
            _messages.Add(message);
            return message;
        }
    }

    private async Task ReplyLaterAsync(long conversationId, string text)
    {
        await Task.Delay(TimeSpan.FromSeconds(1));
        KeyValuePair<long, ConversationSummary> other =
            _byUserId.First(pair => pair.Value.ConversationId == conversationId);
        ChatMessage reply = Add(conversationId, other.Key, other.Value.Title, $"You said: {text}");
        MessageReceived?.Invoke(this, reply);
    }
}