namespace uchat.Themes;

public sealed record AppTheme(
    string Name,
    string Description,
    bool IsDark,
    string Background1,   // window gradient, top left
    string Background2,   // window gradient, bottom right
    string Glow,          // soft light in the corners of the window
    string Panel,         // cards: sidebar, chat, dialogs
    string Line,          // thin borders and dividers
    string Field,         // text boxes and the message area
    string Popup,         // toasts, flyouts, menus
    string Text,
    string Muted,         // secondary text
    string Accent1,       // gradient start: my bubbles, main buttons, avatars
    string Accent2,       // gradient end
    string AccentText,    // names and links in the accent colour
    string Chip,          // accent-tinted badges and tags
    string Selected,      // selected chat in the list
    string Hover,
    string Button,        // normal buttons
    string ButtonHover,
    string TheirBubble,   // messages from other people
    string MyBubbleMeta,  // time and name on my own bubbles
    string Danger,
    string DangerSurface,
    string DangerBorder);

public static class AppThemes
{
    public static readonly AppTheme Midnight = new(
        Name: "Midnight",
        Description: "Deep navy, blue to indigo",
        IsDark: true,
        Background1: "#070D1C",
        Background2: "#101B36",
        Glow: "#2E4F6CFF",
        Panel: "#D9121C30",
        Line: "#1F94AADC",
        Field: "#B3080E1C",
        Popup: "#18233B",
        Text: "#EEF2FF",
        Muted: "#8A97B5",
        Accent1: "#3B82F6",
        Accent2: "#6366F1",
        AccentText: "#93B4FF",
        Chip: "#386366F1",
        Selected: "#2E6366F1",
        Hover: "#1494AADC",
        Button: "#1C2A45",
        ButtonHover: "#26375A",
        TheirBubble: "#1B2740",
        MyBubbleMeta: "#DDE6FF",
        Danger: "#FF8494",
        DangerSurface: "#33FF5470",
        DangerBorder: "#66FF5470");

    public static readonly AppTheme Daylight = new(
        Name: "Daylight",
        Description: "Soft white, periwinkle to violet",
        IsDark: false,
        Background1: "#F7F8FC",
        Background2: "#E6ECFF",
        Glow: "#268B5CF6",
        Panel: "#E6FFFFFF",
        Line: "#140F172A",
        Field: "#F3F5FA",
        Popup: "#FFFFFF",
        Text: "#0F172A",
        Muted: "#64748B",
        Accent1: "#4F7CFF",
        Accent2: "#8B5CF6",
        AccentText: "#4F46E5",
        Chip: "#244F7CFF",
        Selected: "#1C4F7CFF",
        Hover: "#0D0F172A",
        Button: "#EEF1F8",
        ButtonHover: "#E2E7F2",
        TheirBubble: "#EEF1F8",
        MyBubbleMeta: "#E8ECFF",
        Danger: "#DC2626",
        DangerSurface: "#1FDC2626",
        DangerBorder: "#4DDC2626");

    public static readonly AppTheme Aurora = new(
        Name: "Aurora",
        Description: "Night green, teal to violet",
        IsDark: true,
        Background1: "#06110F",
        Background2: "#0C1F1D",
        Glow: "#292DD4BF",
        Panel: "#D90E1E1B",
        Line: "#1AA0F0DC",
        Field: "#B3050E0C",
        Popup: "#142A26",
        Text: "#E6FFF8",
        Muted: "#7FA39A",
        Accent1: "#14B8A6",
        Accent2: "#8B5CF6",
        AccentText: "#5EEAD4",
        Chip: "#2E2DD4BF",
        Selected: "#242DD4BF",
        Hover: "#12A0F0DC",
        Button: "#16302B",
        ButtonHover: "#1D3D37",
        TheirBubble: "#152B27",
        MyBubbleMeta: "#D9FFF6",
        Danger: "#FF8494",
        DangerSurface: "#33FF5470",
        DangerBorder: "#66FF5470");

    public static readonly AppTheme Sunset = new(
        Name: "Sunset",
        Description: "Plum night, coral to pink",
        IsDark: true,
        Background1: "#160B26",
        Background2: "#2B1140",
        Glow: "#2EFF5C7A",
        Panel: "#D9241238",
        Line: "#1AFFBEDC",
        Field: "#B3140820",
        Popup: "#2E1847",
        Text: "#FFF1F7",
        Muted: "#B494C4",
        Accent1: "#FF8A4C",
        Accent2: "#F43F8E",
        AccentText: "#FFB38A",
        Chip: "#38F43F8E",
        Selected: "#2AF43F8E",
        Hover: "#12FFBEDC",
        Button: "#331C4D",
        ButtonHover: "#42265F",
        TheirBubble: "#301A4A",
        MyBubbleMeta: "#FFE3EE",
        Danger: "#FF8494",
        DangerSurface: "#33FF5470",
        DangerBorder: "#66FF5470");

    public static readonly IReadOnlyList<AppTheme> All =
        [Midnight, Daylight, Aurora, Sunset];
}