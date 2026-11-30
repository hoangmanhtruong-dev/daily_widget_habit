using HabitGrid.Core.Domain;
using HabitGrid.Presentation.Services;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HabitGrid.WinUI;

/// <summary>Hàm trợ giúp cho <c>x:Bind</c> trong XAML: định dạng chữ, màu, hiển thị theo trạng thái.</summary>
public static class Ui
{
    public static ILocalizer Loc => App.Host.Get<ILocalizer>();

    private static readonly Dictionary<string, (string Vi, string En)> FallbackStrings = new(StringComparer.Ordinal)
    {
        ["studio.focusPill.idle"] = ("Tập trung · 25:00", "Focus · 25:00"),
        ["studio.focusBar.title"] = ("Đồng hồ Tập trung", "In-App Focus Timer"),
        ["studio.ambient.title"] = ("Âm thanh nền", "Ambient Mixer"),
        ["studio.ambient.pause"] = ("Tạm dừng âm nền", "Pause Ambient"),
        ["studio.ambient.rain"] = ("Mưa rơi", "Rain"),
        ["studio.ambient.campfire"] = ("Lửa trại", "Campfire"),
        ["studio.ambient.stream"] = ("Suối chảy", "Stream"),
        ["studio.ambient.nightWind"] = ("Gió đêm", "Night Wind"),
        ["studio.ambient.brownNoise"] = ("Brown Noise", "Brown Noise"),
        ["studio.momentum.tooltip"] = ("Điểm Momentum tổng hợp (0–100)", "Overall Momentum Score (0–100)"),
        ["studio.momentum.label"] = ("Momentum", "Momentum"),
        ["studio.inspector.toggle"] = ("Bật/tắt bảng Chi tiết", "Toggle Inspector"),
        ["studio.inspector.title"] = ("Chi tiết nhanh", "Quick Inspector"),
        ["studio.inspector.backfill"] = ("Check-in nhanh 7 ngày", "7-Day Quick Backfill"),
        ["studio.view.compact"] = ("Dòng gọn (Compact)", "Compact Rows"),
        ["studio.view.tile"] = ("Thẻ lưới (Tiles)", "Tile Cards"),
        ["studio.view.matrix"] = ("Bảng ma trận (Matrix)", "Matrix Board"),
        ["todos.title"] = ("Việc nhanh hôm nay", "Quick To-Do Inbox"),
        ["todos.placeholder"] = ("Thêm việc nhanh (+5 xu khi xong)...", "Add a quick task (+5 coins)..."),
        ["repair.banner.title"] = ("Đừng lỡ 2 ngày liên tiếp", "Never Miss Twice"),
        ["repair.banner.message"] = ("{0} vừa lỡ hôm qua — hoàn thành hôm nay hoặc sửa chuỗi ngay!", "{0} missed yesterday — bounce back today or repair streak!"),
        ["repair.banner.action"] = ("Sửa chuỗi", "Repair Streak"),
        ["substeps.title"] = ("Bước con (Checklist)", "Sub-steps"),
        ["substeps.addPlaceholder"] = ("Thêm bước con...", "Add a sub-step..."),
        ["phases.title"] = ("Giai đoạn tiến hóa", "Evolving Phases"),
        ["phases.add"] = ("Thêm giai đoạn", "Add Phase"),
        ["packs.title"] = ("Gói mẫu 1-chạm", "Habit Packs"),
        ["packs.subtitle"] = ("Chọn bộ thói quen khởi tạo nhanh kèm sẵn bước con gợi ý.", "Pick a curated habit pack with ready-made sub-steps."),
        ["packs.apply"] = ("Áp dụng", "Apply"),
        ["matrix.density"] = ("Mật độ ô", "Cell Density"),
        ["matrix.density.compact"] = ("Nhỏ", "Compact"),
        ["matrix.density.medium"] = ("Vừa", "Medium"),
        ["matrix.density.comfortable"] = ("Rộng", "Comfortable"),
        ["editor.isDiscreet"] = ("Thói quen nhạy cảm (ẩn tên khi bật Chế độ Kín đáo)", "Sensitive habit (masked in Discreet Mode)"),
        ["privacy.discreet.toggle"] = ("Chế độ Kín đáo (ẩn tên thói quen nhạy cảm)", "Discreet Mode (mask sensitive habits)"),
        ["privacy.lock.subtitle"] = ("Nhập mã PIN để mở khóa Nhật ký cá nhân.", "Enter your PIN to unlock your private journal."),
        ["privacy.lock.pinPlaceholder"] = ("Nhập mã PIN (4–6 số)", "Enter 4–6 digit PIN"),
        ["privacy.lock.enablePin"] = ("Bật khóa mã PIN", "Enable PIN Lock"),
        ["privacy.lock.disable"] = ("Tắt khóa riêng tư", "Disable Privacy Lock"),
        ["export.csv"] = ("Xuất CSV (Miễn phí)", "Export CSV (Free)"),
        ["export.json"] = ("Xuất JSON (Miễn phí)", "Export JSON (Free)"),
        ["export.done"] = ("Đã xuất thành công: {0}", "Exported successfully: {0}"),
        ["backup.encrypted.export"] = ("Sao lưu mã hóa AES-256 (PRO)", "Encrypted Backup AES-256 (PRO)"),
        ["backup.encrypted.restore"] = ("Khôi phục bản mã hóa (PRO)", "Restore Encrypted (PRO)"),
        ["backup.encrypted.wrongPassword"] = ("Mật khẩu không đúng hoặc tệp sao lưu không hợp lệ.", "Incorrect password or invalid encrypted backup."),
        ["settings.dayStart.title"] = ("Giờ bắt đầu ngày mới", "Day Start Hour"),
        ["settings.dayStart.desc"] = ("Hữu ích cho cú đêm — check-in sau 00:00 vẫn tính cho ngày hôm trước.", "Great for night owls — late check-ins still count for yesterday."),
        ["insights.peakHour.hint"] = ("Khung giờ bạn check-in đều đặn nhất.", "Your most consistent check-in window."),
        ["insights.multiCompare.title"] = ("So sánh đa thói quen (tối đa 4)", "Multi-Habit Comparison (up to 4)"),
        ["plus.compare.feature"] = ("Tính năng", "Feature"),
        ["plus.compare.habits"] = ("Thói quen & Areas", "Habits & Areas"),
        ["plus.compare.matrix"] = ("Bảng Ma trận", "Matrix Board"),
        ["plus.compare.substeps"] = ("Bước con & Tiến hóa", "Sub-steps & Phases"),
        ["plus.compare.focus"] = ("Focus & Âm thanh nền", "Focus & Ambient"),
        ["plus.compare.security"] = ("Sao lưu & Bảo mật", "Backup & Security"),
        ["plus.active"] = ("HabitGrid Pro đang hoạt động", "HabitGrid Pro Active"),
        ["plus.upgrade"] = ("Nâng cấp HabitGrid Pro", "Upgrade to HabitGrid Pro"),
        ["rewards.wallet"] = ("Ví Xu thưởng", "Reward Coins Wallet"),
        ["common.add"] = ("Thêm", "Add"),
        ["common.save"] = ("Lưu", "Save"),
        ["areas.title"] = ("Lĩnh vực", "Areas"),
        ["routines.title"] = ("Routines", "Routines")
    };

