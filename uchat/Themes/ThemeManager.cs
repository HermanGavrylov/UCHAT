using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace uchat.Themes;

public static class ThemeManager
{
    public static AppTheme Current { get; private set; } = AppThemes.All[0];

    public static event EventHandler<AppTheme>? ThemeChanged;

    public static void ApplyDefault() => Apply(AppThemes.All[0]);

    public static AppTheme? Find(string? name) =>
        AppThemes.All.FirstOrDefault(t =>
            string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));

    public static void Apply(AppTheme theme)
    {
        if (Application.Current is not { } app)
            return;

        Current = theme;
        app.RequestedThemeVariant = theme.IsDark ? ThemeVariant.Dark : ThemeVariant.Light;

        var r = app.Resources;
        Color accent1 = Color.Parse(theme.Accent1);
        Color accent2 = Color.Parse(theme.Accent2);

        r["AppBackgroundBrush"] = Diagonal(Color.Parse(theme.Background1), Color.Parse(theme.Background2));
        r["GlowBrush"] = new RadialGradientBrush
        {
            Center = new RelativePoint(0.9, 0.0, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0.9, 0.0, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(0.6, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(0.7, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.Parse(theme.Glow), 0),
                new GradientStop(Colors.Transparent, 1)
            }
        };

        r["PanelBrush"] = Solid(theme.Panel);
        r["LineBrush"] = Solid(theme.Line);
        r["FieldBrush"] = Solid(theme.Field);
        r["PopupBrush"] = Solid(theme.Popup);
        r["TextBrush"] = Solid(theme.Text);
        r["MutedBrush"] = Solid(theme.Muted);
        r["AccentBrush"] = new SolidColorBrush(accent1);
        r["Accent2Brush"] = new SolidColorBrush(accent2);
        r["AccentGradientBrush"] = Diagonal(accent1, accent2);
        r["AccentTextBrush"] = Solid(theme.AccentText);
        r["ChipBrush"] = Solid(theme.Chip);
        r["SelectedBrush"] = Solid(theme.Selected);
        r["HoverBrush"] = Solid(theme.Hover);
        r["ButtonBrush"] = Solid(theme.Button);
        r["ButtonHoverBrush"] = Solid(theme.ButtonHover);
        r["TheirBubbleBrush"] = Solid(theme.TheirBubble);
        r["MyBubbleBrush"] = Diagonal(accent1, accent2);
        r["MyBubbleTextBrush"] = new SolidColorBrush(Colors.White);
        r["MyBubbleMetaBrush"] = Solid(theme.MyBubbleMeta);
        r["DangerBrush"] = Solid(theme.Danger);
        r["DangerSurfaceBrush"] = Solid(theme.DangerSurface);
        r["DangerBorderBrush"] = Solid(theme.DangerBorder);
        r["AccentShadow"] = new BoxShadows(new BoxShadow
        {
            OffsetY = 6,
            Blur = 18,
            Color = Color.FromArgb(70, accent2.R, accent2.G, accent2.B)
        });
        r["CardShadow"] = new BoxShadows(new BoxShadow
        {
            OffsetY = 10,
            Blur = 30,
            Color = theme.IsDark ? Color.FromArgb(90, 0, 0, 0) : Color.FromArgb(26, 30, 41, 90)
        });

        ThemeChanged?.Invoke(null, theme);
    }

    public static IBrush PreviewBrush(AppTheme theme) =>
        Diagonal(Color.Parse(theme.Accent1), Color.Parse(theme.Accent2));

    private static SolidColorBrush Solid(string hex) => new(Color.Parse(hex));

    private static LinearGradientBrush Diagonal(Color from, Color to) => new()
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(from, 0),
            new GradientStop(to, 1)
        }
    };
}