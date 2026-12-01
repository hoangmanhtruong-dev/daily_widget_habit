using HabitGrid.Data.Migrations;
using Microsoft.Data.Sqlite;

namespace HabitGrid.Data.V3;

/// <summary>Lược đồ SQLite v3 (SPEC-V2-02 A.2). Áp dụng trên file DB mới, không động vào DB v1/v2.</summary>
public sealed class MigrationV3Schema : IMigration
{
    public const int SchemaVersion = 3;

    public int Version => SchemaVersion;

    public void Up(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            CREATE TABLE habits (
                id                  TEXT PRIMARY KEY,
                name                TEXT NOT NULL,
                description         TEXT NULL,
                icon                TEXT NOT NULL,
                color_hue           TEXT NOT NULL,
                kind                INTEGER NOT NULL,
                target_value        INTEGER NOT NULL DEFAULT 1,
                target_unit         TEXT NULL,
                frequency_json      TEXT NOT NULL,
                time_of_day         INTEGER NOT NULL DEFAULT 0,
                start_date          TEXT NOT NULL,
                ask_mood            INTEGER NOT NULL DEFAULT 0,
                allow_notes         INTEGER NOT NULL DEFAULT 1,
                allow_freeze        INTEGER NOT NULL DEFAULT 1,
                routine_id          TEXT NULL,
                routine_order       INTEGER NOT NULL DEFAULT 0,
                tags_json           TEXT NOT NULL DEFAULT '[]',
                sort_key            TEXT NOT NULL,
                archived_at         TEXT NULL,
                deleted_at          TEXT NULL,
                created_at          TEXT NOT NULL,
                updated_at          TEXT NOT NULL,
                hlc                 TEXT NOT NULL,
                shared_challenge_id TEXT NULL
            );
            CREATE INDEX idx_habits_status ON habits(deleted_at, archived_at);
            CREATE INDEX idx_habits_sort ON habits(sort_key);

            CREATE TABLE reminders (
                id         TEXT PRIMARY KEY,
                habit_id   TEXT NOT NULL REFERENCES habits(id) ON DELETE CASCADE,
                position   INTEGER NOT NULL DEFAULT 0,
                time       TEXT NOT NULL,
                days_mask  INTEGER NOT NULL DEFAULT 127,
                smart      INTEGER NOT NULL DEFAULT 0,
                follow_up  INTEGER NOT NULL DEFAULT 0,
                hlc        TEXT NOT NULL,
                deleted_at TEXT NULL
            );
            CREATE INDEX idx_reminders_habit ON reminders(habit_id, position);

            CREATE TABLE day_logs (
                habit_id   TEXT NOT NULL REFERENCES habits(id) ON DELETE CASCADE,
                day        TEXT NOT NULL,
                value      INTEGER NOT NULL,
                status     INTEGER NOT NULL,
                note       TEXT NULL,
                mood       INTEGER NULL,
                checked_at TEXT NULL,
                updated_at TEXT NOT NULL,
                hlc        TEXT NOT NULL,
                PRIMARY KEY (habit_id, day)
            );
            CREATE INDEX idx_day_logs_day ON day_logs(day);

            CREATE TABLE routines (
                id          TEXT PRIMARY KEY,
                name        TEXT NOT NULL,
                icon        TEXT NOT NULL,
                time_of_day INTEGER NOT NULL DEFAULT 0,
                sort_key    TEXT NOT NULL,
                hlc         TEXT NOT NULL,
                deleted_at  TEXT NULL
            );

            CREATE TABLE profile (
                key   TEXT PRIMARY KEY,
                value TEXT NOT NULL,
                hlc   TEXT NOT NULL
            );

            CREATE TABLE xp_events (
                id          TEXT PRIMARY KEY,
                kind        TEXT NOT NULL,
                amount      INTEGER NOT NULL,
                occurred_at TEXT NOT NULL,
                habit_id    TEXT NULL,
                hlc         TEXT NOT NULL
            );

            CREATE TABLE achievements (
                id          TEXT PRIMARY KEY,
                unlocked_at TEXT NOT NULL,
                hlc         TEXT NOT NULL
            );

            -- Dữ liệu theo máy, không đồng bộ.
            CREATE TABLE widgets (
                id            TEXT PRIMARY KEY,
                kind          TEXT NOT NULL,
                habit_ids_json TEXT NOT NULL DEFAULT '[]',
                monitor       TEXT NOT NULL DEFAULT '',
                x             REAL NOT NULL DEFAULT 0,
                y             REAL NOT NULL DEFAULT 0,
                size          INTEGER NOT NULL DEFAULT 1,
                theme_id      TEXT NULL,
                opacity       REAL NOT NULL DEFAULT 1.0,
                visible       INTEGER NOT NULL DEFAULT 1
            );

            CREATE TABLE settings (
                key   TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );

            CREATE TABLE sync_outbox (
                seq          INTEGER PRIMARY KEY AUTOINCREMENT,
                entity       TEXT NOT NULL,
                entity_id    TEXT NOT NULL,
                op           TEXT NOT NULL,
                payload_json TEXT NOT NULL,
                hlc          TEXT NOT NULL,
                created_at   TEXT NOT NULL,
                attempts     INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE sync_state (
                key   TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );
            """;
        command.ExecuteNonQuery();
    }
}

/// <summary>Lược đồ v4.0 Sprint 1: thêm cột skip_weekends/area_id cho habits và các bảng habit_areas, quick_todos, custom_rewards, reward_redemptions.</summary>
public sealed class MigrationV5V4Features : IMigration
{
    public const int SchemaVersion = 5;

    public int Version => SchemaVersion;

    public void Up(SqliteConnection connection, SqliteTransaction transaction)
    {
        AddColumnIfMissing(connection, transaction, "habits", "skip_weekends", "INTEGER NOT NULL DEFAULT 0");
        AddColumnIfMissing(connection, transaction, "habits", "area_id", "TEXT NULL");

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS habit_areas (
                id         TEXT PRIMARY KEY,
                name       TEXT NOT NULL,
                emoji      TEXT NOT NULL,
                color_hex  TEXT NOT NULL,
                sort_key   TEXT NOT NULL DEFAULT 'V'
            );

            CREATE TABLE IF NOT EXISTS quick_todos (
                id           TEXT PRIMARY KEY,
                title        TEXT NOT NULL,
                day          TEXT NOT NULL,
                is_done      INTEGER NOT NULL DEFAULT 0,
                created_at   TEXT NOT NULL,
                completed_at TEXT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_quick_todos_day ON quick_todos(day);

            CREATE TABLE IF NOT EXISTS custom_rewards (
                id         TEXT PRIMARY KEY,
                title      TEXT NOT NULL,
                emoji      TEXT NOT NULL,
                cost_coins INTEGER NOT NULL,
                note       TEXT NULL,
                created_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS reward_redemptions (
                id           TEXT PRIMARY KEY,
                reward_id    TEXT NOT NULL,
                reward_title TEXT NOT NULL,
                cost_coins   INTEGER NOT NULL,
                redeemed_at  TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_reward_redemptions_at ON reward_redemptions(redeemed_at);
            """;
        command.ExecuteNonQuery();
    }

    private static void AddColumnIfMissing(SqliteConnection connection, SqliteTransaction transaction, string table, string column, string definition)
    {
        using var check = connection.CreateCommand();
        check.Transaction = transaction;
        check.CommandText = $"PRAGMA table_info({table});";
        using var reader = check.ExecuteReader();
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        using var alter = connection.CreateCommand();
        alter.Transaction = transaction;
        alter.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {definition};";
        alter.ExecuteNonQuery();
    }
}

/// <summary>
/// Lược đồ v5.0 ("Fluent Glass Studio"):
/// mở rộng habits (substeps, phases, discreet), day_logs (negative_value, substeps_done_json),
/// quick_todos (rollover), thêm bảng focus_sessions, thêm index kết hợp day_logs(habit_id, day DESC),
/// và dọn sạch sync_outbox tồn đọng.
/// </summary>
public sealed class MigrationV6FluentStudio : IMigration
{
    public const int SchemaVersion = 6;

