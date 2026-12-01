using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Momentum;
using HabitGrid.Core.Domain.Phases;
using HabitGrid.Core.Domain.Substeps;
using IDayProvider = HabitGrid.Core.Services.IDayProvider;

namespace HabitGrid.Presentation.Services;

/// <summary>Kết quả hợp nhất sau một lần check-in qua <see cref="CheckInOrchestrator"/>.</summary>
public sealed record CheckInOutcome(
    bool Succeeded,
    string? ErrorCode,
    DayLog? PreviousLog,
    DayLog? NewLog,
    int CoinsDelta = 0,
    int CoinsBalance = 0,
    bool IsPerfectDay = false,
    MomentumResult? Momentum = null,
    PhaseEvaluation? Phase = null,
    DateOnly? RepairedDay = null,
    HabitStackSuggestion? StackSuggestion = null,
    IReadOnlyList<Habit>? StackChain = null,
    GamificationSnapshot? Gamification = null)
{
    public static CheckInOutcome Blocked(string errorCode, DayLog? current = null) =>
        new(false, errorCode, current, current);
}

/// <summary>
/// Đầu mối check-in thống nhất cho toàn ứng dụng (WinUI, WidgetHost, Routine, Focus, Toast):
/// - Hỗ trợ Boolean, Count, Duration, Quit, Dual (+1 / −1 kể cả khi Value == 0), và Substeps.
/// - Cộng/thu hồi XP + Xu (×2 cho Goal of the Day, thưởng Perfect Day, phạt nhẹ Dual âm) trong một luồng.
/// - Tính lại Momentum, kiểm tra thăng cấp Evolving Phase, tự hàn gắn 2-day bounce-back và đánh giá Habit Stack đa tầng (A → B → C).
/// </summary>
public sealed class CheckInOrchestrator
{
    public const int PerfectDayBonusCoins = 15;
    public const int MaxLogValue = 100_000;
    public const int MaxStackDepth = 5;

    private readonly IHabitRepository _habits;
    private readonly IDayLogRepository _logs;
    private readonly IDayProvider _days;
    private readonly ISettingsStore? _settings;
    private readonly RewardService? _rewards;
    private readonly GoalOfTheDayService? _goalOfDay;
    private readonly GamificationService? _gamification;
    private readonly GentleRepairService? _gentleRepair;
    private readonly RollingLogCache? _logCache;
    private readonly IScheduleCalculator _schedule;

    public CheckInOrchestrator(
        IHabitRepository habits,
        IDayLogRepository logs,
        IDayProvider days,
        ISettingsStore? settings = null,
        RewardService? rewards = null,
        GoalOfTheDayService? goalOfDay = null,
        GamificationService? gamification = null,
        GentleRepairService? gentleRepair = null,
        RollingLogCache? logCache = null,
        IScheduleCalculator? schedule = null)
    {
        _habits = habits ?? throw new ArgumentNullException(nameof(habits));
        _logs = logs ?? throw new ArgumentNullException(nameof(logs));
        _days = days ?? throw new ArgumentNullException(nameof(days));
        _settings = settings;
        _rewards = rewards;
        _goalOfDay = goalOfDay ?? (settings is not null ? new GoalOfTheDayService(settings) : null);
        _gamification = gamification;
        _gentleRepair = gentleRepair;
        _logCache = logCache;
        _schedule = schedule ?? new ScheduleCalculator();
    }

    /// <summary>Phát sau mỗi lần check-in thành công (để WinUI/WidgetHost đẩy tín hiệu IPC).</summary>
    public event EventHandler<CheckInOutcome>? CheckInCompleted;

