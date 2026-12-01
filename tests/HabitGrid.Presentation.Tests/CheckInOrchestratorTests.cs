using FluentAssertions;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Monetization;
using HabitGrid.Core.Domain.Phases;
using HabitGrid.Core.Domain.Substeps;
using HabitGrid.Data.V3;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.ViewModels;

namespace HabitGrid.Presentation.Tests;

public sealed class CheckInOrchestratorTests
{
    private sealed class TestSigner : IIntegritySigner
    {
        public string Sign(string purpose, string value) => $"sig:{purpose}:{value}";

        public bool Verify(string purpose, string value, string? signature) =>
            string.Equals(signature, Sign(purpose, value), StringComparison.Ordinal);

        public string HashPin(string pin) => $"pin:{pin}";

        public bool VerifyPin(string pin, string storedHash) => storedHash == HashPin(pin);
    }

    private static (CheckInOrchestrator Orchestrator, RewardService Rewards, GoalOfTheDayService Goal, GentleRepairService Repair, RollingLogCache Cache) CreateStack(
        AppFixture f,
        IIntegritySigner? signer = null)
    {
        var rewardRepo = new RewardRepository(f.Database, f.Clock, f.Bus);
        var rewards = new RewardService(rewardRepo, f.Settings, new FreeEntitlements(), signer);
        var goal = new GoalOfTheDayService(f.Settings);
        var cache = new RollingLogCache(f.Logs, f.Bus);
        var repair = new GentleRepairService(f.Habits, f.Logs, f.Settings, cache);
        var gamification = new GamificationService(f.Habits, f.Logs, f.Profile, f.Achievements, f.Settings, f.Days, new FreeEntitlements(), f.Focus, cache);
        var orchestrator = new CheckInOrchestrator(f.Habits, f.Logs, f.Days, f.Settings, rewards, goal, gamification, repair, cache);
        return (orchestrator, rewards, goal, repair, cache);
    }

    [Fact]
    public async Task DualHabit_RecordsNegativeFromZero_WithCoinPenalty_AndPositiveCheckIn()
    {
        using var f = new AppFixture();
        var (orchestrator, rewards, _, _, cache) = CreateStack(f);
        using var _ = cache;

        await rewards.AddCoinsAsync(20);
        var dual = await f.AddAsync("Tập trung vs Lướt web", HabitKind.Dual, target: 2, startDaysAgo: 3);

        // Ghi nhận -1 ngay cả khi Value == 0
        var negOutcome = await orchestrator.RecordDualNegativeAsync(dual.Id);
        negOutcome.Succeeded.Should().BeTrue();
        negOutcome.NewLog.Should().NotBeNull();
        negOutcome.NewLog!.Value.Should().Be(0);
        negOutcome.NewLog.NegativeValue.Should().Be(1);
        negOutcome.CoinsDelta.Should().Be(-RewardWallet.DualNegativePenalty);
        negOutcome.CoinsBalance.Should().Be(20 - RewardWallet.DualNegativePenalty);

        // Ghi nhận +1 hai lần để đạt target = 2 (Done)
        var pos1 = await orchestrator.ToggleAsync(dual.Id);
        pos1.NewLog!.Value.Should().Be(1);
        pos1.NewLog.NegativeValue.Should().Be(1);
        pos1.NewLog.Status.Should().Be(DayStatus.Partial);

        var pos2 = await orchestrator.ToggleAsync(dual.Id);
        pos2.NewLog!.Value.Should().Be(2);
        pos2.NewLog.NegativeValue.Should().Be(1);
        pos2.NewLog.Status.Should().Be(DayStatus.Done);
        pos2.IsPerfectDay.Should().BeTrue();
        pos2.CoinsDelta.Should().Be(RewardWallet.CheckInCoins + CheckInOrchestrator.PerfectDayBonusCoins);
    }

