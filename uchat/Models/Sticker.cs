using Avalonia.Media;

namespace uchat.Models;

public sealed record Sticker(string Id, string Emoji, string Caption, string Color)
{
    private const string Prefix = "[sticker:";
    private const string Suffix = "]";

    public static IReadOnlyList<Sticker> All { get; } =
    [
        new("hello", "👋", "Hello!", "#FDE68A"),
        new("thanks", "🙏", "Thank you", "#BBF7D0"),
        new("ok", "👌", "OK!", "#BFDBFE"),
        new("lol", "😂", "LOL", "#FBCFE8"),
        new("love", "❤️", "Love it", "#FECACA"),
        new("party", "🎉", "Party!", "#DDD6FE"),
        new("coffee", "☕", "Coffee?", "#FED7AA"),
        new("think", "🤔", "Hmm...", "#E5E7EB"),
        new("yes", "✅", "Yes", "#D9F99D"),
        new("no", "🙅", "No", "#FCA5A5"),
        new("night", "😴", "Good night", "#C7D2FE"),
        new("fire", "🔥", "On fire", "#FDBA74"),
        new("brb", "🏃", "Be right back", "#A5F3FC"),
        new("win", "🏆", "Well done", "#FEF08A"),
        new("sad", "😢", "Oh no", "#BAE6FD"),
        new("cool", "😎", "Cool", "#99F6E4"),
    ];

    public string MessageText => Prefix + Id + Suffix;

    public IBrush Brush => SolidColorBrush.Parse(Color);

    public static Sticker? FromMessage(string? text)
    {
        if (text is null ||
            !text.StartsWith(Prefix, StringComparison.Ordinal) ||
            !text.EndsWith(Suffix, StringComparison.Ordinal))
        {
            return null;
        }

        string id = text[Prefix.Length..^Suffix.Length];

        return All.FirstOrDefault(s => s.Id == id);
    }
}
