using System.Globalization;
using HabitGrid.Core.Domain.Focus;

namespace HabitGrid.Core.Domain.Insights;

public enum CoachRecommendationKind
{
    TimeDrift,
    BurnoutShield,
    MoodLift,
    FocusLift,
    HabitStackLift
}

public enum CoachSeverity
{
    Info,
    Suggestion,
    Warning
}

/// <summary>Một gợi ý hành động từ Smart Local Coach (100% offline trên thiết bị).</summary>
public sealed record CoachRecommendation(
    CoachRecommendationKind Kind,
    CoachSeverity Severity,
    Guid? HabitId,
    string? HabitName,
    string TitleKey,
    string DescriptionKey,
    IReadOnlyDictionary<string, string> Parameters,
    TimeOnly? SuggestedReminderTime = null,
    int? SuggestedTargetValue = null,
    double? LiftPercent = null);

/// <summary>
/// Động cơ phân tích 100% offline (Pro):
/// 1. Time-Drift Detection: giờ check-in thực tế lệch > 90 phút so với giờ nhắc trong 14 ngày gần nhất.
/// 2. Burnout Shield: tỷ lệ hoàn thành < 30% trong 10 ngày có lịch gần nhất -> đề xuất giảm tạm 50% mục tiêu.
/// 3. Mood × Focus × Habit Lift Correlations: phát hiện thói quen nâng tâm trạng, tăng giờ Focus hoặc kéo thói quen khác.
/// </summary>
public static class SmartLocalCoach
{
    public const int TimeDriftWindowDays = 14;
    public const int TimeDriftMinSamples = 5;
    public const int TimeDriftThresholdMinutes = 90;

    public const int BurnoutWindowScheduledDays = 10;
    public const double BurnoutThresholdRate = 0.30;

    public const int CorrelationWindowDays = 60;
    public const int MinCorrelationSamples = 5;

    public static IReadOnlyList<CoachRecommendation> Analyze(
        IReadOnlyList<Habit> habits,
        IReadOnlyList<DayLog> logs,
        DateOnly today,
        IReadOnlyList<FocusRecord>? focusRecords = null,
        IReadOnlyDictionary<DateOnly, int>? dayMoods = null,
        IScheduleCalculator? schedule = null,
        TimeZoneInfo? timeZone = null)
    {
        ArgumentNullException.ThrowIfNull(habits);
        ArgumentNullException.ThrowIfNull(logs);

        schedule ??= new ScheduleCalculator();
        timeZone ??= TimeZoneInfo.Local;

        var active = habits
            .Where(h => h.IsActive && h.Kind != HabitKind.Quit)
            .OrderBy(h => h.SortKey, StringComparer.Ordinal)
            .ToList();

        var latest = InsightsCalculator.Latest(logs);
        var byHabit = latest.Values
            .GroupBy(l => l.HabitId)
            .ToDictionary(g => g.Key, g => g.ToDictionary(x => x.Day));

        var results = new List<CoachRecommendation>();

        // 1. Burnout Shield (<30% over 10 scheduled days)
        foreach (var habit in active)
        {
            if (DetectBurnout(habit, byHabit.GetValueOrDefault(habit.Id), today, schedule) is { } burnout)
            {
                results.Add(burnout);
            }
        }

        // 2. Time-Drift Detection (>90 min avg drift over last 14 days)
        foreach (var habit in active.Where(h => h.Reminders.Count > 0))
        {
            if (DetectTimeDrift(habit, byHabit.GetValueOrDefault(habit.Id), today, timeZone) is { } drift)
            {
                results.Add(drift);
            }
        }

        // 3. Mood × Focus × Habit Lift Correlations
        var moodByDay = BuildMoodMap(latest.Values, dayMoods);
        var focusByDay = BuildFocusMap(focusRecords);

        var bestMoodLift = FindBestMoodLift(active, byHabit, moodByDay, today, schedule);
        if (bestMoodLift is not null)
        {
            results.Add(bestMoodLift);
        }

        var bestFocusLift = FindBestFocusLift(active, byHabit, focusByDay, today, schedule);
        if (bestFocusLift is not null)
        {
            results.Add(bestFocusLift);
        }

        var habitCorrelations = AdvancedInsights.Correlations(habits, logs, today, schedule);
        if (habitCorrelations.Count > 0)
        {
            var top = habitCorrelations[0];
            var liftPct = Math.Round(top.Lift * 100.0, 1);
            results.Add(new CoachRecommendation(
                CoachRecommendationKind.HabitStackLift,
                CoachSeverity.Info,
                top.A.Id,
                top.A.Name,
                "coach.habit_lift.title",
                "coach.habit_lift.desc",
                new Dictionary<string, string>
                {
                    ["habitA"] = top.A.Name,
                    ["habitB"] = top.B.Name,
                    ["liftPercent"] = liftPct.ToString("0.#", CultureInfo.InvariantCulture)
                },
                LiftPercent: liftPct));
        }

        return results;
    }

