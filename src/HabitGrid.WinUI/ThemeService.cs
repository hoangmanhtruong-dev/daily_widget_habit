using HabitGrid.Core.Domain;
using HabitGrid.Presentation.Theming;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI.ViewManagement;

namespace HabitGrid.WinUI;

/// <summary>
/// Áp dụng theme lúc chạy (03-UI-REBUILD-GLOW2 §8): đổi màu của các brush dùng chung trong <c>Tokens.xaml</c>
/// thay vì thay brush, nên mọi chỗ đang dùng được cập nhật ngay.
/// </summary>
public enum MotionLevel
{
    Full,
    Reduced,
    Off
}

public sealed class ThemeService
{
    private readonly ISettingsStore _settings;
    private readonly UISettings _uiSettings = new();
    private readonly AccessibilitySettings _accessibilitySettings = new();
    private bool _isWindowActive = true;

    public ThemeService(ISettingsStore settings)
    {
        _settings = settings;
    }

    public ThemeDefinition Theme { get; private set; } = Themes.Obsidian;

    /// <summary>
    /// Theme hiển thị thay thế khi theme đã chọn không còn quyền dùng (Plus hết hạn): hiện Obsidian Carbon nhưng vẫn giữ lựa chọn
    /// đã lưu để nâng cấp lại là dùng tiếp (SPEC-V2-10 §5).
    /// </summary>
    public ThemeDefinition? Override { get; set; }

    public ThemeDefinition Effective => Override ?? Theme;

    public ThemeMode Mode { get; private set; } = ThemeMode.Dark;

    public ThemePalette Palette { get; private set; } = Themes.Obsidian.Dark!;

    /// <summary>Phát sau khi bảng màu đổi (nền động, title bar cập nhật theo).</summary>
    public event EventHandler<ThemePalette>? Changed;

    /// <summary>Phát sau khi chế độ compositor thay đổi (true = đang dùng nền đặc fallback).</summary>
    public event EventHandler<bool>? CompositorModeChanged;

    public bool AnimationsEnabled { get; private set; } = true;

    public bool IsHighContrast => _accessibilitySettings.HighContrast;

    public bool AdvancedEffectsEnabled => _uiSettings.AdvancedEffectsEnabled;

    public bool IsWindowActive => _isWindowActive;

    public bool IsTransparencyActive => _isWindowActive && GlassStrength > 0 && AdvancedEffectsEnabled && !IsHighContrast;

    /// <summary>Cấp độ hiệu ứng người dùng chọn (Đầy đủ / Giảm / Tắt).</summary>
    public MotionLevel UserMotionLevel { get; private set; } = MotionLevel.Full;

    /// <summary>Cấp độ hiệu ứng thực tế sau khi tôn trọng prefers-reduced-motion và High Contrast của Windows.</summary>
    public MotionLevel EffectiveMotionLevel => UserMotionLevel switch
    {
        MotionLevel.Off => MotionLevel.Off,
        MotionLevel.Reduced => MotionLevel.Reduced,
        _ => (_uiSettings.AnimationsEnabled && !_accessibilitySettings.HighContrast) ? MotionLevel.Full : MotionLevel.Reduced
    };

    /// <summary>Cường độ kính mờ 0–100 (0 = nền đặc). Lưu ở <c>appearance.glass</c>.</summary>
    public int GlassStrength { get; private set; } = GlassStyle.Default;