    public int Version => SchemaVersion;

    public void Up(SqliteConnection connection, SqliteTransaction transaction)
    {
        AddColumnIfMissing(connection, transaction, "habits", "substeps_json", "TEXT NOT NULL DEFAULT '[]'");
        AddColumnIfMissing(connection, transaction, "habits", "phases_json", "TEXT NOT NULL DEFAULT '[]'");
        AddColumnIfMissing(connection, transaction, "habits", "is_discreet", "INTEGER NOT NULL DEFAULT 0");

        AddColumnIfMissing(connection, transaction, "day_logs", "negative_value", "INTEGER NOT NULL DEFAULT 0");
        AddColumnIfMissing(connection, transaction, "day_logs", "substeps_done_json", "TEXT NULL");

        AddColumnIfMissing(connection, transaction, "quick_todos", "rollover", "INTEGER NOT NULL DEFAULT 1");

        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = """
                CREATE TABLE IF NOT EXISTS focus_sessions (
                    id           TEXT PRIMARY KEY,
                    habit_id     TEXT NULL,
                    mode         INTEGER NOT NULL,
                    started_at   TEXT NOT NULL,
                    ended_at     TEXT NOT NULL,
                    work_seconds INTEGER NOT NULL,
                    completed    INTEGER NOT NULL DEFAULT 1,
                    hlc          TEXT NOT NULL
                );
                CREATE INDEX IF NOT EXISTS idx_focus_sessions_started ON focus_sessions(started_at);
                CREATE INDEX IF NOT EXISTS idx_day_logs_habit_day ON day_logs(habit_id, day DESC);
                DELETE FROM sync_outbox;
                """;
            command.ExecuteNonQuery();
        }

