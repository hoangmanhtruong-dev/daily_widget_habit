namespace HabitGrid.Presentation.Theming;

public enum ThemeMode
{
    System,
    Dark,
    Light
}

/// <summary>
/// Lớp token NGỮ NGHĨA của một theme (03-UI-REBUILD-GLOW2 §8). Thành phần giao diện chỉ dùng các token này,
/// không dùng mã màu trực tiếp. Màu dạng <c>#RRGGBB</c> hoặc <c>#AARRGGBB</c>.
/// </summary>
public sealed record ThemePalette(
    bool IsDark,
    string Canvas,
    IReadOnlyList<string> Blobs,
    double BlobOpacity,
    string Surface,
    string SurfaceStrong,
    string Stroke,
    string StrokeHighlight,
    string TextPrimary,
    string TextSecondary,
    string TextMuted,
    string AccentStart,
    string AccentEnd,
    string CardIdle,
    string HeatEmpty,
    string Success,
    string Warning,
    string Freeze,
    string Rail,
    string RailSelectedText);

/// <summary>Một theme có thể có bản tối, bản sáng, hoặc cả hai.</summary>
public sealed record ThemeDefinition(string Id, string NameKey, ThemePalette? Dark, ThemePalette? Light)
{
    /// <summary>Bảng màu cho chế độ yêu cầu; theme chỉ có một chế độ thì luôn dùng chế độ đó.</summary>
    public ThemePalette Resolve(ThemeMode mode, bool systemIsDark)
    {
        var wantDark = mode switch
        {
            ThemeMode.Dark => true,
            ThemeMode.Light => false,
            _ => systemIsDark
        };

        return (wantDark ? Dark ?? Light : Light ?? Dark)
               ?? throw new InvalidOperationException($"Theme '{Id}' không có bảng màu nào.");
    }
}

public static class Themes
{
    public const string MacOSId = "macos";
    public const string CandyBentoId = "candy-bento";
    public const string NeonNightId = "neon-night";
    public const string SoftPastelId = "soft-pastel";
    public const string ObsidianId = "obsidian";

    // v6.0 Curated Pro Studio Themes (matching Core ThemeAccess IDs)
    public const string MidnightTitaniumId = "midnight-titanium";
    public const string TokyoRainId = "tokyo-rain";
    public const string NordicPineId = "nordic-pine";
    public const string EspressoGoldId = "espresso-gold";

    /// <summary>Zero-Box Modern Canvas (mặc định v4.4) — Things 3 / Griply / Habitify Light &amp; Dark.</summary>
    public static ThemeDefinition MacOS { get; } = new(
        MacOSId,
        "theme.macos",
        Dark: new ThemePalette(
            IsDark: true,
            Canvas: "#141517",
            Blobs: ["#0A84FF", "#5E5CE6", "#30D158"],
            BlobOpacity: 0.0,
            Surface: "#141517",
            SurfaceStrong: "#222428",
            Stroke: "#12FFFFFF",
            StrokeHighlight: "#24FFFFFF",
            TextPrimary: "#F3F4F6",
            TextSecondary: "#9CA3AF",
            TextMuted: "#727885",
            AccentStart: "#0A84FF",
            AccentEnd: "#5E5CE6",
            CardIdle: "#141517",
            HeatEmpty: "#23252A",
            Success: "#30D158",
            Warning: "#FF9F0A",
            Freeze: "#64D2FF",
            Rail: "#191A1D",
            RailSelectedText: "#0A84FF"),
        Light: new ThemePalette(
            IsDark: false,
            Canvas: "#FFFFFF",
            Blobs: ["#007AFF", "#5856D6", "#22C55E"],
            BlobOpacity: 0.0,
            Surface: "#FFFFFF",
            SurfaceStrong: "#F1F2F5",
            Stroke: "#120F172A",
            StrokeHighlight: "#210F172A",
            TextPrimary: "#111827",
            TextSecondary: "#6B7280",
            TextMuted: "#8C93A0",
            AccentStart: "#007AFF",
            AccentEnd: "#5856D6",
            CardIdle: "#FFFFFF",
            HeatEmpty: "#F1F3F5",
            Success: "#22C55E",
            Warning: "#FF9500",
            Freeze: "#32ADE6",
            Rail: "#F7F8FA",
            RailSelectedText: "#007AFF"));

