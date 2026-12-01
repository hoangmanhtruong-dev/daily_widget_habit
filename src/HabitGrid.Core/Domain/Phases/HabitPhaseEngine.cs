namespace HabitGrid.Core.Domain.Phases;

/// <summary>Một giai đoạn tiến hóa của thói quen (Evolving Habits — Pro).</summary>
public sealed record HabitPhase(
    int Order,
    string Label,
    int TargetValue,
    string? Unit = null,
    int DurationDays = 14);

/// <summary>Kết quả đánh giá giai đoạn hiện tại của một thói quen tiến hóa.</summary>
public sealed record PhaseEvaluation(
    HabitPhase? CurrentPhase,
    HabitPhase? NextPhase,
    int PhaseIndex,
    int TotalPhases,
    int EffectiveTarget,
    string? EffectiveUnit,
    int CompletedDaysInPhase,
    int RequiredDaysInPhase,
    bool JustLeveledUp,
    bool IsMaxPhase)
{
    public double Progress => RequiredDaysInPhase <= 0
        ? 1.0
        : Math.Clamp(CompletedDaysInPhase / (double)RequiredDaysInPhase, 0.0, 1.0);
}

/// <summary>
/// Động cơ Evolving Habits: tự động xác định giai đoạn hiện tại dựa trên số ngày đạt chuẩn (Done),
/// trả về mục tiêu hiệu lực và phát hiện thời điểm thăng cấp giai đoạn.
/// </summary>
public static class HabitPhaseEngine
{
    public static PhaseEvaluation EvaluatePhase(Habit habit, IReadOnlyList<DayLog> logs, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(habit);
        ArgumentNullException.ThrowIfNull(logs);

        if (habit.Phases is not { Count: > 0 })
        {
            return new PhaseEvaluation(
                CurrentPhase: null,
                NextPhase: null,
                PhaseIndex: -1,
                TotalPhases: 0,
                EffectiveTarget: habit.EffectiveTarget,
                EffectiveUnit: habit.Target.Unit,
                CompletedDaysInPhase: 0,
                RequiredDaysInPhase: 0,
                JustLeveledUp: false,
                IsMaxPhase: true);
        }

        var ordered = habit.Phases.OrderBy(p => p.Order).ToList();

        var latestByDay = logs
            .Where(l => l.HabitId == habit.Id && l.Day <= today)
            .GroupBy(l => l.Day)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.UpdatedAt).First());

        var doneDays = latestByDay.Values.Count(l => l.Status == DayStatus.Done);
        var todayDone = latestByDay.TryGetValue(today, out var todayLog) && todayLog.Status == DayStatus.Done;

        var remaining = doneDays;
        var phaseIndex = 0;

        for (var i = 0; i < ordered.Count - 1; i++)
        {
            var required = Math.Max(1, ordered[i].DurationDays);
            if (remaining >= required)
            {
                remaining -= required;
                phaseIndex = i + 1;
            }
            else
            {
                phaseIndex = i;
                break;
            }
        }

        var current = ordered[phaseIndex];
        var isMaxPhase = phaseIndex == ordered.Count - 1;
        var next = isMaxPhase ? null : ordered[phaseIndex + 1];
        var requiredInPhase = Math.Max(1, current.DurationDays);

        // Thăng cấp ngay trong hôm nay nếu hôm nay Done và đúng ngày hôm nay vừa đẩy sang giai đoạn mới (remaining == 0).
        var justLeveledUp = todayDone && phaseIndex > 0 && remaining == 0;

        return new PhaseEvaluation(
            CurrentPhase: current,
            NextPhase: next,
            PhaseIndex: phaseIndex,
            TotalPhases: ordered.Count,
            EffectiveTarget: Math.Max(1, current.TargetValue),
            EffectiveUnit: current.Unit ?? habit.Target.Unit,
            CompletedDaysInPhase: remaining,
            RequiredDaysInPhase: requiredInPhase,
            JustLeveledUp: justLeveledUp,
            IsMaxPhase: isMaxPhase);
    }
}
