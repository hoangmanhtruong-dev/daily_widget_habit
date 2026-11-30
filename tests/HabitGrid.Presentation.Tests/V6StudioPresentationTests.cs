using FluentAssertions;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Goals;
using HabitGrid.Core.Domain.ImportExport;
using HabitGrid.Core.Domain.Monetization;
using HabitGrid.Core.Domain.Planner;
using HabitGrid.Core.Domain.Protocols;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.Theming;
using HabitGrid.Presentation.ViewModels;

namespace HabitGrid.Presentation.Tests;

public sealed class V6StudioPresentationTests
{
    [Fact]
    public void Themes_ObsidianHasGraphiteTealDarkAndWarmPaperLight_AndFourProStudioThemesMatchThemeAccess()
    {
        var dark = Themes.Obsidian.Resolve(ThemeMode.Dark, systemIsDark: false);
        dark.IsDark.Should().BeTrue();
        dark.Canvas.Should().Be("#141E35");
        dark.Surface.Should().Be("#263753");
        dark.SurfaceStrong.Should().Be("#354666");
        dark.Rail.Should().Be("#354666");
        dark.Stroke.Should().Be("#22FFFFFF");
        dark.StrokeHighlight.Should().Be("#42FFFFFF");
        dark.TextPrimary.Should().Be("#F4F7FB");
        dark.TextSecondary.Should().Be("#B8C7E0");
        dark.TextMuted.Should().Be("#90A2BD");
        dark.AccentStart.Should().Be("#94F5D3");
        dark.AccentEnd.Should().Be("#2DD4BF");
        dark.BlobOpacity.Should().Be(0.06);
        dark.CardIdle.Should().Be("#263753");
        dark.HeatEmpty.Should().Be("#1E2D47");
        dark.Success.Should().Be("#94F5D3");
        dark.Warning.Should().Be("#FBBF24");
        dark.Freeze.Should().Be("#38BDF8");

        var light = Themes.Obsidian.Resolve(ThemeMode.Light, systemIsDark: true);
        light.IsDark.Should().BeFalse();
        light.Canvas.Should().Be("#F7F6F2");
        light.Surface.Should().Be("#FFFFFF");
        light.SurfaceStrong.Should().Be("#EFECE6");
        light.Stroke.Should().Be("#1418181B");
        light.StrokeHighlight.Should().Be("#2818181B");
        light.TextPrimary.Should().Be("#141518");
        light.TextSecondary.Should().Be("#5A5E66");
        light.TextMuted.Should().Be("#8A8F98");
        light.AccentStart.Should().Be("#0F766E");
        light.AccentEnd.Should().Be("#0284C7");
        light.BlobOpacity.Should().Be(0.0);

        Themes.Find(null).Id.Should().Be(Themes.ObsidianId);
        Themes.Find("unknown-theme").Id.Should().Be(Themes.ObsidianId);

        foreach (var proId in ThemeAccess.ProThemes)
        {
            Themes.Find(proId).Id.Should().Be(proId);
        }

        Themes.All.Select(t => t.Id).Should().Contain([
            ThemeAccess.MidnightTitanium,
            ThemeAccess.TokyoRain,
            ThemeAccess.NordicPine,
            ThemeAccess.EspressoGold
        ]);
    }

    [Fact]
    public void Shell_ExposesFiveStudioDockItems_AndResolvesPlannerAndGoalsTitles()
    {
        var localizer = new Localizer();
        var shell = new ShellViewModel(localizer);

        shell.DockItems.Select(i => i.Key).Should().Equal(
            PageKeys.Today,
            PageKeys.Planner,
            PageKeys.Goals,
            PageKeys.Focus,
            PageKeys.Insights);

        foreach (var lang in new[] { "vi", "en", "ja", "ko" })
        {
            localizer.SetLanguage(lang);
            foreach (var item in shell.DockItems)
            {
                shell.TitleOf(item.Key).Should().NotBeNullOrWhiteSpace().And.NotStartWith("[");
            }
        }
    }

