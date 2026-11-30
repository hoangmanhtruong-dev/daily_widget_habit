#if PRO_TEST_BUILD
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Focus;
using HabitGrid.Core.Domain.Goals;
using HabitGrid.Core.Domain.Planner;
using HabitGrid.Core.Services;
using HabitGrid.Platform.Webhook;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.Theming;

namespace HabitGrid.WinUI.Services;

/// <summary>
/// Chỉ biên dịch trong bản QA <c>PRO_TEST_BUILD</c> (KHÔNG BAO GIỜ có mặt trong bản Microsoft Store sạch).
/// Tự động gieo dữ liệu mẫu phong phú một lần duy nhất (Habits, 45 ngày lịch sử Heatmap, Goals + Milestones,
/// Time-Blocks, Morning Ritual, Top Priorities, Focus Sessions, Repair Streak và chuyển theme sang Obsidian Carbon)
/// để kiểm thử trực quan toàn bộ 5 Hub của HabitGrid 6.0.
/// </summary>
internal static class MockStudioSeeder
{
    private const string SeededKey = "v6.protest.mockSeeded.v1";

    public static async Task EnsureSeededAsync(AppHost host)
    {
        var settings = host.Get<ISettingsStore>();
        if (await settings.GetAsync(SeededKey) == "1")
        {
            return;
        }

        // Chuyển ngay sang Obsidian Carbon để bản QA thấy trọn vẹn giao diện v6 mới.
        await settings.SetAsync(SettingKeys.Theme, Themes.ObsidianId);
        await settings.SetAsync(SettingKeys.ThemeMode, "dark");
        await settings.SetAsync(SettingKeys.OnboardingDone, "1");

        var today = host.Get<IDayProvider>().GetToday();
        var now = DateTime.UtcNow;

        var goalRepo = host.Get<IGoalRepository>();
        var habitRepo = host.Get<IHabitRepository>();
        var logRepo = host.Get<IDayLogRepository>();
        var blockRepo = host.Get<ITimeBlockRepository>();
        var ritualRepo = host.Get<IDailyRitualRepository>();
        var todoService = host.Get<QuickTodoService>();
        var focusRepo = host.Get<IFocusRepository>();

        // 1. Life Goals + Milestones
        var goal1Id = Guid.CreateVersion7();
        var goal2Id = Guid.CreateVersion7();

        var existingGoals = await goalRepo.GetAllAsync();
        if (existingGoals.Count == 0)
        {
            await goalRepo.UpsertAsync(new LifeGoal
            {
                Id = goal1Id,
                Title = "Ship HabitGrid 6.0 Studio",
                Description = "Rebuild Obsidian Bento UI, 5 Studio Hubs, and Pro growth pillars.",
                Icon = "🚀",
                ColorHex = "#10B981",
                Horizon = GoalHorizon.Quarter,
                TargetDate = today.AddDays(45),
                Status = GoalStatus.Active,
                SortKey = "a",
                CreatedAtUtc = now.AddDays(-14),
                UpdatedAtUtc = now
            });
            await goalRepo.UpsertMilestoneAsync(new GoalMilestone(Guid.CreateVersion7(), goal1Id, "Complete Obsidian Bento 5-Hub redesign", true, 0, now.AddDays(-2)));
            await goalRepo.UpsertMilestoneAsync(new GoalMilestone(Guid.CreateVersion7(), goal1Id, "Pass 1,300+ automated tests & smoke audit", true, 1, now.AddDays(-1)));
            await goalRepo.UpsertMilestoneAsync(new GoalMilestone(Guid.CreateVersion7(), goal1Id, "Publish v6.0.0.1 to Microsoft Store", false, 2));

            await goalRepo.UpsertAsync(new LifeGoal
            {
                Id = goal2Id,
                Title = "Peak Energy & Deep Reading",
                Description = "Sustained physical stamina, hydration, and 24 books this year.",
                Icon = "⚡",
                ColorHex = "#0EA5E9",
                Horizon = GoalHorizon.Year,
                TargetDate = today.AddDays(180),
                Status = GoalStatus.Active,
                SortKey = "b",
                CreatedAtUtc = now.AddDays(-30),
                UpdatedAtUtc = now
            });
            await goalRepo.UpsertMilestoneAsync(new GoalMilestone(Guid.CreateVersion7(), goal2Id, "Run 100 km cumulative distance", true, 0, now.AddDays(-5)));
            await goalRepo.UpsertMilestoneAsync(new GoalMilestone(Guid.CreateVersion7(), goal2Id, "Finish 12 non-fiction books", false, 1));
            await goalRepo.UpsertMilestoneAsync(new GoalMilestone(Guid.CreateVersion7(), goal2Id, "Maintain 85%+ Habit Strength for 30 days", false, 2));
        }

        // 2. Rich Habits + 45-Day History (including 1 habit missed yesterday for RepairCard preview)
        var hDeepWork = new Habit
        {
            Id = Guid.CreateVersion7(),
            Name = "Deep Work Coding",
            Description = "90 min uninterrupted architecture & implementation sprint",
            Icon = HabitIcon.Emoji("💻"),
            ColorHue = "#10B981",
            Kind = HabitKind.Duration,
            Target = new HabitTarget(90, "min"),
            Frequency = new HabitFrequency.Daily(),
            TimeOfDay = TimeOfDay.Morning,
            StartDate = today.AddDays(-45),
            GoalId = goal1Id,
            DefaultDurationMinutes = 90,
            SortKey = "m1",
            CreatedAt = now.AddDays(-45),
            UpdatedAt = now
        };

        var hRun = new Habit
        {
            Id = Guid.CreateVersion7(),
            Name = "Morning Run 5K",
            Description = "Zone-2 aerobic run before breakfast",
            Icon = HabitIcon.Emoji("🏃"),
            ColorHue = "#0EA5E9",
            Kind = HabitKind.Count,
            Target = new HabitTarget(5, "km"),
            Frequency = new HabitFrequency.Daily(),
            TimeOfDay = TimeOfDay.Morning,
            StartDate = today.AddDays(-45),
            GoalId = goal2Id,
            DefaultDurationMinutes = 35,
            SortKey = "m2",
            CreatedAt = now.AddDays(-45),
            UpdatedAt = now
        };

        var hRead = new Habit
        {
            Id = Guid.CreateVersion7(),
            Name = "Read Non-Fiction",
            Description = "30 minutes focused reading + Obsidian highlights",
            Icon = HabitIcon.Emoji("📖"),
            ColorHue = "#F59E0B",
            Kind = HabitKind.Duration,
            Target = new HabitTarget(30, "min"),
            Frequency = new HabitFrequency.Daily(),
            TimeOfDay = TimeOfDay.Evening,
            StartDate = today.AddDays(-45),
            GoalId = goal2Id,
            DefaultDurationMinutes = 30,
            SortKey = "m3",
            CreatedAt = now.AddDays(-45),
            UpdatedAt = now
        };

        var hWater = new Habit
        {
            Id = Guid.CreateVersion7(),
            Name = "Hydration",
            Description = "8 glasses of filtered water through the day",
            Icon = HabitIcon.Emoji("💧"),
            ColorHue = "#06B6D4",
            Kind = HabitKind.Count,
            Target = new HabitTarget(8, "glasses"),
            Frequency = new HabitFrequency.Daily(),
            TimeOfDay = TimeOfDay.Anytime,
            StartDate = today.AddDays(-45),
            GoalId = goal2Id,
            DefaultDurationMinutes = 15,
            SortKey = "m4",
            CreatedAt = now.AddDays(-45),
            UpdatedAt = now
        };

        var mockHabits = new[] { hDeepWork, hRun, hRead, hWater };
        foreach (var habit in mockHabits)
        {
            await habitRepo.InsertAsync(habit);
        }

        // Seed 45 days of realistic history
        var rng = new Random(6001);
        for (var offset = 45; offset >= 1; offset--)
        {
            var day = today.AddDays(-offset);
            var ts = now.AddDays(-offset);

            if (offset <= 8 || rng.NextDouble() < 0.82)
            {
                var deepNote = offset == 1 ? "Refactored SQLite batch loader" : null;
                await logRepo.UpsertAsync(new DayLog { HabitId = hDeepWork.Id, Day = day, Value = 90, Status = DayStatus.Done, Note = deepNote, CheckedAt = ts, UpdatedAt = now });
            }

            // Morning Run: strong 7-day streak BEFORE yesterday, intentionally MISSED yesterday (offset == 1) so RepairCard appears!
            if (offset != 1 && (offset <= 8 || rng.NextDouble() < 0.75))
            {
                await logRepo.UpsertAsync(new DayLog { HabitId = hRun.Id, Day = day, Value = 5, Status = DayStatus.Done, CheckedAt = ts, UpdatedAt = now });
            }

            if (offset <= 5 || rng.NextDouble() < 0.78)
            {
                var readNote = offset == 2 ? "Ch. 4 Deep Work notes in Obsidian" : null;
                await logRepo.UpsertAsync(new DayLog { HabitId = hRead.Id, Day = day, Value = 30, Status = DayStatus.Done, Note = readNote, CheckedAt = ts, UpdatedAt = now });
            }

            if (offset <= 6 || rng.NextDouble() < 0.88)
            {
                await logRepo.UpsertAsync(new DayLog { HabitId = hWater.Id, Day = day, Value = 8, Status = DayStatus.Done, CheckedAt = ts, UpdatedAt = now });
            }
        }

        // Today's live progress: Deep Work done, Read partial (15/30), Hydration partial (5/8), Run pending
        await logRepo.UpsertAsync(new DayLog { HabitId = hDeepWork.Id, Day = today, Value = 90, Status = DayStatus.Done, Note = "Obsidian Bento polish", Mood = 5, CheckedAt = now, UpdatedAt = now });
        await logRepo.UpsertAsync(new DayLog { HabitId = hRead.Id, Day = today, Value = 15, Status = DayStatus.Partial, CheckedAt = now, UpdatedAt = now });
        await logRepo.UpsertAsync(new DayLog { HabitId = hWater.Id, Day = today, Value = 5, Status = DayStatus.Partial, CheckedAt = now, UpdatedAt = now });

        // 3. Today Time-Blocks + Morning Plan Ritual
        var existingBlocks = await blockRepo.GetForDayAsync(today);
        if (existingBlocks.Count == 0)
        {
            await blockRepo.UpsertAsync(new TimeBlockItem(Guid.CreateVersion7(), today, 510, 90, "Deep Work Coding", hDeepWork.Id, null, "#10B981", true, 5400, now));
            await blockRepo.UpsertAsync(new TimeBlockItem(Guid.CreateVersion7(), today, 630, 45, "UI Review & Obsidian Polish", null, null, "#0EA5E9", false, 0, now));
            await blockRepo.UpsertAsync(new TimeBlockItem(Guid.CreateVersion7(), today, 840, 90, "Build & Test v6.0 Studio", null, null, "#6366F1", false, 0, now));
            await blockRepo.UpsertAsync(new TimeBlockItem(Guid.CreateVersion7(), today, 1080, 30, "Read Non-Fiction", hRead.Id, null, "#F59E0B", false, 900, now));
        }

        await ritualRepo.UpsertAsync(new DailyRitualRecord(
            today,
            MorningPlannedAtUtc: now.AddHours(-3),
            EveningShutdownAtUtc: null,
            HighlightText: "Review Obsidian Carbon & Warm Paper across all 5 Studio Hubs",
            WinNote: null,
            EnergyRating: 4));

        // 4. Top 3 Daily Priorities
        var todos = await todoService.GetForDayAsync(today);
        if (todos.Count == 0)
        {
            await todoService.AddAsync("Inspect Obsidian Bento & RepairCard layout", today);
            await todoService.AddAsync("Try Flowmodoro + Binaural Alpha soundscape", today);
        }

        // 5. Recent Focus Sessions for Insights & Focus Studio stats
        await focusRepo.AddAsync(new FocusRecord(Guid.CreateVersion7(), hDeepWork.Id, now.AddHours(-4), now.AddHours(-3).AddMinutes(-15), 45, FocusMode.Pomodoro));
        await focusRepo.AddAsync(new FocusRecord(Guid.CreateVersion7(), hDeepWork.Id, now.AddHours(-2), now.AddHours(-1).AddMinutes(-10), 50, FocusMode.Flowmodoro));
        await focusRepo.AddAsync(new FocusRecord(Guid.CreateVersion7(), hRead.Id, now.AddDays(-1).AddHours(-2), now.AddDays(-1).AddHours(-1).AddMinutes(-30), 30, FocusMode.Pomodoro));

        // 6. Default Local Webhook token if empty
        if (string.IsNullOrWhiteSpace(await settings.GetAsync(SettingKeys.LocalWebhookToken)))
        {
            await settings.SetAsync(SettingKeys.LocalWebhookToken, WebhookSnippetGenerator.GenerateToken());
        }

        await settings.SetAsync(SeededKey, "1");
    }
}
#endif