    /// <summary>A. Candy Bento — mặc định: nền tối sâu có đốm màu trôi, thẻ gradient rực.</summary>
    public static ThemeDefinition CandyBento { get; } = new(
        CandyBentoId,
        "theme.candy",
        Dark: new ThemePalette(
            IsDark: true,
            Canvas: "#0E0E14",
            Blobs: ["#8B5CF6", "#EC4899", "#06B6D4"],
            BlobOpacity: 0.32,
            Surface: "#14FFFFFF",
            SurfaceStrong: "#1F1F2B",
            Stroke: "#1AFFFFFF",
            StrokeHighlight: "#26FFFFFF",
            TextPrimary: "#F7F7FB",
            TextSecondary: "#B4B4C6",
            TextMuted: "#7C7C92",
            AccentStart: "#8B5CF6",
            AccentEnd: "#EC4899",
            CardIdle: "#12FFFFFF",
            HeatEmpty: "#1FFFFFFF",
            Success: "#22C55E",
            Warning: "#F59E0B",
            Freeze: "#38BDF8",
            Rail: "#0AFFFFFF",
            RailSelectedText: "#FFFFFF"),
        Light: new ThemePalette(
            IsDark: false,
            Canvas: "#F6F4FB",
            Blobs: ["#C4B5FD", "#FBCFE8", "#A5F3FC"],
            BlobOpacity: 0.55,
            Surface: "#B3FFFFFF",
            SurfaceStrong: "#FFFFFF",
            Stroke: "#14000000",
            StrokeHighlight: "#FFFFFFFF",
            TextPrimary: "#17142B",
            TextSecondary: "#56526E",
            TextMuted: "#7A7694",
            AccentStart: "#7C3AED",
            AccentEnd: "#DB2777",
            CardIdle: "#CCFFFFFF",
            HeatEmpty: "#E7E3F2",
            Success: "#16A34A",
            Warning: "#D97706",
            Freeze: "#0EA5E9",
            Rail: "#80FFFFFF",
            RailSelectedText: "#FFFFFF"));

    /// <summary>B. Neon Night — đen tuyền, viền neon.</summary>
    public static ThemeDefinition NeonNight { get; } = new(
        NeonNightId,
        "theme.neon",
        Dark: new ThemePalette(
            IsDark: true,
            Canvas: "#05050A",
            Blobs: ["#22D3EE", "#A855F7", "#F0ABFC"],
            BlobOpacity: 0.18,
            Surface: "#0DFFFFFF",
            SurfaceStrong: "#12121C",
            Stroke: "#3322D3EE",
            StrokeHighlight: "#5522D3EE",
            TextPrimary: "#E6FBFF",
            TextSecondary: "#9AB8C2",
            TextMuted: "#5F7A85",
            AccentStart: "#22D3EE",
            AccentEnd: "#A855F7",
            CardIdle: "#0AFFFFFF",
            HeatEmpty: "#18FFFFFF",
            Success: "#4ADE80",
            Warning: "#FBBF24",
            Freeze: "#67E8F9",
            Rail: "#08FFFFFF",
            RailSelectedText: "#05050A"),
        Light: null);

    /// <summary>C. Soft Pastel — nền kem, thẻ pastel kiểu sticker.</summary>
    public static ThemeDefinition SoftPastel { get; } = new(
        SoftPastelId,
        "theme.pastel",
        Dark: null,
        Light: new ThemePalette(
            IsDark: false,
            Canvas: "#FBF7F2",
            Blobs: ["#FDE68A", "#FBCFE8", "#BBF7D0"],
            BlobOpacity: 0.6,
            Surface: "#E6FFFFFF",
            SurfaceStrong: "#FFFFFF",
            Stroke: "#33241F1A",
            StrokeHighlight: "#FFFFFFFF",
            TextPrimary: "#2A2420",
            TextSecondary: "#6B5F57",
            TextMuted: "#857970",
            AccentStart: "#F472B6",
            AccentEnd: "#FB923C",
            CardIdle: "#F2FFFFFF",
            HeatEmpty: "#EFE7DD",
            Success: "#16A34A",
            Warning: "#D97706",
            Freeze: "#0EA5E9",
            Rail: "#99FFFFFF",
            RailSelectedText: "#FFFFFF"));

