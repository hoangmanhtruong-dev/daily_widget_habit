using FluentAssertions;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Phases;

namespace HabitGrid.Core.Tests;

public sealed class HabitPhaseEngineTests
{
    [Fact]
    public void HabitWithoutPhases_FallsBackToHabitEffectiveTarget()
    {
        var habit = new Habit
        {
            Name = "Water",
            Kind = HabitKind.Count,
            Target = new HabitTarget(8, "cups")
        };

        var eval = HabitPhaseEngine.EvaluatePhase(habit, [], new DateOnly(2026, 11, 10));

        eval.CurrentPhase.Should().BeNull();
        eval.NextPhase.Should().BeNull();
        eval.PhaseIndex.Should().Be(-1);
        eval.TotalPhases.Should().Be(0);
        eval.EffectiveTarget.Should().Be(8);
        eval.EffectiveUnit.Should().Be("cups");
        eval.JustLeveledUp.Should().BeFalse();
        eval.IsMaxPhase.Should().BeTrue();
    }

    [Fact]
    public void EvaluatePhase_AdvancesThroughPhases_AndDetectsExactLevelUpDay()
    {
        var start = new DateOnly(2026, 11, 1);
        var habit = new Habit
        {
            Name = "Reading",
            Kind = HabitKind.Count,
            Target = new HabitTarget(5, "pages"),
            StartDate = start,
            Phases =
            [
                new HabitPhase(1, "Starter", 5, "pages", DurationDays: 3),
                new HabitPhase(2, "Builder", 15, "pages", DurationDays: 4),
                new HabitPhase(3, "Master", 30, "pages", DurationDays: 7)
            ]
        };

        // 2 Done days => still in Phase 1 (2/3)
        var logs2 = Enumerable.Range(0, 2)
            .Select(i => new DayLog { HabitId = habit.Id, Day = start.AddDays(i), Value = 5, Status = DayStatus.Done })
            .ToList();

        var eval2 = HabitPhaseEngine.EvaluatePhase(habit, logs2, start.AddDays(1));
        eval2.PhaseIndex.Should().Be(0);
        eval2.CurrentPhase!.Label.Should().Be("Starter");
        eval2.NextPhase!.Label.Should().Be("Builder");
        eval2.EffectiveTarget.Should().Be(5);
        eval2.CompletedDaysInPhase.Should().Be(2);
        eval2.RequiredDaysInPhase.Should().Be(3);
        eval2.JustLeveledUp.Should().BeFalse();

        // 3rd Done day on today => just leveled up into Phase 2!
        var logs3 = logs2.Append(new DayLog { HabitId = habit.Id, Day = start.AddDays(2), Value = 5, Status = DayStatus.Done }).ToList();
        var eval3 = HabitPhaseEngine.EvaluatePhase(habit, logs3, start.AddDays(2));
        eval3.PhaseIndex.Should().Be(1);
        eval3.CurrentPhase!.Label.Should().Be("Builder");
        eval3.NextPhase!.Label.Should().Be("Master");
        eval3.EffectiveTarget.Should().Be(15);
        eval3.CompletedDaysInPhase.Should().Be(0);
        eval3.JustLeveledUp.Should().BeTrue();

        // Next day before completing today => still Phase 2, JustLeveledUp is false
        var evalNextDay = HabitPhaseEngine.EvaluatePhase(habit, logs3, start.AddDays(3));
        evalNextDay.PhaseIndex.Should().Be(1);
        evalNextDay.JustLeveledUp.Should().BeFalse();

        // 7 total Done days (3 + 4) => levels up to final Phase 3 (Master)
        var logs7 = Enumerable.Range(0, 7)
            .Select(i => new DayLog { HabitId = habit.Id, Day = start.AddDays(i), Value = 15, Status = DayStatus.Done })
            .ToList();

        var eval7 = HabitPhaseEngine.EvaluatePhase(habit, logs7, start.AddDays(6));
        eval7.PhaseIndex.Should().Be(2);
        eval7.CurrentPhase!.Label.Should().Be("Master");
        eval7.NextPhase.Should().BeNull();
        eval7.EffectiveTarget.Should().Be(30);
        eval7.IsMaxPhase.Should().BeTrue();
        eval7.JustLeveledUp.Should().BeTrue();
    }

    [Fact]
    public void EvaluatePhase_SortsUnorderedPhasesByOrder()
    {
        var habit = new Habit
        {
            Name = "Pushups",
            Kind = HabitKind.Count,
            Phases =
            [
                new HabitPhase(2, "Phase 2", 25, "reps", 14),
                new HabitPhase(1, "Phase 1", 10, "reps", 7)
            ]
        };

        var eval = HabitPhaseEngine.EvaluatePhase(habit, [], new DateOnly(2026, 11, 10));
        eval.CurrentPhase!.Label.Should().Be("Phase 1");
        eval.EffectiveTarget.Should().Be(10);
    }
}