    [Fact]
    public async Task GoalsViewModel_CrudFilterMilestonesProgress_AndFreeLimitPaywall()
    {
        using var f = new AppFixture();
        var goalRepo = new InMemoryGoalRepository();
        var blockRepo = new InMemoryTimeBlockRepository();

        var vm = new GoalsViewModel(goalRepo, f.Habits, f.Logs, f.Days, blockRepo, new FreeEntitlements());
        await vm.LoadAsync();
        vm.IsEmpty.Should().BeTrue();

        var g1 = await vm.CreateGoalAsync(
            "Ship v6.0",
            GoalHorizon.Quarter,
            milestoneTitles: ["Core domain", "WinUI polish"]);
        g1.Should().NotBeNull();

        var g2 = await vm.CreateGoalAsync("Run 10K", GoalHorizon.Year);
        g2.Should().NotBeNull();

        for (var i = 3; i <= FreeEntitlements.FreeMaxActiveGoals; i++)
        {
            (await vm.CreateGoalAsync($"Goal {i}", GoalHorizon.FiveYear)).Should().NotBeNull();
        }

        // Free limit reached -> next goal triggers PaywallRequired
        var blocked = await vm.CreateGoalAsync("Over Limit Goal", GoalHorizon.Month);
        blocked.Should().BeNull();
        vm.PaywallRequired.Should().BeTrue();
        vm.PaywallFeatureKey.Should().Be("limit.goals");
        vm.ActiveGoalCount.Should().Be(FreeEntitlements.FreeMaxActiveGoals);

        // Link a habit to g1 and log 10 days to compute Habit Strength
        var linkedHabit = new Habit
        {
            Id = Guid.CreateVersion7(),
            Name = "Deep Work",
            GoalId = g1!.Id,
            StartDate = AppFixture.Today.AddDays(-10)
        };
        await f.Habits.InsertAsync(linkedHabit);
        for (var i = 0; i < 10; i++)
        {
            await f.LogAsync(linkedHabit, AppFixture.Today.AddDays(-i), 1);
        }

        await vm.LoadAsync();
        var card = vm.Items.Single(i => i.Id == g1.Id);
        card.LinkedHabits.Should().ContainSingle(h => h.Id == linkedHabit.Id);
        card.Progress.HabitStrengthPercent.Should().BeGreaterThan(0);

        // Toggle 1 of 2 milestones -> MilestonePercent becomes 50%
        await vm.ToggleMilestoneAsync(card.Milestones[0]);
        var updatedCard = vm.Items.Single(i => i.Id == g1.Id);
        updatedCard.Progress.CompletedMilestones.Should().Be(1);
        updatedCard.Progress.MilestonePercent.Should().Be(50.0);
        updatedCard.Progress.OverallPercent.Should().BeGreaterThan(30.0);

        // Filter by horizon
        vm.SelectedHorizon = GoalHorizon.Year;
        vm.Items.Should().ContainSingle(i => i.Id == g2!.Id);

        vm.SelectedHorizon = null;
        vm.Items.Should().HaveCount(FreeEntitlements.FreeMaxActiveGoals);

        // Delete g2
        await vm.DeleteGoalAsync(g2!.Id);
        vm.ActiveGoalCount.Should().Be(FreeEntitlements.FreeMaxActiveGoals - 1);
    }

    [Fact]
    public async Task GoalsViewModel_ApplyProtocol_EnforcesProGate_AndInstantiatesGoalHabitsAndBlocks()
    {
        using var f = new AppFixture();
        var goalRepo = new InMemoryGoalRepository();
        var blockRepo = new InMemoryTimeBlockRepository();

        var freeVm = new GoalsViewModel(goalRepo, f.Habits, f.Logs, f.Days, blockRepo, new FreeEntitlements());
        var proPack = ProtocolCatalog.ProPacks[0];
        var blocked = await freeVm.ApplyProtocolAsync(proPack);
        blocked.Should().BeNull();
        freeVm.PaywallRequired.Should().BeTrue();
        freeVm.PaywallFeatureKey.Should().Be("protocols.proOnly");

        var freePack = ProtocolCatalog.FreePacks[0];
        var appliedFree = await freeVm.ApplyProtocolAsync(freePack);
        appliedFree.Should().NotBeNull();
        freeVm.PaywallRequired.Should().BeFalse();
        (await goalRepo.CountActiveAsync()).Should().Be(1);
        (await f.Habits.CountActiveAsync()).Should().Be(freePack.Habits.Count);
        (await blockRepo.GetForDayAsync(AppFixture.Today)).Should().HaveCount(freePack.RecommendedBlocks.Count);

        var proVm = new GoalsViewModel(goalRepo, f.Habits, f.Logs, f.Days, blockRepo, new PlusEntitlements());
        var appliedPro = await proVm.ApplyProtocolAsync(proPack);
        appliedPro.Should().NotBeNull();
        (await goalRepo.CountActiveAsync()).Should().Be(2);
    }

