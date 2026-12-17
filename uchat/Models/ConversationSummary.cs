namespace uchat.Models;

public sealed record ConversationSummary(long ConversationId, string Title)
{
    public string Initial =>
        string.IsNullOrWhiteSpace(Title)
            ? "?"
            : Title[..1].ToUpperInvariant();
}