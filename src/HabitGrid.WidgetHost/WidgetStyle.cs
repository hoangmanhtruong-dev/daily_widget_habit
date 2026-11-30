using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using HabitGrid.Core.Domain;
using HabitGrid.Data;

namespace HabitGrid.WidgetHost;

/// <summary>
/// Bộ token thị giác Graphite Teal &amp; Warm Paper Bento 6.0 dùng chung cho toàn bộ Desktop Widgets
/// (Today List, Dynamic Island Hub, Focus Timer, Pro Widgets) cùng hiệu ứng spring bounce,
/// tự động fallback sang bề mặt đặc khi bật High Contrast hoặc tắt Transparency trong Windows.
/// </summary>
internal static class WidgetStyle
{
    private const string PersonalizeRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    // Graphite Teal Accent (#94F5D3 -> #2DD4BF) + Dark Ink (#0B1722) trên pill đặc
    public static readonly Color AccentMint = Color.FromRgb(0x94, 0xF5, 0xD3);      // #94F5D3
    public static readonly Color AccentTeal = Color.FromRgb(0x2D, 0xD4, 0xBF);      // #2DD4BF
    public static readonly Color TealLight = Color.FromRgb(0x0D, 0x94, 0x88);       // #0D9488 (crisp contrast trên Warm Paper)
    public static readonly Color OnAccent = Color.FromRgb(0x0B, 0x17, 0x22);        // #0B1722

    public static readonly Color Emerald = AccentTeal;                               // #2DD4BF
    public static readonly Color EmeraldBright = AccentMint;                         // #94F5D3
    public static readonly Color Sky = Color.FromRgb(0x38, 0xBD, 0xF8);              // #38BDF8
    public static readonly Color SkyBright = Color.FromRgb(0x38, 0xBD, 0xF8);        // #38BDF8
    public static readonly Color Teal = AccentTeal;                                  // #2DD4BF
    public static readonly Color Amber = Color.FromRgb(0xFB, 0xBF, 0x24);            // #FBBF24
    public static readonly Color Blue = Color.FromRgb(0x3B, 0x82, 0xF6);             // #3B82F6
    public static readonly Color Danger = Color.FromRgb(0xEF, 0x44, 0x44);           // #EF4444
    public static readonly Color SlateMuted = Color.FromRgb(0x90, 0xA2, 0xBD);       // #90A2BD

    // Graphite Teal Dark surfaces (#EE141E35 -> #EB0F172A, opaque fallback #FF141E35 -> #FF0F172A)
    public static readonly Color GlassSurfaceDarkTop = Color.FromArgb(0xEE, 0x14, 0x1E, 0x35);
    public static readonly Color GlassSurfaceDarkBottom = Color.FromArgb(0xEB, 0x0F, 0x17, 0x2A);
    public static readonly Color OpaqueSurfaceDarkTop = Color.FromArgb(0xFF, 0x14, 0x1E, 0x35);
    public static readonly Color OpaqueSurfaceDarkBottom = Color.FromArgb(0xFF, 0x0F, 0x17, 0x2A);

    // Warm Paper 6.0 Light surfaces (#F6F7F6F2 -> #F2EFECE6, opaque fallback #FFF7F6F2 -> #FFEFECE6)
    public static readonly Color GlassSurfaceLightTop = Color.FromArgb(0xF6, 0xF7, 0xF6, 0xF2);
    public static readonly Color GlassSurfaceLightBottom = Color.FromArgb(0xF2, 0xEF, 0xEC, 0xE6);
    public static readonly Color OpaqueSurfaceLightTop = Color.FromArgb(0xFF, 0xF7, 0xF6, 0xF2);
    public static readonly Color OpaqueSurfaceLightBottom = Color.FromArgb(0xFF, 0xEF, 0xEC, 0xE6);

