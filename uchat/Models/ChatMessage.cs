namespace uchat.Models;

public sealed record ChatMessage(
    long Seq,
    long MessageId,
    long ConversationId,
    long SenderId,
    string SenderName,
    string Text,
    DateTimeOffset CreatedAt);