using FluentAssertions;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.AntiProcrastination;
using HabitGrid.Core.Domain.Integrations;
using HabitGrid.Core.Domain.Monetization;
using Xunit;

namespace HabitGrid.Core.Tests.V6;

public class PowerUserMagnetTests
{
    [Theory]
    [InlineData(ProcrastinationBlocker.Overwhelmed, "tinystart.blocker.overwhelmed")]
    [InlineData(ProcrastinationBlocker.TooTired, "tinystart.blocker.tired")]
    [InlineData(ProcrastinationBlocker.UnclearFirstStep, "tinystart.blocker.unclear")]
    [InlineData(ProcrastinationBlocker.Perfectionism, "tinystart.blocker.perfectionism")]
    [InlineData(ProcrastinationBlocker.Distracted, "tinystart.blocker.distracted")]
    public void TinyStartEngine_GetPromptFor_ReturnsCalmCbtReframeAndSuggestions(
        ProcrastinationBlocker blocker,
        string expectedBlockerKey)
    {
        var prompt = TinyStartEngine.GetPromptFor(blocker);

        prompt.Blocker.Should().Be(blocker);
        prompt.BlockerKey.Should().Be(expectedBlockerKey);
        prompt.ReframeKey.Should().StartWith("tinystart.reframe.");
        prompt.ReframeMessage.Should().NotBeNullOrWhiteSpace();
        prompt.SuggestedMicroSteps.Should().NotBeEmpty();
        prompt.DefaultMicroStep.Should().Be(prompt.SuggestedMicroSteps[0]);
    }

    [Fact]
    public void TinyStartEngine_GetAllPrompts_CoversAllBlockers()
    {
        var all = TinyStartEngine.GetAllPrompts();

        all.Select(p => p.Blocker).Should().BeEquivalentTo(Enum.GetValues<ProcrastinationBlocker>());
        all.SelectMany(p => p.SuggestedMicroSteps).Should().Contain("Open the editor and write 3 lines without editing");
        all.SelectMany(p => p.SuggestedMicroSteps).Should().Contain("Put on running shoes only");
    }

