using System.Globalization;
using Avalonia.Data.Converters;

namespace uchat.Themes;

// "bob" -> "B", for the letter inside an avatar
public sealed class InitialConverter : IValueConverter
{
    public static readonly InitialConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string { Length: > 0 } text && !string.IsNullOrWhiteSpace(text)
            ? text.Trim()[..1].ToUpperInvariant()
            : "?";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}