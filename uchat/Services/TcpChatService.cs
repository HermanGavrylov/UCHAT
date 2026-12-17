
using System.Text.Json;
using uchat.Models;
using Uchat.Shared.Protocol;

namespace uchat.Services;

public sealed class TcpChatService : IChatService, IDisposable
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IClientConnectionService _connection;

    public TcpChatService(IClientConnectionService connection)
    {
        _connection = connection;
        _connection.PushReceived += OnPushReceived;
    }

    public event EventHandler<ChatMessage>? MessageReceived;
    public event EventHandler<ChatChange>? MessageChanged;

    public async Task<IReadOnlyList<UserSummary>> SearchUsersAsync(string query)
    {
        JsonElement body = await RequestAsync(
            "search_users",
            new { query });

        return body.GetProperty("users")
            .Deserialize<List<UserSummary>>(Json)!;
    }

    public async Task<IReadOnlyList<ConversationSummary>> ListConversationsAsync()
    {
        JsonElement body = await RequestAsync(
            "list_conversations",
            null);

        return body.GetProperty("conversations")
            .Deserialize<List<ConversationSummary>>(Json)!;
    }

    public async Task<ConversationSummary> OpenConversationAsync(long userId)
    {
        JsonElement body = await RequestAsync(
            "open_conversation",
            new { userId });

        return body.Deserialize<ConversationSummary>(Json)!;
    }

    public async Task<ChatMessage> SendMessageAsync(
        long conversationId,
        string text)
    {
        JsonElement body = await RequestAsync(
            "send_message",
            new { conversationId, text });

        return MessageDto.FromJson(body).ToModel();
    }

    public async Task<IReadOnlyList<ChatChange>> GetHistoryAsync(
        long conversationId,
        long afterSeq)
    {
        JsonElement body = await RequestAsync(
            "history",
            new
            {
                conversationId,
                afterSequence = afterSeq
            });

        return body.GetProperty("changes")
            .Deserialize<List<ChangeDto>>(Json)!
            .Select(dto => dto.ToModel())
            .ToList();
    }

    public async Task<ChatChange> EditMessageAsync(
    long conversationId,
    long messageId,
    string text)
    {
        JsonElement body = await RequestAsync(
            "edit_message",
            new { conversationId, messageId, text });

        return body.Deserialize<ChangeDto>(Json)!.ToModel();
    }

    public async Task<ChatChange> DeleteMessageAsync(
        long conversationId,
        long messageId)
    {
        JsonElement body = await RequestAsync(
            "delete_message",
            new { conversationId, messageId });

        return body.Deserialize<ChangeDto>(Json)!.ToModel();
    }


    public async Task<ChatChange> SetReactionAsync(
        long conversationId,
        long messageId,
        string emoji)
    {
        JsonElement body = await RequestAsync(
            "set_reaction",
            new { conversationId, messageId, emoji });

        return body.Deserialize<ChangeDto>(Json)!.ToModel();
    }


    private async Task<JsonElement> RequestAsync(
        string type,
        object? payload)
    {
        Envelope response = await _connection.SendRequestAsync(type, payload);

        if (response.Type != "ok" || response.Payload is not { } body)
        {
            throw new InvalidOperationException(
                $"{type} failed: {response.Payload}");
        }

        return body;
    }

    private void OnPushReceived(object? sender, Envelope push)
    {
        if (push.Payload is not { } body)
            return;

        try
        {
            switch (push.Type)
            {
                case "new_message":
                    {
                        ChatMessage message =
                            MessageDto.FromJson(body).ToModel();

                        MessageReceived?.Invoke(this, message);
                        break;
                    }

                case "message_changed":
                    {
                        ChatChange change =
                            body.Deserialize<ChangeDto>(Json)!.ToModel();

                        MessageChanged?.Invoke(this, change);
                        break;
                    }
            }
        }
        catch (Exception ex) when (
            ex is JsonException or
            KeyNotFoundException or
            InvalidOperationException)
        {
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    public void Dispose()
    {
        _connection.PushReceived -= OnPushReceived;
        MessageReceived = null;
        MessageChanged = null;
    }

    private sealed record MessageDto(
        long Id,
        long Sequence,
        long ConversationId,
        long SenderId,
        string Text,
        long CreatedAt)
    {
        public static MessageDto FromJson(JsonElement element) =>
            element.Deserialize<MessageDto>(Json)!;

        public ChatMessage ToModel() => new(
            Sequence,
            Id,
            ConversationId,
            SenderId,
            string.Empty,
            Text,
            DateTimeOffset.FromUnixTimeSeconds(CreatedAt));
    }

    private sealed record ChangeDto(
        long Id,
        long Sequence,
        long ConversationId,
        long MessageId,
        string ChangeType,
        long ActorId,
        string? Text,
        long CreatedAt)
    {
        public ChatChange ToModel() => new(
            Id,
            Sequence,
            ConversationId,
            MessageId,
            ChangeType,
            ActorId,
            Text,
            DateTimeOffset.FromUnixTimeSeconds(CreatedAt));
    }
}