    // Dock / Glass & Top Rim (#EA354666 + #3DFFFFFF top rim)
    public static readonly Color DockGlassDark = Color.FromArgb(0xEA, 0x35, 0x46, 0x66);
    public static readonly Color OpaqueDockDark = Color.FromArgb(0xFF, 0x35, 0x46, 0x66);
    public static readonly Color GlassRimDark = Color.FromArgb(0x3D, 0xFF, 0xFF, 0xFF);
    public static readonly Color GlassRimBottomDark = Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF);
    public static readonly Color OpaqueRimDark = Color.FromArgb(0xFF, 0x4D, 0x63, 0x88);
    public static readonly Color GlassRimLight = Color.FromArgb(0x24, 0x0F, 0x17, 0x2A);
    public static readonly Color OpaqueRimLight = Color.FromArgb(0xFF, 0xB8, 0xB2, 0xA6);

    // Cards Dark (#F0263753 / #1E2E4A; opaque fallback #FF263753 / #FF1E2E4A)
    public static readonly Color CardFillDark = Color.FromArgb(0xF0, 0x26, 0x37, 0x53);
    public static readonly Color OpaqueCardDark = Color.FromArgb(0xFF, 0x26, 0x37, 0x53);
    public static readonly Color CardElevatedDark = Color.FromArgb(0xF0, 0x1E, 0x2E, 0x4A);
    public static readonly Color OpaqueCardElevatedDark = Color.FromArgb(0xFF, 0x1E, 0x2E, 0x4A);
    public static readonly Color CardHoverDark = Color.FromArgb(0xF2, 0x35, 0x46, 0x66);
    public static readonly Color OpaqueCardHoverDark = Color.FromArgb(0xFF, 0x35, 0x46, 0x66);
    public static readonly Color CardBorderDark = Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF);
    public static readonly Color OpaqueCardBorderDark = Color.FromArgb(0xFF, 0x41, 0x55, 0x77);

    // Cards Light (Warm Paper)
    public static readonly Color CardFillLight = Color.FromArgb(0xE8, 0xFF, 0xFE, 0xFA);
    public static readonly Color OpaqueCardLight = Color.FromArgb(0xFF, 0xFF, 0xFE, 0xFA);
    public static readonly Color CardElevatedLight = Color.FromArgb(0xDC, 0xEA, 0xE6, 0xDD);
    public static readonly Color OpaqueCardElevatedLight = Color.FromArgb(0xFF, 0xEA, 0xE6, 0xDD);
    public static readonly Color CardHoverLight = Color.FromArgb(0xF5, 0xFF, 0xFF, 0xFF);
    public static readonly Color OpaqueCardHoverLight = Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF);
    public static readonly Color CardBorderLight = Color.FromArgb(0x1E, 0x0F, 0x17, 0x2A);
    public static readonly Color OpaqueCardBorderLight = Color.FromArgb(0xFF, 0xC4, 0xBE, 0xB2);

    // WCAG AA high-contrast typography (>= 4.5:1 trên #141E35/#263753/#354666 và Warm Paper #F7F6F2)
    public static readonly Color TextPrimaryDark = Color.FromRgb(0xF4, 0xF7, 0xFB);   // #F4F7FB
    public static readonly Color TextSecondaryDark = Color.FromRgb(0xB8, 0xC7, 0xE0); // #B8C7E0 (>5.5:1 trên #354666)
    public static readonly Color TextDoneDark = Color.FromRgb(0xA6, 0xB8, 0xD4);      // #A6B8D4 (>=4.5:1 trên #354666)

    public static readonly Color TextPrimaryLight = Color.FromRgb(0x0F, 0x17, 0x2A);  // >14:1 trên #EFECE6
    public static readonly Color TextSecondaryLight = Color.FromRgb(0x47, 0x55, 0x69); // >6.3:1 trên #EFECE6
    public static readonly Color TextDoneLight = Color.FromRgb(0x52, 0x60, 0x75);      // >5.2:1 trên #EFECE6

    public static bool IsHighContrast => SystemParameters.HighContrast;

    public static bool IsTransparencyDisabled()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(PersonalizeRegistryPath);
            return key?.GetValue("EnableTransparency") is int enabled && enabled == 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>True khi Windows bật High Contrast hoặc tắt hiệu ứng trong suốt (EnableTransparency == 0).</summary>
    public static bool UseOpaqueFallback => IsHighContrast || IsTransparencyDisabled();

    public static Color ResolveSurfaceColor(Color translucent) =>
        UseOpaqueFallback ? Color.FromArgb(0xFF, translucent.R, translucent.G, translucent.B) : translucent;

    public static Color SurfaceTop(bool dark) =>
        dark
            ? (UseOpaqueFallback ? OpaqueSurfaceDarkTop : GlassSurfaceDarkTop)
            : (UseOpaqueFallback ? OpaqueSurfaceLightTop : GlassSurfaceLightTop);

    public static Color SurfaceBottom(bool dark) =>
        dark
            ? (UseOpaqueFallback ? OpaqueSurfaceDarkBottom : GlassSurfaceDarkBottom)
            : (UseOpaqueFallback ? OpaqueSurfaceLightBottom : GlassSurfaceLightBottom);

    public static Color DockGlassColor(bool dark) =>
        dark
            ? (UseOpaqueFallback ? OpaqueDockDark : DockGlassDark)
            : (UseOpaqueFallback ? OpaqueCardElevatedLight : CardElevatedLight);

    /// <summary>Che kín tên thói quen nhạy cảm khi bật Discreet Mode (ví dụ "Thiền sáng" -> "T••• s•••").</summary>
    public static string MaskName(string name, bool isDiscreetHabit, bool globalDiscreet)
    {
        if ((!globalDiscreet && !isDiscreetHabit) || string.IsNullOrWhiteSpace(name))
        {
            return name;
        }

        var words = name.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return "•••";
        }

        var masked = new string[Math.Min(words.Length, 3)];
        for (var i = 0; i < masked.Length; i++)
        {
            var word = words[i];
            var first = StringInfo.GetNextTextElement(word, 0);
            masked[i] = first + "•••";
        }

        return string.Join(' ', masked);
    }

    public static LinearGradientBrush AccentGradient() =>
        Freeze(new LinearGradientBrush(AccentMint, AccentTeal, new Point(0, 0), new Point(1, 0)));

    public static LinearGradientBrush AccentSoftGradient(byte alpha = 0x36) =>
        Freeze(new LinearGradientBrush(
            Color.FromArgb(alpha, AccentMint.R, AccentMint.G, AccentMint.B),
            Color.FromArgb(alpha, AccentTeal.R, AccentTeal.G, AccentTeal.B),
            new Point(0, 0),
            new Point(1, 0)));

    public static SolidColorBrush AccentBorderBrush(byte alpha = 0x66) =>
        Brush(Color.FromArgb(alpha, AccentTeal.R, AccentTeal.G, AccentTeal.B));

    public static LinearGradientBrush FocusBreakGradient() =>
        Freeze(new LinearGradientBrush(Sky, AccentTeal, new Point(0, 0), new Point(1, 0)));

    public static LinearGradientBrush SurfaceGradient(bool dark) =>
        Freeze(new LinearGradientBrush(
            SurfaceTop(dark),
            SurfaceBottom(dark),
            new Point(0, 0),
            new Point(0, 1)));

    public static Brush SurfaceRimBrush(bool dark)
    {
        if (dark)
        {
            return UseOpaqueFallback
                ? Brush(OpaqueRimDark)
                : Freeze(new LinearGradientBrush(GlassRimDark, GlassRimBottomDark, new Point(0, 0), new Point(0, 1)));
        }

        return Brush(UseOpaqueFallback ? OpaqueRimLight : GlassRimLight);
    }

    public static SolidColorBrush CardFillBrush(bool dark) =>
        Brush(dark
            ? (UseOpaqueFallback ? OpaqueCardDark : CardFillDark)
            : (UseOpaqueFallback ? OpaqueCardLight : CardFillLight));

    public static SolidColorBrush CardElevatedBrush(bool dark) =>
        Brush(dark
            ? (UseOpaqueFallback ? OpaqueCardElevatedDark : CardElevatedDark)
            : (UseOpaqueFallback ? OpaqueCardElevatedLight : CardElevatedLight));

    public static SolidColorBrush CardHoverBrush(bool dark) =>
        Brush(dark
            ? (UseOpaqueFallback ? OpaqueCardHoverDark : CardHoverDark)
            : (UseOpaqueFallback ? OpaqueCardHoverLight : CardHoverLight));

    public static SolidColorBrush CardBorderBrush(bool dark) =>
        Brush(dark
            ? (UseOpaqueFallback ? OpaqueCardBorderDark : CardBorderDark)
            : (UseOpaqueFallback ? OpaqueCardBorderLight : CardBorderLight));

    public static SolidColorBrush GlassControlFillBrush(bool dark) =>
        Brush(DockGlassColor(dark));

    public static SolidColorBrush TrackBrush(bool dark) =>
        Brush(dark
            ? (UseOpaqueFallback ? Color.FromRgb(0x2E, 0x40, 0x5E) : Color.FromArgb(0xB0, 0x2E, 0x40, 0x5E))
            : (UseOpaqueFallback ? OpaqueCardElevatedLight : Color.FromArgb(0x24, 0x0F, 0x17, 0x2A)));

    public static SolidColorBrush Brush(Color color) => Freeze(new SolidColorBrush(color));

    public static string ExtractEmoji(string? icon)
    {
        if (string.IsNullOrWhiteSpace(icon))
        {
            return "✨";
        }

        return icon.StartsWith(HabitIcon.EmojiPrefix, StringComparison.Ordinal)
            ? icon[HabitIcon.EmojiPrefix.Length..]
            : "✨";
    }

    /// <summary>Hiệu ứng nảy lò xo nhẹ khi bấm check-in hoặc nút bấm widget (tôn trọng cài đặt giảm chuyển động).</summary>
    public static void PlayBounce(UIElement element, double dipScale = 0.95)
    {
        if (!ExtraWidgetWindow.Animations)
        {
            return;
        }

        element.RenderTransformOrigin = new Point(0.5, 0.5);
        if (element.RenderTransform is not ScaleTransform scale)
        {
            scale = new ScaleTransform(1, 1);
            element.RenderTransform = scale;
        }

        var anim = new DoubleAnimationUsingKeyFrames();
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(dipScale, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(65)), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(1.03, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(150)), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(220)), new QuadraticEase { EasingMode = EasingMode.EaseOut }));

        scale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
    }

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        if (freezable.CanFreeze)
        {
            freezable.Freeze();
        }

        return freezable;
    }
}

