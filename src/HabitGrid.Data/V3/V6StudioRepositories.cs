using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Goals;
using HabitGrid.Core.Domain.Planner;
using Microsoft.Data.Sqlite;
using Sql = HabitGrid.Data.Repositories.SqlMapping;

namespace HabitGrid.Data.V3;

/// <summary>Kho SQLite cho mục tiêu cuộc đời (LifeGoal) và các cột mốc (GoalMilestone) — Schema v7.</summary>
public sealed class SqliteGoalRepository : RepositoryBase, IGoalRepository
{
    private const string GoalColumns =
        "id, title, description, icon, color_hex, area_id, horizon, target_date, status, sort_key, created_at, updated_at, deleted_at";

    private const string MilestoneColumns =
        "id, goal_id, title, is_done, position, completed_at";

    public SqliteGoalRepository(HabitGridDatabase database, IHlcClock clock, IDataChangeBus? bus = null)
        : base(database, clock, bus)
    {
    }

    public async Task<IReadOnlyList<LifeGoal>> GetAllAsync(CancellationToken ct = default)
    {
        await using var connection = await Database.OpenConnectionAsync();
        return await QueryGoalsAsync(connection, null, "deleted_at IS NULL", null, ct);
    }

    public async Task<IReadOnlyList<LifeGoal>> GetActiveAsync(CancellationToken ct = default)
    {
        await using var connection = await Database.OpenConnectionAsync();
        return await QueryGoalsAsync(connection, null, "deleted_at IS NULL AND status = 0", null, ct);
    }

