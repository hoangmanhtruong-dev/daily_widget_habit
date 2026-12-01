namespace HabitGrid.Core.Domain.Goals;

/// <summary>Tầm nhìn thời gian của mục tiêu cuộc đời (Goals &amp; Roadmaps).</summary>
public enum GoalHorizon
{
    Month = 0,
    Quarter = 1,
    Year = 2,
    FiveYear = 3
}

/// <summary>Trạng thái vòng đời của một mục tiêu.</summary>
public enum GoalStatus
{
    Active = 0,
    Completed = 1,
    Archived = 2
}

/// <summary>Một cột mốc cụ thể thuộc mục tiêu cuộc đời.</summary>
public sealed record GoalMilestone(
    Guid Id,
    Guid GoalId,
    string Title,
    bool IsDone = false,
    int Position = 0,
    DateTime? CompletedAtUtc = null);

/// <summary>Mục tiêu cuộc đời (Life Goal) kết nối Milestones và các thói quen hằng ngày.</summary>
public sealed record LifeGoal
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    public string Title { get; init; } = string.Empty;

    public string? Description { get; init; }

    public string Icon { get; init; } = "🎯";

    public string ColorHex { get; init; } = "#10B981";

    public Guid? AreaId { get; init; }

    public GoalHorizon Horizon { get; init; } = GoalHorizon.Quarter;

    public DateOnly? TargetDate { get; init; }

    public GoalStatus Status { get; init; } = GoalStatus.Active;

    public string SortKey { get; init; } = "V";

    public DateTime CreatedAtUtc { get; init; } = DateTime.UtcNow;

    public DateTime UpdatedAtUtc { get; init; } = DateTime.UtcNow;

    public DateTime? DeletedAtUtc { get; init; }

    public IReadOnlyList<GoalMilestone> Milestones { get; init; } = [];

    public bool IsActive => DeletedAtUtc is null && Status == GoalStatus.Active;
}

/// <summary>Kho lưu trữ mục tiêu cuộc đời và các cột mốc.</summary>
public interface IGoalRepository
{
    Task<IReadOnlyList<LifeGoal>> GetAllAsync(CancellationToken ct = default);

    Task<IReadOnlyList<LifeGoal>> GetActiveAsync(CancellationToken ct = default);

    Task<LifeGoal?> GetByIdAsync(Guid id, CancellationToken ct = default);

    Task UpsertAsync(LifeGoal goal, CancellationToken ct = default);

    Task SoftDeleteAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<GoalMilestone>> GetMilestonesAsync(Guid goalId, CancellationToken ct = default);

    Task UpsertMilestoneAsync(GoalMilestone milestone, CancellationToken ct = default);

    Task DeleteMilestoneAsync(Guid milestoneId, CancellationToken ct = default);

    Task<int> CountActiveAsync(CancellationToken ct = default);
}

/// <summary>Tổng hợp tiến độ của một mục tiêu (0..100%).</summary>
public sealed record GoalProgressSummary(
    double OverallPercent,
    double MilestonePercent,
    double HabitStrengthPercent,
    int CompletedMilestones,
    int TotalMilestones,
    int LinkedHabitCount);

/// <summary>
/// Tính tiến độ mục tiêu kết hợp hoàn thành Milestones và điểm Sức mạnh Thói quen (Habit Strength)
/// theo công thức trung bình trượt hàm mũ kiểu Loop Habit Tracker (<c>uhabits</c>):
/// không phạt gãy chuỗi về 0 khi lỡ một ngày.
/// </summary>
public static class GoalProgressCalculator
{
    public const double MilestoneWeight = 0.60;
    public const double HabitStrengthWeight = 0.40;
    public const int DefaultLookbackDays = 90;

    /// <summary>
    /// Tính điểm Habit Strength (0..100%) theo công thức exponential moving average kiểu Loop <c>uhabits</c>.
    /// Hệ số suy giảm <c>m = 0.5^(sqrt(freq) / 13)</c> giúp 1 lần bỏ lỡ chỉ giảm nhẹ thay vì xóa sạch công sức.
    /// Ngày không có lịch, Skipped, hoặc Frozen giữ nguyên điểm (không bị phạt).
    /// </summary>
    public static double ComputeHabitStrength(
        Habit habit,
        IReadOnlyList<DayLog> logs,
        DateOnly asOfDay,
        IScheduleCalculator? schedule = null,
        int lookbackDays = DefaultLookbackDays)
    {
        ArgumentNullException.ThrowIfNull(habit);
        ArgumentNullException.ThrowIfNull(logs);

        if (asOfDay < habit.StartDate || lookbackDays <= 0)
        {
            return 0.0;
        }

        schedule ??= new ScheduleCalculator();

        var startDay = asOfDay.AddDays(-(lookbackDays - 1));
        if (startDay < habit.StartDate)
        {
            startDay = habit.StartDate;
        }

        var byDay = new Dictionary<DateOnly, DayLog>(logs.Count);
        foreach (var log in logs)
        {
            if (log.HabitId == habit.Id)
            {
                byDay[log.Day] = log;
            }
        }

        var frequencyRatio = EstimateDailyFrequencyRatio(habit);
        var multiplier = Math.Pow(0.5, Math.Sqrt(frequencyRatio) / 13.0);

        double score = 0.0;
        for (var day = startDay; day <= asOfDay; day = day.AddDays(1))
        {
            var isScheduled = schedule.IsScheduled(habit, day);
            byDay.TryGetValue(day, out var log);

            if (log is not null && log.Status is DayStatus.Skipped or DayStatus.Frozen)
            {
                continue;
            }

            if (!isScheduled)
            {
                // Nếu người dùng vẫn làm vào ngày nghỉ thì cộng thưởng nhẹ, không làm thì giữ nguyên điểm.
                if (log is not null && ComputeDayCheckValue(habit, log) > 0)
                {
                    var bonus = ComputeDayCheckValue(habit, log);
                    score = (score * multiplier) + (bonus * (1.0 - multiplier));
                }

                continue;
            }

            var checkValue = log is null
                ? (habit.Kind == HabitKind.Quit ? 1.0 : 0.0)
                : ComputeDayCheckValue(habit, log);

            score = (score * multiplier) + (checkValue * (1.0 - multiplier));
        }

        return Math.Clamp(score * 100.0, 0.0, 100.0);
    }

