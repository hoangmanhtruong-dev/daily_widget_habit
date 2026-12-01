using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Focus;
using Sql = HabitGrid.Data.Repositories.SqlMapping;

namespace HabitGrid.Data.V3;

/// <summary>
/// Nhật ký phiên Focus, lưu chính thức trong bảng <c>focus_sessions</c> (Schema v6).
/// </summary>
public sealed class FocusRepository : RepositoryBase, IFocusRepository
{
    public const string Kind = "focus";

    public FocusRepository(HabitGridDatabase database, IHlcClock clock, IDataChangeBus? bus = null)
        : base(database, clock, bus)
    {
    }

    public async Task<IReadOnlyList<FocusRecord>> GetAllAsync(CancellationToken ct = default)
    {
        await using var connection = await Database.OpenConnectionAsync();
        await using var command = Command(connection, null,
            "SELECT id, habit_id, mode, started_at, ended_at, work_seconds FROM focus_sessions ORDER BY started_at;");
        await using var reader = await command.ExecuteReaderAsync(ct);
        var list = new List<FocusRecord>();

        while (await reader.ReadAsync(ct))
        {
            Guid? habit = reader.IsDBNull(1) ? null : Guid.Parse(reader.GetString(1));
            var mode = (FocusMode)reader.GetInt32(2);
            var started = Sql.ToTimestamp(reader.GetString(3));
            var ended = Sql.ToTimestamp(reader.GetString(4));
            var minutes = Math.Max(1, reader.GetInt32(5) / 60);
            list.Add(new FocusRecord(Guid.Parse(reader.GetString(0)), habit, started, ended, minutes, mode));
        }

        return list;
    }

    public async Task AddAsync(FocusRecord record, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentOutOfRangeException.ThrowIfLessThan(record.Minutes, 1);

        await InTransactionAsync((connection, transaction) =>
        {
            var hlc = Clock.Now();
            using var command = Command(connection, transaction, """
                INSERT INTO focus_sessions (id, habit_id, mode, started_at, ended_at, work_seconds, completed, hlc)
                VALUES ($id, $habit, $mode, $started, $ended, $seconds, 1, $hlc);
                """);
            command.Parameters.AddWithValue("$id", record.Id.ToString("D"));
            command.Parameters.AddWithValue("$habit", (object?)record.HabitId?.ToString("D") ?? DBNull.Value);
            command.Parameters.AddWithValue("$mode", (int)record.Mode);
            command.Parameters.AddWithValue("$started", Sql.ToSqlTimestamp(record.StartedAtUtc));
            command.Parameters.AddWithValue("$ended", Sql.ToSqlTimestamp(record.EndedAtUtc));
            command.Parameters.AddWithValue("$seconds", record.Minutes * 60);
            command.Parameters.AddWithValue("$hlc", hlc.ToString());
            command.ExecuteNonQuery();

            Enqueue(connection, transaction, "focus_sessions", record.Id.ToString("D"), "upsert",
                new { id = record.Id, habitId = record.HabitId, mode = record.Mode, startedAt = record.StartedAtUtc, endedAt = record.EndedAtUtc, minutes = record.Minutes, version = hlc }, hlc);
            return 0;
        });

        Publish(DataEntity.XpEvent, record.Id.ToString("D"));
    }
}