    public async Task<LifeGoal?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        await using var connection = await Database.OpenConnectionAsync();
        var list = await QueryGoalsAsync(connection, null, "id = $id", id, ct);
        return list.Count == 0 ? null : list[0];
    }

    public async Task UpsertAsync(LifeGoal goal, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(goal);

        await InTransactionAsync((connection, transaction) =>
        {
            UpsertGoalRow(connection, transaction, goal);

            if (goal.Milestones is { Count: > 0 })
            {
                foreach (var milestone in goal.Milestones)
                {
                    var normalized = milestone.GoalId == Guid.Empty
                        ? milestone with { GoalId = goal.Id }
                        : milestone;
                    UpsertMilestoneRow(connection, transaction, normalized);
                }
            }

            return 0;
        });

        Publish(DataEntity.Everything, goal.Id.ToString("D"));
    }

    public async Task SoftDeleteAsync(Guid id, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;

        await InTransactionAsync((connection, transaction) =>
        {
            using var command = Command(connection, transaction, """
                UPDATE goals
                SET deleted_at = $now, updated_at = $now
                WHERE id = $id AND deleted_at IS NULL;
                """);
            command.Parameters.AddWithValue("$id", id.ToString("D"));
            command.Parameters.AddWithValue("$now", Sql.ToSqlTimestamp(now));
            command.ExecuteNonQuery();
            return 0;
        });

        Publish(DataEntity.Everything, id.ToString("D"));
    }

    public async Task<IReadOnlyList<GoalMilestone>> GetMilestonesAsync(Guid goalId, CancellationToken ct = default)
    {
        await using var connection = await Database.OpenConnectionAsync();
        await using var command = Command(connection, null, $"""
            SELECT {MilestoneColumns}
            FROM goal_milestones
            WHERE goal_id = $goal_id
            ORDER BY position ASC, id ASC;
            """);
        command.Parameters.AddWithValue("$goal_id", goalId.ToString("D"));
        await using var reader = await command.ExecuteReaderAsync(ct);

        var list = new List<GoalMilestone>();
        while (await reader.ReadAsync(ct))
        {
            list.Add(ReadMilestone(reader));
        }

        return list;
    }

    public async Task UpsertMilestoneAsync(GoalMilestone milestone, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(milestone);

        await InTransactionAsync((connection, transaction) =>
        {
            UpsertMilestoneRow(connection, transaction, milestone);
            return 0;
        });

        Publish(DataEntity.Everything, milestone.Id.ToString("D"));
    }

    /// <summary>Chuyển trạng thái hoàn thành cho một cột mốc.</summary>
    public async Task ToggleMilestoneAsync(Guid milestoneId, bool isDone, DateTime? completedAtUtc = null, CancellationToken ct = default)
    {
        var completedAt = isDone ? (completedAtUtc ?? DateTime.UtcNow) : (DateTime?)null;

        await InTransactionAsync((connection, transaction) =>
        {
            using var command = Command(connection, transaction, """
                UPDATE goal_milestones
                SET is_done = $is_done, completed_at = $completed_at
                WHERE id = $id;
                """);
            command.Parameters.AddWithValue("$id", milestoneId.ToString("D"));
            command.Parameters.AddWithValue("$is_done", isDone ? 1 : 0);
            command.Parameters.AddWithValue("$completed_at", (object?)Sql.ToSqlTimestamp(completedAt) ?? DBNull.Value);
            command.ExecuteNonQuery();
            return 0;
        });

        Publish(DataEntity.Everything, milestoneId.ToString("D"));
    }

    public async Task DeleteMilestoneAsync(Guid milestoneId, CancellationToken ct = default)
    {
        await InTransactionAsync((connection, transaction) =>
        {
            using var command = Command(connection, transaction, "DELETE FROM goal_milestones WHERE id = $id;");
            command.Parameters.AddWithValue("$id", milestoneId.ToString("D"));
            command.ExecuteNonQuery();
            return 0;
        });

        Publish(DataEntity.Everything, milestoneId.ToString("D"));
    }

    public async Task<int> CountActiveAsync(CancellationToken ct = default)
    {
        await using var connection = await Database.OpenConnectionAsync();
        await using var command = Command(
            connection,
            null,
            "SELECT COUNT(*) FROM goals WHERE deleted_at IS NULL AND status = 0;");
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct));
    }

    internal static Task<IReadOnlyList<LifeGoal>> ReadAllForBackupAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CancellationToken ct) =>
        QueryGoalsAsync(connection, transaction, "deleted_at IS NULL", null, ct);

    internal static void UpsertGoalRow(SqliteConnection connection, SqliteTransaction transaction, LifeGoal goal)
    {
        var createdAt = goal.CreatedAtUtc == default ? DateTime.UtcNow : goal.CreatedAtUtc;
        var updatedAt = goal.UpdatedAtUtc == default ? DateTime.UtcNow : goal.UpdatedAtUtc;

        using var command = Command(connection, transaction, $"""
            INSERT INTO goals ({GoalColumns})
            VALUES ($id, $title, $description, $icon, $color_hex, $area_id, $horizon, $target_date, $status, $sort_key, $created_at, $updated_at, $deleted_at)
            ON CONFLICT(id) DO UPDATE SET
                title = $title,
                description = $description,
                icon = $icon,
                color_hex = $color_hex,
                area_id = $area_id,
                horizon = $horizon,
                target_date = $target_date,
                status = $status,
                sort_key = $sort_key,
                updated_at = $updated_at,
                deleted_at = $deleted_at;
            """);
        command.Parameters.AddWithValue("$id", goal.Id.ToString("D"));
        command.Parameters.AddWithValue("$title", goal.Title);
        command.Parameters.AddWithValue("$description", (object?)goal.Description ?? DBNull.Value);
        command.Parameters.AddWithValue("$icon", goal.Icon);
        command.Parameters.AddWithValue("$color_hex", goal.ColorHex);
        command.Parameters.AddWithValue("$area_id", goal.AreaId is { } aid ? aid.ToString("D") : DBNull.Value);
        command.Parameters.AddWithValue("$horizon", (int)goal.Horizon);
        command.Parameters.AddWithValue("$target_date", goal.TargetDate is { } td ? Sql.ToSqlDate(td) : DBNull.Value);
        command.Parameters.AddWithValue("$status", (int)goal.Status);
        command.Parameters.AddWithValue("$sort_key", string.IsNullOrWhiteSpace(goal.SortKey) ? "V" : goal.SortKey);
        command.Parameters.AddWithValue("$created_at", Sql.ToSqlTimestamp(createdAt));
        command.Parameters.AddWithValue("$updated_at", Sql.ToSqlTimestamp(updatedAt));
        command.Parameters.AddWithValue("$deleted_at", (object?)Sql.ToSqlTimestamp(goal.DeletedAtUtc) ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    internal static void UpsertMilestoneRow(SqliteConnection connection, SqliteTransaction transaction, GoalMilestone milestone)
    {
        using var command = Command(connection, transaction, $"""
            INSERT INTO goal_milestones ({MilestoneColumns})
            VALUES ($id, $goal_id, $title, $is_done, $position, $completed_at)
            ON CONFLICT(id) DO UPDATE SET
                title = $title,
                is_done = $is_done,
                position = $position,
                completed_at = $completed_at;
            """);
        command.Parameters.AddWithValue("$id", milestone.Id.ToString("D"));
        command.Parameters.AddWithValue("$goal_id", milestone.GoalId.ToString("D"));
        command.Parameters.AddWithValue("$title", milestone.Title);
        command.Parameters.AddWithValue("$is_done", milestone.IsDone ? 1 : 0);
        command.Parameters.AddWithValue("$position", milestone.Position);
        command.Parameters.AddWithValue("$completed_at", (object?)Sql.ToSqlTimestamp(milestone.CompletedAtUtc) ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    private static async Task<IReadOnlyList<LifeGoal>> QueryGoalsAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string where,
        Guid? id,
        CancellationToken ct)
    {
        var goals = new List<LifeGoal>();
        await using (var command = Command(connection, transaction, $"SELECT {GoalColumns} FROM goals WHERE {where} ORDER BY sort_key ASC, created_at ASC;"))
        {
            if (id is not null)
            {
                command.Parameters.AddWithValue("$id", id.Value.ToString("D"));
            }

            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                goals.Add(ReadGoal(reader));
            }
        }

        if (goals.Count == 0)
        {
            return goals;
        }

        var milestonesByGoal = new Dictionary<Guid, List<GoalMilestone>>(goals.Count);
        foreach (var g in goals)
        {
            milestonesByGoal[g.Id] = [];
        }

        var milestoneSql = id is not null
            ? $"SELECT {MilestoneColumns} FROM goal_milestones WHERE goal_id = $id ORDER BY position ASC, id ASC;"
            : $"SELECT {MilestoneColumns} FROM goal_milestones ORDER BY goal_id ASC, position ASC, id ASC;";

        await using (var mCmd = Command(connection, transaction, milestoneSql))
        {
            if (id is not null)
            {
                mCmd.Parameters.AddWithValue("$id", id.Value.ToString("D"));
            }

            await using var mReader = await mCmd.ExecuteReaderAsync(ct);
            while (await mReader.ReadAsync(ct))
            {
                var milestone = ReadMilestone(mReader);
                if (milestonesByGoal.TryGetValue(milestone.GoalId, out var bucket))
                {
                    bucket.Add(milestone);
                }
            }
        }

        for (var i = 0; i < goals.Count; i++)
        {
            var g = goals[i];
            if (milestonesByGoal[g.Id].Count > 0)
            {
                goals[i] = g with { Milestones = milestonesByGoal[g.Id] };
            }
        }

        return goals;
    }

    private static LifeGoal ReadGoal(SqliteDataReader r) => new()
    {
        Id = Guid.Parse(r.GetString(0)),
        Title = r.GetString(1),
        Description = r.IsDBNull(2) ? null : r.GetString(2),
        Icon = r.GetString(3),
        ColorHex = r.GetString(4),
        AreaId = r.IsDBNull(5) ? null : Guid.Parse(r.GetString(5)),
        Horizon = (GoalHorizon)r.GetInt32(6),
        TargetDate = r.IsDBNull(7) ? null : Sql.ToDateOnly(r.GetString(7)),
        Status = (GoalStatus)r.GetInt32(8),
        SortKey = r.GetString(9),
        CreatedAtUtc = Sql.ToTimestamp(r.GetString(10)),
        UpdatedAtUtc = Sql.ToTimestamp(r.GetString(11)),
        DeletedAtUtc = Sql.ToTimestampOrNull(r.IsDBNull(12) ? null : r.GetString(12))
    };

    private static GoalMilestone ReadMilestone(SqliteDataReader r) => new(
        Id: Guid.Parse(r.GetString(0)),
        GoalId: Guid.Parse(r.GetString(1)),
        Title: r.GetString(2),
        IsDone: r.GetInt32(3) != 0,
        Position: r.GetInt32(4),
        CompletedAtUtc: Sql.ToTimestampOrNull(r.IsDBNull(5) ? null : r.GetString(5)));
}

/// <summary>Kho SQLite cho các khung giờ Time-Block (Daily Time-Block Planner) — Schema v7.</summary>
public sealed class SqliteTimeBlockRepository : RepositoryBase, ITimeBlockRepository
{
    private const string Columns =
        "id, day, start_minute, duration_minutes, title, habit_id, todo_id, color_hex, is_done, actual_seconds, created_at";

    public SqliteTimeBlockRepository(HabitGridDatabase database, IHlcClock clock, IDataChangeBus? bus = null)
        : base(database, clock, bus)
    {
    }

    public async Task<IReadOnlyList<TimeBlockItem>> GetForDayAsync(DateOnly day, CancellationToken ct = default)
    {
        await using var connection = await Database.OpenConnectionAsync();
        await using var command = Command(connection, null, $"""
            SELECT {Columns}
            FROM time_blocks
            WHERE day = $day
            ORDER BY start_minute ASC, created_at ASC;
            """);
        command.Parameters.AddWithValue("$day", Sql.ToSqlDate(day));
        return await ReadListAsync(command, ct);
    }

    public async Task<IReadOnlyList<TimeBlockItem>> GetRangeAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        await using var connection = await Database.OpenConnectionAsync();
        await using var command = Command(connection, null, $"""
            SELECT {Columns}
            FROM time_blocks
            WHERE day >= $from AND day <= $to
            ORDER BY day ASC, start_minute ASC, created_at ASC;
            """);
        command.Parameters.AddWithValue("$from", Sql.ToSqlDate(from));
        command.Parameters.AddWithValue("$to", Sql.ToSqlDate(to));
        return await ReadListAsync(command, ct);
    }

    public async Task UpsertAsync(TimeBlockItem block, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(block);

        await InTransactionAsync((connection, transaction) =>
        {
            UpsertRow(connection, transaction, block);
            return 0;
        });

        Publish(DataEntity.Everything, block.Id.ToString("D"));
    }

    public async Task SetDoneAsync(Guid id, bool isDone, int actualSeconds, CancellationToken ct = default)
    {
        await InTransactionAsync((connection, transaction) =>
        {
            using var command = Command(connection, transaction, """
                UPDATE time_blocks
                SET is_done = $is_done, actual_seconds = $actual_seconds
                WHERE id = $id;
                """);
            command.Parameters.AddWithValue("$id", id.ToString("D"));
            command.Parameters.AddWithValue("$is_done", isDone ? 1 : 0);
            command.Parameters.AddWithValue("$actual_seconds", Math.Max(0, actualSeconds));
            command.ExecuteNonQuery();
            return 0;
        });

        Publish(DataEntity.Everything, id.ToString("D"));
    }

    /// <summary>Cộng dồn số giây thực tế vào một khối Time-Block (an toàn, không âm).</summary>
    public async Task AddActualSecondsAsync(Guid id, int deltaSeconds, CancellationToken ct = default)
    {
        await InTransactionAsync((connection, transaction) =>
        {
            using var command = Command(connection, transaction, """
                UPDATE time_blocks
                SET actual_seconds = MAX(0, actual_seconds + $delta)
                WHERE id = $id;
                """);
            command.Parameters.AddWithValue("$id", id.ToString("D"));
            command.Parameters.AddWithValue("$delta", deltaSeconds);
            command.ExecuteNonQuery();
            return 0;
        });

        Publish(DataEntity.Everything, id.ToString("D"));
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await InTransactionAsync((connection, transaction) =>
        {
            using var command = Command(connection, transaction, "DELETE FROM time_blocks WHERE id = $id;");
            command.Parameters.AddWithValue("$id", id.ToString("D"));
            command.ExecuteNonQuery();
            return 0;
        });

        Publish(DataEntity.Everything, id.ToString("D"));
    }

    internal static async Task<IReadOnlyList<TimeBlockItem>> ReadAllForBackupAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CancellationToken ct)
    {
        await using var command = Command(connection, transaction, $"""
            SELECT {Columns}
            FROM time_blocks
            ORDER BY day ASC, start_minute ASC, created_at ASC;
            """);
        return await ReadListAsync(command, ct);
    }

    internal static void UpsertRow(SqliteConnection connection, SqliteTransaction transaction, TimeBlockItem block)
    {
        var createdAt = block.CreatedAtUtc == default ? DateTime.UtcNow : block.CreatedAtUtc;

        using var command = Command(connection, transaction, $"""
            INSERT INTO time_blocks ({Columns})
            VALUES ($id, $day, $start_minute, $duration_minutes, $title, $habit_id, $todo_id, $color_hex, $is_done, $actual_seconds, $created_at)
            ON CONFLICT(id) DO UPDATE SET
                day = $day,
                start_minute = $start_minute,
                duration_minutes = $duration_minutes,
                title = $title,
                habit_id = $habit_id,
                todo_id = $todo_id,
                color_hex = $color_hex,
                is_done = $is_done,
                actual_seconds = $actual_seconds;
            """);
        command.Parameters.AddWithValue("$id", block.Id.ToString("D"));
        command.Parameters.AddWithValue("$day", Sql.ToSqlDate(block.Day));
        command.Parameters.AddWithValue("$start_minute", block.StartMinute);
        command.Parameters.AddWithValue("$duration_minutes", Math.Max(0, block.DurationMinutes));
        command.Parameters.AddWithValue("$title", block.Title);
        command.Parameters.AddWithValue("$habit_id", block.HabitId is { } hid ? hid.ToString("D") : DBNull.Value);
        command.Parameters.AddWithValue("$todo_id", block.TodoId is { } tid ? tid.ToString("D") : DBNull.Value);
        command.Parameters.AddWithValue("$color_hex", string.IsNullOrWhiteSpace(block.ColorHex) ? "#10B981" : block.ColorHex);
        command.Parameters.AddWithValue("$is_done", block.IsDone ? 1 : 0);
        command.Parameters.AddWithValue("$actual_seconds", Math.Max(0, block.ActualSeconds));
        command.Parameters.AddWithValue("$created_at", Sql.ToSqlTimestamp(createdAt));
        command.ExecuteNonQuery();
    }

    private static async Task<IReadOnlyList<TimeBlockItem>> ReadListAsync(SqliteCommand command, CancellationToken ct)
    {
        await using var reader = await command.ExecuteReaderAsync(ct);
        var list = new List<TimeBlockItem>();
        while (await reader.ReadAsync(ct))
        {
            list.Add(new TimeBlockItem(
                Id: Guid.Parse(reader.GetString(0)),
                Day: Sql.ToDateOnly(reader.GetString(1)),
                StartMinute: reader.GetInt32(2),
                DurationMinutes: reader.GetInt32(3),
                Title: reader.GetString(4),
                HabitId: reader.IsDBNull(5) ? null : Guid.Parse(reader.GetString(5)),
                TodoId: reader.IsDBNull(6) ? null : Guid.Parse(reader.GetString(6)),
                ColorHex: reader.GetString(7),
                IsDone: reader.GetInt32(8) != 0,
                ActualSeconds: reader.GetInt32(9),
                CreatedAtUtc: Sql.ToTimestamp(reader.GetString(10))));
        }

        return list;
    }
}

