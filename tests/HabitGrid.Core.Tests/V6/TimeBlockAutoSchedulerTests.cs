using FluentAssertions;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Planner;
using Xunit;
using static HabitGrid.Core.Tests.Domain.DomainTestData;

namespace HabitGrid.Core.Tests.V6;

public class TimeBlockAutoSchedulerTests
{
    [Fact]
    public void FindNextOpenSlot_SkipsExistingBlocks_WithoutCollision()
    {
        var existing = new List<TimeBlockItem>
        {
            new(Guid.NewGuid(), Today, StartMinute: 360, DurationMinutes: 60, Title: "06:00-07:00"),
            new(Guid.NewGuid(), Today, StartMinute: 420, DurationMinutes: 90, Title: "07:00-08:30"),
            new(Guid.NewGuid(), Today, StartMinute: 540, DurationMinutes: 60, Title: "09:00-10:00")
        };

        // 08:30-09:00 is a 30-min gap, so a 30-min task fits at 510 (08:30).
        TimeBlockAutoScheduler.FindNextOpenSlot(existing, 30).Should().Be(510);

        // A 45-min task won't fit in the 30-min gap, so it jumps to 600 (10:00).
        TimeBlockAutoScheduler.FindNextOpenSlot(existing, 45).Should().Be(600);
    }

    [Fact]
    public void FindNextOpenSlot_ReturnsNull_WhenDayIsFull()
    {
        var fullDay = new List<TimeBlockItem>
        {
            new(Guid.NewGuid(), Today, StartMinute: 360, DurationMinutes: 960, Title: "06:00-22:00")
        };

        TimeBlockAutoScheduler.FindNextOpenSlot(fullDay, 30).Should().BeNull();
    }

    [Fact]
    public void AutoSchedule_RespectsPreferredTimeOfDay_AndNeverOverlaps()
    {
        var existing = new List<TimeBlockItem>
        {
            new(Guid.NewGuid(), Today, StartMinute: 540, DurationMinutes: 60, Title: "Standup 09:00-10:00")
        };

        var requests = new List<AutoScheduleRequest>
        {
            new("Morning Run", 45, PreferredTimeOfDay: TimeOfDay.Morning),
            new("Afternoon Deep Work", 90, PreferredTimeOfDay: TimeOfDay.Afternoon),
            new("Evening Reading", 30, PreferredTimeOfDay: TimeOfDay.Evening),
            new("Anytime Admin", 30, PreferredTimeOfDay: TimeOfDay.Anytime)
        };

        var scheduled = TimeBlockAutoScheduler.AutoSchedule(Today, existing, requests);

        scheduled.Should().HaveCount(4);
        scheduled[0].StartMinute.Should().BeInRange(360, 720 - 45);
        scheduled[1].StartMinute.Should().BeInRange(720, 1080 - 90);
        scheduled[2].StartMinute.Should().BeInRange(1080, 1320 - 30);

        var all = existing.Concat(scheduled).OrderBy(b => b.StartMinute).ToList();
        for (var i = 1; i < all.Count; i++)
        {
            TimeBlockAutoScheduler.HasOverlap(
                all[i - 1].StartMinute,
                all[i - 1].DurationMinutes,
                all[i].StartMinute,
                all[i].DurationMinutes).Should().BeFalse();
        }
    }

    [Fact]
    public void AutoSchedule_FallsBackToOpenDaySlot_WhenPreferredWindowIsFull()
    {
        var morningFull = new List<TimeBlockItem>
        {
            new(Guid.NewGuid(), Today, StartMinute: 360, DurationMinutes: 360, Title: "Morning Busy 06:00-12:00")
        };

        var scheduled = TimeBlockAutoScheduler.AutoSchedule(
            Today,
            morningFull,
            [new AutoScheduleRequest("Morning Habit", 30, PreferredTimeOfDay: TimeOfDay.Morning)]);

        scheduled.Should().ContainSingle();
        scheduled[0].StartMinute.Should().Be(720, "falls back to 12:00 when morning window is full");
    }

    [Fact]
    public void ComputePlannedVsActual_SummarizesMinutesAndCompletionRate()
    {
        var blocks = new List<TimeBlockItem>
        {
            new(Guid.NewGuid(), Today, 540, 60, "Block 1", IsDone: true, ActualSeconds: 3300),
            new(Guid.NewGuid(), Today, 600, 30, "Block 2", IsDone: false, ActualSeconds: 600)
        };

        var summary = TimeBlockAutoScheduler.ComputePlannedVsActual(blocks);

        summary.TotalBlocks.Should().Be(2);
        summary.CompletedBlocks.Should().Be(1);
        summary.PlannedMinutes.Should().Be(90);
        summary.ActualMinutes.Should().Be(65);
        summary.CompletionRate.Should().Be(50.0);
    }
}