    /// <summary>Check-in một chạm: Boolean đảo 0/1; Duration đảo 0/target; Count/Dual/Quit +1.</summary>
    public Task<CheckInOutcome> ToggleAsync(Guid habitId, DateOnly? day = null, CancellationToken ct = default) =>
        ExecuteAsync(
            habitId,
            day ?? _days.GetToday(),
            (habit, existing, effectiveTarget) =>
            {
                var current = existing?.Status == DayStatus.Skipped ? 0 : existing?.Value ?? 0;
                var nextValue = habit.Kind switch
                {
                    HabitKind.Boolean => current > 0 ? 0 : 1,
                    HabitKind.Duration => current >= effectiveTarget ? 0 : effectiveTarget,
                    _ => Math.Clamp(current + 1, 0, MaxLogValue)
                };

                return BuildLog(habit, existing, day ?? _days.GetToday(), nextValue, existing?.NegativeValue ?? 0, existing?.CompletedSubstepIds, effectiveTarget);
            },
            protectFrozen: true,
            dualNegativeDelta: 0,
            ct);

    /// <summary>Tăng/giảm giá trị dương theo <paramref name="delta"/>.</summary>
    public Task<CheckInOutcome> AdjustAsync(Guid habitId, int delta, DateOnly? day = null, CancellationToken ct = default)
    {
        var targetDay = day ?? _days.GetToday();
        return ExecuteAsync(
            habitId,
            targetDay,
            (habit, existing, effectiveTarget) =>
            {
                var current = existing?.Status == DayStatus.Skipped ? 0 : existing?.Value ?? 0;
                var nextValue = habit.Kind == HabitKind.Boolean
                    ? (delta > 0 ? 1 : 0)
                    : Math.Clamp(current + delta, 0, MaxLogValue);
                return BuildLog(habit, existing, targetDay, nextValue, existing?.NegativeValue ?? 0, existing?.CompletedSubstepIds, effectiveTarget);
            },
            protectFrozen: true,
            dualNegativeDelta: 0,
            ct);
    }

    /// <summary>Đặt giá trị cụ thể cho ngày.</summary>
    public Task<CheckInOutcome> SetValueAsync(Guid habitId, int value, DateOnly? day = null, CancellationToken ct = default)
    {
        var targetDay = day ?? _days.GetToday();
        return ExecuteAsync(
            habitId,
            targetDay,
            (habit, existing, effectiveTarget) =>
            {
                var clamped = Math.Clamp(value, 0, MaxLogValue);
                return BuildLog(habit, existing, targetDay, clamped, existing?.NegativeValue ?? 0, existing?.CompletedSubstepIds, effectiveTarget);
            },
            protectFrozen: false,
            dualNegativeDelta: 0,
            ct);
    }

    /// <summary>
    /// Ghi nhận chiều tiêu cực (−1) cho thói quen <see cref="HabitKind.Dual"/> qua <see cref="DayLog.NegativeValue"/>,
    /// hoạt động ngay cả khi <see cref="DayLog.Value"/> == 0.
    /// </summary>
    public Task<CheckInOutcome> RecordDualNegativeAsync(Guid habitId, int delta = 1, DateOnly? day = null, CancellationToken ct = default)
    {
        var targetDay = day ?? _days.GetToday();
        return ExecuteAsync(
            habitId,
            targetDay,
            (habit, existing, effectiveTarget) =>
            {
                if (habit.Kind != HabitKind.Dual)
                {
                    return existing;
                }

                var currentNeg = existing?.NegativeValue ?? 0;
                var nextNeg = Math.Clamp(currentNeg + delta, 0, MaxLogValue);
                var currentVal = existing?.Status == DayStatus.Skipped ? 0 : existing?.Value ?? 0;
                return BuildLog(habit, existing, targetDay, currentVal, nextNeg, existing?.CompletedSubstepIds, effectiveTarget);
            },
            protectFrozen: true,
            dualNegativeDelta: delta,
            ct);
    }