/// <summary>Kho SQLite cho nghi thức đầu ngày (Morning Plan) và khép ngày (Evening Shutdown) — Schema v7.</summary>
public sealed class SqliteDailyRitualRepository : RepositoryBase, IDailyRitualRepository
{
    private const string Columns =
        "day, morning_planned_at, evening_shutdown_at, highlight_text, win_note, energy_rating";

    public SqliteDailyRitualRepository(HabitGridDatabase database, IHlcClock clock, IDataChangeBus? bus = null)
        : base(database, clock, bus)
    {
    }

    public async Task<DailyRitualRecord?> GetAsync(DateOnly day, CancellationToken ct = default)
    {
        await using var connection = await Database.OpenConnectionAsync();
        await using var command = Command(connection, null, $"SELECT {Columns} FROM daily_rituals WHERE day = $day;");
        command.Parameters.AddWithValue("$day", Sql.ToSqlDate(day));
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Read(reader) : null;
    }

    public async Task<IReadOnlyList<DailyRitualRecord>> GetRangeAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        await using var connection = await Database.OpenConnectionAsync();
        await using var command = Command(connection, null, $"""
            SELECT {Columns}
            FROM daily_rituals
            WHERE day >= $from AND day <= $to
            ORDER BY day DESC;
            """);
        command.Parameters.AddWithValue("$from", Sql.ToSqlDate(from));
        command.Parameters.AddWithValue("$to", Sql.ToSqlDate(to));
        return await ReadListAsync(command, ct);
    }

    /// <summary>Lấy danh sách nghi thức gần nhất, mới nhất trước.</summary>
    public async Task<IReadOnlyList<DailyRitualRecord>> GetRecentAsync(int limit = 14, CancellationToken ct = default)
    {
        await using var connection = await Database.OpenConnectionAsync();
        await using var command = Command(connection, null, $"""
            SELECT {Columns}
            FROM daily_rituals
            ORDER BY day DESC
            LIMIT $limit;
            """);
        command.Parameters.AddWithValue("$limit", Math.Max(1, limit));
        return await ReadListAsync(command, ct);
    }

    public async Task UpsertAsync(DailyRitualRecord record, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        await InTransactionAsync((connection, transaction) =>
        {
            UpsertRow(connection, transaction, record);
            return 0;
        });

        Publish(DataEntity.Everything, Sql.ToSqlDate(record.Day));
    }

    internal static async Task<IReadOnlyList<DailyRitualRecord>> ReadAllForBackupAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CancellationToken ct)
    {
        await using var command = Command(connection, transaction, $"SELECT {Columns} FROM daily_rituals ORDER BY day DESC;");
        return await ReadListAsync(command, ct);
    }

    internal static void UpsertRow(SqliteConnection connection, SqliteTransaction transaction, DailyRitualRecord record)
    {
        using var command = Command(connection, transaction, $"""
            INSERT INTO daily_rituals ({Columns})
            VALUES ($day, $morning, $evening, $highlight, $win, $energy)
            ON CONFLICT(day) DO UPDATE SET
                morning_planned_at = $morning,
                evening_shutdown_at = $evening,
                highlight_text = $highlight,
                win_note = $win,
                energy_rating = $energy;
            """);
        command.Parameters.AddWithValue("$day", Sql.ToSqlDate(record.Day));
        command.Parameters.AddWithValue("$morning", (object?)Sql.ToSqlTimestamp(record.MorningPlannedAtUtc) ?? DBNull.Value);
        command.Parameters.AddWithValue("$evening", (object?)Sql.ToSqlTimestamp(record.EveningShutdownAtUtc) ?? DBNull.Value);
        command.Parameters.AddWithValue("$highlight", (object?)record.HighlightText ?? DBNull.Value);
        command.Parameters.AddWithValue("$win", (object?)record.WinNote ?? DBNull.Value);
        command.Parameters.AddWithValue("$energy", record.EnergyRating is { } rating ? rating : DBNull.Value);
        command.ExecuteNonQuery();
    }

    private static async Task<IReadOnlyList<DailyRitualRecord>> ReadListAsync(SqliteCommand command, CancellationToken ct)
    {
        await using var reader = await command.ExecuteReaderAsync(ct);
        var list = new List<DailyRitualRecord>();
        while (await reader.ReadAsync(ct))
        {
            list.Add(Read(reader));
        }

        return list;
    }

    private static DailyRitualRecord Read(SqliteDataReader r) => new(
        Day: Sql.ToDateOnly(r.GetString(0)),
        MorningPlannedAtUtc: Sql.ToTimestampOrNull(r.IsDBNull(1) ? null : r.GetString(1)),
        EveningShutdownAtUtc: Sql.ToTimestampOrNull(r.IsDBNull(2) ? null : r.GetString(2)),
        HighlightText: r.IsDBNull(3) ? null : r.GetString(3),
        WinNote: r.IsDBNull(4) ? null : r.GetString(4),
        EnergyRating: r.IsDBNull(5) ? null : r.GetInt32(5));
}
