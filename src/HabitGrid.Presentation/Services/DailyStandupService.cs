using System.Globalization;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Focus;
using HabitGrid.Core.Domain.Integrations;
using HabitGrid.Core.Domain.Planner;
using IDayProvider = HabitGrid.Core.Services.IDayProvider;

namespace HabitGrid.Presentation.Services;

/// <summary>Result of generating a Markdown Daily Standup summary.</summary>
public sealed record DailyStandupResult(
    bool Succeeded,
    bool PaywallRequired,
    DateOnly Day,
    string Markdown,
    int YesterdayCompletedCount,
    int TodayPlannedCount,
    int BlocksCompletedCount,
    int FocusMinutes,
    string? Error = null);

/// <summary>
/// Presentation service wrapping <see cref="DailyStandupGenerator"/>:
/// enforces PRO entitlement (<see cref="IEntitlements.CanUseIssueSyncAndStandup"/>),
/// aggregates yesterday's completions, today's scheduled habits/blocks, and deep work stats,
/// and produces Slack/Teams-ready Markdown.
/// </summary>
public sealed class DailyStandupService
{
    private readonly IHabitRepository _habits;
    private readonly IDayLogRepository _logs;
    private readonly ITimeBlockRepository _timeBlocks;
    private readonly IFocusRepository _focus;
    private readonly IDayProvider _days;
    private readonly IEntitlements _entitlements;
    private readonly IQuickTodoRepository? _todos;
    private readonly IDailyRitualRepository? _rituals;
    private readonly IScheduleCalculator _schedule;

    public DailyStandupService(
        IHabitRepository habits,
        IDayLogRepository logs,
        ITimeBlockRepository timeBlocks,
        IFocusRepository focus,
        IDayProvider days,
        IEntitlements entitlements,
        IQuickTodoRepository? todos = null,
        IDailyRitualRepository? rituals = null,
        IScheduleCalculator? schedule = null)
    {
        _habits = habits ?? throw new ArgumentNullException(nameof(habits));
        _logs = logs ?? throw new ArgumentNullException(nameof(logs));
        _timeBlocks = timeBlocks ?? throw new ArgumentNullException(nameof(timeBlocks));
        _focus = focus ?? throw new ArgumentNullException(nameof(focus));
        _days = days ?? throw new ArgumentNullException(nameof(days));
        _entitlements = entitlements ?? throw new ArgumentNullException(nameof(entitlements));
        _todos = todos;
        _rituals = rituals;
        _schedule = schedule ?? new ScheduleCalculator();
    }

    public bool CanGenerate => _entitlements.CanUseIssueSyncAndStandup;

    public async Task<DailyStandupResult> GenerateAsync(
        DateOnly? day = null,
        string? topHighlight = null,
        CancellationToken ct = default)
    {
        var targetDay = day ?? _days.GetToday();

        if (!_entitlements.CanUseIssueSyncAndStandup)
        {
            return new DailyStandupResult(
                Succeeded: false,
                PaywallRequired: true,
                Day: targetDay,
                Markdown: string.Empty,
                YesterdayCompletedCount: 0,
                TodayPlannedCount: 0,
                BlocksCompletedCount: 0,
                FocusMinutes: 0,
                Error: "integrations.proDesc");
        }

        var yesterday = targetDay.AddDays(-1);
        var activeHabits = await _habits.GetAllActiveAsync(ct);
        var habitById = activeHabits.ToDictionary(h => h.Id);

        var yesterdayLogs = await _logs.GetForDayAsync(yesterday, ct);
        var yesterdayBlocks = await _timeBlocks.GetForDayAsync(yesterday, ct);
        var todayBlocks = await _timeBlocks.GetForDayAsync(targetDay, ct);
        var focusRecords = await _focus.GetAllAsync(ct);

        var yesterdayTodos = _todos is not null ? await _todos.GetForDayAsync(yesterday, ct) : [];
        var todayTodos = _todos is not null ? await _todos.GetForDayAsync(targetDay, ct) : [];

        var resolvedHighlight = topHighlight;
        if (string.IsNullOrWhiteSpace(resolvedHighlight) && _rituals is not null)
        {
            var ritual = await _rituals.GetAsync(targetDay, ct);
            resolvedHighlight = ritual?.HighlightText;
        }

        var yesterdayDone = CollectYesterdayCompleted(habitById, yesterdayLogs, yesterdayBlocks, yesterdayTodos);
        var todayPlanned = CollectTodayPlanned(activeHabits, todayBlocks, todayTodos, targetDay);
        var blocksDone = todayBlocks
            .Where(b => b.IsDone)
            .OrderBy(b => b.StartMinute)
            .Select(b => FormattableString.Invariant($"{b.Title.Trim()} ({Math.Max(0, b.DurationMinutes)}m)"))
            .ToList();

        var focusMinutes = FocusStats.Compute(focusRecords, targetDay).TodayMinutes;

        var markdown = DailyStandupGenerator.BuildMarkdown(
            targetDay,
            yesterdayDone,
            todayPlanned,
            blocksDone,
            focusMinutes,
            resolvedHighlight);

        return new DailyStandupResult(
            Succeeded: true,
            PaywallRequired: false,
            Day: targetDay,
            Markdown: markdown,
            YesterdayCompletedCount: yesterdayDone.Count,
            TodayPlannedCount: todayPlanned.Count,
            BlocksCompletedCount: blocksDone.Count,
            FocusMinutes: focusMinutes,
            Error: null);
    }

    private static List<string> CollectYesterdayCompleted(
        IReadOnlyDictionary<Guid, Habit> habitById,
        IReadOnlyList<DayLog> yesterdayLogs,
        IReadOnlyList<TimeBlockItem> yesterdayBlocks,
        IReadOnlyList<QuickTodo> yesterdayTodos)
    {
        var items = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var log in yesterdayLogs)
        {
            if (log.Status == DayStatus.Done && habitById.TryGetValue(log.HabitId, out var habit))
            {
                AddUnique(items, seen, habit.Name);
            }
        }

        foreach (var block in yesterdayBlocks.Where(b => b.IsDone).OrderBy(b => b.StartMinute))
        {
            AddUnique(items, seen, block.Title);
        }

        foreach (var todo in yesterdayTodos.Where(t => t.IsDone))
        {
            AddUnique(items, seen, todo.Title);
        }

        return items;
    }

    private List<string> CollectTodayPlanned(
        IReadOnlyList<Habit> activeHabits,
        IReadOnlyList<TimeBlockItem> todayBlocks,
        IReadOnlyList<QuickTodo> todayTodos,
        DateOnly targetDay)
    {
        var items = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var habit in activeHabits)
        {
            if (_schedule.IsScheduled(habit, targetDay))
            {
                AddUnique(items, seen, habit.Name);
            }
        }

        foreach (var block in todayBlocks.Where(b => !b.IsDone).OrderBy(b => b.StartMinute))
        {
            var label = FormattableString.Invariant(
                $"{block.StartTime.ToString("HH:mm", CultureInfo.InvariantCulture)} {block.Title.Trim()} ({Math.Max(0, block.DurationMinutes)}m)");
            AddUnique(items, seen, label);
        }

        foreach (var todo in todayTodos.Where(t => !t.IsDone))
        {
            AddUnique(items, seen, todo.Title);
        }

        return items;
    }

    private static void AddUnique(List<string> items, HashSet<string> seen, string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        var trimmed = raw.Trim();
        if (seen.Add(trimmed))
        {
            items.Add(trimmed);
        }
    }
}
