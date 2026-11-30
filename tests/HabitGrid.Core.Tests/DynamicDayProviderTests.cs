using FluentAssertions;
using HabitGrid.Core.Services;

namespace HabitGrid.Core.Tests;

public sealed class DynamicDayProviderTests
{
    [Fact]
    public void UpdateDayStartHour_ClampsTo0Through5_AndRaisesEventOnlyOnChange()
    {
        var now = new DateTime(2026, 11, 20, 2, 30, 0, DateTimeKind.Local);
        var provider = new DynamicDayProvider(initialDayStartHour: 0, localNowProvider: () => now);

        var raised = new List<int>();
        provider.DayStartHourChanged += (_, h) => raised.Add(h);

        provider.DayStartHour.Should().Be(0);
        provider.GetToday().Should().Be(new DateOnly(2026, 11, 20));

        // Update to 4 => 02:30 is before 04:00, so logical day shifts back to Nov 19!
        provider.UpdateDayStartHour(4);
        provider.DayStartHour.Should().Be(4);
        provider.DayStartOffset.Should().Be(TimeSpan.FromHours(4));
        provider.GetToday().Should().Be(new DateOnly(2026, 11, 19));

        // Same value should not re-raise event
        provider.UpdateDayStartHour(4);

        // Out-of-range values clamp to 5 and 0
        provider.UpdateDayStartHour(99);
        provider.DayStartHour.Should().Be(5);

        provider.UpdateDayStartHour(-3);
        provider.DayStartHour.Should().Be(0);
        provider.GetToday().Should().Be(new DateOnly(2026, 11, 20));

        raised.Should().Equal(4, 5, 0);
    }

    [Fact]
    public void GetNextDayTransitionUtc_ReflectsUpdatedDayStartHour()
    {
        var tz = TimeZoneInfo.Utc;
        var now = new DateTime(2026, 11, 20, 2, 0, 0, DateTimeKind.Utc);
        var provider = new DynamicDayProvider(initialDayStartHour: 4, localNowProvider: () => now, timeZone: tz);

        // Logical today is Nov 19, next transition is Nov 20 04:00 UTC.
        provider.GetNextDayTransitionUtc().Should().Be(new DateTime(2026, 11, 20, 4, 0, 0, DateTimeKind.Utc));

        provider.UpdateDayStartHour(1);
        // Logical today is now Nov 20, next transition is Nov 21 01:00 UTC.
        provider.GetNextDayTransitionUtc().Should().Be(new DateTime(2026, 11, 21, 1, 0, 0, DateTimeKind.Utc));
    }
}
