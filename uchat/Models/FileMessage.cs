using System.Globalization;

namespace uchat.Models;

public static class FileMessage
{
    private const string Prefix = "[file:";
    private const string Suffix = "]";

    public static string Format(long fileId) =>
        Prefix + fileId.ToString(CultureInfo.InvariantCulture) + Suffix;

    public static bool TryParse(string? text, out long fileId)
    {
        fileId = 0;

        if (text is null ||
            !text.StartsWith(Prefix, StringComparison.Ordinal) ||
            !text.EndsWith(Suffix, StringComparison.Ordinal))
        {
            return false;
        }

        string number = text[Prefix.Length..^Suffix.Length];

        return long.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out fileId)
            && fileId > 0;
    }

    public static string FormatSize(long bytes)
    {
        if (bytes < 1024)
            return $"{bytes} B";
        if (bytes < 1024 * 1024)
            return (bytes / 1024.0).ToString("0.#", CultureInfo.InvariantCulture) + " KB";
        return (bytes / (1024.0 * 1024.0)).ToString("0.#", CultureInfo.InvariantCulture) + " MB";
    }
}
