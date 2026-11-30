using HabitGrid.Core.Domain;

namespace HabitGrid.Presentation.Services;

/// <summary>Một ô ngày trên heatmap đóng góp (GitHub-style) của trang Hôm nay.</summary>
public sealed record TodayHeatmapCell(
    DateOnly Day,
    int Done,
    int Total,
    double Ratio,
    int Level,
    bool IsFuture);

/// <summary>Lưới heatmap 12–16 tuần gần nhất (căn theo thứ Hai) cho trang Hôm nay.</summary>
public sealed record TodayHeatmapGrid(
    IReadOnlyList<TodayHeatmapCell> Cells,
    int Weeks,
    DateOnly StartDate,
    DateOnly EndDate,
    int TotalDone,
    Guid? FilterHabitId);

/// <summary>Mẫu thói quen gợi ý 1 chạm khi người dùng có ít hơn 3 thói quen.</summary>
public sealed record SuggestedHabitTemplate(
    string Key,
    string Emoji,
    string NameKey,
    HabitKind Kind,
    int Target,
    string? UnitKey,
    TimeOfDay TimeOfDay);

/// <summary>Danh mục 6 mẫu gợi ý sẵn sàng thêm 1 chạm trên trang Hôm nay.</summary>
public static class SuggestedHabitCatalog
{
    public static IReadOnlyList<SuggestedHabitTemplate> All { get; } =
    [
        new("morning_routine", "🌅", "today.suggest.item.morning", HabitKind.Boolean, 1, null, TimeOfDay.Morning),
        new("drink_water", "💧", "today.suggest.item.water", HabitKind.Count, 8, "today.suggest.unit.glasses", TimeOfDay.Anytime),
        new("read_20", "📖", "today.suggest.item.read", HabitKind.Duration, 20, "today.suggest.unit.min", TimeOfDay.Evening),
        new("learn_english", "🗣️", "today.suggest.item.english", HabitKind.Duration, 15, "today.suggest.unit.min", TimeOfDay.Anytime),
        new("meditate_10", "🧘", "today.suggest.item.meditate", HabitKind.Duration, 10, "today.suggest.unit.min", TimeOfDay.Morning),
        new("sleep_23", "🌙", "today.suggest.item.sleep", HabitKind.Boolean, 1, null, TimeOfDay.Evening)
    ];
}

/// <summary>Tính lưới heatmap 12–16 tuần theo tỉ lệ hoàn thành mỗi ngày (tất cả habit hoặc lọc theo 1 habit).</summary>
public static class TodayHeatmapBuilder
{
    public static TodayHeatmapGrid Build(
        IReadOnlyList<Habit> habits,
        IReadOnlyDictionary<Guid, IReadOnlyList<DayLog>> logsByHabit,
        IScheduleCalculator schedule,
        DateOnly today,
        int weeks = 16,
        Guid? filterHabitId = null)
    {
        var clampedWeeks = Math.Clamp(weeks, 8, 20);
        var active = filterHabitId is Guid targetId
            ? habits.Where(h => h.Id == targetId && h.IsActive).ToList()
            : habits.Where(h => h.IsActive).ToList();

        // Căn cột cuối kết thúc ở Chủ nhật của tuần chứa `today`
        var offsetFromMonday = ((int)today.DayOfWeek + 6) % 7;
        var currentMonday = today.AddDays(-offsetFromMonday);
        var startDate = currentMonday.AddDays(-(clampedWeeks - 1) * 7);
        var endDate = currentMonday.AddDays(6);

        // Tra cứu nhanh DayLog theo (HabitId, Day)
        var doneLookup = new Dictionary<Guid, HashSet<DateOnly>>(active.Count);
        foreach (var h in active)
        {
            var set = new HashSet<DateOnly>();
            if (logsByHabit.TryGetValue(h.Id, out var list))
            {
                foreach (var log in list)
                {
                    if (log.Day >= startDate && log.Day <= today && log.Status == DayStatus.Done)
                    {
                        set.Add(log.Day);
                    }
                }
            }

            doneLookup[h.Id] = set;
        }

        var totalDays = clampedWeeks * 7;
        var cells = new List<TodayHeatmapCell>(totalDays);
        var totalDone = 0;

        for (var i = 0; i < totalDays; i++)
        {
            var day = startDate.AddDays(i);
            if (day > today)
            {
                cells.Add(new TodayHeatmapCell(day, 0, 0, 0, 0, IsFuture: true));
                continue;
            }

            var scheduled = 0;
            var done = 0;
            foreach (var h in active)
            {
                var isDone = doneLookup[h.Id].Contains(day);
                var isScheduled = schedule.IsScheduled(h, day);
                if (isScheduled || isDone)
                {
                    scheduled++;
                    if (isDone)
                    {
                        done++;
                    }
                }
            }

            totalDone += done;
            var ratio = scheduled > 0 ? Math.Clamp(done / (double)scheduled, 0, 1) : 0;
            var level = RatioToLevel(ratio, done);
            cells.Add(new TodayHeatmapCell(day, done, scheduled, ratio, level, IsFuture: false));
        }

        return new TodayHeatmapGrid(cells, clampedWeeks, startDate, endDate, totalDone, filterHabitId);
    }

    public static int RatioToLevel(double ratio, int done)
    {
        if (done <= 0 || ratio <= 0) return 0;
        if (ratio <= 0.25) return 1;
        if (ratio <= 0.50) return 2;
        if (ratio <= 0.75) return 3;
        return 4;
    }
}
