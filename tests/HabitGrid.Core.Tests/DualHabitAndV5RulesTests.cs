using FluentAssertions;
using HabitGrid.Core.Domain;

namespace HabitGrid.Core.Tests;

public sealed class DualHabitAndV5RulesTests
{
    [Fact]
    public void DualHabit_AllowsNegativeValueWhenPositiveValueIsZero_AndClampsNegatives()
    {
        var habit = new Habit
        {
            Name = "Clean Eating",
            Kind = HabitKind.Dual,
            Target = new HabitTarget(3)
        };
        var today = new DateOnly(2026, 11, 20);

        // Negative lapse recorded when positive value is 0
        var lapseOnly = DayLogRules.Normalize(habit, new DayLog
        {
            HabitId = habit.Id,
            Day = today,
            Value = 0,
            NegativeValue = 2
        });

        lapseOnly.Value.Should().Be(0);
        lapseOnly.NegativeValue.Should().Be(2);
        lapseOnly.Status.Should().Be(DayStatus.None);

        // Negative numbers clamp to 0
        var clamped = DayLogRules.Normalize(habit, new DayLog
        {
            HabitId = habit.Id,
            Day = today,
            Value = -3,
            NegativeValue = -5
        });

        clamped.Value.Should().Be(0);
        clamped.NegativeValue.Should().Be(0);

        // Reaching custom target on Dual habit marks Done while preserving NegativeValue
        var both = DayLogRules.Normalize(habit, new DayLog
        {
            HabitId = habit.Id,
            Day = today,
            Value = 3,
            NegativeValue = 1
        });

        both.Value.Should().Be(3);
        both.NegativeValue.Should().Be(1);
        both.Status.Should().Be(DayStatus.Done);
    }

    [Fact]
    public void DayLogRules_Normalize_DeduplicatesSubstepsAndIsIdempotent()
    {
        var habit = new Habit { Name = "Morning", Kind = HabitKind.Boolean };
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        var log = new DayLog
        {
            HabitId = habit.Id,
            Day = new DateOnly(2026, 11, 20),
            Value = 1,
            CompletedSubstepIds = [id1, id2, id1]
        };

        var once = DayLogRules.Normalize(habit, log);
        var twice = DayLogRules.Normalize(habit, once);

        once.CompletedSubstepIds.Should().Equal(id1, id2);
        twice.Should().Be(once);
    }

    [Fact]
    public void GentleStreakRules_TokenAndTwoDayBounceBackValidation()
    {
        var start = new DateOnly(2026, 11, 1);
        var habit = new Habit { Name = "Exercise", Kind = HabitKind.Boolean, StartDate = start };

        // Done on Nov 10, missed Nov 11, today is Nov 12
        var logsDay12 = new List<DayLog>
        {
            new() { HabitId = habit.Id, Day = new DateOnly(2026, 11, 10), Value = 1, Status = DayStatus.Done }
        };

        GentleStreakRules.CanRepairWithToken(habit, logsDay12, new DateOnly(2026, 11, 12), availableTokens: 0).Should().BeFalse();
        GentleStreakRules.CanRepairWithToken(habit, logsDay12, new DateOnly(2026, 11, 12), availableTokens: 1).Should().BeTrue();
        GentleStreakRules.CanRepairWithBounceBack(habit, logsDay12, new DateOnly(2026, 11, 12)).Should().BeFalse();

        // User completes Nov 12 (1st bounce-back day) => not yet 2 days
        logsDay12.Add(new DayLog { HabitId = habit.Id, Day = new DateOnly(2026, 11, 12), Value = 1, Status = DayStatus.Done });
        GentleStreakRules.CanRepairWithBounceBack(habit, logsDay12, new DateOnly(2026, 11, 12)).Should().BeFalse();

        // User completes Nov 13 (2nd consecutive bounce-back day) => Nov 11 is now repairable via bounce-back!
        logsDay12.Add(new DayLog { HabitId = habit.Id, Day = new DateOnly(2026, 11, 13), Value = 1, Status = DayStatus.Done });
        GentleStreakRules.CanRepairWithBounceBack(habit, logsDay12, new DateOnly(2026, 11, 13)).Should().BeTrue();
        GentleStreakRules.FindBounceBackRepairableDay(habit, logsDay12, new DateOnly(2026, 11, 13)).Should().Be(new DateOnly(2026, 11, 11));
    }

    [Fact]
    public void QuickTodo_DefaultsRolloverToTrue()
    {
        var todo = new QuickTodo(Guid.NewGuid(), "Pay bills", new DateOnly(2026, 11, 20), false, DateTime.UtcNow);
        todo.Rollover.Should().BeTrue();

        var noRollover = todo with { Rollover = false };
        noRollover.Rollover.Should().BeFalse();
    }

    [Fact]
    public void SettingKeys_ContainsAllV5Keys()
    {
        var keys = new[]
        {
            SettingKeys.PrivacyLockEnabled,
            SettingKeys.PrivacyPinHash,
            SettingKeys.PrivacyWindowsHello,
            SettingKeys.DiscreetMode,
            SettingKeys.TodayViewMode,
            SettingKeys.MatrixDensity,
            SettingKeys.CoinsSignature,
            SettingKeys.PlanSignature
        };

        keys.Should().OnlyContain(k => !string.IsNullOrWhiteSpace(k));
        keys.Should().OnlyHaveUniqueItems();
    }
}
