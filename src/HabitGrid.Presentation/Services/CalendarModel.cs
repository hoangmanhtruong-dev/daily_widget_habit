using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Calendar;
using HabitGrid.Core.Services;

namespace HabitGrid.Presentation.Services;

/// <summary>Tỉ lệ hoàn thành theo từng habit trong tháng (dùng tìm habit tốt nhất / cần cố gắng).</summary>
public sealed record HabitMonthRate(Guid HabitId, string Name, string Emoji, int Done, int Due)
{
    public int Percent => Due == 0 ? 0 : (int)Math.Round(Done * 100.0 / Due);
}

/// <summary>Phân tích mở rộng cho Month Summary: streak dài nhất tháng, habit tốt/kém nhất, 7 thứ trong tuần, so sánh tháng trước.</summary>
public sealed record MonthAnalytics(
    int LongestStreakInMonth,
    HabitMonthRate? BestHabit,
    HabitMonthRate? NeedsFocusHabit,
    IReadOnlyList<double> WeekdayRates,
    int? DeltaVsPreviousMonthPercent,
    DateOnly PreviousMonth);

/// <summary>
/// Dữ liệu và thao tác cho trang Lịch: lưới tháng (có lọc theo habit), chuỗi streak,
/// xem lại/sửa bù (backfill 7 ngày gần nhất), ghi chú ngày và phân tích tháng.
/// </summary>
public sealed class CalendarModel
{
    public const int BackfillMaxDays = 7;

    private readonly IHabitRepository _habits;
    private readonly IDayLogRepository _logs;
    private readonly IDayProvider _days;
    private readonly ISettingsStore? _settings;
    private readonly HabitGrid.Core.Domain.IScheduleCalculator _schedule;
    private readonly QuickCheckInModel _day;

    public CalendarModel(
        IHabitRepository habits,
        IDayLogRepository logs,
        IDayProvider days,
        ISettingsStore? settings = null,
        HabitGrid.Core.Domain.IScheduleCalculator? schedule = null)
    {
        _habits = habits ?? throw new ArgumentNullException(nameof(habits));
        _logs = logs ?? throw new ArgumentNullException(nameof(logs));
        _days = days ?? throw new ArgumentNullException(nameof(days));
        _settings = settings;
        _schedule = schedule ?? new HabitGrid.Core.Domain.ScheduleCalculator();
        _day = new QuickCheckInModel(habits, logs, _schedule, settings);
    }

    public DateOnly Today => _days.GetToday();

    /// <summary>Tuần bắt đầu từ thứ Hai (cùng quy ước với widget).</summary>
    public DayOfWeek WeekStart { get; init; } = DayOfWeek.Monday;

    /// <summary>Tháng đang xem (ngày 1).</summary>
    public DateOnly Month { get; private set; }

    public DateOnly SelectedDay { get; private set; }

    /// <summary>Lọc lưới lịch theo 1 habit cụ thể (null = tất cả).</summary>
    public Guid? FilterHabitId { get; private set; }

    public IReadOnlyList<Habit> ActiveHabits { get; private set; } = [];

    public MonthGrid? Grid { get; private set; }

    public MonthAnalytics? Analytics { get; private set; }

    /// <summary>Việc của ngày được chọn (đến hạn ngày đó).</summary>
    public IReadOnlyList<QuickItem> DayItems => _day.Items;

    /// <summary>Không cho xem tháng sau tháng hiện tại (chưa có dữ liệu).</summary>
    public bool CanGoNext => Month < new DateOnly(Today.Year, Today.Month, 1);

    /// <summary>Cho phép check/bỏ check bù trong 7 ngày gần nhất (không tính ngày tương lai).</summary>
    public bool CanBackfillSelectedDay => SelectedDay <= Today && SelectedDay >= Today.AddDays(-BackfillMaxDays);

    public async Task LoadAsync(DateOnly? month = null, DateOnly? selected = null, CancellationToken ct = default)
    {
        var today = Today;
        var target = month ?? Month;
        target = target == default ? today : target;

        if (target > today)
        {
            target = today;
        }

        Month = new DateOnly(target.Year, target.Month, 1);
        var first = Month;
        var last = first.AddMonths(1).AddDays(-1);
        var prevFirst = first.AddMonths(-1);

        var allActive = (await _habits.GetAllActiveAsync(ct)).Where(h => h.Kind != HabitKind.Quit).ToList();
        ActiveHabits = allActive;

        if (FilterHabitId is Guid fid && allActive.All(h => h.Id != fid))
        {
            FilterHabitId = null;
        }

        var filteredHabits = FilterHabitId is Guid filterId
            ? allActive.Where(h => h.Id == filterId).ToList()
            : allActive;

        var habitIds = allActive.Select(h => h.Id).ToList();
        var rangeLogs = habitIds.Count > 0
            ? await _logs.GetAllForHabitsAsync(habitIds, ct)
            : new Dictionary<Guid, IReadOnlyList<DayLog>>();

        var currentLogs = new Dictionary<(Guid, DateOnly), DayLog>();
        var prevLogs = new Dictionary<(Guid, DateOnly), DayLog>();

        foreach (var (habitId, habitLogs) in rangeLogs)
        {
            foreach (var log in habitLogs)
            {
                if (log.Day >= first && log.Day <= last)
                {
                    currentLogs[(habitId, log.Day)] = log;
                }
                else if (log.Day >= prevFirst && log.Day < first)
                {
                    prevLogs[(habitId, log.Day)] = log;
                }
            }
        }

        Grid = MonthCalendar.Build(first, WeekStart, filteredHabits, currentLogs, _schedule, today);
        var prevGrid = MonthCalendar.Build(prevFirst, WeekStart, filteredHabits, prevLogs, _schedule, today);
        Analytics = ComputeAnalytics(Grid, prevGrid, allActive, currentLogs, first, last, today);

        var pick = selected ?? (SelectedDay == default ? today : SelectedDay);
        if (pick < first || pick > last || pick > today)
        {
            pick = today >= first && today <= last ? today : (last > today ? today : last);
        }

        SelectedDay = pick;
        await _day.LoadAsync(SelectedDay, ct);
    }

