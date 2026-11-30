using FluentAssertions;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Calendar;
using Xunit;

namespace HabitGrid.Presentation.Tests;

public sealed class CalendarAnalyticsTests
{
    private static Habit MakeHabit(string name, DateOnly start) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Icon = HabitIcon.Emoji("🔥"),
        Kind = HabitKind.Boolean,
        Target = new HabitTarget(1, null),
        Frequency = new HabitFrequency.Daily(),
        TimeOfDay = TimeOfDay.Anytime,
        ColorHue = "purple",
        StartDate = start,
        CreatedAt = start.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)
    };

    [Fact]
    public void MonthCalendar_SeparatesBeforeFirstHabitAndMissedAndTracksTotals()
    {
        var today = new DateOnly(2026, 11, 24);
        var h1 = MakeHabit("Read", new DateOnly(2026, 11, 20));
        var logs = new Dictionary<(Guid, DateOnly), DayLog>
        {
            [(h1.Id, new DateOnly(2026, 11, 20))] = new() { HabitId = h1.Id, Day = new DateOnly(2026, 11, 20), Value = 1, Status = DayStatus.Done },
            [(h1.Id, new DateOnly(2026, 11, 24))] = new() { HabitId = h1.Id, Day = new DateOnly(2026, 11, 24), Value = 1, Status = DayStatus.Done }
        };

        var grid = MonthCalendar.Build(today, DayOfWeek.Monday, [h1], logs, new ScheduleCalculator(), today);
        var cells = grid.Weeks.SelectMany(w => w).ToList();

        cells.Single(c => c.Day == new DateOnly(2026, 11, 10)).IsBeforeFirstHabit.Should().BeTrue();
        cells.Single(c => c.Day == new DateOnly(2026, 11, 21)).IsMissed.Should().BeTrue();
        cells.Single(c => c.Day == new DateOnly(2026, 11, 20)).IsComplete.Should().BeTrue();
        grid.TotalDone.Should().Be(2);
        grid.TotalDue.Should().Be(5); // Nov 20..24
        grid.PerfectDays.Should().Be(2);
    }
}
