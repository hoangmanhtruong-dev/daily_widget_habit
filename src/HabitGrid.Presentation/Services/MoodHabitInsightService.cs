using HabitGrid.Core.Domain;

namespace HabitGrid.Presentation.Services;

/// <summary>Tương quan giữa hoàn thành một thói quen và điểm tâm trạng trung bình trong ngày.</summary>
public sealed record MoodHabitInsight(
    Guid HabitId,
    string HabitName,
    string HabitEmoji,
    int LiftPercent,
    double AvgWhenDone,
    double AvgWhenMissed,
    int SampleDays);

/// <summary>
/// Phân tích mối liên hệ giữa mood hằng ngày và thói quen đã hoàn thành.
/// Chỉ trả kết quả khi có đủ tối thiểu 7 ngày dữ liệu mood.
/// </summary>
public static class MoodHabitInsightCalculator
{
    public const int DefaultMinMoodDays = 7;

    public static MoodHabitInsight? Compute(
        IReadOnlyList<Habit> habits,
        IReadOnlyDictionary<Guid, IReadOnlyList<DayLog>> logsByHabit,
        IReadOnlyDictionary<DateOnly, DayMood> moods,
        int minMoodDays = DefaultMinMoodDays)
    {
        if (moods.Count < minMoodDays || habits.Count == 0)
        {
            return null;
        }

        MoodHabitInsight? best = null;

        foreach (var habit in habits.Where(h => h.IsActive))
        {
            var doneDays = new HashSet<DateOnly>();
            if (logsByHabit.TryGetValue(habit.Id, out var list))
            {
                foreach (var log in list)
                {
                    if (log.Status == DayStatus.Done)
                    {
                        doneDays.Add(log.Day);
                    }
                }
            }

            double sumDone = 0;
            int countDone = 0;
            double sumMissed = 0;
            int countMissed = 0;

            foreach (var (day, mood) in moods)
            {
                if (doneDays.Contains(day))
                {
                    sumDone += mood.Mood;
                    countDone++;
                }
                else
                {
                    sumMissed += mood.Mood;
                    countMissed++;
                }
            }

            if (countDone < 2 || countMissed < 2)
            {
                continue;
            }

            var avgDone = sumDone / countDone;
            var avgMissed = sumMissed / countMissed;
            if (avgMissed <= 0 || avgDone <= avgMissed)
            {
                continue;
            }

            var lift = (int)Math.Round(((avgDone - avgMissed) / avgMissed) * 100.0);
            if (lift <= 0)
            {
                continue;
            }

            if (best is null || lift > best.LiftPercent)
            {
                best = new MoodHabitInsight(
                    habit.Id,
                    habit.Name,
                    habit.Icon.Value,
                    lift,
                    avgDone,
                    avgMissed,
                    moods.Count);
            }
        }

        return best;
    }
}
