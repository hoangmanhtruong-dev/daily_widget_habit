namespace HabitGrid.Core.Domain.Planner;

/// <summary>Một khung giờ đã khóa trên lịch ngày (Daily Time-Block Planner).</summary>
public sealed record TimeBlockItem(
    Guid Id,
    DateOnly Day,
    int StartMinute,
    int DurationMinutes,
    string Title,
    Guid? HabitId = null,
    Guid? TodoId = null,
    string ColorHex = "#10B981",
    bool IsDone = false,
    int ActualSeconds = 0,
    DateTime CreatedAtUtc = default)
{
    public int EndMinute => StartMinute + Math.Max(0, DurationMinutes);

    public int PlannedSeconds => Math.Max(0, DurationMinutes) * 60;

    public TimeOnly StartTime => TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(Math.Clamp(StartMinute, 0, 1439)));

    public TimeOnly EndTime => TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(Math.Clamp(EndMinute, 0, 1439)));
}

/// <summary>Bản ghi nghi thức đầu ngày (Morning Plan) và khép ngày (Evening Shutdown).</summary>
public sealed record DailyRitualRecord(
    DateOnly Day,
    DateTime? MorningPlannedAtUtc = null,
    DateTime? EveningShutdownAtUtc = null,
    string? HighlightText = null,
    string? WinNote = null,
    int? EnergyRating = null)
{
    public bool IsMorningPlanned => MorningPlannedAtUtc is not null;

    public bool IsEveningShutdownDone => EveningShutdownAtUtc is not null;
}

/// <summary>Kho lưu trữ khung giờ Time-Block.</summary>
public interface ITimeBlockRepository
{
    Task<IReadOnlyList<TimeBlockItem>> GetForDayAsync(DateOnly day, CancellationToken ct = default);

    Task<IReadOnlyList<TimeBlockItem>> GetRangeAsync(DateOnly from, DateOnly to, CancellationToken ct = default);

    Task UpsertAsync(TimeBlockItem block, CancellationToken ct = default);

    Task SetDoneAsync(Guid id, bool isDone, int actualSeconds, CancellationToken ct = default);

    Task DeleteAsync(Guid id, CancellationToken ct = default);
}

/// <summary>Kho lưu trữ nghi thức Morning Plan / Evening Shutdown.</summary>
public interface IDailyRitualRepository
{
    Task<DailyRitualRecord?> GetAsync(DateOnly day, CancellationToken ct = default);

    Task<IReadOnlyList<DailyRitualRecord>> GetRangeAsync(DateOnly from, DateOnly to, CancellationToken ct = default);

    Task UpsertAsync(DailyRitualRecord record, CancellationToken ct = default);
}

/// <summary>Yêu cầu xếp lịch tự động cho một thói quen hoặc việc cần làm.</summary>
public sealed record AutoScheduleRequest(
    string Title,
    int DurationMinutes,
    Guid? HabitId = null,
    Guid? TodoId = null,
    string ColorHex = "#10B981",
    TimeOfDay PreferredTimeOfDay = TimeOfDay.Anytime);

/// <summary>Thống kê dự kiến so với thực tế của các khung giờ trong ngày.</summary>
public sealed record PlannedVsActualSummary(
    int TotalBlocks,
    int CompletedBlocks,
    int PlannedMinutes,
    int ActualMinutes,
    double CompletionRate);

/// <summary>
/// Bộ xếp lịch tự động thuần (deterministic): tìm khung giờ trống từ <c>06:00</c> (360) đến <c>22:00</c> (1320)
/// mà không va chạm với các khối đã đặt.
/// </summary>
public static class TimeBlockAutoScheduler
{
    public const int DefaultDayStartMinute = 360;  // 06:00
    public const int DefaultDayEndMinute = 1320;   // 22:00
    public const int DefaultStepMinutes = 15;

    /// <summary>Kiểm tra hai khoảng thời gian nửa mở [start, start + duration) có chồng lấn nhau không.</summary>
    public static bool HasOverlap(int startA, int durationA, int startB, int durationB)
    {
        if (durationA <= 0 || durationB <= 0)
        {
            return false;
        }

        return startA < startB + durationB && startB < startA + durationA;
    }