    [Fact]
    public async Task GoalOfTheDay_DoublesCoins_AndPerfectDayAddsBonus()
    {
        using var f = new AppFixture();
        var (orchestrator, rewards, goal, _, cache) = CreateStack(f);
        using var _ = cache;

        var h1 = await f.AddAsync("Đọc sách", startDaysAgo: 2);
        var h2 = await f.AddAsync("Chạy bộ", startDaysAgo: 2);
        await goal.SetGoalAsync(h1.Id, AppFixture.Today);

        var r1 = await orchestrator.ToggleAsync(h1.Id);
        r1.Succeeded.Should().BeTrue();
        r1.CoinsDelta.Should().Be(RewardWallet.CheckInCoins * 2);
        r1.IsPerfectDay.Should().BeFalse();

        var r2 = await orchestrator.ToggleAsync(h2.Id);
        r2.Succeeded.Should().BeTrue();
        r2.IsPerfectDay.Should().BeTrue();
        r2.CoinsDelta.Should().Be(RewardWallet.CheckInCoins + CheckInOrchestrator.PerfectDayBonusCoins);
        (await rewards.GetBalanceAsync()).Should().Be(RewardWallet.CheckInCoins * 3 + CheckInOrchestrator.PerfectDayBonusCoins);
    }

    [Fact]
    public async Task ToggleSubstep_AutoCompletesParentWhenAllChecked()
    {
        using var f = new AppFixture();
        var (orchestrator, _, _, _, cache) = CreateStack(f);
        using var _ = cache;

        var s1 = new HabitSubstep(Guid.CreateVersion7(), "Khởi động", 0);
        var s2 = new HabitSubstep(Guid.CreateVersion7(), "Tập chính", 1);
        var created = await f.Creation.CreateAsync(new HabitDraft(
            "Tập thể dục", HabitIcon.Emoji("💪"), HabitKind.Boolean, 1, null, TimeOfDay.Morning,
            StartDate: AppFixture.Today.AddDays(-2),
            Substeps: [s1, s2]));
        var habit = created.Habit!;

        var first = await orchestrator.ToggleSubstepAsync(habit.Id, s1.Id);
        first.Succeeded.Should().BeTrue();
        first.NewLog!.CompletedSubstepIds.Should().ContainSingle().Which.Should().Be(s1.Id);
        first.NewLog.Status.Should().Be(DayStatus.None);

        var second = await orchestrator.ToggleSubstepAsync(habit.Id, s2.Id);
        second.Succeeded.Should().BeTrue();
        second.NewLog!.CompletedSubstepIds.Should().BeEquivalentTo([s1.Id, s2.Id]);
        second.NewLog.Status.Should().Be(DayStatus.Done);
        second.NewLog.Value.Should().Be(1);
    }

    [Fact]
    public async Task MultiStepHabitStack_TraversesAToBToC_AndSkipsAlreadyDoneStep()
    {
        using var f = new AppFixture();
        var (orchestrator, _, _, _, cache) = CreateStack(f);
        using var _ = cache;

        var a = await f.AddAsync("Uống nước", startDaysAgo: 2);
        var b = await f.AddAsync("Thiền 5 phút", startDaysAgo: 2);
        var c = await f.AddAsync("Viết nhật ký", startDaysAgo: 2);

        var rules = new List<HabitStackRule>
        {
            new(Guid.NewGuid(), a.Id, b.Id, "Ngay sau khi uống nước"),
            new(Guid.NewGuid(), b.Id, c.Id, "Sau khi thiền xong")
        };
        await f.Settings.SetAsync(SettingKeys.HabitStacks, HabitStackRules.SerializeRules(rules));

        // Khi chưa làm B và C: xong A gợi ý B và chuỗi [B, C]
        var r1 = await orchestrator.ToggleAsync(a.Id);
        r1.StackSuggestion.Should().NotBeNull();
        r1.StackSuggestion!.Next.Id.Should().Be(b.Id);
        r1.StackChain!.Select(h => h.Id).Should().Equal(b.Id, c.Id);

        // Bỏ chọn A, đánh dấu xong B, rồi chọn lại A -> phải bỏ qua B và gợi ý thẳng C
        await orchestrator.ToggleAsync(a.Id);
        await orchestrator.ToggleAsync(b.Id);
        var r2 = await orchestrator.ToggleAsync(a.Id);
        r2.StackSuggestion.Should().NotBeNull();
        r2.StackSuggestion!.Next.Id.Should().Be(c.Id);
        r2.StackChain!.Select(h => h.Id).Should().Equal(c.Id);
    }

