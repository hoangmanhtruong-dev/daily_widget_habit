namespace HabitGrid.Core.Domain.Momentum;

/// <summary>Xu hướng đà thói quen hiện tại.</summary>
public enum MomentumTrend
{
    Steady,
    Rising,
    Dipping,
    Recovering
}

/// <summary>Một điểm trên đường cong Momentum theo ngày (0..100).</summary>
public sealed record MomentumPoint(
    DateOnly Day,
    int Score,
    int Delta,
    DayStatus Status,
    bool Scheduled);

/// <summary>Kết quả tính Momentum Score (0..100) và đường cong theo ngày lấy cảm hứng từ Polar Habits.</summary>
public sealed record MomentumResult(
    int CurrentScore,
    int PeakScore,
    int DeltaToday,
    MomentumTrend Trend,
    IReadOnlyList<MomentumPoint> Curve);

/// <summary>
/// Thuật toán Momentum Score (0..100):
/// - Hoàn thành liên tiếp tăng gia tốc mềm (+4, +5, +6... tối đa +12/ngày, trần 100).
/// - Ngày Partial giữ đà (+2) và xóa mạch lỡ.
/// - Ngày Skipped / Frozen / không có lịch giữ nguyên điểm (đi ngang, không phá mạch).
/// - Ngày hôm nay chưa làm xong (None) đi ngang để không phạt sớm giữa ngày.
/// - Ngày lỡ đầu tiên chỉ giảm nhẹ (-4); lỡ liên tiếp giảm nhanh hơn (-7, -10...), sàn 0.
/// </summary>
public static class MomentumCalculator
{
    public const int MaxScore = 100;
    public const int MinScore = 0;
    public const int PartialBonus = 2;
    public const int FirstMissPenalty = -4;
    public const int SecondMissPenalty = -7;
    public const int ConsecutiveMissPenalty = -10;
    public const int MaxDailyGain = 12;

