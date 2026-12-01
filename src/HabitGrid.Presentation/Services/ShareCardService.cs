using System.Globalization;
using System.Net;
using System.Text;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Goals;
using HabitGrid.Core.Domain.Moments;
using HabitGrid.Presentation.ViewModels;
using IDayProvider = HabitGrid.Core.Services.IDayProvider;

namespace HabitGrid.Presentation.Services;

/// <summary>Dữ liệu một thẻ chia sẻ kiểu photobooth (dải dọc 4 ô: ảnh, chuỗi, lưới 12 tuần, Buddy).</summary>
public sealed record ShareCard(
    string HabitName,
    string Icon,
    string ColorHue,
    int Streak,
    int BestStreak,
    StreakUnit StreakUnit,
    int? Rate30,
    HeatmapData Heatmap,
    int Level,
    BuddyStage Stage,
    string BuddyName,
    string? PhotoPath,
    DateOnly Day,
    ShareFrame Frame,
    bool ShowWatermark,
    ShareLayout Layout = ShareLayout.Single,
    IReadOnlyList<string>? StripPhotos = null,
    double HabitStrength = 0);

/// <summary>Kết quả dựng thẻ xã hội Obsidian Bento kèm nội dung SVG sắc nét.</summary>
public sealed record ObsidianShareCardRender(ShareCard Card, string Svg);

/// <summary>
/// Dựng thẻ chia sẻ. Không đăng lên mạng xã hội nào: người dùng tự lưu/sao chép ảnh rồi đăng (không cần mật khẩu tài khoản khác).
/// Free: 2 khung và có logo HabitGrid nhỏ; Plus: mọi khung và tắt được logo.
/// </summary>
public sealed class ShareCardService
{
    public const int HeatmapWeeks = 12;

    /// <summary>Khung thẻ Obsidian Bento v6.0 (Carbon #0A0B0E, viền bạc 1px, chữ trắng lạnh).</summary>
    public static ShareFrame ObsidianStudioFrame { get; } = new(
        Id: "obsidian-studio",
        NameKey: "theme.obsidian",
        BackgroundStart: "#0A0B0E",
        BackgroundEnd: "#12141A",
        Ink: "#F4F5F7",
        Panel: "#181B23",
        IsFree: true,
        Sticker: "✦");

    private readonly IHabitRepository _habits;
    private readonly IDayLogRepository _logs;
    private readonly IProfileRepository _profile;
    private readonly IEntitlements _entitlements;
    private readonly IDayProvider _days;
    private readonly MomentStore? _moments;
    private readonly IStreakCalculator _streaks;
    private readonly IStatsCalculator _stats;

    public ShareCardService(
        IHabitRepository habits,
        IDayLogRepository logs,
        IProfileRepository profile,
        IEntitlements entitlements,
        IDayProvider days,
        MomentStore? moments = null,
        IStreakCalculator? streaks = null,
        IStatsCalculator? stats = null)
    {
        _habits = habits ?? throw new ArgumentNullException(nameof(habits));
        _logs = logs ?? throw new ArgumentNullException(nameof(logs));
        _profile = profile ?? throw new ArgumentNullException(nameof(profile));
        _entitlements = entitlements ?? throw new ArgumentNullException(nameof(entitlements));
        _days = days ?? throw new ArgumentNullException(nameof(days));
        _moments = moments;
        _streaks = streaks ?? new StreakCalculator();
        _stats = stats ?? new StatsCalculator();
    }

    public bool IsPlus => _entitlements.IsPlus;

    public bool CanUse(ShareFrame frame) => ShareFrames.CanUse(frame, IsPlus);

