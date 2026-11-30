using FluentAssertions;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Momentum;

namespace HabitGrid.Core.Tests;

public sealed class MomentumCalculatorTests
{
    [Fact]
    public void ConsecutiveCompletions_AccelerateSoftly_AndCapAt100()
    {
        var start = new DateOnly(2026, 10, 1);
        var today = start.AddDays(19);
        var habit = new Habit { Name = "Run", Kind = HabitKind.Boolean, StartDate = start };

        var logs = Enumerable.Range(0, 20)
            .Select(i => new DayLog { HabitId = habit.Id, Day = start.AddDays(i), Value = 1, Status = DayStatus.Done })
            .ToList();

        var result = MomentumCalculator.Calculate(habit, logs, today, windowDays: 20);

        result.Curve.Should().HaveCount(20);
        // Day 1: +4, Day 2: +5, Day 3: +6, Day 4: +7
        result.Curve[0].Score.Should().Be(4);
        result.Curve[0].Delta.Should().Be(4);
        result.Curve[1].Score.Should().Be(9);
        result.Curve[1].Delta.Should().Be(5);
        result.Curve[2].Score.Should().Be(15);
        result.Curve[2].Delta.Should().Be(6);
        result.Curve[3].Score.Should().Be(22);
        result.Curve[3].Delta.Should().Be(7);

        result.CurrentScore.Should().Be(100);
        result.PeakScore.Should().Be(100);
        result.Curve.All(p => p.Score is >= 0 and <= 100).Should().BeTrue();
    }

    [Fact]
    public void Partial_KeepsMomentumPlusTwo_AndSkippedFrozenUnscheduledStayFlat()
    {
        var start = new DateOnly(2026, 11, 2); // Monday
        var today = start.AddDays(6); // Sunday
        var habit = new Habit
        {
            Name = "Deep Work",
            Kind = HabitKind.Count,
            Target = new HabitTarget(4),
            StartDate = start,
            SkipWeekends = true
        };

        var logs = new List<DayLog>
        {
            new() { HabitId = habit.Id, Day = start, Value = 4, Status = DayStatus.Done },             // Mon: +4 => 4
            new() { HabitId = habit.Id, Day = start.AddDays(1), Value = 2, Status = DayStatus.Partial }, // Tue: +2 => 6
            new() { HabitId = habit.Id, Day = start.AddDays(2), Value = 0, Status = DayStatus.Skipped }, // Wed: 0 => 6
            new() { HabitId = habit.Id, Day = start.AddDays(3), Value = 0, Status = DayStatus.Frozen },  // Thu: 0 => 6
            new() { HabitId = habit.Id, Day = start.AddDays(4), Value = 4, Status = DayStatus.Done }     // Fri: +5 => 11
            // Sat, Sun unscheduled => 0 => 11
        };

        var result = MomentumCalculator.Calculate(habit, logs, today, windowDays: 7);

        result.Curve[0].Score.Should().Be(4);
        result.Curve[1].Score.Should().Be(6);
        result.Curve[1].Delta.Should().Be(2);
        result.Curve[2].Score.Should().Be(6);
        result.Curve[2].Delta.Should().Be(0);
        result.Curve[3].Score.Should().Be(6);
        result.Curve[3].Delta.Should().Be(0);
        result.Curve[4].Score.Should().Be(11);
        result.Curve[5].Score.Should().Be(11);
        result.Curve[5].Scheduled.Should().BeFalse();
        result.Curve[6].Score.Should().Be(11);
        result.CurrentScore.Should().Be(11);
    }

    [Fact]
    public void FirstMissIsGentleDip_ConsecutiveMissesDecayFaster_FlooredAtZero()
    {
        var start = new DateOnly(2026, 11, 1);
        var habit = new Habit { Name = "Read", Kind = HabitKind.Boolean, StartDate = start };

        // 5 consecutive Done days: 4 + 5 + 6 + 7 + 8 = 30
        var logs = Enumerable.Range(0, 5)
            .Select(i => new DayLog { HabitId = habit.Id, Day = start.AddDays(i), Value = 1, Status = DayStatus.Done })
            .ToList();

        // Days 5, 6, 7, 8 missed; Day 9 is today (unfinished => flat)
        var today = start.AddDays(9);
        var result = MomentumCalculator.Calculate(habit, logs, today, windowDays: 10);

        result.Curve[4].Score.Should().Be(30);
        // 1st miss: -4 => 26
        result.Curve[5].Score.Should().Be(26);
        result.Curve[5].Delta.Should().Be(-4);
        // 2nd miss: -7 => 19
        result.Curve[6].Score.Should().Be(19);
        result.Curve[6].Delta.Should().Be(-7);
        // 3rd miss: -10 => 9
        result.Curve[7].Score.Should().Be(9);
        result.Curve[7].Delta.Should().Be(-10);
        // 4th miss: -10 => floored at 0 (actual delta -9)
        result.Curve[8].Score.Should().Be(0);
        result.Curve[8].Delta.Should().Be(-9);
        // Today unfinished => flat 0
        result.Curve[9].Score.Should().Be(0);
        result.Curve[9].Delta.Should().Be(0);
        result.Trend.Should().Be(MomentumTrend.Dipping);
    }

    [Fact]
    public void RecoveringAfterSingleMiss_SetsRecoveringTrend()
    {
        var start = new DateOnly(2026, 11, 1);
        var today = start.AddDays(4);
        var habit = new Habit { Name = "Meditate", Kind = HabitKind.Boolean, StartDate = start };

        var logs = new List<DayLog>
        {
            new() { HabitId = habit.Id, Day = start, Value = 1, Status = DayStatus.Done },
            new() { HabitId = habit.Id, Day = start.AddDays(1), Value = 1, Status = DayStatus.Done },
            new() { HabitId = habit.Id, Day = start.AddDays(2), Value = 1, Status = DayStatus.Done },
            // start+3 missed (-4)
            new() { HabitId = habit.Id, Day = today, Value = 1, Status = DayStatus.Done }
        };

        var result = MomentumCalculator.Calculate(habit, logs, today, windowDays: 5);

        result.Curve[2].Score.Should().Be(15);
        result.Curve[3].Score.Should().Be(11);
        result.Curve[4].Score.Should().Be(15);
        result.DeltaToday.Should().Be(4);
        result.Trend.Should().Be(MomentumTrend.Recovering);
    }

    [Fact]
    public void CalculateOverall_AveragesActiveNonQuitHabits()
    {
        var start = new DateOnly(2026, 11, 1);
        var today = start.AddDays(2);
        var h1 = new Habit { Name = "H1", Kind = HabitKind.Boolean, StartDate = start };
        var h2 = new Habit { Name = "H2", Kind = HabitKind.Boolean, StartDate = start };

        // h1 done all 3 days => score 4+5+6 = 15; h2 not done => score 0; avg = 8 (7.5 rounds to 8)
        var logs = Enumerable.Range(0, 3)
            .Select(i => new DayLog { HabitId = h1.Id, Day = start.AddDays(i), Value = 1, Status = DayStatus.Done })
            .ToList();

        var overall = MomentumCalculator.CalculateOverall([h1, h2], logs, today, windowDays: 3);

        overall.Curve.Should().HaveCount(3);
        overall.CurrentScore.Should().Be(8);
    }
}
