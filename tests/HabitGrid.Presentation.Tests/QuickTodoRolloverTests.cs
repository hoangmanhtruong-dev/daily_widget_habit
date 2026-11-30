using FluentAssertions;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Monetization;
using HabitGrid.Data.V3;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.Templates;
using HabitGrid.Presentation.ViewModels;

namespace HabitGrid.Presentation.Tests;

public sealed class QuickTodoRolloverTests
{
    [Fact]
    public async Task RolloverPastIncompleteAsync_MovesOnlyIncompleteRolloverTodos_AndIsIdempotent()
    {
        using var f = new AppFixture();
        var repo = new QuickTodoRepository(f.Database, f.Clock, f.Bus);
        var service = new QuickTodoService(repo);
        var yesterday = AppFixture.Today.AddDays(-1);
        var twoDaysAgo = AppFixture.Today.AddDays(-2);

        await repo.InsertAsync(new QuickTodo(Guid.CreateVersion7(), "Gửi báo cáo tuần", yesterday, false, DateTime.UtcNow.AddDays(-1), Rollover: true));
        await repo.InsertAsync(new QuickTodo(Guid.CreateVersion7(), "Việc đã xong hôm qua", yesterday, true, DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(-1), Rollover: true));
        await repo.InsertAsync(new QuickTodo(Guid.CreateVersion7(), "Việc không rollover", yesterday, false, DateTime.UtcNow.AddDays(-1), Rollover: false));
        await repo.InsertAsync(new QuickTodo(Guid.CreateVersion7(), "Mua sách", twoDaysAgo, false, DateTime.UtcNow.AddDays(-2), Rollover: true));

        var movedFirst = await service.RolloverPastIncompleteAsync(AppFixture.Today);
        movedFirst.Should().Be(2);

        var todayList = await service.GetForDayAsync(AppFixture.Today);
        todayList.Select(t => t.Title).Should().BeEquivalentTo(["Gửi báo cáo tuần", "Mua sách"]);

        // Chạy lại lần 2 không nhân bản
        var movedSecond = await service.RolloverPastIncompleteAsync(AppFixture.Today);
        movedSecond.Should().Be(0);
        (await service.GetForDayAsync(AppFixture.Today)).Should().HaveCount(2);

        // Việc không rollover và việc đã xong vẫn ở ngày cũ
        var yesterdayRemaining = await service.GetForDayAsync(yesterday);
        yesterdayRemaining.Select(t => t.Title).Should().BeEquivalentTo(["Việc đã xong hôm qua", "Việc không rollover"]);
    }

    [Fact]
    public async Task TodayViewModel_AutoRollsOverQuickTodos_AndAwardsCoinsOnToggle()
    {
        using var f = new AppFixture();
        var todoRepo = new QuickTodoRepository(f.Database, f.Clock, f.Bus);
        var rewardRepo = new RewardRepository(f.Database, f.Clock, f.Bus);
        var rewards = new RewardService(rewardRepo, f.Settings, new FreeEntitlements());
        var todoService = new QuickTodoService(todoRepo, rewards);

        await todoRepo.InsertAsync(new QuickTodo(Guid.CreateVersion7(), "Dọn bàn làm việc", AppFixture.Today.AddDays(-1), false, DateTime.UtcNow.AddDays(-1), Rollover: true));

        var vm = new TodayViewModel(f.Habits, f.Logs, f.Days)
        {
            Settings = f.Settings,
            QuickTodos = todoService,
            Rewards = rewards
        };

        await vm.LoadAsync();
        vm.TodayTodos.Should().ContainSingle(t => t.Title == "Dọn bàn làm việc" && t.Day == AppFixture.Today);

        await vm.ToggleQuickTodoAsync(vm.TodayTodos[0]);
        vm.CoinsBalance.Should().Be(RewardWallet.QuickTodoCoins);

        await vm.SetViewModeAsync(TodayViewMode.Matrix);
        vm.ViewMode.Should().Be(TodayViewMode.Matrix);
        (await f.Settings.GetAsync(SettingKeys.TodayViewMode)).Should().Be("Matrix");
    }

    [Fact]
    public async Task HabitPacks_AndEditorSubstepsPhases_EnforceEntitlements()
    {
        using var f = new AppFixture();
        HabitTemplates.Packs.Should().HaveCount(5);

        var habitsVm = new HabitsViewModel(f.Habits, f.Logs, f.Days)
        {
            Entitlements = new UnlimitedEntitlements(),
            Settings = f.Settings
        };

        var pack = HabitTemplates.FindPack("pack.deepwork")!;
        var created = await habitsVm.ApplyHabitPackAsync(pack, "vi");
        created.Should().Be(pack.Items.Count);
        habitsVm.Items.Should().HaveCount(pack.Items.Count);
        habitsVm.Items.Should().OnlyContain(i => i.Habit.Substeps.Count >= 2);

        await habitsVm.SetMatrixDensityAsync(MatrixDensity.Compact);
        (await f.Settings.GetAsync(SettingKeys.MatrixDensity)).Should().Be("Compact");

        // Free editor giới hạn 3 substeps và chặn Phases
        var freeEditor = f.NewEditor(new FreeEntitlements());
        freeEditor.Name = "Thử nghiệm";
        freeEditor.AddSubstep("Bước 1").Should().NotBeNull();
        freeEditor.AddSubstep("Bước 2").Should().NotBeNull();
        freeEditor.AddSubstep("Bước 3").Should().NotBeNull();
        freeEditor.CanAddSubstep.Should().BeFalse();
        freeEditor.AddSubstep("Bước 4").Should().BeNull();
        freeEditor.CanUsePhases.Should().BeFalse();
        freeEditor.AddPhase("Phase 1", 10).Should().BeNull();
        freeEditor.IsDiscreet = true;
    }

    [Fact]
    public async Task InsightsViewModel_ComputesMomentumComparisonPeakHourAndMilestones()
    {
        using var f = new AppFixture();
        var h1 = await f.AddAsync("Đọc sách", startDaysAgo: 20);
        var h2 = await f.AddAsync("Thiền", startDaysAgo: 20);

        for (var i = 0; i < 10; i++)
        {
            var day = AppFixture.Today.AddDays(-i);
            await f.Logs.UpsertAsync(new DayLog
            {
                HabitId = h1.Id,
                Day = day,
                Value = 1,
                Status = DayStatus.Done,
                CheckedAt = new DateTime(2026, 10, 12, 8, 30, 0, DateTimeKind.Local)
            });
            await f.LogAsync(h2, day, 1);
        }

        var live = new LiveEntitlements();
        live.Set(true);
        using var cache = new RollingLogCache(f.Logs, f.Bus);
        var vm = new InsightsViewModel(f.Habits, f.Logs, f.Days, live, f.Settings)
        {
            LogCache = cache,
            Focus = f.Focus
        };

        await vm.LoadAsync();

        vm.OverallMomentum.Should().NotBeNull();
        vm.OverallMomentum!.CurrentScore.Should().BeGreaterThan(0);
        vm.MultiHabitComparison.Should().HaveCount(2);
        vm.PeakCheckInHour.Should().Be(8);
        vm.MilestoneForecasts.Should().Contain(m => m.HabitId == h1.Id && m.TargetMilestone == 100 && m.Remaining == 90);
    }
}