    /// <summary>
    /// Bật/tắt một bước con (Substep). Khi tick đủ toàn bộ bước con sẽ tự động đánh dấu hoàn thành thói quen cha.
    /// </summary>
    public Task<CheckInOutcome> ToggleSubstepAsync(Guid habitId, Guid substepId, DateOnly? day = null, CancellationToken ct = default)
    {
        var targetDay = day ?? _days.GetToday();
        return ExecuteAsync(
            habitId,
            targetDay,
            (habit, existing, effectiveTarget) =>
            {
                if (habit.Substeps.Count == 0)
                {
                    return existing;
                }

                var nextCompleted = HabitSubstepRules.ToggleSubstep(habit.Substeps, existing?.CompletedSubstepIds, substepId);
                var progress = HabitSubstepRules.EvaluateProgress(habit.Substeps, nextCompleted);

                var nextValue = habit.Kind switch
                {
                    HabitKind.Boolean => progress.IsAllCompleted ? 1 : 0,
                    HabitKind.Quit => existing?.Value ?? 0,
                    _ => progress.IsAllCompleted
                        ? effectiveTarget
                        : progress.CompletedCount == 0
                            ? 0
                            : Math.Clamp((int)Math.Round(effectiveTarget * progress.Ratio), 1, Math.Max(1, effectiveTarget - 1))
                };

                return BuildLog(habit, existing, targetDay, nextValue, existing?.NegativeValue ?? 0, nextCompleted, effectiveTarget);
            },
            protectFrozen: true,
            dualNegativeDelta: 0,
            ct);
    }

    /// <summary>Đánh giá chuỗi Habit Stacking đa tầng (A → B → C), bỏ qua bước đã xong và chống vòng lặp.</summary>
    public async Task<(HabitStackSuggestion? Suggestion, IReadOnlyList<Habit> Chain)> EvaluateMultiStepStackAsync(
        Guid completedHabitId,
        DateOnly day,
        CancellationToken ct = default)
    {
        if (_settings is null)
        {
            return (null, []);
        }

        var raw = await _settings.GetAsync(SettingKeys.HabitStacks, ct);
        var rules = HabitStackRules.ParseRules(raw);
        if (rules.Count == 0)
        {
            return (null, []);
        }

        var active = await _habits.GetAllActiveAsync(ct);
        var habitById = active.ToDictionary(h => h.Id);
        if (!habitById.TryGetValue(completedHabitId, out var rootTrigger))
        {
            return (null, []);
        }

        var dayLogs = await _logs.GetForDayAsync(day, ct);
        var doneSet = dayLogs
            .Where(l => l.Status == DayStatus.Done)
            .Select(l => l.HabitId)
            .ToHashSet();

        var chain = new List<Habit>();
        HabitStackSuggestion? firstSuggestion = null;
        var visited = new HashSet<Guid> { completedHabitId };
        var currentId = completedHabitId;

        for (var depth = 0; depth < MaxStackDepth; depth++)
        {
            var nextRule = rules.FirstOrDefault(r => r.TriggerHabitId == currentId && !visited.Contains(r.NextHabitId));
            if (nextRule is null || !habitById.TryGetValue(nextRule.NextHabitId, out var nextHabit))
            {
                break;
            }

            visited.Add(nextHabit.Id);

            if (!doneSet.Contains(nextHabit.Id))
            {
                chain.Add(nextHabit);
                firstSuggestion ??= new HabitStackSuggestion(rootTrigger, nextHabit, nextRule.CueNote);
            }

            currentId = nextHabit.Id;
        }

        return (firstSuggestion, chain);
    }