    [Fact]
    public async Task BounceBackRepair_AutoRepairsMissedDayOnSecondConsecutiveDone()
    {
        using var f = new AppFixture();
        var (orchestrator, _, _, _, cache) = CreateStack(f);
        using var _ = cache;

        var habit = await f.AddAsync("Đọc sách", startDaysAgo: 10);
        // Ngày -3: Done, Ngày -2: Missed, Ngày -1: Done, Today: check-in -> tự động hàn gắn Ngày -2 thành Frozen
        await f.LogAsync(habit, AppFixture.Today.AddDays(-3), 1);
        await f.LogAsync(habit, AppFixture.Today.AddDays(-1), 1);

        var outcome = await orchestrator.ToggleAsync(habit.Id);
        outcome.Succeeded.Should().BeTrue();
        outcome.RepairedDay.Should().Be(AppFixture.Today.AddDays(-2));

        var repairedLog = await f.Logs.GetAsync(habit.Id, AppFixture.Today.AddDays(-2));
        repairedLog.Should().NotBeNull();
        repairedLog!.Status.Should().Be(DayStatus.Frozen);
    }

    [Fact]
    public async Task EvolvingPhase_LevelsUpAndUpdatesEffectiveTarget()
    {
        using var f = new AppFixture();
        var (orchestrator, _, _, _, cache) = CreateStack(f);
        using var _ = cache;

        var phases = new List<HabitPhase>
        {
            new(0, "Giai đoạn 1", 10, "phút", DurationDays: 2),
            new(1, "Giai đoạn 2", 20, "phút", DurationDays: 7)
        };
        var created = await f.Creation.CreateAsync(new HabitDraft(
            "Chạy bộ", HabitIcon.Emoji("🏃"), HabitKind.Duration, 10, "phút", TimeOfDay.Morning,
            StartDate: AppFixture.Today.AddDays(-5),
            Phases: phases));
        var habit = created.Habit!;

        await f.LogAsync(habit, AppFixture.Today.AddDays(-1), 10);

        // Ngày Done thứ 2 đẩy từ Giai đoạn 1 -> Giai đoạn 2
        var outcome = await orchestrator.ToggleAsync(habit.Id);
        outcome.Succeeded.Should().BeTrue();
        outcome.Phase.Should().NotBeNull();
        outcome.Phase!.JustLeveledUp.Should().BeTrue();
        outcome.Phase.PhaseIndex.Should().Be(1);
        outcome.Phase.EffectiveTarget.Should().Be(20);
    }

    [Fact]
    public async Task IntegritySigner_DetectsTamperedCoinsAndPlanSettings()
    {
        using var f = new AppFixture();
        var signer = new TestSigner();
        var rewardRepo = new RewardRepository(f.Database, f.Clock, f.Bus);
        var rewards = new RewardService(rewardRepo, f.Settings, new FreeEntitlements(), signer);

        await rewards.AddCoinsAsync(50);
        (await rewards.GetBalanceAsync()).Should().Be(50);
        (await f.Settings.GetAsync(SettingKeys.CoinsSignature)).Should().Be("sig:coins:50");

        // Giả mạo trực tiếp số xu trong SQLite
        await f.Settings.SetAsync(SettingKeys.CoinsBalance, "99999");
        (await rewards.GetBalanceAsync()).Should().Be(0, "chữ ký không khớp phải vô hiệu hóa số xu giả mạo");

        // Kiểm tra chữ ký Plan trong PlusService
        var store = new FakePlusStore();
        var live = new LiveEntitlements();
        var plus = new PlusService(store, new MemoryLicenseCache(), live, f.Settings, f.Habits, signer: signer) { PromoEnabled = false };
        await plus.InitializeAsync();
        (await plus.VerifyStoredPlanIntegrityAsync()).Should().BeTrue();

        // Giả mạo trực tiếp plan.isPlus trong SQLite
        await f.Settings.SetAsync(PlusService.PlusFlagKey, "1");
        (await plus.VerifyStoredPlanIntegrityAsync()).Should().BeFalse();
    }
}
