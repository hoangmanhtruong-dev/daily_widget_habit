using FluentAssertions;
using HabitGrid.Core.Domain;
using HabitGrid.Presentation.Services;
using Xunit;

namespace HabitGrid.Presentation.Tests;

public sealed class TodayHeatmapTests
{
    private readonly IScheduleCalculator _schedule = new ScheduleCalculator();

    private static Habit MakeHabit(string name) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Icon = HabitIcon.Emoji("✨"),
        Kind = HabitKind.Boolean,
        Target = new HabitTarget(1, null),
        Frequency = new HabitFrequency.Daily(),
        TimeOfDay = TimeOfDay.Anytime,
        ColorHue = "purple",
        StartDate = new DateOnly(2026, 1, 1),
        CreatedAt = DateTime.UtcNow
    };

    [Fact]
    public void Build_ReturnsRequestedWeeksAlignedToMonday_WithFutureCellsMarked()
    {
        var today = new DateOnly(2026, 11, 24); // Tuesday
        var h1 = MakeHabit("Read");
        var h2 = MakeHabit("Run");

        var logs = new Dictionary<Guid, IReadOnlyList<DayLog>>
        {
            [h1.Id] = [new DayLog { HabitId = h1.Id, Day = today, Value = 1, Status = DayStatus.Done }],
            [h2.Id] = [new DayLog { HabitId = h2.Id, Day = today, Value = 1, Status = DayStatus.Done }]
        };

        var grid = TodayHeatmapBuilder.Build([h1, h2], logs, _schedule, today, weeks: 16);

        grid.Weeks.Should().Be(16);
        grid.Cells.Should().HaveCount(16 * 7);
        grid.StartDate.DayOfWeek.Should().Be(DayOfWeek.Monday);
        grid.EndDate.DayOfWeek.Should().Be(DayOfWeek.Sunday);
        grid.TotalDone.Should().Be(2);

        var todayCell = grid.Cells.Single(c => c.Day == today);
        todayCell.Done.Should().Be(2);
        todayCell.Total.Should().Be(2);
        todayCell.Level.Should().Be(4);
        todayCell.IsFuture.Should().BeFalse();

        grid.Cells.Where(c => c.Day > today).Should().OnlyContain(c => c.IsFuture && c.Level == 0);
    }

    [Fact]
    public void Build_FilterBySingleHabit_OnlyCountsSelectedHabit()
    {
        var today = new DateOnly(2026, 11, 24);
        var h1 = MakeHabit("Read");
        var h2 = MakeHabit("Run");

        var logs = new Dictionary<Guid, IReadOnlyList<DayLog>>
        {
            [h1.Id] = [new DayLog { HabitId = h1.Id, Day = today, Value = 1, Status = DayStatus.Done }],
            [h2.Id] = []
        };

        var allGrid = TodayHeatmapBuilder.Build([h1, h2], logs, _schedule, today, weeks: 12);
        allGrid.Cells.Single(c => c.Day == today).Level.Should().Be(2); // 1/2 = 50%

        var h1Grid = TodayHeatmapBuilder.Build([h1, h2], logs, _schedule, today, weeks: 12, filterHabitId: h1.Id);
        h1Grid.Cells.Single(c => c.Day == today).Level.Should().Be(4); // 1/1 = 100%

        var h2Grid = TodayHeatmapBuilder.Build([h1, h2], logs, _schedule, today, weeks: 12, filterHabitId: h2.Id);
        h2Grid.Cells.Single(c => c.Day == today).Level.Should().Be(0); // 0/1 = 0%
    }

    [Fact]
    public void SuggestedHabitCatalog_ContainsSixDistinctTemplates()
    {
        SuggestedHabitCatalog.All.Should().HaveCount(6);
        SuggestedHabitCatalog.All.Select(t => t.Key).Should().OnlyHaveUniqueItems();
    }
}
