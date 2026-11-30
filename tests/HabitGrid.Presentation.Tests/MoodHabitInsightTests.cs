using FluentAssertions;
using HabitGrid.Core.Domain;
using HabitGrid.Presentation.Services;
using Xunit;

namespace HabitGrid.Presentation.Tests;

public sealed class MoodHabitInsightTests
{
    private static Habit MakeHabit(string name) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Icon = HabitIcon.Emoji("🏃"),
        Kind = HabitKind.Boolean,
        Target = new HabitTarget(1, null),
        Frequency = new HabitFrequency.Daily(),
        TimeOfDay = TimeOfDay.Anytime,
        ColorHue = "purple",
        CreatedAt = DateTime.UtcNow
    };

    [Fact]
    public void Compute_LessThanSevenMoodDays_ReturnsNull()
    {
        var habit = MakeHabit("Exercise");
        var start = new DateOnly(2026, 11, 1);
        var moods = Enumerable.Range(0, 6)
            .ToDictionary(i => start.AddDays(i), i => new DayMood(start.AddDays(i), i % 2 == 0 ? 5 : 2, null));
        var logs = new Dictionary<Guid, IReadOnlyList<DayLog>>
        {
            [habit.Id] = new[] { 0, 2, 4 }.Select(i => new DayLog { HabitId = habit.Id, Day = start.AddDays(i), Value = 1, Status = DayStatus.Done }).ToList()
        };

        MoodHabitInsightCalculator.Compute([habit], logs, moods).Should().BeNull();
    }

    [Fact]
    public void Compute_WithSevenOrMoreDays_ReturnsPositiveLiftPercent()
    {
        var habit = MakeHabit("Tập thể dục");
        var start = new DateOnly(2026, 11, 1);
        var moods = new Dictionary<DateOnly, DayMood>();
        var doneLogs = new List<DayLog>();

        for (var i = 0; i < 8; i++)
        {
            var d = start.AddDays(i);
            var done = i < 4;
            moods[d] = new DayMood(d, done ? 5 : 3, null);
            if (done)
            {
                doneLogs.Add(new DayLog { HabitId = habit.Id, Day = d, Value = 1, Status = DayStatus.Done });
            }
        }

        var logs = new Dictionary<Guid, IReadOnlyList<DayLog>> { [habit.Id] = doneLogs };
        var insight = MoodHabitInsightCalculator.Compute([habit], logs, moods);

        insight.Should().NotBeNull();
        insight!.HabitName.Should().Be("Tập thể dục");
        insight.LiftPercent.Should().Be(67); // (5 - 3) / 3 = 66.7% -> 67%
        insight.SampleDays.Should().Be(8);
    }
}