/// <summary>
/// Trình phát âm thanh xúc giác nhẹ cho WidgetHost: đọc cùng cài đặt âm thanh với app chính
/// (<c>v4.audio.muted</c>, <c>sound.effects</c>, <c>v4.audio.volume</c>, <c>v4.audio.soundpack</c>)
/// và tổng hợp trực tiếp trong RAM qua <see cref="TactileAudioSynthesizer"/>.
/// </summary>
internal sealed class WidgetAudio
{
    [DllImport("winmm.dll", EntryPoint = "PlaySoundW", SetLastError = true)]
    private static extern bool PlaySound(IntPtr ptrToSound, IntPtr hmod, uint fdwSound);

    private const uint SndAsync = 0x0001;
    private const uint SndNoDefault = 0x0002;
    private const uint SndMemory = 0x0004;

    private readonly ISettingsStore _settings;
    private readonly object _gate = new();
    private GCHandle _pinnedWav;
    private bool _muted;
    private double _volume = 0.75;
    private SoundPackProfile _pack = SoundPackProfile.Mechanical;
    private byte[]? _checkInWav;
    private byte[]? _celebrateWav;
    private byte[]? _incrementWav;
    private byte[]? _popWav;

    public WidgetAudio(ISettingsStore settings)
    {
        _settings = settings;
        RebuildBuffers();
    }