    /// <summary>Obsidian Bento &amp; Command Studio (mặc định v6.0) — Graphite Teal (Dark) &amp; Warm Paper (Light).</summary>
    public static ThemeDefinition Obsidian { get; } = new(
        ObsidianId,
        "theme.obsidian",
        Dark: new ThemePalette(
            IsDark: true,
            Canvas: "#141E35",
            Blobs: ["#2DD4BF", "#38BDF8", "#354666"],
            BlobOpacity: 0.06,
            Surface: "#263753",
            SurfaceStrong: "#354666",
            Stroke: "#22FFFFFF",
            StrokeHighlight: "#42FFFFFF",
            TextPrimary: "#F4F7FB",
            TextSecondary: "#B8C7E0",
            TextMuted: "#90A2BD",
            AccentStart: "#94F5D3",
            AccentEnd: "#2DD4BF",
            CardIdle: "#263753",
            HeatEmpty: "#1E2D47",
            Success: "#94F5D3",
            Warning: "#FBBF24",
            Freeze: "#38BDF8",
            Rail: "#354666",
            RailSelectedText: "#F4F7FB"),
        Light: new ThemePalette(
            IsDark: false,
            Canvas: "#F7F6F2",
            Blobs: ["#0F766E", "#0284C7", "#6366F1"],
            BlobOpacity: 0.0,
            Surface: "#FFFFFF",
            SurfaceStrong: "#EFECE6",
            Stroke: "#1418181B",
            StrokeHighlight: "#2818181B",
            TextPrimary: "#141518",
            TextSecondary: "#5A5E66",
            TextMuted: "#8A8F98",
            AccentStart: "#0F766E",
            AccentEnd: "#0284C7",
            CardIdle: "#FFFFFF",
            HeatEmpty: "#E6E3DC",
            Success: "#0F766E",
            Warning: "#D97706",
            Freeze: "#0284C7",
            Rail: "#F1EFEA",
            RailSelectedText: "#141518"));

    /// <summary>Pro Studio Theme: Midnight Titanium — cool machined slate with steel-azure accents.</summary>
    public static ThemeDefinition MidnightTitanium { get; } = new(
        MidnightTitaniumId,
        "theme.midnight",
        Dark: new ThemePalette(
            IsDark: true,
            Canvas: "#0B0D12",
            Blobs: ["#38BDF8", "#6366F1", "#818CF8"],
            BlobOpacity: 0.06,
            Surface: "#131722",
            SurfaceStrong: "#1B2130",
            Stroke: "#18FFFFFF",
            StrokeHighlight: "#30FFFFFF",
            TextPrimary: "#F1F5F9",
            TextSecondary: "#94A3B8",
            TextMuted: "#64748B",
            AccentStart: "#38BDF8",
            AccentEnd: "#6366F1",
            CardIdle: "#131722",
            HeatEmpty: "#212838",
            Success: "#22C55E",
            Warning: "#F59E0B",
            Freeze: "#38BDF8",
            Rail: "#0E1118",
            RailSelectedText: "#F1F5F9"),
        Light: new ThemePalette(
            IsDark: false,
            Canvas: "#F4F6FA",
            Blobs: ["#0284C7", "#4F46E5", "#6366F1"],
            BlobOpacity: 0.0,
            Surface: "#FFFFFF",
            SurfaceStrong: "#E9EEF5",
            Stroke: "#140F172A",
            StrokeHighlight: "#280F172A",
            TextPrimary: "#0F172A",
            TextSecondary: "#475569",
            TextMuted: "#64748B",
            AccentStart: "#0284C7",
            AccentEnd: "#4F46E5",
            CardIdle: "#FFFFFF",
            HeatEmpty: "#E2E8F0",
            Success: "#16A34A",
            Warning: "#D97706",
            Freeze: "#0284C7",
            Rail: "#EEF2F7",
            RailSelectedText: "#0F172A"));

    /// <summary>Pro Studio Theme: Tokyo Rain — atmospheric nocturnal indigo with cyan and sakura accents.</summary>
    public static ThemeDefinition TokyoRain { get; } = new(
        TokyoRainId,
        "theme.tokyo",
        Dark: new ThemePalette(
            IsDark: true,
            Canvas: "#090B14",
            Blobs: ["#06B6D4", "#EC4899", "#8B5CF6"],
            BlobOpacity: 0.08,
            Surface: "#111526",
            SurfaceStrong: "#181E34",
            Stroke: "#1A94A3B8",
            StrokeHighlight: "#3338BDF8",
            TextPrimary: "#F0F4FF",
            TextSecondary: "#9BA7C9",
            TextMuted: "#6B789E",
            AccentStart: "#06B6D4",
            AccentEnd: "#EC4899",
            CardIdle: "#111526",
            HeatEmpty: "#1E2540",
            Success: "#10B981",
            Warning: "#F59E0B",
            Freeze: "#22D3EE",
            Rail: "#0C0F1C",
            RailSelectedText: "#F0F4FF"),
        Light: null);

