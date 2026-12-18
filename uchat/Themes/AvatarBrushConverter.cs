using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace uchat.Themes;

public sealed class AvatarBrushConverter : IValueConverter
{
    public static readonly AvatarBrushConverter Instance = new();

    private static readonly (string From, string To)[] Gradients =
    [
        ("#F472B6", "#A855F7"),
        ("#38BDF8", "#6366F1"),
        ("#FBBF24", "#F97316"),
        ("#34D399", "#0EA5E9"),
        ("#FB7185", "#F43F5E"),
        ("#A78BFA", "#6366F1"),
        ("#2DD4BF", "#22C55E"),
        ("#F59E0B", "#EF4444"),
    ];

    private static readonly IBrush[] Brushes = Gradients
        .Select(g => (IBrush)new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.Parse(g.From), 0),
                new GradientStop(Color.Parse(g.To), 1)
            }
        })
        .ToArray();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        string name = (value as string ?? string.Empty).ToLowerInvariant();

        int hash = 17;
        foreach (char c in name)
            hash = unchecked(hash * 31 + c);

        return Brushes[(hash & int.MaxValue) % Brushes.Length];
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}