namespace uchat.Models;

public static class MessagePreview
{
    public static string For(string text)
    {
        if (ImageMessage.TryParse(text, out _))
            return "📷 Photo";

        if (FileMessage.TryParse(text, out _))
            return "📎 File";

        if (Sticker.FromMessage(text) is { } sticker)
            return $"{sticker.Emoji} Sticker";

        return text;
    }
}
