using FluentAssertions;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Monetization;
using HabitGrid.Core.Domain.Substeps;

namespace HabitGrid.Core.Tests;

public sealed class HabitSubstepTests
{
    [Fact]
    public void EntitlementLimits_FreeAllowsMax3_ProIsUnlimited()
    {
        var free = new FreeEntitlements();
        var plus = new PlusEntitlements();
        var unlimited = new UnlimitedEntitlements();
        var live = new LiveEntitlements();

        free.MaxSubstepsPerHabit.Should().Be(3);
        plus.MaxSubstepsPerHabit.Should().Be(int.MaxValue);
        unlimited.MaxSubstepsPerHabit.Should().Be(int.MaxValue);

        HabitSubstepRules.CanAdd(0, free).Should().BeTrue();
        HabitSubstepRules.CanAdd(2, free).Should().BeTrue();
        HabitSubstepRules.CanAdd(3, free).Should().BeFalse();

        HabitSubstepRules.CanAdd(50, plus).Should().BeTrue();
        HabitSubstepRules.CanAdd(3, live).Should().BeFalse();

        live.Set(true);
        HabitSubstepRules.CanAdd(3, live).Should().BeTrue();
    }

    [Fact]
    public void EvaluateProgress_DetectsNonePartialAndAutoCompleteDone()
    {
        var s1 = new HabitSubstep(Guid.NewGuid(), "Open notebook", 0);
        var s2 = new HabitSubstep(Guid.NewGuid(), "Write 3 priorities", 1);
        var s3 = new HabitSubstep(Guid.NewGuid(), "Review calendar", 2);
        var substeps = new[] { s1, s2, s3 };

        var p0 = HabitSubstepRules.EvaluateProgress(substeps, null);
        p0.CompletedCount.Should().Be(0);
        p0.TotalCount.Should().Be(3);
        p0.IsAllCompleted.Should().BeFalse();
        p0.SuggestedStatus.Should().Be(DayStatus.None);

        var p1 = HabitSubstepRules.EvaluateProgress(substeps, [s1.Id]);
        p1.CompletedCount.Should().Be(1);
        p1.Ratio.Should().BeApproximately(1.0 / 3.0, 0.001);
        p1.SuggestedStatus.Should().Be(DayStatus.None);

        var p2 = HabitSubstepRules.EvaluateProgress(substeps, [s1.Id, s2.Id, Guid.NewGuid()]); // ignores unknown ID
        p2.CompletedCount.Should().Be(2);
        p2.SuggestedStatus.Should().Be(DayStatus.Partial);

        var p3 = HabitSubstepRules.EvaluateProgress(substeps, [s1.Id, s2.Id, s3.Id, s1.Id]); // deduplicates
        p3.CompletedCount.Should().Be(3);
        p3.Ratio.Should().Be(1.0);
        p3.IsAllCompleted.Should().BeTrue();
        p3.SuggestedStatus.Should().Be(DayStatus.Done);
    }

    [Fact]
    public void ToggleSubstep_AddsAndRemovesValidIds_IgnoresInvalidIds()
    {
        var s1 = new HabitSubstep(Guid.NewGuid(), "Step 1", 0);
        var s2 = new HabitSubstep(Guid.NewGuid(), "Step 2", 1);
        var substeps = new[] { s1, s2 };

        var afterAdd = HabitSubstepRules.ToggleSubstep(substeps, null, s1.Id);
        afterAdd.Should().BeEquivalentTo([s1.Id]);

        var afterRemove = HabitSubstepRules.ToggleSubstep(substeps, afterAdd, s1.Id);
        afterRemove.Should().BeEmpty();

        var afterUnknown = HabitSubstepRules.ToggleSubstep(substeps, [s2.Id], Guid.NewGuid());
        afterUnknown.Should().BeEquivalentTo([s2.Id]);
    }
}