    /// <summary>Điểm Habit Strength trung bình của một tập thói quen đang hoạt động (0..100%).</summary>
    public static double ComputeAverageHabitStrength(
        IReadOnlyList<Habit> habits,
        IReadOnlyDictionary<Guid, IReadOnlyList<DayLog>> logsByHabit,
        DateOnly asOfDay,
        IScheduleCalculator? schedule = null,
        int lookbackDays = DefaultLookbackDays)
    {
        ArgumentNullException.ThrowIfNull(habits);
        ArgumentNullException.ThrowIfNull(logsByHabit);

        var active = habits.Where(h => h.IsActive).ToList();
        if (active.Count == 0)
        {
            return 0.0;
        }

        schedule ??= new ScheduleCalculator();
        double total = 0;
        foreach (var habit in active)
        {
            var logs = logsByHabit.TryGetValue(habit.Id, out var list) ? list : [];
            total += ComputeHabitStrength(habit, logs, asOfDay, schedule, lookbackDays);
        }

        return Math.Clamp(total / active.Count, 0.0, 100.0);
    }

    /// <summary>Tính tổng hợp tiến độ (0..100%) của một <see cref="LifeGoal"/> từ Milestones và Linked Habits.</summary>
    public static GoalProgressSummary ComputeGoalProgress(
        LifeGoal goal,
        IReadOnlyList<GoalMilestone> milestones,
        IReadOnlyList<Habit> linkedHabits,
        IReadOnlyDictionary<Guid, IReadOnlyList<DayLog>> logsByHabit,
        DateOnly asOfDay,
        IScheduleCalculator? schedule = null)
    {
        ArgumentNullException.ThrowIfNull(goal);
        ArgumentNullException.ThrowIfNull(milestones);
        ArgumentNullException.ThrowIfNull(linkedHabits);
        ArgumentNullException.ThrowIfNull(logsByHabit);

        var totalMilestones = milestones.Count;
        var completedMilestones = milestones.Count(m => m.IsDone);
        var milestonePercent = totalMilestones > 0
            ? (completedMilestones * 100.0) / totalMilestones
            : 0.0;

        var activeLinked = linkedHabits.Where(h => h.IsActive).ToList();
        var habitStrengthPercent = activeLinked.Count > 0
            ? ComputeAverageHabitStrength(activeLinked, logsByHabit, asOfDay, schedule)
            : 0.0;

        double overall;
        if (goal.Status == GoalStatus.Completed)
        {
            overall = 100.0;
        }
        else if (totalMilestones > 0 && activeLinked.Count > 0)
        {
            overall = (MilestoneWeight * milestonePercent) + (HabitStrengthWeight * habitStrengthPercent);
        }
        else if (totalMilestones > 0)
        {
            overall = milestonePercent;
        }
        else if (activeLinked.Count > 0)
        {
            overall = habitStrengthPercent;
        }
        else
        {
            overall = 0.0;
        }

        return new GoalProgressSummary(
            OverallPercent: Math.Clamp(Math.Round(overall, 1), 0.0, 100.0),
            MilestonePercent: Math.Clamp(Math.Round(milestonePercent, 1), 0.0, 100.0),
            HabitStrengthPercent: Math.Clamp(Math.Round(habitStrengthPercent, 1), 0.0, 100.0),
            CompletedMilestones: completedMilestones,
            TotalMilestones: totalMilestones,
            LinkedHabitCount: activeLinked.Count);
    }

    private static double ComputeDayCheckValue(Habit habit, DayLog log)
    {
        if (habit.Kind == HabitKind.Quit)
        {
            return log.Status == DayStatus.Failed || log.Value > 0 ? 0.0 : 1.0;
        }

        if (log.Status == DayStatus.Done)
        {
            return 1.0;
        }

        if (log.Status == DayStatus.Partial && habit.EffectiveTarget > 0)
        {
            return Math.Clamp((double)log.Value / habit.EffectiveTarget, 0.0, 1.0);
        }

        return 0.0;
    }

    private static double EstimateDailyFrequencyRatio(Habit habit) => habit.Frequency switch
    {
        HabitFrequency.Daily => habit.SkipWeekends ? 5.0 / 7.0 : 1.0,
        HabitFrequency.TimesPerWeek w => Math.Clamp(w.Times / 7.0, 1.0 / 7.0, 1.0),
        HabitFrequency.TimesPerMonth m => Math.Clamp(m.Times / 30.0, 1.0 / 30.0, 1.0),
        HabitFrequency.EveryNDays n => Math.Clamp(1.0 / Math.Max(1, n.N), 1.0 / 30.0, 1.0),
        HabitFrequency.WeekDays wd => Math.Clamp(CountSetBits((int)wd.Days) / 7.0, 1.0 / 7.0, 1.0),
        _ => 1.0
    };

    private static int CountSetBits(int mask)
    {
        var count = 0;
        while (mask != 0)
        {
            count += mask & 1;
            mask >>= 1;
        }

        return Math.Max(1, count);
    }
}