    /// <param name="frameId">Khung muốn dùng; khung của Plus khi đang Free thì dùng khung mặc định.</param>
    /// <param name="hideWatermark">Chỉ có tác dụng với Plus.</param>
    /// <param name="photoPath">Ảnh chọn riêng; null thì lấy ảnh khoảnh khắc mới nhất của thói quen (nếu có).</param>
    /// <param name="layout">Dải 4 ảnh chỉ cho Plus và cần ≥ 2 ảnh ở các ngày khác nhau; nếu không đủ điều kiện thì tự dùng một ảnh.</param>
    public async Task<ShareCard?> BuildAsync(Guid habitId, string? frameId = null, bool hideWatermark = false, string? photoPath = null, ShareLayout layout = ShareLayout.Single)
    {
        if (await _habits.GetByIdAsync(habitId) is not { DeletedAt: null } habit)
        {
            return null;
        }

        var today = _days.GetToday();
        var logs = await _logs.GetAllForHabitAsync(habitId);
        var streak = _streaks.Calculate(habit, logs, today);
        var rate = _stats.CompletionRate(habit, logs, today.AddDays(-29), today);
        var profile = await _profile.GetAsync();
        var frame = ShareFrames.Find(frameId);

        if (!CanUse(frame))
        {
            frame = ShareFrames.Default;
        }

        var photo = photoPath ?? _moments?.ForHabit(habitId).FirstOrDefault()?.Path;
        IReadOnlyList<string>? strip = null;

        if (layout == ShareLayout.Strip4 && ShareLayouts.CanUse(layout, IsPlus) && _moments is not null)
        {
            var picked = ShareLayouts.PickStrip(_moments.ForHabit(habitId).Where(m => File.Exists(m.Path)));

            if (picked.Count >= ShareLayouts.StripMinPhotos)
            {
                strip = picked.Select(m => m.Path).ToList();
            }
        }

        var strength = Math.Round(GoalProgressCalculator.ComputeHabitStrength(habit, logs, today), 1);

        return new ShareCard(
            habit.Name,
            habit.Icon.Value,
            habit.ColorHue,
            streak.Current,
            streak.Best,
            streak.Unit,
            rate is { } r ? (int)Math.Round(r * 100) : null,
            HeatmapBuilder.Build(habit, logs, today, HeatmapWeeks),
            profile.Level,
            BuddyViewModel.StageFor(profile.Level),
            profile.BuddyName,
            photo is not null && File.Exists(photo) ? photo : null,
            today,
            frame,
            ShowWatermark: !(IsPlus && hideWatermark),
            Layout: strip is null ? ShareLayout.Single : ShareLayout.Strip4,
            StripPhotos: strip,
            HabitStrength: strength);
    }

    /// <summary>Dựng thẻ chia sẻ xã hội phong cách Obsidian Bento v6.0 kèm SVG sẵn sàng xuất ảnh.</summary>
    public async Task<ObsidianShareCardRender?> BuildObsidianBentoCardAsync(Guid habitId, bool hideWatermark = false)
    {
        var baseCard = await BuildAsync(habitId, frameId: null, hideWatermark: hideWatermark);
        if (baseCard is null)
        {
            return null;
        }

        var obsidianCard = baseCard with { Frame = ObsidianStudioFrame };
        var svg = RenderObsidianBentoSvg(obsidianCard);
        return new ObsidianShareCardRender(obsidianCard, svg);
    }

