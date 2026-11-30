using System.Globalization;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Goals;
using HabitGrid.Core.Domain.Planner;
using HabitGrid.Core.Services;
using HabitGrid.Platform.Mcp;
using HabitGrid.Presentation.Services;
using IDayProvider = HabitGrid.Core.Services.IDayProvider;
using IScheduleCalculator = HabitGrid.Core.Domain.IScheduleCalculator;
using IStreakCalculator = HabitGrid.Core.Domain.IStreakCalculator;

namespace HabitGrid.WinUI.Services;

/// <summary>
/// Local SQLite-backed <see cref="IMcpDataProvider"/> bridging <see cref="LocalMcpServer"/>
/// to HabitGrid repositories and engines (100% offline, Pro-gated).
/// </summary>
public sealed class HabitGridMcpDataProvider : IMcpDataProvider
{
    private readonly IHabitRepository _habits;
    private readonly IDayLogRepository _logs;
    private readonly IGoalRepository _goals;
    private readonly ITimeBlockRepository _timeBlocks;
    private readonly IFocusRepository _focus;
    private readonly IDayProvider _days;
    private readonly IStreakCalculator _streaks;
    private readonly IScheduleCalculator _schedule;
    private readonly RewardService _rewards;
    private readonly IEntitlements _entitlements;

    public HabitGridMcpDataProvider(
        IHabitRepository habits,
        IDayLogRepository logs,
        IGoalRepository goals,
        ITimeBlockRepository timeBlocks,
        IFocusRepository focus,
        IDayProvider days,
        IStreakCalculator streaks,
        IScheduleCalculator schedule,
        RewardService rewards,
        IEntitlements entitlements)
    {
        _habits = habits;
        _logs = logs;
        _goals = goals;
        _timeBlocks = timeBlocks;
        _focus = focus;
        _days = days;
        _streaks = streaks;
        _schedule = schedule;
        _rewards = rewards;
        _entitlements = entitlements;
    }

    public bool IsProUnlocked => _entitlements.CanUseObsidianAndMcp;

    public async Task<McpTodayBentoSummary> GetTodayBentoSummaryAsync(DateOnly? date = null, CancellationToken ct = default)
    {
        var day = date ?? _days.GetToday();
        var habits = await _habits.GetAllActiveAsync(ct);
        var lookbackStart = day.AddDays(-(GoalProgressCalculator.DefaultLookbackDays - 1));
        var habitIds = habits.Select(h => h.Id).ToList();
        var logsByHabit = habitIds.Count > 0
            ? await _logs.GetRangeForHabitsAsync(habitIds, lookbackStart, day, ct)
            : new Dictionary<Guid, IReadOnlyList<DayLog>>();

        var items = new List<McpHabitSummary>(habits.Count);
        var completedCount = 0;

        foreach (var habit in habits)
        {
            var habitLogs = logsByHabit.TryGetValue(habit.Id, out var list) ? list : [];
            var dayLog = habitLogs.FirstOrDefault(l => l.Day == day);
            var isDone = dayLog is not null && dayLog.Status == DayStatus.Done;
            if (isDone)
            {
                completedCount++;
            }

            var streak = _streaks.Calculate(habit, habitLogs, day).Current;
            var strength = Math.Round(GoalProgressCalculator.ComputeHabitStrength(habit, habitLogs, day, _schedule), 1);

            items.Add(new McpHabitSummary(
                Id: habit.Id.ToString("D"),
                Title: habit.Name,
                HabitType: habit.Kind.ToString(),
                IsCompleted: isDone,
                CurrentValue: dayLog?.Value ?? 0,
                TargetValue: habit.EffectiveTarget,
                CurrentStreak: streak,
                MomentumScore: strength));
        }

        var overallStrength = Math.Round(
            GoalProgressCalculator.ComputeAverageHabitStrength(habits, logsByHabit, day, _schedule),
            1);

        var focusRecords = await _focus.GetAllAsync(ct);
        var focusMinutes = focusRecords
            .Where(r => r.Day == day)
            .Sum(r => Math.Max(0, r.Minutes));

        var coins = await _rewards.GetBalanceAsync();
        var completionRate = habits.Count == 0 ? 0.0 : Math.Round((double)completedCount / habits.Count * 100.0, 1);

        return new McpTodayBentoSummary(
            Date: day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            CompletedCount: completedCount,
            TotalCount: habits.Count,
            CompletionRate: completionRate,
            OverallMomentum: overallStrength,
            FocusMinutesToday: focusMinutes,
            CoinsBalance: coins,
            Habits: items);
    }