    public static MomentumResult Calculate(
        Habit habit,
        IReadOnlyList<DayLog> logs,
        DateOnly today,
        int windowDays = 30,
        IScheduleCalculator? schedule = null)
    {
        ArgumentNullException.ThrowIfNull(habit);
        ArgumentNullException.ThrowIfNull(logs);
        ArgumentOutOfRangeException.ThrowIfLessThan(windowDays, 1);

        schedule ??= new ScheduleCalculator();
        var latestByDay = logs
            .Where(l => l.HabitId == habit.Id)
            .GroupBy(l => l.Day)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.UpdatedAt).First());

        var windowStart = today.AddDays(-(windowDays - 1));
        // Khởi động từ trước cửa sổ hiển thị (tối đa 90 ngày hoặc từ StartDate) để điểm đầu cửa sổ chính xác.
        var warmupStart = today.AddDays(-Math.Max(windowDays + 60, 90));
        var evalStart = habit.StartDate > warmupStart ? habit.StartDate : warmupStart;
        if (evalStart > today)
        {
            evalStart = windowStart;
        }

        var score = 0;
        var consecutiveDone = 0;
        var consecutiveMisses = 0;
        var hadRecentMiss = false;
        var curve = new List<MomentumPoint>(windowDays);

        // Điền các ngày trước StartDate nếu nằm trong cửa sổ hiển thị.
        if (windowStart < evalStart)
        {
            for (var d = windowStart; d < evalStart && d <= today; d = d.AddDays(1))
            {
                curve.Add(new MomentumPoint(d, 0, 0, DayStatus.None, false));
            }
        }

        for (var day = evalStart; day <= today; day = day.AddDays(1))
        {
            var scheduled = schedule.IsScheduled(habit, day);
            var hasLog = latestByDay.TryGetValue(day, out var log);
            var status = hasLog ? log!.Status : DayStatus.None;

            // Với thói quen Quit: ngày quá khứ có lịch mà không ghi nhận lỡ (Failed) được tính là giữ được (Done).
            if (habit.Kind == HabitKind.Quit && scheduled && status == DayStatus.None && day < today)
            {
                status = DayStatus.Done;
            }

            var prevScore = score;
            int rawDelta;

            if (!scheduled || status is DayStatus.Skipped or DayStatus.Frozen)
            {
                rawDelta = 0;
            }
            else if (status == DayStatus.Done)
            {
                consecutiveDone++;
                if (consecutiveMisses > 0)
                {
                    hadRecentMiss = true;
                }

                consecutiveMisses = 0;
                rawDelta = Math.Min(MaxDailyGain, 3 + consecutiveDone); // +4, +5, +6...
            }
            else if (status == DayStatus.Partial)
            {
                if (consecutiveMisses > 0)
                {
                    hadRecentMiss = true;
                }

                consecutiveMisses = 0;
                rawDelta = PartialBonus;
            }
            else if (day == today && status == DayStatus.None)
            {
                // Hôm nay chưa kết thúc: không phạt sớm.
                rawDelta = 0;
            }
            else
            {
                // Ngày lỡ (None trong quá khứ hoặc Failed).
                consecutiveDone = 0;
                consecutiveMisses++;
                hadRecentMiss = false;
                rawDelta = consecutiveMisses switch
                {
                    1 => FirstMissPenalty,
                    2 => SecondMissPenalty,
                    _ => ConsecutiveMissPenalty
                };
            }

            score = Math.Clamp(score + rawDelta, MinScore, MaxScore);
            var actualDelta = score - prevScore;

            if (day >= windowStart)
            {
                curve.Add(new MomentumPoint(day, score, actualDelta, status, scheduled));
            }
        }

        var current = curve.Count > 0 ? curve[^1].Score : 0;
        var deltaToday = curve.Count > 0 ? curve[^1].Delta : 0;
        var peak = curve.Count > 0 ? curve.Max(p => p.Score) : 0;
        var trend = ResolveTrend(curve, deltaToday, hadRecentMiss);

        return new MomentumResult(current, peak, deltaToday, trend, curve);
    }

    /// <summary>Tính đường cong Momentum tổng hợp (trung bình theo ngày) cho toàn bộ thói quen đang hoạt động.</summary>
    public static MomentumResult CalculateOverall(
        IReadOnlyList<Habit> habits,
        IReadOnlyList<DayLog> logs,
        DateOnly today,
        int windowDays = 30,
        IScheduleCalculator? schedule = null)
    {
        ArgumentNullException.ThrowIfNull(habits);
        ArgumentNullException.ThrowIfNull(logs);
        ArgumentOutOfRangeException.ThrowIfLessThan(windowDays, 1);

        schedule ??= new ScheduleCalculator();
        var active = habits.Where(h => h.IsActive && h.Kind != HabitKind.Quit).ToList();
        var windowStart = today.AddDays(-(windowDays - 1));

        if (active.Count == 0)
        {
            var empty = Enumerable.Range(0, windowDays)
                .Select(i => new MomentumPoint(windowStart.AddDays(i), 0, 0, DayStatus.None, false))
                .ToList();
            return new MomentumResult(0, 0, 0, MomentumTrend.Steady, empty);
        }

        var byHabit = logs.GroupBy(l => l.HabitId).ToDictionary(g => g.Key, g => (IReadOnlyList<DayLog>)g.ToList());
        var results = active
            .Select(h => Calculate(h, byHabit.TryGetValue(h.Id, out var l) ? l : [], today, windowDays, schedule))
            .ToList();

        var curve = new List<MomentumPoint>(windowDays);
        for (var i = 0; i < windowDays; i++)
        {
            var day = windowStart.AddDays(i);
            var avgScore = (int)Math.Round(results.Average(r => r.Curve[i].Score));
            var prev = i > 0 ? curve[i - 1].Score : avgScore;
            var anyScheduled = results.Any(r => r.Curve[i].Scheduled);
            var allDone = anyScheduled && results.Where(r => r.Curve[i].Scheduled).All(r => r.Curve[i].Status == DayStatus.Done);
            var status = allDone ? DayStatus.Done : results.Any(r => r.Curve[i].Status == DayStatus.Done) ? DayStatus.Partial : DayStatus.None;
            curve.Add(new MomentumPoint(day, avgScore, avgScore - prev, status, anyScheduled));
        }

        var current = curve[^1].Score;
        var deltaToday = curve[^1].Delta;
        var peak = curve.Max(p => p.Score);
        var trend = ResolveTrend(curve, deltaToday, hadRecentMiss: false);
        return new MomentumResult(current, peak, deltaToday, trend, curve);
    }

    private static MomentumTrend ResolveTrend(IReadOnlyList<MomentumPoint> curve, int deltaToday, bool hadRecentMiss)
    {
        if (curve.Count == 0)
        {
            return MomentumTrend.Steady;
        }

        if (deltaToday > 0 && hadRecentMiss)
        {
            return MomentumTrend.Recovering;
        }

        if (deltaToday > 0)
        {
            return MomentumTrend.Rising;
        }

        if (deltaToday < 0)
        {
            return MomentumTrend.Dipping;
        }

        var lookbackIndex = Math.Max(0, curve.Count - 4);
        var net = curve[^1].Score - curve[lookbackIndex].Score;
        return net switch
        {
            > 0 => MomentumTrend.Rising,
            < 0 => MomentumTrend.Dipping,
            _ => MomentumTrend.Steady
        };
    }
}