    public Task SetFilterAsync(Guid? habitId, CancellationToken ct = default)
    {
        FilterHabitId = habitId;
        return LoadAsync(Month, SelectedDay, ct);
    }

    public Task SelectDayAsync(DateOnly day, CancellationToken ct = default) => LoadAsync(Month, day, ct);

    public Task ShiftMonthAsync(int delta, CancellationToken ct = default) => LoadAsync(Month.AddMonths(delta), null, ct);

    public async Task ToggleAsync(QuickItem item, CancellationToken ct = default)
    {
        if (!CanBackfillSelectedDay) return;
        await _day.ToggleAsync(item, ct);
        await LoadAsync(Month, SelectedDay, ct);
    }

    public async Task AdjustAsync(QuickItem item, int delta, CancellationToken ct = default)
    {
        if (!CanBackfillSelectedDay) return;
        await _day.AdjustAsync(item, delta, ct);
        await LoadAsync(Month, SelectedDay, ct);
    }

    public async Task<string> GetDayNoteAsync(DateOnly day, CancellationToken ct = default)
    {
        if (_settings is null) return string.Empty;
        return await _settings.GetAsync($"calendar.note.{day:yyyy-MM-dd}", ct) ?? string.Empty;
    }

    public async Task SaveDayNoteAsync(DateOnly day, string note, CancellationToken ct = default)
    {
        if (_settings is null) return;
        await _settings.SetAsync($"calendar.note.{day:yyyy-MM-dd}", (note ?? string.Empty).Trim(), ct);
    }

    private MonthAnalytics ComputeAnalytics(
        MonthGrid grid,
        MonthGrid prevGrid,
        IReadOnlyList<Habit> habits,
        IReadOnlyDictionary<(Guid, DateOnly), DayLog> logs,
        DateOnly first,
        DateOnly last,
        DateOnly today)
    {
        // 1. Streak dài nhất trong tháng (số ngày liên tiếp hoàn thành 100%)
        var longest = 0;
        var current = 0;
        var weekdaySum = new double[7];
        var weekdayCount = new int[7];

        foreach (var week in grid.Weeks)
        {
            foreach (var cell in week)
            {
                if (!cell.InMonth || cell.IsFuture || cell.IsBeforeFirstHabit) continue;

                if (cell.IsComplete)
                {
                    current++;
                    if (current > longest) longest = current;
                }
                else if (cell.Due > 0)
                {
                    current = 0;
                }

                if (cell.Due > 0)
                {
                    var wd = ((int)cell.Day.DayOfWeek + 6) % 7; // Mon=0..Sun=6
                    weekdaySum[wd] += cell.Fraction;
                    weekdayCount[wd]++;
                }
            }
        }

        var weekdayRates = new double[7];
        for (var i = 0; i < 7; i++)
        {
            weekdayRates[i] = weekdayCount[i] > 0 ? weekdaySum[i] / weekdayCount[i] : 0;
        }

        // 2. Habit tốt nhất & habit cần cố gắng nhất trong tháng
        var rates = new List<HabitMonthRate>();
        var capEnd = last > today ? today : last;
        foreach (var h in habits)
        {
            var due = 0;
            var done = 0;
            for (var d = first; d <= capEnd; d = d.AddDays(1))
            {
                if (d < h.StartDate || !_schedule.IsScheduled(h, d)) continue;
                logs.TryGetValue((h.Id, d), out var log);
                if (log is { Status: DayStatus.Skipped or DayStatus.Frozen }) continue;
                due++;
                if (log is { Status: DayStatus.Done }) done++;
            }

            if (due > 0)
            {
                rates.Add(new HabitMonthRate(h.Id, h.Name, h.Icon.Value, done, due));
            }
        }

        HabitMonthRate? best = rates.OrderByDescending(r => r.Percent).ThenByDescending(r => r.Done).FirstOrDefault();
        HabitMonthRate? worst = rates.Count >= 2
            ? rates.OrderBy(r => r.Percent).ThenBy(r => r.Done).FirstOrDefault()
            : null;

        // 3. So sánh với tháng trước (ẩn nếu tháng trước không có dữ liệu)
        int? delta = prevGrid.ActiveDays > 0 && grid.ActiveDays > 0
            ? (int)Math.Round((grid.AverageFraction - prevGrid.AverageFraction) * 100)
            : null;

        return new MonthAnalytics(longest, best, worst, weekdayRates, delta, first.AddMonths(-1));
    }
}