    private static CoachRecommendation? DetectTimeDrift(
        Habit habit,
        Dictionary<DateOnly, DayLog>? habitLogs,
        DateOnly today,
        TimeZoneInfo timeZone)
    {
        if (habitLogs is null || habit.Reminders.Count == 0)
        {
            return null;
        }

        var from = today.AddDays(-(TimeDriftWindowDays - 1));
        var reminder = habit.Reminders[0].Time;
        var reminderMinutes = reminder.Hour * 60 + reminder.Minute;

        var checkedMinutes = new List<double>();
        var drifts = new List<double>();

        foreach (var log in habitLogs.Values)
        {
            if (log.Day < from || log.Day > today || log.Status != DayStatus.Done || log.CheckedAt is not { } checkedAt)
            {
                continue;
            }

            var local = checkedAt.Kind == DateTimeKind.Utc
                ? TimeZoneInfo.ConvertTimeFromUtc(checkedAt, timeZone)
                : checkedAt;

            var actualMin = local.Hour * 60 + local.Minute;
            var rawDiff = Math.Abs(actualMin - reminderMinutes);
            var circularDiff = Math.Min(rawDiff, 1440 - rawDiff);

            checkedMinutes.Add(actualMin);
            drifts.Add(circularDiff);
        }

        if (drifts.Count < TimeDriftMinSamples)
        {
            return null;
        }

        var avgDrift = drifts.Average();
        if (avgDrift <= TimeDriftThresholdMinutes)
        {
            return null;
        }

        // Trung bình vòng tròn theo góc 24h để xử lý đúng quanh nửa đêm.
        var sinSum = checkedMinutes.Sum(m => Math.Sin(m / 1440.0 * 2.0 * Math.PI));
        var cosSum = checkedMinutes.Sum(m => Math.Cos(m / 1440.0 * 2.0 * Math.PI));
        var angle = Math.Atan2(sinSum, cosSum);
        if (angle < 0)
        {
            angle += 2.0 * Math.PI;
        }

        var avgMin = (int)Math.Round(angle / (2.0 * Math.PI) * 1440.0) % 1440;
        var roundedMin = ((avgMin + 7) / 15 * 15) % 1440;
        var suggested = new TimeOnly(roundedMin / 60, roundedMin % 60);

        return new CoachRecommendation(
            CoachRecommendationKind.TimeDrift,
            CoachSeverity.Suggestion,
            habit.Id,
            habit.Name,
            "coach.time_drift.title",
            "coach.time_drift.desc",
            new Dictionary<string, string>
            {
                ["habit"] = habit.Name,
                ["reminderTime"] = reminder.ToString("HH:mm", CultureInfo.InvariantCulture),
                ["suggestedTime"] = suggested.ToString("HH:mm", CultureInfo.InvariantCulture),
                ["driftMinutes"] = ((int)Math.Round(avgDrift)).ToString(CultureInfo.InvariantCulture)
            },
            SuggestedReminderTime: suggested);
    }

