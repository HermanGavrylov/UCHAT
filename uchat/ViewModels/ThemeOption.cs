using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using uchat.Themes;

namespace uchat.ViewModels;

public sealed partial class ThemeOption : ObservableObject
{
    [ObservableProperty] private bool _isSelected;

    public ThemeOption(AppTheme theme)
    {
        Theme = theme;
        AccentBrush = ThemeManager.PreviewBrush(theme);
        BackgroundBrush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.Parse(theme.Background1), 0),
                new GradientStop(Color.Parse(theme.Background2), 1)
            }
        };
        PanelBrush = new SolidColorBrush(Color.Parse(theme.Panel));
        TheirBubbleBrush = new SolidColorBrush(Color.Parse(theme.TheirBubble));
        LineBrush = new SolidColorBrush(Color.Parse(theme.Line));
    }

    public AppTheme Theme { get; }
    public string Name => Theme.Name;
    public string Description => Theme.Description;
    public IBrush AccentBrush { get; }
    public IBrush BackgroundBrush { get; }
    public IBrush PanelBrush { get; }
    public IBrush TheirBubbleBrush { get; }
    public IBrush LineBrush { get; }
}