    /// <summary>
    /// Tìm phút bắt đầu sớm nhất trong khoảng [<paramref name="earliestMinute"/>, <paramref name="latestEndMinute"/>]
    /// đủ chỗ cho <paramref name="durationMinutes"/> mà không va chạm với <paramref name="existingBlocks"/>.
    /// </summary>
    public static int? FindNextOpenSlot(
        IReadOnlyList<TimeBlockItem> existingBlocks,
        int durationMinutes,
        int earliestMinute = DefaultDayStartMinute,
        int latestEndMinute = DefaultDayEndMinute,
        int stepMinutes = DefaultStepMinutes,
        int bufferMinutes = 0)
    {
        ArgumentNullException.ThrowIfNull(existingBlocks);

        if (durationMinutes <= 0 || stepMinutes <= 0 || earliestMinute >= latestEndMinute)
        {
            return null;
        }

        var clampedStart = Math.Max(0, earliestMinute);
        var clampedEnd = Math.Min(1440, latestEndMinute);
        if (clampedStart + durationMinutes > clampedEnd)
        {
            return null;
        }

        var sorted = existingBlocks
            .Where(b => b.DurationMinutes > 0)
            .OrderBy(b => b.StartMinute)
            .ThenBy(b => b.EndMinute)
            .ToList();

        var candidate = AlignUp(clampedStart, stepMinutes);

        while (candidate + durationMinutes <= clampedEnd)
        {
            TimeBlockItem? blocker = null;
            foreach (var block in sorted)
            {
                var blockedStart = Math.Max(0, block.StartMinute - bufferMinutes);
                var blockedEnd = Math.Min(1440, block.EndMinute + bufferMinutes);
                if (HasOverlap(candidate, durationMinutes, blockedStart, blockedEnd - blockedStart))
                {
                    blocker = block;
                    break;
                }
            }

            if (blocker is null)
            {
                return candidate;
            }

            var nextAfterBlocker = AlignUp(blocker.EndMinute + bufferMinutes, stepMinutes);
            candidate = Math.Max(candidate + stepMinutes, nextAfterBlocker);
        }

        return null;
    }

    /// <summary>
    /// Tự động xếp một danh sách công việc/thói quen vào các khoảng trống từ <c>06:00</c> đến <c>22:00</c>,
    /// ưu tiên khung giờ ưa thích (<see cref="TimeOfDay"/>) rồi mới rơi về bất kỳ chỗ trống nào còn lại.
    /// </summary>
    public static IReadOnlyList<TimeBlockItem> AutoSchedule(
        DateOnly day,
        IReadOnlyList<TimeBlockItem> existingBlocks,
        IReadOnlyList<AutoScheduleRequest> requests,
        int dayStartMinute = DefaultDayStartMinute,
        int dayEndMinute = DefaultDayEndMinute,
        int stepMinutes = DefaultStepMinutes,
        int bufferMinutes = 0,
        DateTime? nowUtc = null)
    {
        ArgumentNullException.ThrowIfNull(existingBlocks);
        ArgumentNullException.ThrowIfNull(requests);

        var occupied = existingBlocks.Where(b => b.Day == day).ToList();
        var scheduled = new List<TimeBlockItem>(requests.Count);
        var timestamp = nowUtc ?? DateTime.UtcNow;

        foreach (var req in requests)
        {
            if (req.DurationMinutes <= 0 || string.IsNullOrWhiteSpace(req.Title))
            {
                continue;
            }

            var (prefStart, prefEnd) = WindowFor(req.PreferredTimeOfDay, dayStartMinute, dayEndMinute);
            var slot = FindNextOpenSlot(occupied, req.DurationMinutes, prefStart, prefEnd, stepMinutes, bufferMinutes)
                       ?? FindNextOpenSlot(occupied, req.DurationMinutes, dayStartMinute, dayEndMinute, stepMinutes, bufferMinutes);

            if (slot is null)
            {
                continue;
            }

            var created = new TimeBlockItem(
                Id: Guid.CreateVersion7(),
                Day: day,
                StartMinute: slot.Value,
                DurationMinutes: req.DurationMinutes,
                Title: req.Title.Trim(),
                HabitId: req.HabitId,
                TodoId: req.TodoId,
                ColorHex: string.IsNullOrWhiteSpace(req.ColorHex) ? "#10B981" : req.ColorHex,
                IsDone: false,
                ActualSeconds: 0,
                CreatedAtUtc: timestamp);

            occupied.Add(created);
            scheduled.Add(created);
        }

        return scheduled;
    }

    /// <summary>Tổng hợp thống kê Planned vs. Actual cho tập Time-Block.</summary>
    public static PlannedVsActualSummary ComputePlannedVsActual(IReadOnlyList<TimeBlockItem> blocks)
    {
        ArgumentNullException.ThrowIfNull(blocks);

        var total = blocks.Count;
        if (total == 0)
        {
            return new PlannedVsActualSummary(0, 0, 0, 0, 0.0);
        }

        var completed = blocks.Count(b => b.IsDone);
        var plannedMinutes = blocks.Sum(b => Math.Max(0, b.DurationMinutes));
        var actualMinutes = blocks.Sum(b => Math.Max(0, b.ActualSeconds)) / 60;
        var rate = Math.Round((completed * 100.0) / total, 1);

        return new PlannedVsActualSummary(total, completed, plannedMinutes, actualMinutes, rate);
    }

    private static (int Start, int End) WindowFor(TimeOfDay timeOfDay, int dayStart, int dayEnd) => timeOfDay switch
    {
        TimeOfDay.Morning => (Math.Max(dayStart, 360), Math.Min(dayEnd, 720)),
        TimeOfDay.Afternoon => (Math.Max(dayStart, 720), Math.Min(dayEnd, 1080)),
        TimeOfDay.Evening => (Math.Max(dayStart, 1080), Math.Min(dayEnd, 1320)),
        _ => (dayStart, dayEnd)
    };

    private static int AlignUp(int minute, int step)
    {
        var rem = minute % step;
        return rem == 0 ? minute : minute + (step - rem);
    }
}
