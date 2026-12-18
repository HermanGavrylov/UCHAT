namespace uchat.Models;

public sealed record GroupMembers(long ConversationId, IReadOnlyList<UserSummary> Members);