using FluentAssertions;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Goals;
using Xunit;
using static HabitGrid.Core.Tests.Domain.DomainTestData;

namespace HabitGrid.Core.Tests.V6;

public class GoalProgressCalculatorTests
{
    [Fact]
    public void HabitStrength_GrowsWithConsistentCheckIns_AndForgivesSingleMiss()
    {
        var start = Today.AddDays(-59);
        var habit = NewHabit(start: start);
        var logs = DoneRange(habit, start, Today.AddDays(-1)).ToList();

        var strengthBeforeMiss = GoalProgressCalculator.ComputeHabitStrength(habit, logs, Today.AddDays(-1));
        var strengthAfterOneMiss = GoalProgressCalculator.ComputeHabitStrength(habit, logs, Today);

        strengthBeforeMiss.Should().BeGreaterThan(90.0, "60 days of unbroken check-ins should yield high strength");
        strengthAfterOneMiss.Should().BeLessThan(strengthBeforeMiss);
        strengthAfterOneMiss.Should().BeGreaterThan(80.0, "Loop-style EMA forgives a single miss instead of resetting to 0");
    }

    [Fact]
    public void HabitStrength_SkippedAndFrozenDays_DoNotPenalizeScore()
    {
        var start = Today.AddDays(-20);
        var habit = NewHabit(start: start);
        var logs = DoneRange(habit, start, Today.AddDays(-2)).ToList();
        var beforeSkip = GoalProgressCalculator.ComputeHabitStrength(habit, logs, Today.AddDays(-2));

        logs.Add(WithStatus(habit, Today.AddDays(-1), DayStatus.Skipped));
        logs.Add(WithStatus(habit, Today, DayStatus.Frozen));

        var afterSkipAndFreeze = GoalProgressCalculator.ComputeHabitStrength(habit, logs, Today);
        afterSkipAndFreeze.Should().BeApproximately(beforeSkip, 0.001);
    }

    [Fact]
    public void ComputeGoalProgress_CombinesMilestonesAndLinkedHabitStrength()
    {
        var goalId = Guid.NewGuid();
        var goal = new LifeGoal
        {
            Id = goalId,
            Title = "Run Half Marathon",
            Horizon = GoalHorizon.Quarter
        };

        var milestones = new List<GoalMilestone>
        {
            new(Guid.NewGuid(), goalId, "Run 5K", IsDone: true, Position: 0),
            new(Guid.NewGuid(), goalId, "Run 10K", IsDone: true, Position: 1),
            new(Guid.NewGuid(), goalId, "Run 15K", IsDone: false, Position: 2),
            new(Guid.NewGuid(), goalId, "Run 21K", IsDone: false, Position: 3)
        };

        var habit = NewHabit(start: Today.AddDays(-89));
        habit.GoalId = goalId;
        var logs = DoneRange(habit, Today.AddDays(-89), Today).ToList();
        var logsByHabit = new Dictionary<Guid, IReadOnlyList<DayLog>> { [habit.Id] = logs };

        var summary = GoalProgressCalculator.ComputeGoalProgress(goal, milestones, [habit], logsByHabit, Today);

        summary.CompletedMilestones.Should().Be(2);
        summary.TotalMilestones.Should().Be(4);
        summary.MilestonePercent.Should().Be(50.0);
        summary.HabitStrengthPercent.Should().BeGreaterThan(95.0);
        summary.LinkedHabitCount.Should().Be(1);
        // 0.60 * 50 + 0.40 * ~99 = ~69.6%
        summary.OverallPercent.Should().BeInRange(68.0, 71.0);
    }

    [Fact]
    public void ComputeGoalProgress_OnlyMilestones_UsesMilestonePercentDirectly()
    {
        var goal = new LifeGoal { Title = "Ship v6", Horizon = GoalHorizon.Month };
        var milestones = new List<GoalMilestone>
        {
            new(Guid.NewGuid(), goal.Id, "M1", IsDone: true),
            new(Guid.NewGuid(), goal.Id, "M2", IsDone: false)
        };

        var summary = GoalProgressCalculator.ComputeGoalProgress(
            goal,
            milestones,
            [],
            new Dictionary<Guid, IReadOnlyList<DayLog>>(),
            Today);

        summary.OverallPercent.Should().Be(50.0);
        summary.HabitStrengthPercent.Should().Be(0.0);
    }

    [Fact]
    public void ComputeGoalProgress_CompletedGoal_AlwaysReports100()
    {
        var goal = new LifeGoal { Title = "Done Goal", Status = GoalStatus.Completed };
        var summary = GoalProgressCalculator.ComputeGoalProgress(
            goal,
            [],
            [],
            new Dictionary<Guid, IReadOnlyList<DayLog>>(),
            Today);

        summary.OverallPercent.Should().Be(100.0);
    }
}