    private static CoachRecommendation? DetectBurnout(
        Habit habit,
        Dictionary<DateOnly, DayLog>? habitLogs,
        DateOnly today,
        IScheduleCalculator schedule)
    {
        var scheduledCount = 0;
        var doneCount = 0;

        // Xét 10 ngày có lịch gần nhất trước hôm nay (không tính Skipped/Frozen).
        for (var d = today.AddDays(-1); d >= habit.StartDate && d >= today.AddDays(-60) && scheduledCount < BurnoutWindowScheduledDays; d = d.AddDays(-1))
        {
            if (!schedule.IsScheduled(habit, d))
            {
                continue;
            }

            var status = habitLogs is not null && habitLogs.TryGetValue(d, out var log) ? log.Status : DayStatus.None;
            if (status is DayStatus.Skipped or DayStatus.Frozen)
            {
                continue;
            }

            scheduledCount++;
            if (status == DayStatus.Done)
            {
                doneCount++;
            }
        }

        if (scheduledCount < BurnoutWindowScheduledDays)
        {
            return null;
        }

        var rate = doneCount / (double)scheduledCount;
        if (rate >= BurnoutThresholdRate)
        {
            return null;
        }

        var suggestedTarget = Math.Max(1, (int)Math.Ceiling(habit.EffectiveTarget * 0.5));
        return new CoachRecommendation(
            CoachRecommendationKind.BurnoutShield,
            CoachSeverity.Warning,
            habit.Id,
            habit.Name,
            "coach.burnout.title",
            "coach.burnout.desc",
            new Dictionary<string, string>
            {
                ["habit"] = habit.Name,
                ["ratePercent"] = ((int)Math.Round(rate * 100)).ToString(CultureInfo.InvariantCulture),
                ["currentTarget"] = habit.EffectiveTarget.ToString(CultureInfo.InvariantCulture),
                ["suggestedTarget"] = suggestedTarget.ToString(CultureInfo.InvariantCulture)
            },
            SuggestedTargetValue: suggestedTarget);
    }

    private static Dictionary<DateOnly, double> BuildMoodMap(
        IEnumerable<DayLog> logs,
        IReadOnlyDictionary<DateOnly, int>? dayMoods)
    {
        var map = logs
            .Where(l => l.Mood is >= 1 and <= 5)
            .GroupBy(l => l.Day)
            .ToDictionary(g => g.Key, g => g.Average(l => l.Mood!.Value));

        if (dayMoods is not null)
        {
            foreach (var (day, mood) in dayMoods)
            {
                if (mood is >= 1 and <= 5)
                {
                    map[day] = mood;
                }
            }
        }

        return map;
    }

    private static Dictionary<DateOnly, int> BuildFocusMap(IReadOnlyList<FocusRecord>? focusRecords)
    {
        if (focusRecords is null || focusRecords.Count == 0)
        {
            return [];
        }

        return focusRecords
            .GroupBy(r => r.Day)
            .ToDictionary(g => g.Key, g => g.Sum(r => Math.Max(0, r.Minutes)));
    }