    /// <summary>
    /// Xuất SVG thẻ xã hội **Obsidian Bento** (640×400): nền Obsidian Carbon <c>#0A0B0E</c>,
    /// khung viền bạc 1px, vòng tiến độ 30 ngày, điểm Habit Strength, mini-heatmap 12 tuần và chân trang <c>HabitGrid Studio</c>.
    /// </summary>
    public static string RenderObsidianBentoSvg(ShareCard card)
    {
        ArgumentNullException.ThrowIfNull(card);

        var accent = NormalizeHex(card.ColorHue, "#10B981");
        var rate = Math.Clamp(card.Rate30 ?? (int)Math.Round(card.HabitStrength), 0, 100);
        var strength = Math.Clamp(Math.Round(card.HabitStrength, 1), 0, 100);

        const double radius = 38.0;
        var circumference = 2.0 * Math.PI * radius;
        var dashOffset = circumference * (1.0 - (rate / 100.0));

        var sb = new StringBuilder(2048);
        sb.AppendLine("""<svg xmlns="http://www.w3.org/2000/svg" width="640" height="400" viewBox="0 0 640 400" fill="none">""");
        sb.AppendLine("  <defs>");
        sb.AppendLine($"""    <linearGradient id="accentGrad" x1="0" y1="0" x2="1" y2="1"><stop offset="0%" stop-color="{accent}"/><stop offset="100%" stop-color="#0EA5E9"/></linearGradient>""");
        sb.AppendLine("  </defs>");

        // Obsidian Carbon canvas + 1px silver frame
        sb.AppendLine("""  <rect x="0.5" y="0.5" width="639" height="399" rx="24" fill="#0A0B0E" stroke="#2BFFFFFF" stroke-width="1"/>""");

        // Header Bento tile
        sb.AppendLine("""  <rect x="24" y="24" width="592" height="76" rx="16" fill="#12141A" stroke="#16FFFFFF" stroke-width="1"/>""");
        sb.AppendLine($"""  <text x="48" y="68" font-family="Segoe UI, Inter, sans-serif" font-size="24" font-weight="700" fill="#F4F5F7">{EscapeXml(card.Icon)} {EscapeXml(card.HabitName)}</text>""");
        sb.AppendLine($"""  <text x="592" y="66" text-anchor="end" font-family="Segoe UI, Inter, sans-serif" font-size="13" fill="#949AA6">{card.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}</text>""");

        // Left Bento tile: Progress Ring
        sb.AppendLine("""  <rect x="24" y="116" width="184" height="140" rx="16" fill="#12141A" stroke="#16FFFFFF" stroke-width="1"/>""");
        sb.AppendLine("""  <circle cx="116" cy="180" r="38" stroke="#1E222E" stroke-width="8" fill="none"/>""");
        sb.AppendLine(FormattableString.Invariant(
            $"""  <circle cx="116" cy="180" r="38" stroke="url(#accentGrad)" stroke-width="8" stroke-linecap="round" fill="none" stroke-dasharray="{circumference:0.##}" stroke-dashoffset="{dashOffset:0.##}" transform="rotate(-90 116 180)"/>"""));
        sb.AppendLine($"""  <text x="116" y="186" text-anchor="middle" font-family="Segoe UI, Inter, sans-serif" font-size="20" font-weight="700" fill="#F4F5F7">{rate}%</text>""");
        sb.AppendLine("""  <text x="116" y="240" text-anchor="middle" font-family="Segoe UI, Inter, sans-serif" font-size="11" fill="#949AA6">30-DAY CONSISTENCY</text>""");

        // Right Bento tiles: Streak + Habit Strength
        sb.AppendLine("""  <rect x="224" y="116" width="188" height="140" rx="16" fill="#12141A" stroke="#16FFFFFF" stroke-width="1"/>""");
        sb.AppendLine("""  <text x="244" y="144" font-family="Segoe UI, Inter, sans-serif" font-size="11" fill="#949AA6">CURRENT STREAK</text>""");
        sb.AppendLine($"""  <text x="244" y="192" font-family="Segoe UI, Inter, sans-serif" font-size="36" font-weight="700" fill="#F4F5F7">{card.Streak}</text>""");
        sb.AppendLine($"""  <text x="244" y="232" font-family="Segoe UI, Inter, sans-serif" font-size="12" fill="#636976">Best: {card.BestStreak}</text>""");

        sb.AppendLine("""  <rect x="428" y="116" width="188" height="140" rx="16" fill="#12141A" stroke="#16FFFFFF" stroke-width="1"/>""");
        sb.AppendLine("""  <text x="448" y="144" font-family="Segoe UI, Inter, sans-serif" font-size="11" fill="#949AA6">HABIT STRENGTH</text>""");
        sb.AppendLine(FormattableString.Invariant(
            $"""  <text x="448" y="192" font-family="Segoe UI, Inter, sans-serif" font-size="36" font-weight="700" fill="{accent}">{strength:0.#}%</text>"""));
        sb.AppendLine($"""  <text x="448" y="232" font-family="Segoe UI, Inter, sans-serif" font-size="12" fill="#636976">Level {card.Level}</text>""");

        // Bottom Bento tile: 12-week mini heatmap
        sb.AppendLine("""  <rect x="24" y="272" width="592" height="84" rx="16" fill="#12141A" stroke="#16FFFFFF" stroke-width="1"/>""");
        var weeks = card.Heatmap.Weeks;
        var cellSize = 7;
        var gap = 3;
        var gridStartX = 48;
        var gridStartY = 282;

        for (var w = 0; w < weeks.Count; w++)
        {
            var week = weeks[w];
            for (var d = 0; d < week.Count; d++)
            {
                var cell = week[d];
                var fill = cell.Level switch
                {
                    >= 3 => accent,
                    2 => "#0EA5E9",
                    1 => "#1F4B43",
                    _ => "#1E222E"
                };
                var x = gridStartX + (w * (cellSize + gap));
                var y = gridStartY + (d * (cellSize + gap));
                sb.AppendLine($"""  <rect x="{x}" y="{y}" width="{cellSize}" height="{cellSize}" rx="2" fill="{fill}"/>""");
            }
        }

        // Footer
        if (card.ShowWatermark)
        {
            sb.AppendLine("""  <text x="616" y="382" text-anchor="end" font-family="Segoe UI, Inter, sans-serif" font-size="12" font-weight="600" fill="#949AA6">HabitGrid Studio</text>""");
        }

        sb.AppendLine("</svg>");
        return sb.ToString();
    }

    private static string NormalizeHex(string? raw, string fallback) =>
        !string.IsNullOrWhiteSpace(raw) && raw.StartsWith('#') && (raw.Length == 7 || raw.Length == 9)
            ? raw
            : fallback;

    private static string EscapeXml(string? value) =>
        WebUtility.HtmlEncode(value ?? string.Empty);
}