        MigrateLegacyFocusEvents(connection, transaction);
    }

    private static void MigrateLegacyFocusEvents(SqliteConnection connection, SqliteTransaction transaction)
    {
        var legacy = new List<(string Id, int Minutes, string EndedAt, string? HabitId, string Hlc)>();
        using (var read = connection.CreateCommand())
        {
            read.Transaction = transaction;
            read.CommandText = "SELECT id, amount, occurred_at, habit_id, hlc FROM xp_events WHERE kind = 'focus';";
            using var reader = read.ExecuteReader();
            while (reader.Read())
            {
                legacy.Add((
                    reader.GetString(0),
                    reader.GetInt32(1),
                    reader.GetString(2),
                    reader.IsDBNull(3) ? null : reader.GetString(3),
                    reader.GetString(4)));
            }
        }

        foreach (var item in legacy)
        {
            var ended = HabitGrid.Data.Repositories.SqlMapping.ToTimestamp(item.EndedAt);
            var minutes = Math.Max(1, item.Minutes);
            var started = ended.AddMinutes(-minutes);

            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT OR IGNORE INTO focus_sessions (id, habit_id, mode, started_at, ended_at, work_seconds, completed, hlc)
                VALUES ($id, $habit, 0, $started, $ended, $seconds, 1, $hlc);
                """;
            insert.Parameters.AddWithValue("$id", item.Id);
            insert.Parameters.AddWithValue("$habit", (object?)item.HabitId ?? DBNull.Value);
            insert.Parameters.AddWithValue("$started", HabitGrid.Data.Repositories.SqlMapping.ToSqlTimestamp(started));
            insert.Parameters.AddWithValue("$ended", item.EndedAt);
            insert.Parameters.AddWithValue("$seconds", minutes * 60);
            insert.Parameters.AddWithValue("$hlc", item.Hlc);
            insert.ExecuteNonQuery();
        }
    }

    private static void AddColumnIfMissing(SqliteConnection connection, SqliteTransaction transaction, string table, string column, string definition)
    {
        using var check = connection.CreateCommand();
        check.Transaction = transaction;
        check.CommandText = $"PRAGMA table_info({table});";
        using var reader = check.ExecuteReader();
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        using var alter = connection.CreateCommand();
        alter.Transaction = transaction;
        alter.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {definition};";
        alter.ExecuteNonQuery();
    }
}

/// <summary>
/// Lược đồ v6.0 ("Obsidian Bento &amp; Command Studio"):
/// mở rộng habits (goal_id, default_duration_min), quick_todos (is_priority),
/// và thêm các bảng goals, goal_milestones, time_blocks, daily_rituals.
/// </summary>
public sealed class MigrationV7ObsidianStudio : IMigration
{
    public const int SchemaVersion = 7;

    public int Version => SchemaVersion;

    public void Up(SqliteConnection connection, SqliteTransaction transaction)
    {
        AddColumnIfMissing(connection, transaction, "habits", "goal_id", "TEXT NULL");
        AddColumnIfMissing(connection, transaction, "habits", "default_duration_min", "INTEGER NULL");
        AddColumnIfMissing(connection, transaction, "quick_todos", "is_priority", "INTEGER NOT NULL DEFAULT 0");

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS goals (
                id          TEXT PRIMARY KEY,
                title       TEXT NOT NULL,
                description TEXT NULL,
                icon        TEXT NOT NULL,
                color_hex   TEXT NOT NULL,
                area_id     TEXT NULL,
                horizon     INTEGER NOT NULL DEFAULT 1,
                target_date TEXT NULL,
                status      INTEGER NOT NULL DEFAULT 0,
                sort_key    TEXT NOT NULL DEFAULT 'V',
                created_at  TEXT NOT NULL,
                updated_at  TEXT NOT NULL,
                deleted_at  TEXT NULL
            );

            CREATE TABLE IF NOT EXISTS goal_milestones (
                id           TEXT PRIMARY KEY,
                goal_id      TEXT NOT NULL REFERENCES goals(id) ON DELETE CASCADE,
                title        TEXT NOT NULL,
                is_done      INTEGER NOT NULL DEFAULT 0,
                position     INTEGER NOT NULL DEFAULT 0,
                completed_at TEXT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_goal_milestones_goal ON goal_milestones(goal_id, position);

            CREATE TABLE IF NOT EXISTS time_blocks (
                id               TEXT PRIMARY KEY,
                day              TEXT NOT NULL,
                start_minute     INTEGER NOT NULL,
                duration_minutes INTEGER NOT NULL,
                title            TEXT NOT NULL,
                habit_id         TEXT NULL,
                todo_id          TEXT NULL,
                color_hex        TEXT NOT NULL,
                is_done          INTEGER NOT NULL DEFAULT 0,
                actual_seconds   INTEGER NOT NULL DEFAULT 0,
                created_at       TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_time_blocks_day ON time_blocks(day);

            CREATE TABLE IF NOT EXISTS daily_rituals (
                day                 TEXT PRIMARY KEY,
                morning_planned_at  TEXT NULL,
                evening_shutdown_at TEXT NULL,
                highlight_text      TEXT NULL,
                win_note            TEXT NULL,
                energy_rating       INTEGER NULL
            );
            """;
        command.ExecuteNonQuery();
    }

    private static void AddColumnIfMissing(SqliteConnection connection, SqliteTransaction transaction, string table, string column, string definition)
    {
        using var check = connection.CreateCommand();
        check.Transaction = transaction;
        check.CommandText = $"PRAGMA table_info({table});";
        using var reader = check.ExecuteReader();
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        using var alter = connection.CreateCommand();
        alter.Transaction = transaction;
        alter.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {definition};";
        alter.ExecuteNonQuery();
    }
}

/// <summary>Tạo và khởi tạo CSDL v3.</summary>
public static class HabitGridV3
{
    public const string FileName = "habitgrid-v3.db";

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "HabitGrid",
        FileName);

    public static HabitGridDatabase Open(string? path = null)
    {
        var database = HabitGridDatabase.CreateAtPath(path ?? DefaultPath);

        try
        {
            Migrate(database);
            return database;
        }
        catch
        {
            // Không để kết nối rò rỉ giữ khóa file khi mở thất bại.
            database.Dispose();
            throw;
        }
    }

    public static HabitGridDatabase OpenInMemory()
    {
        var database = HabitGridDatabase.CreateInMemory();
        Migrate(database);
        return database;
    }

    /// <summary>Áp dụng lược đồ v3–v7 (an toàn khi gọi lại).</summary>
    public static void Migrate(HabitGridDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        new MigrationRunner(database, [new MigrationV3Schema(), new MigrationV4Journal(), new MigrationV5V4Features(), new MigrationV6FluentStudio(), new MigrationV7ObsidianStudio()]).ApplyMigrations();
    }
}
