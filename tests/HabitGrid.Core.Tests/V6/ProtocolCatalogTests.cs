using FluentAssertions;
using HabitGrid.Core.Domain.Protocols;
using Xunit;
using static HabitGrid.Core.Tests.Domain.DomainTestData;

namespace HabitGrid.Core.Tests.V6;

public class ProtocolCatalogTests
{
    [Fact]
    public void Catalog_Contains12CuratedProtocols_3Free_And9Pro()
    {
        ProtocolCatalog.All.Should().HaveCount(12);
        ProtocolCatalog.FreePacks.Should().HaveCount(3);
        ProtocolCatalog.ProPacks.Should().HaveCount(9);
        ProtocolCatalog.All.Select(p => p.Id).Should().OnlyHaveUniqueItems();

        ProtocolCatalog.FreePacks.Select(p => p.Id).Should().BeEquivalentTo(
            ["morning-kickstart", "deep-hydration", "daily-reader"]);

        ProtocolCatalog.ProPacks.Select(p => p.Id).Should().BeEquivalentTo(
            [
                "75-soft",
                "huberman-morning",
                "dev-deep-work",
                "dopamine-reset-14d",
                "exam-sprint-30d",
                "creator-consistency",
                "mindful-calisthenics",
                "financial-hygiene",
                "polyglot-20min"
            ]);
    }

    [Fact]
    public void EveryProtocol_HasValidGoalHabitsAndRecommendedBlocks()
    {
        foreach (var pack in ProtocolCatalog.All)
        {
            pack.Title.Should().NotBeNullOrWhiteSpace();
            pack.DurationDays.Should().BeGreaterThan(0);
            pack.Goal.Title.Should().NotBeNullOrWhiteSpace();
            pack.Goal.Milestones.Should().NotBeEmpty();
            pack.Habits.Should().NotBeEmpty();
            pack.RecommendedBlocks.Should().NotBeEmpty();

            foreach (var block in pack.RecommendedBlocks)
            {
                block.StartMinute.Should().BeInRange(360, 1320);
                block.DurationMinutes.Should().BeGreaterThan(0);
            }
        }
    }

    [Fact]
    public void Instantiate_LinksHabitsAndMilestonesToCreatedGoal_AndLinksTimeBlocksToHabits()
    {
        var pack = ProtocolCatalog.Find("dev-deep-work")!;
        pack.Should().NotBeNull();

        var created = ProtocolCatalog.Instantiate(pack, Today);

        created.Goal.Title.Should().Be(pack.Goal.Title);
        created.Goal.TargetDate.Should().Be(Today.AddDays(pack.DurationDays));
        created.Milestones.Should().HaveCount(pack.Goal.Milestones.Count);
        created.Milestones.Should().OnlyContain(m => m.GoalId == created.Goal.Id);

        created.Habits.Should().HaveCount(pack.Habits.Count);
        created.Habits.Should().OnlyContain(h => h.GoalId == created.Goal.Id && h.StartDate == Today);

        created.TimeBlocks.Should().HaveCount(pack.RecommendedBlocks.Count);
        created.TimeBlocks.Should().OnlyContain(b => b.Day == Today);
        created.TimeBlocks[0].HabitId.Should().Be(created.Habits[0].Id);
    }
}