    public async Task ReloadAsync()
    {
        try
        {
            var rawMuted = await _settings.GetAsync("v4.audio.muted");
            var rawEffects = await _settings.GetAsync(SettingKeys.SoundEffects);
            var muted = string.Equals(rawMuted, "1", StringComparison.Ordinal) ||
                        string.Equals(rawEffects, "0", StringComparison.Ordinal) ||
                        string.Equals(rawEffects, "false", StringComparison.OrdinalIgnoreCase);

            var rawVolume = await _settings.GetAsync("v4.audio.volume");
            var volume = double.TryParse(rawVolume, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                ? Math.Clamp(parsed, 0.0, 1.0)
                : 0.75;

            var rawPack = await _settings.GetAsync("v4.audio.soundpack");
            var pack = rawPack?.ToLowerInvariant() switch
            {
                "zen" => SoundPackProfile.Zen,
                "cyber" => SoundPackProfile.Cyber,
                _ => SoundPackProfile.Mechanical
            };

            lock (_gate)
            {
                var changed = Math.Abs(_volume - volume) > 0.01 || _pack != pack;
                _muted = muted;
                _volume = volume;
                _pack = pack;
                if (changed)
                {
                    RebuildBuffers();
                }
            }
        }
        catch (Exception)
        {
            // Giữ cấu hình cũ nếu CSDL tạm bận.
        }
    }

    public void Play(SoundCueKind cue)
    {
        byte[]? wav;
        lock (_gate)
        {
            if (_muted || _volume <= 0.001)
            {
                return;
            }

            wav = cue switch
            {
                SoundCueKind.Celebrate => _celebrateWav,
                SoundCueKind.Increment => _incrementWav,
                SoundCueKind.Pop => _popWav,
                _ => _checkInWav
            };
        }

        if (wav is not { Length: > 0 })
        {
            return;
        }

        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                lock (_gate)
                {
                    PlaySound(IntPtr.Zero, IntPtr.Zero, 0);
                    if (_pinnedWav.IsAllocated)
                    {
                        _pinnedWav.Free();
                    }

                    _pinnedWav = GCHandle.Alloc(wav, GCHandleType.Pinned);
                    PlaySound(_pinnedWav.AddrOfPinnedObject(), IntPtr.Zero, SndAsync | SndMemory | SndNoDefault);
                }
            }
            catch (Exception)
            {
                // An toàn trên máy không có thiết bị âm thanh hoặc chạy CI headless.
            }
        });
    }

    private void RebuildBuffers()
    {
        try
        {
            _checkInWav = TactileAudioSynthesizer.SynthesizeWav(_pack, SoundCueKind.CheckIn, _volume);
            _celebrateWav = TactileAudioSynthesizer.SynthesizeWav(_pack, SoundCueKind.Celebrate, _volume);
            _incrementWav = TactileAudioSynthesizer.SynthesizeWav(_pack, SoundCueKind.Increment, _volume);
            _popWav = TactileAudioSynthesizer.SynthesizeWav(_pack, SoundCueKind.Pop, _volume);
        }
        catch (Exception)
        {
            // Bỏ qua nếu không tổng hợp được.
        }
    }
}
