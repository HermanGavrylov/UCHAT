using System.Text.Json;
using uchat.Models;
using Uchat.Shared.Protocol;

namespace uchat.Services;

public sealed class TcpChatService : IChatService, IDisposable
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    private readonly IClientConnectionService _connection;

    public TcpChatService(IClientConnectionService connection)
    {
        _connection = connection;
        _connection.PushReceived += OnPushReceived;
    }

    public event EventHandler<ChatMessage>? MessageReceived;

    public async Task<IReadOnlyList<UserSummary>> SearchUsersAsync(string query)
    {
        JsonElement body = await RequestAsync("search_users", new { query });
        return body.GetProperty("users").Deserialize<List<UserSummary>>(Json)!;
    }

    public async Task<IReadOnlyList<ConversationSummary>> ListConversationsAsync()
    {
        JsonElement body = await RequestAsync("list_conversations", null);
        return body.GetProperty("conversations").Deserialize<List<ConversationSummary>>(Json)!;
    }

    public async Task<ConversationSummary> OpenConversationAsync(long userId)
    {
        JsonElement body = await RequestAsync("open_conversation", new { userId });
        return body.Deserialize<ConversationSummary>(Json)!;
    }

    public async Task<ChatMessage> SendMessageAsync(long conversationId, string text)
    {
        JsonElement body = await RequestAsync("send_message", new { conversationId, text });
        return body.GetProperty("message").Deserialize<MessageDto>(Json)!.ToModel();
    }

    public async Task<IReadOnlyList<ChatMessage>> GetHistoryAsync(long conversationId, long afterSeq)
    {
        JsonElement body = await RequestAsync("history", new { conversationId, afterSeq });
        return body.GetProperty("messages").Deserialize<List<MessageDto>>(Json)!
            .Select(dto => dto.ToModel())
            .ToList();
    }

    private async Task<JsonElement> RequestAsync(string type, object? payload)
    {
        Envelope response = await _connection.SendRequestAsync(type, payload);
        if (response.Type != "ok" || response.Payload is not { } body)
            throw new InvalidOperationException($"{type} failed: {response.Payload}");
        return body;
    }

    private void OnPushReceived(object? sender, Envelope push)
    {
        if (push.Type != "message_new" || push.Payload is not { } body)
            return;

        try
        {
            MessageDto? dto = body.GetProperty("message").Deserialize<MessageDto>(Json);
            if (dto is not null)
                MessageReceived?.Invoke(this, dto.ToModel());
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    public void Dispose()
    {
        _connection.PushReceived -= OnPushReceived;
        MessageReceived = null;
    }

    private sealed record MessageDto(
        long Seq, long MessageId, long ConversationId, long SenderId,
        string SenderName, string Text, long CreatedAt)
    {
        public ChatMessage ToModel() => new(
            Seq, MessageId, ConversationId, SenderId, SenderName, Text,
            DateTimeOffset.FromUnixTimeSeconds(CreatedAt));
    }
}