    [Fact]
    public void TinyStartEngine_CreatePlan_UsesDefaultsAndValidatesInputs()
    {
        var habitId = Guid.NewGuid();
        var defaultPlan = TinyStartEngine.CreatePlan("  Write Architecture Doc  ", ProcrastinationBlocker.Overwhelmed, habitId: habitId);

        defaultPlan.HabitId.Should().Be(habitId);
        defaultPlan.Title.Should().Be("Write Architecture Doc");
        defaultPlan.Blocker.Should().Be(ProcrastinationBlocker.Overwhelmed);
        defaultPlan.MicroStep.Should().Be(TinyStartEngine.GetPromptFor(ProcrastinationBlocker.Overwhelmed).DefaultMicroStep);
        defaultPlan.DurationSeconds.Should().Be(120);

        var customPlan = TinyStartEngine.CreatePlan(
            "Morning Run",
            ProcrastinationBlocker.TooTired,
            microStep: "  Put on running shoes only  ",
            durationSeconds: 180);

        customPlan.HabitId.Should().BeNull();
        customPlan.MicroStep.Should().Be("Put on running shoes only");
        customPlan.DurationSeconds.Should().Be(180);

        var clampedLow = TinyStartEngine.CreatePlan("Quick check", ProcrastinationBlocker.Distracted, durationSeconds: 5);
        clampedLow.DurationSeconds.Should().Be(TinyStartEngine.MinDurationSeconds);

        var clampedHigh = TinyStartEngine.CreatePlan("Deep prep", ProcrastinationBlocker.Perfectionism, durationSeconds: 9999);
        clampedHigh.DurationSeconds.Should().Be(TinyStartEngine.MaxDurationSeconds);

        var resetZero = TinyStartEngine.CreatePlan("Reset", ProcrastinationBlocker.UnclearFirstStep, durationSeconds: 0);
        resetZero.DurationSeconds.Should().Be(TinyStartEngine.DefaultDurationSeconds);

        var act = () => TinyStartEngine.CreatePlan("   ", ProcrastinationBlocker.Overwhelmed);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void DailyStandupGenerator_BuildMarkdown_FormatsSlackTeamsReadySections()
    {
        var day = new DateOnly(2026, 11, 29);
        var markdown = DailyStandupGenerator.BuildMarkdown(
            day,
            yesterdayDone: ["Shipped v6.0.0.2", "Reviewed PR #42\nwith team"],
            todayPlanned: ["Implement TinyStartEngine", "Sync Linear issues"],
            blocksDone: ["09:00-10:30 Core Engine Sprint", "14:00-15:00 Unit Tests"],
            focusMinutes: 135,
            topHighlight: "Zero warnings across 12 projects");

        markdown.Should().Contain("**Daily Standup — 2026-11-29**");
        markdown.Should().Contain("> **Highlight:** Zero warnings across 12 projects");
        markdown.Should().Contain("### Yesterday");
        markdown.Should().Contain("- Shipped v6.0.0.2");
        markdown.Should().Contain("- Reviewed PR #42 with team");
        markdown.Should().Contain("### Today");
        markdown.Should().Contain("- Implement TinyStartEngine");
        markdown.Should().Contain("- Sync Linear issues");
        markdown.Should().Contain("### Deep Work");
        markdown.Should().Contain("- **Focus:** 135 min");
        markdown.Should().Contain("- 09:00-10:30 Core Engine Sprint");
        markdown.Should().Contain("- 14:00-15:00 Unit Tests");
    }

    [Fact]
    public void DailyStandupGenerator_BuildMarkdown_HandlesEmptyListsAndNegativeFocusMinutes()
    {
        var day = new DateOnly(2026, 11, 29);
        var markdown = DailyStandupGenerator.BuildMarkdown(
            day,
            yesterdayDone: ["  ", string.Empty],
            todayPlanned: [],
            blocksDone: [],
            focusMinutes: -20,
            topHighlight: null);

        markdown.Should().NotContain("**Highlight:**");
        markdown.Should().Contain("### Yesterday");
        markdown.Should().Contain("- _No completed items recorded_");
        markdown.Should().Contain("### Today");
        markdown.Should().Contain("- _No items planned yet_");
        markdown.Should().Contain("### Deep Work");
        markdown.Should().Contain("- **Focus:** 0 min");
        markdown.Should().Contain("- _No time blocks completed_");
    }

    [Fact]
    public void ExternalIssueItem_StoresProviderAndMetadataCleanly()
    {
        var item = new ExternalIssueItem(
            Id: "gh-101",
            Provider: ExternalTaskProvider.GitHub,
            Key: "#101",
            Title: "Add local webhook support",
            Url: "https://github.com/org/repo/issues/101",
            RepoOrTeam: "org/repo",
            Labels: ["enhancement", "v6"]);

        item.Provider.Should().Be(ExternalTaskProvider.GitHub);
        item.Key.Should().Be("#101");
        item.Labels.Should().Equal("enhancement", "v6");
    }

    [Fact]
    public void SettingKeys_ExposeExpectedV6003PowerUserKeys()
    {
        SettingKeys.LocalWebhookEnabled.Should().Be("v6.webhook.enabled");
        SettingKeys.LocalWebhookPort.Should().Be("v6.webhook.port");
        SettingKeys.LocalWebhookToken.Should().Be("v6.webhook.token");
        SettingKeys.LocalWebhookPinnedHabitId.Should().Be("v6.webhook.pinnedHabitId");
        SettingKeys.GitHubPatProtected.Should().Be("v6.integrations.githubPat");
        SettingKeys.LinearApiKeyProtected.Should().Be("v6.integrations.linearKey");
    }

    [Fact]
    public void Entitlements_EnforceFreeVsProForIssueSyncStandupAndWebhookHabits()
    {
        IEntitlements free = new FreeEntitlements();
        free.CanUseIssueSyncAndStandup.Should().BeFalse();
        free.MaxLocalWebhookHabits.Should().Be(1);

        IEntitlements[] proImpls = [new PlusEntitlements(), new UnlimitedEntitlements()];
        foreach (var pro in proImpls)
        {
            pro.CanUseIssueSyncAndStandup.Should().BeTrue();
            pro.MaxLocalWebhookHabits.Should().Be(int.MaxValue);
        }

        var live = new LiveEntitlements();
        live.CanUseIssueSyncAndStandup.Should().BeFalse();
        live.MaxLocalWebhookHabits.Should().Be(1);

        live.Set(true);
        live.CanUseIssueSyncAndStandup.Should().BeTrue();
        live.MaxLocalWebhookHabits.Should().Be(int.MaxValue);

        live.Set(false);
        live.CanUseIssueSyncAndStandup.Should().BeFalse();
        live.MaxLocalWebhookHabits.Should().Be(1);
    }
}