    /// <summary>Pro Studio Theme: Nordic Pine — calm Scandinavian forest charcoal &amp; misty pine.</summary>
    public static ThemeDefinition NordicPine { get; } = new(
        NordicPineId,
        "theme.nordic",
        Dark: new ThemePalette(
            IsDark: true,
            Canvas: "#09100E",
            Blobs: ["#059669", "#0D9488", "#10B981"],
            BlobOpacity: 0.06,
            Surface: "#101A17",
            SurfaceStrong: "#172521",
            Stroke: "#18D1FAE5",
            StrokeHighlight: "#30A7F3D0",
            TextPrimary: "#ECFDF5",
            TextSecondary: "#94B3A8",
            TextMuted: "#648378",
            AccentStart: "#059669",
            AccentEnd: "#0D9488",
            CardIdle: "#101A17",
            HeatEmpty: "#1C2E28",
            Success: "#10B981",
            Warning: "#F59E0B",
            Freeze: "#2DD4BF",
            Rail: "#0C1412",
            RailSelectedText: "#ECFDF5"),
        Light: new ThemePalette(
            IsDark: false,
            Canvas: "#F3F6F4",
            Blobs: ["#047857", "#0F766E", "#10B981"],
            BlobOpacity: 0.0,
            Surface: "#FFFFFF",
            SurfaceStrong: "#E6ECE8",
            Stroke: "#14102A20",
            StrokeHighlight: "#28102A20",
            TextPrimary: "#0F241D",
            TextSecondary: "#455E55",
            TextMuted: "#647B73",
            AccentStart: "#047857",
            AccentEnd: "#0F766E",
            CardIdle: "#FFFFFF",
            HeatEmpty: "#DCE5DF",
            Success: "#059669",
            Warning: "#D97706",
            Freeze: "#0D9488",
            Rail: "#EBF0ED",
            RailSelectedText: "#0F241D"));

    /// <summary>Pro Studio Theme: Espresso Gold — warm dark roast obsidian with burnished amber-gold accents.</summary>
    public static ThemeDefinition EspressoGold { get; } = new(
        EspressoGoldId,
        "theme.espresso",
        Dark: new ThemePalette(
            IsDark: true,
            Canvas: "#110D0A",
            Blobs: ["#D97706", "#B45309", "#F59E0B"],
            BlobOpacity: 0.06,
            Surface: "#1B1511",
            SurfaceStrong: "#251D17",
            Stroke: "#1AFDE68A",
            StrokeHighlight: "#33F59E0B",
            TextPrimary: "#FAF5EE",
            TextSecondary: "#B8A695",
            TextMuted: "#847262",
            AccentStart: "#D97706",
            AccentEnd: "#B45309",
            CardIdle: "#1B1511",
            HeatEmpty: "#2D241D",
            Success: "#22C55E",
            Warning: "#F59E0B",
            Freeze: "#38BDF8",
            Rail: "#15100D",
            RailSelectedText: "#FAF5EE"),
        Light: new ThemePalette(
            IsDark: false,
            Canvas: "#F8F5F0",
            Blobs: ["#B45309", "#D97706", "#92400E"],
            BlobOpacity: 0.0,
            Surface: "#FFFFFF",
            SurfaceStrong: "#EFE9DF",
            Stroke: "#14291E15",
            StrokeHighlight: "#28291E15",
            TextPrimary: "#231912",
            TextSecondary: "#615043",
            TextMuted: "#7E6D60",
            AccentStart: "#B45309",
            AccentEnd: "#92400E",
            CardIdle: "#FFFFFF",
            HeatEmpty: "#E6DDD1",
            Success: "#15803D",
            Warning: "#B45309",
            Freeze: "#0284C7",
            Rail: "#F2ECE3",
            RailSelectedText: "#231912"));

    public static IReadOnlyList<ThemeDefinition> All { get; } =
    [
        Obsidian,
        CandyBento,
        NeonNight,
        SoftPastel,
        MacOS,
        MidnightTitanium,
        TokyoRain,
        NordicPine,
        EspressoGold
    ];

    public static ThemeDefinition Find(string? id) =>
        All.FirstOrDefault(t => t.Id == id) ?? Obsidian;
}