    private static CoachRecommendation? FindBestMoodLift(
        IReadOnlyList<Habit> habits,
        Dictionary<Guid, Dictionary<DateOnly, DayLog>> byHabit,
        Dictionary<DateOnly, double> moodByDay,
        DateOnly today,
        IScheduleCalculator schedule)
    {
        if (moodByDay.Count < MinCorrelationSamples * 2)
        {
            return null;
        }

        var from = today.AddDays(-(CorrelationWindowDays - 1));
        CoachRecommendation? best = null;
        var bestLift = 0.0;

        foreach (var habit in habits)
        {
            var habitLogs = byHabit.GetValueOrDefault(habit.Id);
            var doneMoods = new List<double>();
            var missMoods = new List<double>();

            foreach (var (day, mood) in moodByDay)
            {
                if (day < from || day > today || day < habit.StartDate || !schedule.IsScheduled(habit, day))
                {
                    continue;
                }

                var status = habitLogs is not null && habitLogs.TryGetValue(day, out var log) ? log.Status : DayStatus.None;
                if (status is DayStatus.Skipped or DayStatus.Frozen)
                {
                    continue;
                }

                if (status == DayStatus.Done)
                {
                    doneMoods.Add(mood);
                }
                else if (day < today)
                {
                    missMoods.Add(mood);
                }
            }

            if (doneMoods.Count < MinCorrelationSamples || missMoods.Count < MinCorrelationSamples)
            {
                continue;
            }

            var doneAvg = doneMoods.Average();
            var missAvg = missMoods.Average();
            var diff = doneAvg - missAvg;
            if (diff < 0.4 || missAvg <= 0)
            {
                continue;
            }

            var liftPct = Math.Round(diff / missAvg * 100.0, 1);
            if (liftPct > bestLift)
            {
                bestLift = liftPct;
                best = new CoachRecommendation(
                    CoachRecommendationKind.MoodLift,
                    CoachSeverity.Info,
                    habit.Id,
                    habit.Name,
                    "coach.mood_lift.title",
                    "coach.mood_lift.desc",
                    new Dictionary<string, string>
                    {
                        ["habit"] = habit.Name,
                        ["doneMood"] = doneAvg.ToString("0.0", CultureInfo.InvariantCulture),
                        ["otherMood"] = missAvg.ToString("0.0", CultureInfo.InvariantCulture),
                        ["liftPercent"] = liftPct.ToString("0.#", CultureInfo.InvariantCulture)
                    },
                    LiftPercent: liftPct);
            }
        }

        return best;
    }

    private static CoachRecommendation? FindBestFocusLift(
        IReadOnlyList<Habit> habits,
        Dictionary<Guid, Dictionary<DateOnly, DayLog>> byHabit,
        Dictionary<DateOnly, int> focusByDay,
        DateOnly today,
        IScheduleCalculator schedule)
    {
        if (focusByDay.Count == 0)
        {
            return null;
        }

        var from = today.AddDays(-(CorrelationWindowDays - 1));
        CoachRecommendation? best = null;
        var bestLift = 0.0;

        foreach (var habit in habits)
        {
            var habitLogs = byHabit.GetValueOrDefault(habit.Id);
            var doneFocus = new List<int>();
            var missFocus = new List<int>();

            for (var d = from < habit.StartDate ? habit.StartDate : from; d < today; d = d.AddDays(1))
            {
                if (!schedule.IsScheduled(habit, d))
                {
                    continue;
                }

                var status = habitLogs is not null && habitLogs.TryGetValue(d, out var log) ? log.Status : DayStatus.None;
                if (status is DayStatus.Skipped or DayStatus.Frozen)
                {
                    continue;
                }

                var mins = focusByDay.GetValueOrDefault(d, 0);
                if (status == DayStatus.Done)
                {
                    doneFocus.Add(mins);
                }
                else
                {
                    missFocus.Add(mins);
                }
            }

            if (doneFocus.Count < MinCorrelationSamples || missFocus.Count < MinCorrelationSamples)
            {
                continue;
            }

            var doneAvg = doneFocus.Average();
            var missAvg = missFocus.Average();
            var diff = doneAvg - missAvg;
            if (diff < 10.0)
            {
                continue;
            }

            var liftPct = missAvg > 0 ? Math.Round(diff / missAvg * 100.0, 1) : 100.0;
            if (liftPct < 25.0)
            {
                continue;
            }

            if (liftPct > bestLift)
            {
                bestLift = liftPct;
                best = new CoachRecommendation(
                    CoachRecommendationKind.FocusLift,
                    CoachSeverity.Info,
                    habit.Id,
                    habit.Name,
                    "coach.focus_lift.title",
                    "coach.focus_lift.desc",
                    new Dictionary<string, string>
                    {
                        ["habit"] = habit.Name,
                        ["doneMinutes"] = ((int)Math.Round(doneAvg)).ToString(CultureInfo.InvariantCulture),
                        ["otherMinutes"] = ((int)Math.Round(missAvg)).ToString(CultureInfo.InvariantCulture),
                        ["liftPercent"] = liftPct.ToString("0.#", CultureInfo.InvariantCulture)
                    },
                    LiftPercent: liftPct);
            }
        }

        return best;
    }
}
