using System.Diagnostics;

namespace uchat.Services;

public static class RecentEmojis
{
    private const int MaxCount = 24;

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "uchat",
        "recent-emoji.txt");

    private static List<string>? _items;

    public static IReadOnlyList<string> Items => _items ??= Load();

    public static void Add(string emoji)
    {
        _items ??= Load();
        _items.Remove(emoji);
        _items.Insert(0, emoji);

        if (_items.Count > MaxCount)
            _items.RemoveRange(MaxCount, _items.Count - MaxCount);

        Save(_items);
    }

    private static List<string> Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                return File.ReadAllLines(FilePath)
                    .Where(line => line.Length > 0)
                    .Distinct()
                    .Take(MaxCount)
                    .ToList();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine(ex);
        }

        return [];
    }

    private static void Save(List<string> items)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllLines(FilePath, items);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine(ex);
        }
    }
}
