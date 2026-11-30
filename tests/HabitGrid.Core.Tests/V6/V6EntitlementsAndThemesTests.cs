using FluentAssertions;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Monetization;
using Xunit;

namespace HabitGrid.Core.Tests.V6;

public class V6EntitlementsAndThemesTests
{
    [Fact]
    public void FreeEntitlements_EnforcesV6Limits()
    {
        IEntitlements free = new FreeEntitlements();

        free.MaxActiveGoals.Should().Be(FreeEntitlements.FreeMaxActiveGoals);
        free.MaxActiveHabits.Should().Be(FreeEntitlements.FreeMaxActiveHabits);
        free.MaxAreas.Should().Be(FreeEntitlements.FreeMaxAreas);
        free.CanUseBinauralAudio.Should().BeFalse();
        free.CanUseProProtocols.Should().BeFalse();
        free.CanUseObsidianAndMcp.Should().BeFalse();
        free.CanUseUnlimitedTimeBlocks.Should().BeFalse();
    }

    [Fact]
    public void PlusAndUnlimitedEntitlements_UnlockAllV6ProCapabilities()
    {
        IEntitlements[] proImpls = [new PlusEntitlements(), new UnlimitedEntitlements()];

        foreach (var pro in proImpls)
        {
            pro.MaxActiveGoals.Should().Be(int.MaxValue);
            pro.CanUseBinauralAudio.Should().BeTrue();
            pro.CanUseProProtocols.Should().BeTrue();
            pro.CanUseObsidianAndMcp.Should().BeTrue();
            pro.CanUseUnlimitedTimeBlocks.Should().BeTrue();
        }
    }

    [Fact]
    public void LiveEntitlements_TogglesV6FlagsDynamically()
    {
        var live = new LiveEntitlements();

        live.MaxActiveGoals.Should().Be(FreeEntitlements.FreeMaxActiveGoals);
        live.CanUseBinauralAudio.Should().BeFalse();
        live.CanUseProProtocols.Should().BeFalse();
        live.CanUseObsidianAndMcp.Should().BeFalse();
        live.CanUseUnlimitedTimeBlocks.Should().BeFalse();

        live.Set(true);

        live.MaxActiveGoals.Should().Be(int.MaxValue);
        live.CanUseBinauralAudio.Should().BeTrue();
        live.CanUseProProtocols.Should().BeTrue();
        live.CanUseObsidianAndMcp.Should().BeTrue();
        live.CanUseUnlimitedTimeBlocks.Should().BeTrue();
    }

    [Theory]
    [InlineData(ThemeAccess.MidnightTitanium, false, 99, false)]
    [InlineData(ThemeAccess.MidnightTitanium, true, 1, true)]
    [InlineData(ThemeAccess.TokyoRain, false, 99, false)]
    [InlineData(ThemeAccess.TokyoRain, true, 1, true)]
    [InlineData(ThemeAccess.NordicPine, false, 99, false)]
    [InlineData(ThemeAccess.NordicPine, true, 1, true)]
    [InlineData(ThemeAccess.EspressoGold, false, 99, false)]
    [InlineData(ThemeAccess.EspressoGold, true, 1, true)]
    public void ProThemes_RequirePlus(string themeId, bool isPlus, int level, bool expected)
    {
        ThemeAccess.ProThemes.Should().Contain(themeId);
        ThemeAccess.IsUnlocked(themeId, isPlus, level).Should().Be(expected);
    }

    [Fact]
    public void Habit_OptionalGoalIdAndDefaultDurationMinutes_DefaultToNull()
    {
        var habit = new Habit { Name = "Read" };
        habit.GoalId.Should().BeNull();
        habit.DefaultDurationMinutes.Should().BeNull();

        var goalId = Guid.NewGuid();
        habit.GoalId = goalId;
        habit.DefaultDurationMinutes = 30;

        habit.GoalId.Should().Be(goalId);
        habit.DefaultDurationMinutes.Should().Be(30);
    }
}
