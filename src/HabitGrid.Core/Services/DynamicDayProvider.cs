namespace HabitGrid.Core.Services;

/// <summary>
/// <see cref="IDayProvider"/> hỗ trợ cập nhật mốc chuyển ngày (0..5 giờ) trực tiếp khi chạy
/// và phát sự kiện cho toàn bộ App + WidgetHost đồng bộ tức thì.
/// </summary>
public interface IDynamicDayProvider : IDayProvider
{
    int DayStartHour { get; }

    void UpdateDayStartHour(int hour);

    event EventHandler<int>? DayStartHourChanged;
}

public sealed class DynamicDayProvider : IDynamicDayProvider
{
    public const int MinDayStartHour = 0;
    public const int MaxDayStartHour = 5;

    private readonly Func<DateTime> _localNowProvider;
    private readonly TimeZoneInfo _timeZone;
    private int _dayStartHour;

    public DynamicDayProvider(
        int initialDayStartHour = 0,
        Func<DateTime>? localNowProvider = null,
        TimeZoneInfo? timeZone = null)
    {
        _dayStartHour = Math.Clamp(initialDayStartHour, MinDayStartHour, MaxDayStartHour);
        _timeZone = timeZone ?? TimeZoneInfo.Local;
        _localNowProvider = localNowProvider ?? (() => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, _timeZone));
    }

    public int DayStartHour => Volatile.Read(ref _dayStartHour);

    public TimeSpan DayStartOffset => TimeSpan.FromHours(DayStartHour);

    public event EventHandler<int>? DayStartHourChanged;

    public void UpdateDayStartHour(int hour)
    {
        var clamped = Math.Clamp(hour, MinDayStartHour, MaxDayStartHour);
        var previous = Interlocked.Exchange(ref _dayStartHour, clamped);
        if (previous != clamped)
        {
            DayStartHourChanged?.Invoke(this, clamped);
        }
    }

    public DateOnly GetToday() => ToLogicalDate(_localNowProvider());

    public DateOnly ToLogicalDate(DateTime localDateTime)
    {
        var local = localDateTime.Kind == DateTimeKind.Utc
            ? TimeZoneInfo.ConvertTimeFromUtc(localDateTime, _timeZone)
            : localDateTime;

        return local.TimeOfDay < DayStartOffset
            ? DateOnly.FromDateTime(local.AddDays(-1))
            : DateOnly.FromDateTime(local);
    }

    public DateTime GetNextDayTransitionUtc()
    {
        var nowLocal = _localNowProvider();
        var logicalToday = ToLogicalDate(nowLocal);

        var nextTransitionLocal = logicalToday
            .AddDays(1)
            .ToDateTime(TimeOnly.MinValue)
            .Add(DayStartOffset);

        if (nextTransitionLocal <= nowLocal)
        {
            nextTransitionLocal = nowLocal.AddHours(1);
        }

        nextTransitionLocal = DateTime.SpecifyKind(nextTransitionLocal, DateTimeKind.Unspecified);
        if (_timeZone.IsInvalidTime(nextTransitionLocal))
        {
            nextTransitionLocal = nextTransitionLocal.AddHours(1);
        }

        return TimeZoneInfo.ConvertTimeToUtc(nextTransitionLocal, _timeZone);
    }
}