    public async Task<McpGoalsOverview> GetGoalsAndRoadmapsAsync(bool includeCompleted = false, CancellationToken ct = default)
    {
        var today = _days.GetToday();
        var lookbackStart = today.AddDays(-(GoalProgressCalculator.DefaultLookbackDays - 1));
        var allGoals = includeCompleted
            ? await _goals.GetAllAsync(ct)
            : await _goals.GetActiveAsync(ct);
        var activeHabits = await _habits.GetAllActiveAsync(ct);
        var habitIds = activeHabits.Select(h => h.Id).ToList();
        var logsByHabit = habitIds.Count > 0
            ? await _logs.GetRangeForHabitsAsync(habitIds, lookbackStart, today, ct)
            : new Dictionary<Guid, IReadOnlyList<DayLog>>();

        var roadmaps = new List<McpGoalRoadmap>(allGoals.Count);
        foreach (var goal in allGoals)
        {
            var milestones = await _goals.GetMilestonesAsync(goal.Id, ct);
            var effectiveMilestones = milestones.Count > 0 ? milestones : goal.Milestones;
            var linkedHabits = activeHabits.Where(h => h.GoalId == goal.Id).ToList();
            var progress = GoalProgressCalculator.ComputeGoalProgress(
                goal, effectiveMilestones, linkedHabits, logsByHabit, today, _schedule);

            roadmaps.Add(new McpGoalRoadmap(
                Id: goal.Id.ToString("D"),
                Title: goal.Title,
                Status: goal.Status.ToString(),
                ProgressPercent: Math.Round(progress.OverallPercent, 1),
                TargetDate: goal.TargetDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                LinkedHabitIds: linkedHabits.Select(h => h.Id.ToString("D")).ToList(),
                Milestones: effectiveMilestones
                    .OrderBy(m => m.Position)
                    .Select(m => new McpGoalMilestone(
                        Id: m.Id.ToString("D"),
                        Title: m.Title,
                        IsCompleted: m.IsDone,
                        TargetDate: null))
                    .ToList()));
        }

        var activeCount = allGoals.Count(g => g.Status == GoalStatus.Active);
        var completedCount = allGoals.Count(g => g.Status == GoalStatus.Completed);

        return new McpGoalsOverview(
            TotalGoals: allGoals.Count,
            ActiveGoals: activeCount,
            CompletedGoals: completedCount,
            Goals: roadmaps);
    }

    public async Task<McpFocusAnalytics> GetFocusAnalyticsAsync(int days = 7, CancellationToken ct = default)
    {
        var windowDays = Math.Clamp(days, 1, 365);
        var today = _days.GetToday();
        var startDay = today.AddDays(-(windowDays - 1));
        var records = (await _focus.GetAllAsync(ct))
            .Where(r => r.Day >= startDay && r.Day <= today)
            .ToList();

        var totalMinutes = records.Sum(r => Math.Max(0, r.Minutes));
        var totalSessions = records.Count;
        var avgMinutes = totalSessions == 0 ? 0.0 : Math.Round((double)totalMinutes / totalSessions, 1);

        int? peakHour = records.Count == 0
            ? null
            : records
                .GroupBy(r => r.StartedAtUtc.ToLocalTime().Hour)
                .OrderByDescending(g => g.Sum(x => x.Minutes))
                .First()
                .Key;

        var byDay = records
            .GroupBy(r => r.Day)
            .ToDictionary(g => g.Key, g => (Minutes: g.Sum(x => Math.Max(0, x.Minutes)), Sessions: g.Count()));

        var breakdown = new List<McpDailyFocusMetric>(windowDays);
        for (var i = 0; i < windowDays; i++)
        {
            var d = startDay.AddDays(i);
            var (minutes, sessions) = byDay.TryGetValue(d, out var entry) ? entry : (0, 0);
            breakdown.Add(new McpDailyFocusMetric(
                Date: d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Minutes: minutes,
                Sessions: sessions));
        }

        return new McpFocusAnalytics(
            WindowDays: windowDays,
            TotalMinutes: totalMinutes,
            TotalSessions: totalSessions,
            AverageSessionMinutes: avgMinutes,
            PeakFocusHour: peakHour,
            DailyBreakdown: breakdown);
    }