    public static string T(string key)
    {
        var text = Loc[key];
        if (!text.StartsWith('['))
        {
            return text;
        }

        if (FallbackStrings.TryGetValue(key, out var fb))
        {
            return Loc.Language == "vi" ? fb.Vi : fb.En;
        }

        return text;
    }

    public static Color ParseColor(string? hex, Color fallback = default)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return fallback;
        }

        var s = hex.TrimStart('#');
        if (!uint.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out var v))
        {
            return fallback;
        }

        return s.Length switch
        {
            6 => Color.FromArgb(255, (byte)(v >> 16), (byte)(v >> 8), (byte)v),
            8 => Color.FromArgb((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v),
            _ => fallback
        };
    }

    private static readonly Dictionary<string, SolidColorBrush> BrushCache = new(StringComparer.OrdinalIgnoreCase);

    public static SolidColorBrush Brush(string? hex) => BrushWithAlpha(hex, 255);

    public static SolidColorBrush BrushWithAlpha(string? hex, byte alpha)
    {
        var key = $"{alpha:X2}:{hex ?? "gray"}";
        if (BrushCache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var c = ParseColor(hex, Colors.Gray);
        var brush = new SolidColorBrush(Color.FromArgb(alpha == 255 ? c.A : alpha, c.R, c.G, c.B));
        BrushCache[key] = brush;
        return brush;
    }

    /// <summary>Nền nhạt (22% độ đậm) của màu thói quen, dùng làm nền icon (có cache brush).</summary>
    public static SolidColorBrush SoftBrush(string? hex) => BrushWithAlpha(hex, 56);

    public static string GroupTitle(TimeOfDay time) => time switch
    {
        TimeOfDay.Morning => T("group.morning"),
        TimeOfDay.Afternoon => T("group.afternoon"),
        TimeOfDay.Evening => T("group.evening"),
        _ => T("group.anytime")
    };

    public static string StreakText(int streak, StreakUnit unit) => unit switch
    {
        StreakUnit.Week => Loc.Plural(streak, "streak.week", "streak.weeks"),
        StreakUnit.Month => Loc.Plural(streak, "streak.month", "streak.months"),
        StreakUnit.Window => Loc.Plural(streak, "streak.window", "streak.windows"),
        _ => Loc.FormatDays(streak)
    };

    /// <summary>Dòng phụ dưới tên thói quen: tiến độ (đếm/thời lượng) hoặc streak.</summary>
    public static string SubText(HabitKind kind, int value, int target, string? unit, int streak, StreakUnit streakUnit, bool atRisk)
    {
        var parts = new List<string>();

        if (kind is HabitKind.Count or HabitKind.Duration)
        {
            var label = kind == HabitKind.Duration ? "min" : unit ?? string.Empty;
            parts.Add(Loc.Format("today.progressUnit", value, target, label).Trim());
        }

        if (kind == HabitKind.Quit)
        {
            parts.Add(Loc.Plural(streak, "quit.clean.one", "quit.clean"));
        }
        else if (streak > 0)
        {
            parts.Add("🔥 " + StreakText(streak, streakUnit));
        }

        if (atRisk)
        {
            parts.Add(T("streak.atRisk"));
        }

        return string.Join(" · ", parts);
    }

    public static string Progress(int done, int total) => Loc.Format("today.progress", done, total);

    public static Visibility Show(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility ShowWhenAny(int count) => count > 0 ? Visibility.Visible : Visibility.Collapsed;

    public static string Greeting(DateTime now, string? userName = null)
    {
        var baseGreeting = now.Hour switch
        {
            < 12 => T("today.greeting.morning"),
            < 18 => T("today.greeting.afternoon"),
            _ => T("today.greeting.evening")
        };

        var clean = userName?.Trim();
        return string.IsNullOrEmpty(clean) ? baseGreeting : $"{baseGreeting}, {clean}";
    }

    public static string LongDate(DateOnly day) =>
        day.ToDateTime(TimeOnly.MinValue).ToString("dddd, d MMMM", CurrentCulture);

    /// <summary>Icon hiển thị: emoji dùng nguyên; icon Fluent của v1 được ánh xạ sang emoji gần nghĩa.</summary>
    public static string IconText(string icon)
    {
        if (icon.StartsWith("emoji:", StringComparison.Ordinal))
        {
            return icon["emoji:".Length..];
        }

        var key = icon.StartsWith("fluent:", StringComparison.Ordinal) ? icon["fluent:".Length..] : icon;

        return key switch
        {
            _ when key.StartsWith("Drop", StringComparison.OrdinalIgnoreCase) => "💧",
            _ when key.StartsWith("Book", StringComparison.OrdinalIgnoreCase) => "📚",
            _ when key.StartsWith("Dumbbell", StringComparison.OrdinalIgnoreCase) => "🏋️",
            _ when key.StartsWith("Heart", StringComparison.OrdinalIgnoreCase) => "❤️",
            _ when key.StartsWith("Sleep", StringComparison.OrdinalIgnoreCase) => "😴",
            _ when key.StartsWith("Run", StringComparison.OrdinalIgnoreCase) => "🏃",
            _ => "✨"
        };
    }

    /// <summary>Chữ nhỏ trong vòng check-in của loại đếm/thời lượng ("3/8"); rỗng với loại khác.</summary>
    public static string RingLabel(HabitKind kind, int value, int target) =>
        kind is HabitKind.Count or HabitKind.Duration && value > 0 ? $"{value}/{target}" : string.Empty;

    /// <summary>Dòng phụ trong danh sách thói quen: streak và tỷ lệ 30 ngày.</summary>
    public static string HabitSubText(int streak, StreakUnit unit, int? rate30)
    {
        var parts = new List<string>();
        if (streak > 0)
        {
            parts.Add("🔥 " + StreakText(streak, unit));
        }

        if (rate30 is { } rate)
        {
            parts.Add(Loc.Format("habits.rate30", rate));
        }

        return string.Join(" · ", parts);
    }

    public static string TopicEmoji(Presentation.Templates.HabitTopic topic) => topic switch
    {
        Presentation.Templates.HabitTopic.Study => "📚",
        Presentation.Templates.HabitTopic.Health => "🍎",
        Presentation.Templates.HabitTopic.Fitness => "💪",
        Presentation.Templates.HabitTopic.Mind => "🧘",
        Presentation.Templates.HabitTopic.Creative => "🎨",
        Presentation.Templates.HabitTopic.Work => "💼",
        Presentation.Templates.HabitTopic.Home => "🏠",
        _ => "🚭"
    };

    public static string TopicTitle(Presentation.Templates.HabitTopic topic) =>
        T($"topic.{topic.ToString().ToLowerInvariant()}");

    /// <summary>Gradient chéo của một thói quen; <paramref name="opacity"/> dùng cho viền/nền nhạt.</summary>
    public static LinearGradientBrush GradientBrush(GradientStops stops, double opacity = 1)
    {
        var brush = new LinearGradientBrush { StartPoint = new Windows.Foundation.Point(0, 0), EndPoint = new Windows.Foundation.Point(1, 1), Opacity = opacity };
        brush.GradientStops.Add(new GradientStop { Color = ParseColor(stops.Start), Offset = 0 });
        brush.GradientStops.Add(new GradientStop { Color = ParseColor(stops.End), Offset = 1 });
        return brush;
    }

    /// <summary>Văn hoá theo ngôn ngữ đang dùng (định dạng ngày).</summary>
    public static System.Globalization.CultureInfo CurrentCulture =>
        System.Globalization.CultureInfo.GetCultureInfo(Loc.Language);
}