    /// <summary>Đặt cường độ kính mờ, lưu và áp ngay (phát <see cref="Changed"/> để cửa sổ đổi nền).</summary>
    public async Task SetGlassAsync(int strength, FrameworkElement? root)
    {
        GlassStrength = GlassStyle.Clamp(strength);
        await _settings.SetAsync(GlassStyle.SettingKey, GlassStrength.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Apply(root);
    }

    /// <summary>Màu nhấn người dùng chọn (#RRGGBB), lưu ngay cả khi hết Plus để nâng cấp lại là dùng tiếp.</summary>
    public string? AccentColor { get; private set; }

    /// <summary>Plus mới được áp màu nhấn tùy chỉnh; Free vẫn thấy màu của theme.</summary>
    public bool AccentAllowed { get; set; }

    public async Task LoadAsync()
    {
        var savedTheme = await _settings.GetAsync(SettingKeys.Theme);
        var savedMode = await _settings.GetAsync(SettingKeys.ThemeMode);

        Theme = Themes.Find(savedTheme);
        Mode = Enum.TryParse<ThemeMode>(savedMode, out var mode)
            ? mode
            : (Theme.Dark is not null ? ThemeMode.Dark : ThemeMode.System);

        ReduceMotionSetting = await _settings.GetAsync(SettingKeys.ReduceMotion) == "1";
        var rawMotion = await _settings.GetAsync(SettingKeys.MotionLevel);
        UserMotionLevel = rawMotion switch
        {
            "off" => MotionLevel.Off,
            "reduced" => MotionLevel.Reduced,
            "full" => MotionLevel.Full,
            _ => ReduceMotionSetting ? MotionLevel.Reduced : MotionLevel.Full
        };
        AnimationsEnabled = EffectiveMotionLevel == MotionLevel.Full;
        AccentColor = AccentColors.Normalize(await _settings.GetAsync(AccentColors.SettingKey));
        GlassStrength = GlassStyle.Parse(await _settings.GetAsync(GlassStyle.SettingKey));
    }

    /// <summary>Đặt (hoặc xóa với null) màu nhấn tùy chỉnh và áp ngay. Trả false nếu mã màu không hợp lệ.</summary>
    public async Task<bool> SetAccentAsync(string? hex, FrameworkElement? root)
    {
        var normalized = AccentColors.Normalize(hex);

        if (hex is not null && normalized is null)
        {
            return false;
        }

        AccentColor = normalized;

        if (normalized is null)
        {
            await _settings.RemoveAsync(AccentColors.SettingKey);
        }
        else
        {
            await _settings.SetAsync(AccentColors.SettingKey, normalized);
        }

        Apply(root);
        return true;
    }

    /// <summary>Đặt cấp độ hiệu ứng (Đầy đủ / Giảm / Tắt) ngay lập tức và lưu cài đặt.</summary>
    public async Task SetMotionLevelAsync(MotionLevel level)
    {
        UserMotionLevel = level;
        ReduceMotionSetting = level != MotionLevel.Full;
        var encoded = level switch
        {
            MotionLevel.Off => "off",
            MotionLevel.Reduced => "reduced",
            _ => "full"
        };
        await _settings.SetAsync(SettingKeys.MotionLevel, encoded);
        await _settings.SetAsync(SettingKeys.ReduceMotion, ReduceMotionSetting ? "1" : "0");
        AnimationsEnabled = EffectiveMotionLevel == MotionLevel.Full;
        Changed?.Invoke(this, Palette);
    }

    /// <summary>Bật/tắt giảm chuyển động ngay lập tức và nhớ lựa chọn.</summary>
    public Task SetReduceMotionAsync(bool reduce) =>
        SetMotionLevelAsync(reduce ? MotionLevel.Reduced : MotionLevel.Full);

    /// <summary>Lựa chọn của người dùng (độc lập với cài đặt hệ thống).</summary>
    public bool ReduceMotionSetting { get; private set; }

    public async Task SetAsync(ThemeDefinition theme, ThemeMode mode, FrameworkElement? root)
    {
        Theme = theme;
        Mode = mode;
        await _settings.SetAsync(SettingKeys.Theme, theme.Id);
        await _settings.SetAsync(SettingKeys.ThemeMode, mode.ToString());
        Apply(root);
    }

    public void Apply(FrameworkElement? root)
    {
        Palette = Effective.Resolve(Mode, SystemIsDark());
        var resources = Application.Current.Resources;

        void Set(string key, string hex)
        {
            if (resources.TryGetValue(key, out var value) && value is SolidColorBrush brush)
            {
                brush.Color = Ui.ParseColor(hex, brush.Color);
            }
        }

        var p = Palette;
        var cleanSurface = p.Surface.TrimStart('#');
        var cleanCanvas = p.Canvas.TrimStart('#');
        var cleanStrong = p.SurfaceStrong.TrimStart('#');
        var surfaceRgb = cleanSurface.Length == 6 ? cleanSurface : (p.IsDark ? "263753" : "FFFFFF");
        var canvasRgb = cleanCanvas.Length == 6 ? cleanCanvas : (p.IsDark ? "141E35" : "F7F6F2");
        var strongRgb = cleanStrong.Length == 6 ? cleanStrong : (p.IsDark ? "354666" : "EFECE6");

        Set("CanvasBrush", p.Canvas);
        Set("SurfaceBrush", p.Surface);
        Set("Surface1Brush", p.Surface);
        Set("Surface2Brush", p.SurfaceStrong);
        Set("ElevatedBrush", Effective.Id switch
        {
            Themes.MacOSId => p.IsDark ? "#1F2126" : "#FFFFFF",
            Themes.ObsidianId => p.IsDark ? p.SurfaceStrong : "#FFFFFF",
            _ => p.IsDark ? p.SurfaceStrong : "#FFFFFF"
        });
        Set("SidebarBrush", p.IsDark ? p.Rail : p.SurfaceStrong);
        Set("InspectorBrush", p.IsDark ? $"#EB{surfaceRgb}" : "#F5F7F6F2");
        Set("PaneGlassBrush", p.IsDark ? $"#EB{surfaceRgb}" : "#F2FFFFFF");
        Set("CardSurfaceBrush", p.Surface);
        Set("CardElevatedBrush", p.SurfaceStrong);
        Set("HeaderGlassBrush", p.IsDark ? $"#D9{canvasRgb}" : "#E6F7F6F2");
        Set("BentoModuleBrush", p.IsDark ? $"#EB{surfaceRgb}" : $"#F5{surfaceRgb}");

        Set("StrokeSubtleBrush", p.Stroke);
        Set("StrokeHighlightBrush", p.StrokeHighlight);
        Set("BorderSubtleBrush", p.Stroke);
        Set("BorderHoverBrush", p.StrokeHighlight);
        Set("MacGroupedDividerBrush", p.Stroke);
        Set("MacSegmentedActiveBrush", Effective.Id == Themes.MacOSId
            ? (p.IsDark ? "#2C2F36" : "#FFFFFF")
            : (p.IsDark ? "#3A3A3F" : "#FFFFFF"));
        Set("HoverOverlayBrush", Effective.Id == Themes.MacOSId
            ? (p.IsDark ? "#0CFFFFFF" : "#F3F4F6")
            : (p.IsDark ? "#0EFFFFFF" : "#0C000000"));
        Set("PressedOverlayBrush", Effective.Id == Themes.MacOSId
            ? (p.IsDark ? "#18FFFFFF" : "#160F172A")
            : (p.IsDark ? "#18FFFFFF" : "#16000000"));
        Set("TextPrimaryBrush", p.TextPrimary);
        Set("TextSecondaryBrush", p.TextSecondary);
        Set("TextMutedBrush", p.TextMuted);
        Set("AccentBrandBrush", p.AccentStart);
        Set("CardIdleBrush", p.CardIdle);
        Set("HeatEmptyBrush", p.HeatEmpty);
        Set("SuccessBrush", p.Success);
        Set("WarningBrush", p.Warning);
        Set("FreezeBrush", p.Freeze);
        Set("RailBrush", p.Rail);
        Set("RailSelectedTextBrush", p.RailSelectedText);

        var hasCustomAccent = AccentAllowed && AccentColor is not null;
        var accentHex = hasCustomAccent ? AccentColor! : p.AccentStart;
        var cleanAccent = accentHex.TrimStart('#');
        if (cleanAccent.Length == 6)
        {
            Set("BorderActiveBrush", $"#40{cleanAccent}");
            var tint = Effective.Id == Themes.MacOSId && !hasCustomAccent
                ? (p.IsDark ? "#280A84FF" : "#E8F0FE")
                : (p.IsDark ? $"#28{cleanAccent}" : $"#1A{cleanAccent}");
            Set("AccentTintBrush", tint);

            var onAccentHex = HabitGradient.ContrastRatio("#FFFFFF", $"#{cleanAccent}") >= 3.5
                ? "#FFFFFF"
                : "#0B1722";
            Set("OnAccentBrush", onAccentHex);
            Set("OnGradientBrush", onAccentHex);
        }

        if (resources.TryGetValue("AccentGradientBrush", out var gradient) && gradient is LinearGradientBrush accent && accent.GradientStops.Count >= 2)
        {
            accent.GradientStops[0].Color = Ui.ParseColor(p.AccentStart);
            accent.GradientStops[1].Color = Ui.ParseColor(p.AccentEnd);
        }

        if (AccentAllowed && AccentColor is { } custom)
        {
            var end = AccentColors.DeriveEnd(custom);
            Set("AccentBrandBrush", custom);

            if (resources.TryGetValue("AccentGradientBrush", out var g2) && g2 is LinearGradientBrush custom2 && custom2.GradientStops.Count >= 2)
            {
                custom2.GradientStops[0].Color = Ui.ParseColor(custom);
                custom2.GradientStops[1].Color = Ui.ParseColor(end);
            }
        }

        ApplyCompositorMode(_isWindowActive);

        // Control hệ thống (TextBox, NumberBox…) theo sáng/tối của bảng màu.
        if (root is not null)
        {
            root.RequestedTheme = p.IsDark ? ElementTheme.Dark : ElementTheme.Light;
        }

        Changed?.Invoke(this, p);
    }

    /// <summary>
    /// Chuyển đổi chế độ kính mờ / nền đặc cho Dock, Mini Timer và Sheet theo trạng thái cửa sổ,
    /// cài đặt độ trong suốt hệ thống (<c>AdvancedEffectsEnabled</c>) và High Contrast.
    /// Khi tắt trong suốt, bật High Contrast hoặc cửa sổ mất tiêu điểm, chuyển về nền đặc <c>SurfaceStrong</c> (<c>#354666</c>) + viền sắc nét.
    /// </summary>
    public void ApplyCompositorMode(bool isWindowActive)
    {
        _isWindowActive = isWindowActive;
        var highContrast = _accessibilitySettings.HighContrast;
        var transparencyAllowed = _uiSettings.AdvancedEffectsEnabled && !highContrast && GlassStrength > 0;
        var useOpaqueFallback = !transparencyAllowed || !isWindowActive;

        AnimationsEnabled = EffectiveMotionLevel == MotionLevel.Full;

        var resources = Application.Current?.Resources;
        if (resources is null)
        {
            CompositorModeChanged?.Invoke(this, useOpaqueFallback);
            return;
        }

        var p = Palette;
        var cleanSurface = p.Surface.TrimStart('#');
        var cleanCanvas = p.Canvas.TrimStart('#');
        var cleanStrong = p.SurfaceStrong.TrimStart('#');
        var surfaceRgb = cleanSurface.Length == 6 ? cleanSurface : (p.IsDark ? "263753" : "FFFFFF");
        var canvasRgb = cleanCanvas.Length == 6 ? cleanCanvas : (p.IsDark ? "141E35" : "F7F6F2");
        var strongRgb = cleanStrong.Length == 6 ? cleanStrong : (p.IsDark ? "354666" : "EFECE6");
        var opaqueSurfaceStrong = $"#FF{strongRgb}";

        void SetAcrylic(string key, string tintHex, double tintOpacity, double luminosityOpacity, string fallbackHex)
        {
            if (resources.TryGetValue(key, out var value) && value is AcrylicBrush acrylic)
            {
                if (useOpaqueFallback)
                {
                    acrylic.AlwaysUseFallback = true;
                    acrylic.TintColor = Ui.ParseColor(opaqueSurfaceStrong, acrylic.TintColor);
                    acrylic.TintOpacity = 1.0;
                    acrylic.TintLuminosityOpacity = 1.0;
                    acrylic.FallbackColor = Ui.ParseColor(opaqueSurfaceStrong, acrylic.FallbackColor);
                }
                else
                {
                    acrylic.AlwaysUseFallback = false;
                    acrylic.TintColor = Ui.ParseColor(tintHex, acrylic.TintColor);
                    acrylic.TintOpacity = tintOpacity;
                    acrylic.TintLuminosityOpacity = luminosityOpacity;
                    acrylic.FallbackColor = Ui.ParseColor(fallbackHex, acrylic.FallbackColor);
                }
            }
        }

        if (p.IsDark)
        {
            SetAcrylic("LiquidGlassBrush", $"#{surfaceRgb}", 0.72, 0.82, $"#EB{surfaceRgb}");
            SetAcrylic("LiquidPaneBrush", $"#{canvasRgb}", 0.78, 0.86, $"#F0{canvasRgb}");
            SetAcrylic("LiquidHeaderBrush", $"#{canvasRgb}", 0.76, 0.85, $"#E8{canvasRgb}");
            SetAcrylic("DockGlassBrush", $"#{strongRgb}", 0.82, 0.88, $"#F2{strongRgb}");
        }
        else
        {
            SetAcrylic("LiquidGlassBrush", $"#{surfaceRgb}", 0.76, 0.86, $"#F2{surfaceRgb}");
            SetAcrylic("LiquidPaneBrush", $"#{canvasRgb}", 0.80, 0.88, $"#F5{canvasRgb}");
            SetAcrylic("LiquidHeaderBrush", $"#{canvasRgb}", 0.78, 0.88, $"#F0{canvasRgb}");
            SetAcrylic("DockGlassBrush", $"#{surfaceRgb}", 0.86, 0.92, $"#F5{surfaceRgb}");
        }

        if (resources.TryGetValue("GlassRimBrush", out var rimVal) && rimVal is LinearGradientBrush glassRim && glassRim.GradientStops.Count >= 2)
        {
            if (highContrast)
            {
                glassRim.GradientStops[0].Color = Ui.ParseColor(p.IsDark ? "#CCFFFFFF" : "#CC000000");
                glassRim.GradientStops[1].Color = Ui.ParseColor(p.IsDark ? "#88FFFFFF" : "#88000000");
            }
            else if (useOpaqueFallback)
            {
                glassRim.GradientStops[0].Color = Ui.ParseColor(p.IsDark ? "#52FFFFFF" : "#3818181B");
                glassRim.GradientStops[1].Color = Ui.ParseColor(p.IsDark ? "#28FFFFFF" : "#2018181B");
            }
            else
            {
                glassRim.GradientStops[0].Color = Ui.ParseColor(p.IsDark ? "#47FFFFFF" : "#3018181B");
                glassRim.GradientStops[1].Color = Ui.ParseColor(p.IsDark ? "#14FFFFFF" : "#1418181B");
            }
        }

        if (resources.TryGetValue("GlassStrokeBrush", out var strokeVal) && strokeVal is LinearGradientBrush glassStroke && glassStroke.GradientStops.Count >= 3)
        {
            if (highContrast)
            {
                glassStroke.GradientStops[0].Color = Ui.ParseColor(p.IsDark ? "#CCFFFFFF" : "#CC000000");
                glassStroke.GradientStops[1].Color = Ui.ParseColor(p.IsDark ? "#99FFFFFF" : "#99000000");
                glassStroke.GradientStops[2].Color = Ui.ParseColor(p.IsDark ? "#80FFFFFF" : "#80000000");
            }
            else if (useOpaqueFallback)
            {
                glassStroke.GradientStops[0].Color = Ui.ParseColor(p.IsDark ? "#52FFFFFF" : "#3818181B");
                glassStroke.GradientStops[1].Color = Ui.ParseColor(p.IsDark ? "#33FFFFFF" : "#2418181B");
                glassStroke.GradientStops[2].Color = Ui.ParseColor(p.IsDark ? "#22FFFFFF" : "#1818181B");
            }
            else
            {
                glassStroke.GradientStops[0].Color = Ui.ParseColor(p.IsDark ? "#47FFFFFF" : "#2818181B");
                glassStroke.GradientStops[1].Color = Ui.ParseColor(p.IsDark ? "#22FFFFFF" : "#1618181B");
                glassStroke.GradientStops[2].Color = Ui.ParseColor(p.IsDark ? "#14FFFFFF" : "#0C18181B");
            }
        }

        var borderHex = highContrast ? (p.IsDark ? "#99FFFFFF" : "#99000000") : p.Stroke;
        if (resources.TryGetValue("StrokeSubtleBrush", out var s1) && s1 is SolidColorBrush b1)
        {
            b1.Color = Ui.ParseColor(borderHex, b1.Color);
        }
        if (resources.TryGetValue("BorderSubtleBrush", out var s2) && s2 is SolidColorBrush b2)
        {
            b2.Color = Ui.ParseColor(borderHex, b2.Color);
        }

        CompositorModeChanged?.Invoke(this, useOpaqueFallback);
    }

    private bool SystemIsDark()
    {
        // Nền hệ thống tối ⇔ màu Background có độ sáng thấp.
        var bg = _uiSettings.GetColorValue(UIColorType.Background);
        return bg.R + bg.G + bg.B < 3 * 128;
    }
}