    public async Task<McpCheckInResult> LogHabitCheckInAsync(McpCheckInRequest request, CancellationToken ct = default)
    {
        var day = request.Date ?? _days.GetToday();
        var allHabits = await _habits.GetAllActiveAsync(ct);

        Habit? habit = null;
        if (Guid.TryParse(request.HabitId, out var parsedId))
        {
            habit = allHabits.FirstOrDefault(h => h.Id == parsedId);
        }

        habit ??= allHabits.FirstOrDefault(h => string.Equals(h.Name, request.HabitId, StringComparison.OrdinalIgnoreCase));

        if (habit is null)
        {
            return new McpCheckInResult(
                Success: false,
                HabitId: request.HabitId,
                Date: day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                NewValue: 0,
                IsCompleted: false,
                NewStreak: 0,
                XpAwarded: 0,
                Message: $"Habit '{request.HabitId}' not found.");
        }

        var intValue = Math.Max(0, (int)Math.Round(request.Value));
        var normalized = DayLogRules.Normalize(habit, new DayLog
        {
            HabitId = habit.Id,
            Day = day,
            Value = intValue,
            Status = intValue >= habit.EffectiveTarget ? DayStatus.Done : DayStatus.Partial,
            Note = request.Note
        });

        await _logs.UpsertAsync(normalized, ct);

        var recentLogs = await _logs.GetRangeAsync(habit.Id, day.AddDays(-60), day, ct);
        var streak = _streaks.Calculate(habit, recentLogs, day).Current;
        var xp = normalized.Status == DayStatus.Done ? 10 : 0;

        return new McpCheckInResult(
            Success: true,
            HabitId: habit.Id.ToString("D"),
            Date: day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            NewValue: normalized.Value,
            IsCompleted: normalized.Status == DayStatus.Done,
            NewStreak: streak,
            XpAwarded: xp,
            Message: $"Logged '{habit.Name}' ({normalized.Value}/{habit.EffectiveTarget}) on {day:yyyy-MM-dd}.");
    }

    public async Task<McpTimeBlockResult> ScheduleTimeBlockAsync(McpScheduleTimeBlockRequest request, CancellationToken ct = default)
    {
        var day = request.Date ?? _days.GetToday();
        if (!TimeOnly.TryParseExact(request.StartTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start))
        {
            return new McpTimeBlockResult(
                Success: false,
                BlockId: string.Empty,
                Title: request.Title,
                Date: day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                StartTime: request.StartTime,
                DurationMinutes: request.DurationMinutes,
                Message: "Invalid startTime format. Expected HH:mm.");
        }

        var startMinute = start.Hour * 60 + start.Minute;
        var habitId = Guid.TryParse(request.HabitId, out var parsedHabitId) ? parsedHabitId : (Guid?)null;

        var block = new TimeBlockItem(
            Id: Guid.CreateVersion7(),
            Day: day,
            StartMinute: startMinute,
            DurationMinutes: Math.Clamp(request.DurationMinutes, 5, 480),
            Title: request.Title.Trim(),
            HabitId: habitId,
            TodoId: null,
            ColorHex: "#10B981",
            IsDone: false,
            ActualSeconds: 0,
            CreatedAtUtc: DateTime.UtcNow);

        await _timeBlocks.UpsertAsync(block, ct);

        return new McpTimeBlockResult(
            Success: true,
            BlockId: block.Id.ToString("D"),
            Title: block.Title,
            Date: day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            StartTime: request.StartTime,
            DurationMinutes: block.DurationMinutes,
            Message: $"Scheduled '{block.Title}' on {day:yyyy-MM-dd} at {request.StartTime} ({block.DurationMinutes}m).");
    }
}