    private async Task<CheckInOutcome> ExecuteAsync(
        Guid habitId,
        DateOnly day,
        Func<Habit, DayLog?, int, DayLog?> transform,
        bool protectFrozen,
        int dualNegativeDelta,
        CancellationToken ct)
    {
        var habit = await _habits.GetByIdAsync(habitId, ct);
        if (habit is null)
        {
            return CheckInOutcome.Blocked("habit.not_found");
        }

        if (_settings is not null && (await ReadOnlyHabits.LoadAsync(_settings, ct)).Contains(habitId))
        {
            return CheckInOutcome.Blocked("plan.readonly", await _logs.GetAsync(habitId, day, ct));
        }

        if (day < habit.StartDate)
        {
            return CheckInOutcome.Blocked("day.before_start", await _logs.GetAsync(habitId, day, ct));
        }

        var today = _days.GetToday();
        var logsBefore = await LoadHabitLogsAsync(habitId, today, ct);
        var phaseBefore = HabitPhaseEngine.EvaluatePhase(habit, logsBefore, today);
        var effectiveTarget = phaseBefore.EffectiveTarget;

        var wasPerfectBefore = day == today && await IsPerfectDayAsync(today, ct);

        DayLog? previousLog = null;
        var updatedLog = await _logs.UpdateAsync(habitId, day, (h, existing) =>
        {
            previousLog = existing;
            if (protectFrozen && existing?.Status == DayStatus.Frozen)
            {
                return existing;
            }

            return transform(h, existing, effectiveTarget);
        }, ct);

        // Cập nhật cache nội bộ ngay để Momentum/Phase/Gamification thấy dữ liệu mới nhất.
        if (_logCache is not null)
        {
            if (updatedLog is null)
            {
                _logCache.RemoveLocal(habitId, day);
            }
            else
            {
                _logCache.UpsertLocal(updatedLog);
            }
        }

        var wasDone = previousLog?.Status == DayStatus.Done;
        var isDoneNow = updatedLog?.Status == DayStatus.Done;

        // 1. Xu (RewardService): ×2 khi GoalOfTheDay, thưởng Perfect Day, phạt nhẹ khi ghi nhận Dual âm.
        var coinsDelta = 0;
        var coinsBalance = 0;
        var isPerfectNow = day == today && isDoneNow && await IsPerfectDayAsync(today, ct);

        if (_rewards is not null)
        {
            var isGoal = day == today
                && _goalOfDay is not null
                && GoalOfTheDayRules.IsGoal(await _goalOfDay.GetGoalHabitIdAsync(today, ct), habitId);

            if (!wasDone && isDoneNow && habit.Kind != HabitKind.Quit)
            {
                coinsDelta += RewardWallet.EarnForCheckIn(isGoal);
            }
            else if (wasDone && !isDoneNow && habit.Kind != HabitKind.Quit)
            {
                coinsDelta -= RewardWallet.EarnForCheckIn(isGoal);
            }

            if (isPerfectNow && !wasPerfectBefore)
            {
                coinsDelta += PerfectDayBonusCoins;
            }

            var prevNeg = previousLog?.NegativeValue ?? 0;
            var newNeg = updatedLog?.NegativeValue ?? 0;
            if (dualNegativeDelta != 0 && newNeg != prevNeg)
            {
                var negDiff = newNeg - prevNeg;
                coinsDelta -= negDiff * RewardWallet.DualNegativePenalty;
            }

            coinsBalance = coinsDelta != 0
                ? await _rewards.AddCoinsAsync(coinsDelta, ct)
                : await _rewards.GetBalanceAsync(ct);
        }

        // 2. Nạp lại nhật ký sau ghi để tính Momentum, Evolving Phase, và Bounce-Back Repair.
        var logsAfter = await LoadHabitLogsAsync(habitId, today, ct);
        DateOnly? repairedDay = null;
        if (day == today && !wasDone && isDoneNow)
        {
            if (_gentleRepair is not null)
            {
                repairedDay = await _gentleRepair.TryBounceBackRepairAsync(habitId, today, ct);
            }
            else
            {
                var bounceDay = GentleStreakRules.FindBounceBackRepairableDay(habit, logsAfter, today, _schedule);
                if (bounceDay is not null)
                {
                    var frozenLog = new DayLog
                    {
                        HabitId = habitId,
                        Day = bounceDay.Value,
                        Value = effectiveTarget,
                        Status = DayStatus.Frozen,
                        Note = "Bounce-back repair",
                        CheckedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    };
                    await _logs.UpsertAsync(frozenLog, ct);
                    _logCache?.UpsertLocal(frozenLog);
                    repairedDay = bounceDay;
                }
            }

            if (repairedDay is not null)
            {
                logsAfter = await LoadHabitLogsAsync(habitId, today, ct);
            }
        }

        var momentum = MomentumCalculator.Calculate(habit, logsAfter, today, windowDays: 30, _schedule);
        var phaseAfter = HabitPhaseEngine.EvaluatePhase(habit, logsAfter, today);

        // 3. XP & Huy hiệu (GamificationService).
        GamificationSnapshot? gamification = null;
        if (_gamification is not null)
        {
            gamification = await _gamification.RefreshAsync(ct);
        }

        // 4. Habit Stacking đa tầng (A → B → C).
        HabitStackSuggestion? stackSuggestion = null;
        IReadOnlyList<Habit> stackChain = [];
        if (day == today && !wasDone && isDoneNow)
        {
            (stackSuggestion, stackChain) = await EvaluateMultiStepStackAsync(habitId, day, ct);
        }

        var outcome = new CheckInOutcome(
            Succeeded: true,
            ErrorCode: null,
            PreviousLog: previousLog,
            NewLog: updatedLog,
            CoinsDelta: coinsDelta,
            CoinsBalance: coinsBalance,
            IsPerfectDay: isPerfectNow,
            Momentum: momentum,
            Phase: phaseAfter,
            RepairedDay: repairedDay,
            StackSuggestion: stackSuggestion,
            StackChain: stackChain,
            Gamification: gamification);

        CheckInCompleted?.Invoke(this, outcome);
        return outcome;
    }