    [Fact]
    public async Task PlannerViewModel_BlocksLimitsMoveCompleteAutoScheduleAndRituals()
    {
        using var f = new AppFixture();
        var blockRepo = new InMemoryTimeBlockRepository();
        var ritualRepo = new InMemoryDailyRitualRepository();
        var todoRepo = new InMemoryQuickTodoRepository();

        var h1 = await f.AddAsync("Morning Run", time: TimeOfDay.Morning);
        var h2 = await f.AddAsync("Read Book", time: TimeOfDay.Evening);
        await todoRepo.InsertAsync(new QuickTodo(Guid.CreateVersion7(), "Send invoice", AppFixture.Today, false, DateTime.UtcNow));

        // Free tier: max 3 time blocks/day + AutoSchedule blocked
        var freeVm = new PlannerViewModel(blockRepo, ritualRepo, f.Habits, f.Days, todoRepo, new FreeEntitlements());
        await freeVm.LoadAsync();
        freeVm.UnscheduledHabits.Should().HaveCount(2);
        freeVm.UnscheduledTodos.Should().HaveCount(1);

        var b1 = await freeVm.AddBlockAsync("Block 1", 480, 30, habitId: h1.Id);
        var b2 = await freeVm.AddBlockAsync("Block 2", 540, 45);
        var b3 = await freeVm.AddBlockAsync("Block 3", 600, 60);
        b1.Should().NotBeNull();
        b2.Should().NotBeNull();
        b3.Should().NotBeNull();
        for (var i = 4; i <= FreeEntitlements.FreeMaxDailyTimeBlocks; i++)
        {
            (await freeVm.AddBlockAsync($"Block {i}", 600 + i * 30, 20)).Should().NotBeNull();
        }
        freeVm.UnscheduledHabits.Should().ContainSingle(h => h.Id == h2.Id);

        var overLimitBlock = await freeVm.AddBlockAsync("Block Over Limit", 960, 30);
        overLimitBlock.Should().BeNull();
        freeVm.PaywallRequired.Should().BeTrue();
        freeVm.PaywallFeatureKey.Should().Be("limit.timeblocks");

        var freeAuto = await freeVm.AutoScheduleAsync();
        freeAuto.Should().BeEmpty();
        freeVm.PaywallRequired.Should().BeTrue();
        freeVm.PaywallFeatureKey.Should().Be("planner.autoSchedulePro");

        // Move, complete, delete
        var moved = await freeVm.MoveBlockAsync(b1!.Id, 500, 40);
        moved!.StartMinute.Should().Be(500);
        moved.DurationMinutes.Should().Be(40);

        await freeVm.CompleteBlockAsync(b1.Id, true, 2400);
        freeVm.Summary.CompletedBlocks.Should().Be(1);
        freeVm.Summary.ActualMinutes.Should().Be(40);

        await freeVm.DeleteBlockAsync(b3!.Id);
        freeVm.Blocks.Should().HaveCount(FreeEntitlements.FreeMaxDailyTimeBlocks - 1);

        // Pro tier: AutoSchedule places remaining habit + todo without overlaps
        var proVm = new PlannerViewModel(blockRepo, ritualRepo, f.Habits, f.Days, todoRepo, new PlusEntitlements());
        await proVm.LoadAsync();
        var scheduled = await proVm.AutoScheduleAsync();
        scheduled.Should().HaveCount(2);
        proVm.UnscheduledHabits.Should().BeEmpty();
        proVm.UnscheduledTodos.Should().BeEmpty();

        // Morning Plan + Evening Shutdown preserve both fields
        await proVm.SaveMorningPlanAsync("Finish Wave 2 cleanly");
        await proVm.SaveEveningShutdownAsync("All tests green", energyRating: 5);

        proVm.Ritual.Should().NotBeNull();
        proVm.Ritual!.IsMorningPlanned.Should().BeTrue();
        proVm.Ritual.IsEveningShutdownDone.Should().BeTrue();
        proVm.Ritual.HighlightText.Should().Be("Finish Wave 2 cleanly");
        proVm.Ritual.WinNote.Should().Be("All tests green");
        proVm.Ritual.EnergyRating.Should().Be(5);
    }

