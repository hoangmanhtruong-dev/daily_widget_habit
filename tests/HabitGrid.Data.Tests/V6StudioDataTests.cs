using FluentAssertions;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Goals;
using HabitGrid.Core.Domain.Planner;
using HabitGrid.Data.Migrations;
using HabitGrid.Data.Tests.V3;
using HabitGrid.Data.V3;

namespace HabitGrid.Data.Tests;

public sealed class V6StudioDataTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hg-v6-studio-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task MigrationV6ToV7_IsIdempotent_PreservesData_AndCreatesV7SchemaAndIndexes()
    {
        using var db = HabitGridDatabase.CreateInMemory();

        // 1. Apply migrations only up to v6.
        new MigrationRunner(db, [
            new MigrationV3Schema(),
            new MigrationV4Journal(),
            new MigrationV5V4Features(),
            new MigrationV6FluentStudio()
        ]).ApplyMigrations();

        var clock = new HlcClock("v6-dev");
        var hlc = clock.Now().ToString();
        var habitId = Guid.NewGuid();
        var todoId = Guid.NewGuid();

        await using (var conn = await db.OpenConnectionAsync())
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $$"""
                INSERT INTO habits (id, name, icon, color_hue, kind, target_value, frequency_json, time_of_day, start_date, sort_key, created_at, updated_at, hlc)
                VALUES ('{{habitId:D}}', 'Deep Work', 'emoji:🧠', '#10B981', 0, 1, '{"type":"daily"}', 1, '2026-01-01', 'V', '2026-01-01T00:00:00Z', '2026-01-01T00:00:00Z', '{{hlc}}');

                INSERT INTO quick_todos (id, title, day, is_done, created_at, rollover)
                VALUES ('{{todoId:D}}', 'Review PR', '2026-02-01', 0, '2026-02-01T08:00:00Z', 1);
                """;
            cmd.ExecuteNonQuery();
        }

        // 2. Run full migration (up to v7) twice to verify idempotency.
        HabitGridV3.Migrate(db);
        HabitGridV3.Migrate(db);

        // 3. Verify existing data preserved and default values applied.
        var habits = new HabitRepository(db, clock);
        var loaded = await habits.GetByIdAsync(habitId);
        loaded.Should().NotBeNull();
        loaded!.Name.Should().Be("Deep Work");
        loaded.GoalId.Should().BeNull();
        loaded.DefaultDurationMinutes.Should().BeNull();

        await using (var conn = await db.OpenConnectionAsync())
        {
            // Verify quick_todos.is_priority column exists and defaults to 0.
            using (var checkTodo = conn.CreateCommand())
            {
                checkTodo.CommandText = $"SELECT is_priority FROM quick_todos WHERE id = '{todoId:D}';";
                Convert.ToInt64(checkTodo.ExecuteScalar()).Should().Be(0);
            }

            // Verify all 4 new tables exist.
            foreach (var table in new[] { "goals", "goal_milestones", "time_blocks", "daily_rituals" })
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = $"SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='{table}';";
                Convert.ToInt64(cmd.ExecuteScalar()).Should().Be(1, $"table {table} must exist");
            }

            // Verify both new indexes exist.
            foreach (var index in new[] { "idx_goal_milestones_goal", "idx_time_blocks_day" })
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = $"SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name='{index}';";
                Convert.ToInt64(cmd.ExecuteScalar()).Should().Be(1, $"index {index} must exist");
            }
        }
    }

    [Fact]
    public async Task HabitRepository_RoundTrips_GoalId_And_DefaultDurationMinutes()
    {
        using var f = new V3Fixture();
        var goalId = Guid.CreateVersion7();

        var habit = V3Fixture.NewHabit("Write Spec");
        habit.GoalId = goalId;
        habit.DefaultDurationMinutes = 45;

        await f.Habits.InsertAsync(habit);

        var loaded = await f.Habits.GetByIdAsync(habit.Id);
        loaded.Should().NotBeNull();
        loaded!.GoalId.Should().Be(goalId);
        loaded.DefaultDurationMinutes.Should().Be(45);

        // Update both fields to new values.
        var newGoalId = Guid.CreateVersion7();
        loaded.GoalId = newGoalId;
        loaded.DefaultDurationMinutes = 90;
        await f.Habits.UpdateAsync(loaded);

        var updated = await f.Habits.GetByIdAsync(habit.Id);
        updated!.GoalId.Should().Be(newGoalId);
        updated.DefaultDurationMinutes.Should().Be(90);

        // Clear both fields back to null.
        updated.GoalId = null;
        updated.DefaultDurationMinutes = null;
        await f.Habits.UpdateAsync(updated);

        var cleared = await f.Habits.GetByIdAsync(habit.Id);
        cleared!.GoalId.Should().BeNull();
        cleared.DefaultDurationMinutes.Should().BeNull();
    }

    [Fact]
    public async Task SqliteGoalRepository_Crud_Milestones_Toggle_And_SoftDelete()
    {
        using var f = new V3Fixture();
        var repo = new SqliteGoalRepository(f.Database, f.Clock, f.Bus);

        var areaId = Guid.CreateVersion7();
        var goalId = Guid.CreateVersion7();
        var m1 = new GoalMilestone(Guid.CreateVersion7(), goalId, "Draft outline", IsDone: false, Position: 0);
        var m2 = new GoalMilestone(Guid.CreateVersion7(), goalId, "Ship beta", IsDone: false, Position: 1);

        var goal = new LifeGoal
        {
            Id = goalId,
            Title = "Launch HabitGrid 6.0",
            Description = "Obsidian Bento & Command Studio",
            Icon = "🚀",
            ColorHex = "#0EA5E9",
            AreaId = areaId,
            Horizon = GoalHorizon.Quarter,
            TargetDate = new DateOnly(2026, 9, 30),
            Status = GoalStatus.Active,
            SortKey = "V",
            Milestones = [m1, m2]
        };

        await repo.UpsertAsync(goal);

        var completedGoal = new LifeGoal
        {
            Title = "Run 5K",
            Status = GoalStatus.Completed,
            Horizon = GoalHorizon.Month,
            SortKey = "W"
        };
        await repo.UpsertAsync(completedGoal);

        // Verify GetById, GetAll, GetActive, CountActive.
        var loaded = await repo.GetByIdAsync(goalId);
        loaded.Should().NotBeNull();
        loaded!.Title.Should().Be("Launch HabitGrid 6.0");
        loaded.Description.Should().Be("Obsidian Bento & Command Studio");
        loaded.AreaId.Should().Be(areaId);
        loaded.TargetDate.Should().Be(new DateOnly(2026, 9, 30));
        loaded.Milestones.Should().HaveCount(2);
        loaded.Milestones.Select(m => m.Title).Should().Equal("Draft outline", "Ship beta");

        (await repo.GetAllAsync()).Should().HaveCount(2);
        (await repo.GetActiveAsync()).Should().ContainSingle().Which.Id.Should().Be(goalId);
        (await repo.CountActiveAsync()).Should().Be(1);

        // Updating goal metadata without Milestones list should preserve existing milestones.
        await repo.UpsertAsync(loaded with { Title = "Launch HabitGrid 6.0 Pro", Milestones = [] });
        var afterMetaUpdate = await repo.GetByIdAsync(goalId);
        afterMetaUpdate!.Title.Should().Be("Launch HabitGrid 6.0 Pro");
        afterMetaUpdate.Milestones.Should().HaveCount(2);

        // Toggle milestone done and back to undone.
        var doneAt = new DateTime(2026, 7, 1, 12, 0, 0, DateTimeKind.Utc);
        await repo.ToggleMilestoneAsync(m1.Id, isDone: true, completedAtUtc: doneAt);
        var milestonesAfterToggle = await repo.GetMilestonesAsync(goalId);
        milestonesAfterToggle[0].IsDone.Should().BeTrue();
        milestonesAfterToggle[0].CompletedAtUtc.Should().Be(doneAt);

        await repo.ToggleMilestoneAsync(m1.Id, isDone: false);
        var milestonesAfterUntoggle = await repo.GetMilestonesAsync(goalId);
        milestonesAfterUntoggle[0].IsDone.Should().BeFalse();
        milestonesAfterUntoggle[0].CompletedAtUtc.Should().BeNull();

        // Upsert new milestone and delete one.
        var m3 = new GoalMilestone(Guid.CreateVersion7(), goalId, "Post-launch review", IsDone: false, Position: 2);
        await repo.UpsertMilestoneAsync(m3);
        (await repo.GetMilestonesAsync(goalId)).Should().HaveCount(3);

        await repo.DeleteMilestoneAsync(m2.Id);
        (await repo.GetMilestonesAsync(goalId)).Select(m => m.Id).Should().Equal(m1.Id, m3.Id);

        // Soft delete goal.
        await repo.SoftDeleteAsync(goalId);
        (await repo.GetAllAsync()).Should().ContainSingle().Which.Id.Should().Be(completedGoal.Id);
        (await repo.GetActiveAsync()).Should().BeEmpty();
        (await repo.CountActiveAsync()).Should().Be(0);

        var deleted = await repo.GetByIdAsync(goalId);
        deleted.Should().NotBeNull();
        deleted!.DeletedAtUtc.Should().NotBeNull();
    }

    [Fact]
    public async Task SqliteTimeBlockRepository_Crud_Range_SetDone_And_AddActualSeconds()
    {
        using var f = new V3Fixture();
        var repo = new SqliteTimeBlockRepository(f.Database, f.Clock, f.Bus);

        var day1 = new DateOnly(2026, 7, 10);
        var day2 = new DateOnly(2026, 7, 11);
        var habitId = Guid.CreateVersion7();
        var todoId = Guid.CreateVersion7();

        var afternoon = new TimeBlockItem(
            Id: Guid.CreateVersion7(),
            Day: day1,
            StartMinute: 840, // 14:00
            DurationMinutes: 60,
            Title: "Architecture Review",
            TodoId: todoId,
            ColorHex: "#F59E0B",
            CreatedAtUtc: new DateTime(2026, 7, 10, 6, 0, 0, DateTimeKind.Utc));

        var morning = new TimeBlockItem(
            Id: Guid.CreateVersion7(),
            Day: day1,
            StartMinute: 540, // 09:00
            DurationMinutes: 45,
            Title: "Deep Coding",
            HabitId: habitId,
            ColorHex: "#10B981",
            CreatedAtUtc: new DateTime(2026, 7, 10, 6, 1, 0, DateTimeKind.Utc));

        var nextDay = new TimeBlockItem(
            Id: Guid.CreateVersion7(),
            Day: day2,
            StartMinute: 600,
            DurationMinutes: 30,
            Title: "Weekly Sync",
            CreatedAtUtc: new DateTime(2026, 7, 11, 6, 0, 0, DateTimeKind.Utc));

        await repo.UpsertAsync(afternoon);
        await repo.UpsertAsync(morning);
        await repo.UpsertAsync(nextDay);

        // GetForDay returns blocks sorted by start_minute ASC.
        var day1Blocks = await repo.GetForDayAsync(day1);
        day1Blocks.Select(b => b.Id).Should().Equal(morning.Id, afternoon.Id);
        day1Blocks[0].HabitId.Should().Be(habitId);
        day1Blocks[1].TodoId.Should().Be(todoId);

        // GetRange returns all blocks in [from, to] ordered by day ASC, start_minute ASC.
        var range = await repo.GetRangeAsync(day1, day2);
        range.Select(b => b.Id).Should().Equal(morning.Id, afternoon.Id, nextDay.Id);

        // Update via Upsert.
        await repo.UpsertAsync(morning with { Title = "Deep Coding v2", DurationMinutes = 90 });
        var updatedMorning = (await repo.GetForDayAsync(day1)).First(b => b.Id == morning.Id);
        updatedMorning.Title.Should().Be("Deep Coding v2");
        updatedMorning.DurationMinutes.Should().Be(90);

        // SetDone + AddActualSeconds.
        await repo.SetDoneAsync(morning.Id, isDone: true, actualSeconds: 1500);
        await repo.AddActualSecondsAsync(morning.Id, 300);

        var doneMorning = (await repo.GetForDayAsync(day1)).First(b => b.Id == morning.Id);
        doneMorning.IsDone.Should().BeTrue();
        doneMorning.ActualSeconds.Should().Be(1800);

        // Delete.
        await repo.DeleteAsync(afternoon.Id);
        (await repo.GetForDayAsync(day1)).Should().ContainSingle().Which.Id.Should().Be(morning.Id);
    }

    [Fact]
    public async Task SqliteDailyRitualRepository_Get_Upsert_Range_And_Recent()
    {
        using var f = new V3Fixture();
        var repo = new SqliteDailyRitualRepository(f.Database, f.Clock, f.Bus);

        var d1 = new DateOnly(2026, 7, 1);
        var d2 = new DateOnly(2026, 7, 2);
        var d3 = new DateOnly(2026, 7, 3);

        (await repo.GetAsync(d1)).Should().BeNull();

        var morningAt = new DateTime(2026, 7, 1, 7, 30, 0, DateTimeKind.Utc);
        var eveningAt = new DateTime(2026, 7, 1, 21, 15, 0, DateTimeKind.Utc);

        await repo.UpsertAsync(new DailyRitualRecord(
            Day: d1,
            MorningPlannedAtUtc: morningAt,
            HighlightText: "Finish Wave 2 Data Layer"));

        var afterMorning = await repo.GetAsync(d1);
        afterMorning.Should().NotBeNull();
        afterMorning!.IsMorningPlanned.Should().BeTrue();
        afterMorning.IsEveningShutdownDone.Should().BeFalse();
        afterMorning.HighlightText.Should().Be("Finish Wave 2 Data Layer");

        // Update with evening shutdown.
        await repo.UpsertAsync(afterMorning with
        {
            EveningShutdownAtUtc = eveningAt,
            WinNote = "Zero warnings on first try",
            EnergyRating = 5
        });

        var afterEvening = await repo.GetAsync(d1);
        afterEvening!.IsEveningShutdownDone.Should().BeTrue();
        afterEvening.WinNote.Should().Be("Zero warnings on first try");
        afterEvening.EnergyRating.Should().Be(5);

        await repo.UpsertAsync(new DailyRitualRecord(d2, HighlightText: "Day 2", EnergyRating: 4));
        await repo.UpsertAsync(new DailyRitualRecord(d3, HighlightText: "Day 3", EnergyRating: 3));

        var range = await repo.GetRangeAsync(d1, d2);
        range.Select(r => r.Day).Should().Equal(d2, d1);

        var recent = await repo.GetRecentAsync(limit: 2);
        recent.Select(r => r.Day).Should().Equal(d3, d2);
    }

    [Fact]
    public async Task DataEraser_And_SnapshotBackup_Cover_V7_Tables()
    {
        Directory.CreateDirectory(_dir);
        using var source = new V3Fixture();

        var goals = new SqliteGoalRepository(source.Database, source.Clock, source.Bus);
        var blocks = new SqliteTimeBlockRepository(source.Database, source.Clock, source.Bus);
        var rituals = new SqliteDailyRitualRepository(source.Database, source.Clock, source.Bus);

        var goalId = Guid.CreateVersion7();
        var milestone = new GoalMilestone(Guid.CreateVersion7(), goalId, "Milestone A", IsDone: true, Position: 0, CompletedAtUtc: new DateTime(2026, 7, 5, 10, 0, 0, DateTimeKind.Utc));
        await goals.UpsertAsync(new LifeGoal
        {
            Id = goalId,
            Title = "Master Rust",
            Horizon = GoalHorizon.Year,
            Milestones = [milestone]
        });

        var habit = V3Fixture.NewHabit("Code Rust");
        habit.GoalId = goalId;
        habit.DefaultDurationMinutes = 60;
        await source.Habits.InsertAsync(habit);

        var day = new DateOnly(2026, 7, 5);
        await blocks.UpsertAsync(new TimeBlockItem(Guid.CreateVersion7(), day, 600, 60, "Rust Practice", HabitId: habit.Id, IsDone: true, ActualSeconds: 3600));
        await rituals.UpsertAsync(new DailyRitualRecord(day, new DateTime(2026, 7, 5, 7, 0, 0, DateTimeKind.Utc), HighlightText: "Ship Borrow Checker", EnergyRating: 4));

        // 1. Export & restore into a fresh database.
        var backupPath = Path.Combine(_dir, "v7-studio.hgbackup");
        var manifest = await new SnapshotBackupService(source.Database, source.Clock, source.Bus).ExportAsync(backupPath);
        manifest.SchemaVersion.Should().Be(MigrationV7ObsidianStudio.SchemaVersion);

        using var target = new V3Fixture();
        await new SnapshotBackupService(target.Database, target.Clock, target.Bus).RestoreAsync(backupPath);

        var restoredHabit = (await target.Habits.GetAllAsync()).Should().ContainSingle().Subject;
        restoredHabit.GoalId.Should().Be(goalId);
        restoredHabit.DefaultDurationMinutes.Should().Be(60);

        var targetGoals = new SqliteGoalRepository(target.Database, target.Clock, target.Bus);
        var restoredGoal = (await targetGoals.GetAllAsync()).Should().ContainSingle().Subject;
        restoredGoal.Id.Should().Be(goalId);
        restoredGoal.Milestones.Should().ContainSingle().Which.Title.Should().Be("Milestone A");

        var targetBlocks = new SqliteTimeBlockRepository(target.Database, target.Clock, target.Bus);
        (await targetBlocks.GetForDayAsync(day)).Should().ContainSingle().Which.ActualSeconds.Should().Be(3600);

        var targetRituals = new SqliteDailyRitualRepository(target.Database, target.Clock, target.Bus);
        (await targetRituals.GetAsync(day))!.HighlightText.Should().Be("Ship Borrow Checker");

        // 2. DataEraser removes all v7 table rows cleanly.
        var removed = await DataEraser.EraseAllAsync(target.Database);
        removed.Should().BeGreaterThan(0);

        foreach (var table in new[] { "goals", "goal_milestones", "time_blocks", "daily_rituals", "habits" })
        {
            target.Scalar($"SELECT COUNT(*) FROM {table};").Should().Be(0, table);
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }
}
