namespace uchat.Models;

public sealed record ConversationSummary(long ConversationId, string Title, bool IsGroup = false);