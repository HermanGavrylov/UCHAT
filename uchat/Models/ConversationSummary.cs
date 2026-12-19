namespace uchat.Models;

public sealed record ConversationSummary(
    long ConversationId,
    string Title,
    bool IsGroup = false,
    int UnreadCount = 0)
{
    public string Initial =>
        string.IsNullOrWhiteSpace(Title)
            ? "?"
            : Title[..1].ToUpperInvariant();

    public bool HasUnread => UnreadCount > 0;

    public string UnreadBadge => UnreadCount > 99 ? "99+" : UnreadCount.ToString();

    public string Subtitle => UnreadCount switch
    {
        0 => "Open conversation",
        1 => "1 new message",
        _ => $"{UnreadBadge} new messages"
    };
}