    private async Task<IReadOnlyList<DayLog>> LoadHabitLogsAsync(Guid habitId, DateOnly today, CancellationToken ct) =>
        _logCache is not null
            ? await _logCache.GetForHabitAsync(habitId, today, ct)
            : await _logs.GetAllForHabitAsync(habitId, ct);

    private async Task<bool> IsPerfectDayAsync(DateOnly day, CancellationToken ct)
    {
        var active = await _habits.GetAllActiveAsync(ct);
        var scheduled = active
            .Where(h => h.Kind != HabitKind.Quit && day >= h.StartDate && _schedule.IsScheduled(h, day))
            .ToList();

        if (scheduled.Count == 0)
        {
            return false;
        }

        var logs = await _logs.GetForDayAsync(day, ct);
        var byHabit = logs.GroupBy(l => l.HabitId).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.UpdatedAt).First());

        var trackableCount = 0;
        foreach (var habit in scheduled)
        {
            var status = byHabit.TryGetValue(habit.Id, out var log) ? log.Status : DayStatus.None;
            if (status is DayStatus.Skipped or DayStatus.Frozen)
            {
                continue;
            }

            trackableCount++;
            if (status != DayStatus.Done)
            {
                return false;
            }
        }

        return trackableCount > 0;
    }

    private static DayLog? BuildLog(
        Habit habit,
        DayLog? existing,
        DateOnly day,
        int value,
        int negativeValue,
        IReadOnlyList<Guid>? completedSubsteps,
        int effectiveTarget)
    {
        var effectiveHabit = effectiveTarget != habit.EffectiveTarget && habit.Kind is HabitKind.Count or HabitKind.Duration or HabitKind.Dual
            ? new Habit
            {
                Id = habit.Id,
                Kind = habit.Kind,
                Target = new HabitTarget(effectiveTarget, habit.Target.Unit)
            }
            : habit;

        var normalized = DayLogRules.Normalize(effectiveHabit, new DayLog
        {
            HabitId = habit.Id,
            Day = day,
            Value = value,
            NegativeValue = negativeValue,
            CompletedSubstepIds = completedSubsteps,
            Note = existing?.Note,
            Mood = existing?.Mood,
            Status = DayStatus.None,
            CheckedAt = value > 0 || negativeValue > 0 ? DateTime.UtcNow : existing?.CheckedAt,
            UpdatedAt = DateTime.UtcNow
        });

        var hasSubsteps = normalized.CompletedSubstepIds is { Count: > 0 };
        var isBlank = normalized.Value == 0
            && normalized.NegativeValue == 0
            && !hasSubsteps
            && normalized.Note is null
            && normalized.Mood is null
            && normalized.Status is DayStatus.None or DayStatus.Done;

        return isBlank ? null : normalized;
    }
}