    [Fact]
    public async Task ObsidianExportService_EnforcesProGate_AndWritesDailyAndIndexFiles()
    {
        using var f = new AppFixture();
        var goalRepo = new InMemoryGoalRepository();
        var ritualRepo = new InMemoryDailyRitualRepository();
        var habit = await f.AddAsync("Meditate", startDaysAgo: 5);
        await f.LogAsync(habit, AppFixture.Today, 1);

        var tempDir = Path.Combine(Path.GetTempPath(), $"hg-obsidian-{Guid.NewGuid():N}");
        try
        {
            var freeExport = new ObsidianExportService(f.Habits, f.Logs, f.Focus, new FreeEntitlements(), f.Days, goalRepo, rituals: ritualRepo);
            var denied = await freeExport.ExportDayAsync(tempDir);
            denied.Succeeded.Should().BeFalse();
            denied.PaywallRequired.Should().BeTrue();

            var proExport = new ObsidianExportService(f.Habits, f.Logs, f.Focus, new PlusEntitlements(), f.Days, goalRepo, rituals: ritualRepo);
            var ok = await proExport.ExportDayAsync(tempDir);
            ok.Succeeded.Should().BeTrue();
            ok.PaywallRequired.Should().BeFalse();
            File.Exists(ok.DailyNotePath).Should().BeTrue();
            File.Exists(ok.IndexPath).Should().BeTrue();

            var dailyContent = await File.ReadAllTextAsync(ok.DailyNotePath!);
            dailyContent.Should().Contain("habits_done: 1");
            dailyContent.Should().Contain("Meditate");
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task ImportService_ImportsGenericCsvFreeForAllUsers()
    {
        using var f = new AppFixture();
        var svc = new ImportService(f.Habits, f.Logs, f.Days);

        const string csv = """
            Name,Date,Status,Value
            Drink Water,2026-10-21,done,1
            Drink Water,2026-10-22,done,1
            Journal,2026-10-22,done,1
            """;

        var result = await svc.ImportCsvAsync(csv);
        result.Succeeded.Should().BeTrue();
        result.Format.Should().Be(ImportSourceFormat.GenericCsv);
        result.HabitsImported.Should().Be(2);
        result.LogsImported.Should().Be(3);

        var active = await f.Habits.GetAllActiveAsync();
        active.Select(h => h.Name).Should().Contain(["Drink Water", "Journal"]);
    }

    [Fact]
    public async Task ShareCardService_RendersObsidianBentoSocialCardSvg()
    {
        using var f = new AppFixture();
        var habit = await f.AddAsync("Deep Coding", startDaysAgo: 14);
        for (var i = 0; i < 10; i++)
        {
            await f.LogAsync(habit, AppFixture.Today.AddDays(-i), 1);
        }

        var svc = new ShareCardService(f.Habits, f.Logs, f.Profile, new FreeEntitlements(), f.Days);
        var rendered = await svc.BuildObsidianBentoCardAsync(habit.Id, hideWatermark: true);

        rendered.Should().NotBeNull();
        rendered!.Card.HabitStrength.Should().BeGreaterThan(0);
        rendered.Card.ShowWatermark.Should().BeTrue("Free tier always keeps watermark");
        rendered.Svg.Should().Contain("#0A0B0E");
        rendered.Svg.Should().Contain("#2BFFFFFF");
        rendered.Svg.Should().Contain("Deep Coding");
        rendered.Svg.Should().Contain("HABIT STRENGTH");
        rendered.Svg.Should().Contain("HabitGrid Studio");
    }

    [Fact]
    public void Localizer_ResolvesAllV6StudioKeysAcrossAllFourLanguages()
    {
        var keys = new[]
        {
            "nav.planner", "nav.goals",
            "theme.midnight", "theme.tokyo", "theme.nordic", "theme.espresso",
            "goals.title", "goals.add", "goals.horizon.quarter", "limit.goals",
            "protocols.title", "protocols.proOnly",
            "planner.title", "planner.autoSchedule", "planner.morningPlan", "planner.eveningShutdown", "limit.timeblocks",
            "focus.flowmodoro", "focus.binaural.alpha", "focus.binaural.beta", "focus.binaural.theta", "focus.binaural.gamma",
            "settings.import.title", "settings.obsidian.title", "settings.mcp.title",
            "repair.banner.success", "repair.banner.error", "repair.banner.retry"
        };

        var loc = new Localizer();
        foreach (var lang in new[] { "vi", "en", "ja", "ko" })
        {
            loc.SetLanguage(lang);
            foreach (var key in keys)
            {
                loc[key].Should().NotBeNullOrWhiteSpace().And.NotStartWith("[", $"missing '{key}' in {lang}");
            }
        }
    }

    private sealed class InMemoryGoalRepository : IGoalRepository
    {
        private readonly Dictionary<Guid, LifeGoal> _goals = [];
        private readonly Dictionary<Guid, GoalMilestone> _milestones = [];

        public Task<IReadOnlyList<LifeGoal>> GetAllAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LifeGoal>>(_goals.Values.Where(g => g.DeletedAtUtc is null).ToList());

        public Task<IReadOnlyList<LifeGoal>> GetActiveAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LifeGoal>>(_goals.Values.Where(g => g.IsActive).ToList());

        public Task<LifeGoal?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(_goals.TryGetValue(id, out var g) ? g : null);

        public Task UpsertAsync(LifeGoal goal, CancellationToken ct = default)
        {
            _goals[goal.Id] = goal;
            return Task.CompletedTask;
        }

        public Task SoftDeleteAsync(Guid id, CancellationToken ct = default)
        {
            if (_goals.TryGetValue(id, out var existing))
            {
                _goals[id] = existing with { DeletedAtUtc = DateTime.UtcNow };
            }

            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<GoalMilestone>> GetMilestonesAsync(Guid goalId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<GoalMilestone>>(
                _milestones.Values.Where(m => m.GoalId == goalId).OrderBy(m => m.Position).ToList());

        public Task UpsertMilestoneAsync(GoalMilestone milestone, CancellationToken ct = default)
        {
            _milestones[milestone.Id] = milestone;
            return Task.CompletedTask;
        }

        public Task DeleteMilestoneAsync(Guid milestoneId, CancellationToken ct = default)
        {
            _milestones.Remove(milestoneId);
            return Task.CompletedTask;
        }

        public Task<int> CountActiveAsync(CancellationToken ct = default) =>
            Task.FromResult(_goals.Values.Count(g => g.IsActive));
    }

    private sealed class InMemoryTimeBlockRepository : ITimeBlockRepository
    {
        private readonly Dictionary<Guid, TimeBlockItem> _blocks = [];

        public Task<IReadOnlyList<TimeBlockItem>> GetForDayAsync(DateOnly day, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TimeBlockItem>>(
                _blocks.Values.Where(b => b.Day == day).OrderBy(b => b.StartMinute).ToList());

        public Task<IReadOnlyList<TimeBlockItem>> GetRangeAsync(DateOnly from, DateOnly to, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TimeBlockItem>>(
                _blocks.Values.Where(b => b.Day >= from && b.Day <= to).OrderBy(b => b.Day).ThenBy(b => b.StartMinute).ToList());

        public Task UpsertAsync(TimeBlockItem block, CancellationToken ct = default)
        {
            _blocks[block.Id] = block;
            return Task.CompletedTask;
        }

        public Task SetDoneAsync(Guid id, bool isDone, int actualSeconds, CancellationToken ct = default)
        {
            if (_blocks.TryGetValue(id, out var existing))
            {
                _blocks[id] = existing with { IsDone = isDone, ActualSeconds = actualSeconds };
            }

            return Task.CompletedTask;
        }

        public Task DeleteAsync(Guid id, CancellationToken ct = default)
        {
            _blocks.Remove(id);
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryDailyRitualRepository : IDailyRitualRepository
    {
        private readonly Dictionary<DateOnly, DailyRitualRecord> _rituals = [];

        public Task<DailyRitualRecord?> GetAsync(DateOnly day, CancellationToken ct = default) =>
            Task.FromResult(_rituals.TryGetValue(day, out var r) ? r : null);

        public Task<IReadOnlyList<DailyRitualRecord>> GetRangeAsync(DateOnly from, DateOnly to, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<DailyRitualRecord>>(
                _rituals.Values.Where(r => r.Day >= from && r.Day <= to).OrderBy(r => r.Day).ToList());

        public Task UpsertAsync(DailyRitualRecord record, CancellationToken ct = default)
        {
            _rituals[record.Day] = record;
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryQuickTodoRepository : IQuickTodoRepository
    {
        private readonly Dictionary<Guid, QuickTodo> _todos = [];

        public Task<IReadOnlyList<QuickTodo>> GetForDayAsync(DateOnly day, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<QuickTodo>>(_todos.Values.Where(t => t.Day == day).ToList());

        public Task InsertAsync(QuickTodo todo, CancellationToken ct = default)
        {
            _todos[todo.Id] = todo;
            return Task.CompletedTask;
        }

        public Task SetDoneAsync(Guid id, bool isDone, DateTime? completedAt, CancellationToken ct = default)
        {
            if (_todos.TryGetValue(id, out var existing))
            {
                _todos[id] = existing with { IsDone = isDone, CompletedAt = completedAt };
            }

            return Task.CompletedTask;
        }

        public Task DeleteAsync(Guid id, CancellationToken ct = default)
        {
            _todos.Remove(id);
            return Task.CompletedTask;
        }
    }
}
