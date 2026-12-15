namespace uchat.Models;

public sealed record ChatChange(
    long Id,
    long Seq,
    long ConversationId,
    long MessageId,
    string ChangeType,
    long ActorId,
    string? Text,
    DateTimeOffset CreatedAt);
