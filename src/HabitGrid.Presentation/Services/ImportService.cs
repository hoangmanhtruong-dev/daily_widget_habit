using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.ImportExport;
using IDayProvider = HabitGrid.Core.Services.IDayProvider;

namespace HabitGrid.Presentation.Services;

/// <summary>Kết quả nhập thói quen &amp; lịch sử check-in từ CSV bên ngoài (miễn phí cho mọi người dùng).</summary>
public sealed record ImportSummary(
    bool Succeeded,
    ImportSourceFormat Format,
    int HabitsImported,
    int LogsImported,
    IReadOnlyList<string> Warnings);

/// <summary>
/// Dịch vụ tầng Presentation bọc <see cref="ExternalHabitImporter"/>:
/// nhập CSV từ Loop Habit Tracker, Todoist, TickTick hoặc CSV chuẩn vào <see cref="IHabitRepository"/>
/// và <see cref="IDayLogRepository"/>. Hoàn toàn miễn phí cho cả người dùng Free và Pro.
/// </summary>
public sealed class ImportService
{
    private readonly IHabitRepository _habits;
    private readonly IDayLogRepository _logs;
    private readonly IDayProvider _days;

    public ImportService(IHabitRepository habits, IDayLogRepository logs, IDayProvider days)
    {
        _habits = habits ?? throw new ArgumentNullException(nameof(habits));
        _logs = logs ?? throw new ArgumentNullException(nameof(logs));
        _days = days ?? throw new ArgumentNullException(nameof(days));
    }

    public ImportSourceFormat DetectFormat(string? csvContent) =>
        ExternalHabitImporter.DetectFormat(csvContent);

    public Task<ImportSummary> ImportCsvAsync(string? csvContent, CancellationToken ct = default)
    {
        var parsed = ExternalHabitImporter.ImportFromCsv(csvContent, _days.GetToday());
        return PersistAsync(parsed, ct);
    }

    public Task<ImportSummary> ImportLoopAsync(string? habitsCsv, string? checkmarksCsv, CancellationToken ct = default)
    {
        var parsed = ExternalHabitImporter.ImportLoopHabitsAndCheckmarks(habitsCsv, checkmarksCsv, _days.GetToday());
        return PersistAsync(parsed, ct);
    }

    private async Task<ImportSummary> PersistAsync(ImportedHabitSet parsed, CancellationToken ct)
    {
        if (parsed.Format == ImportSourceFormat.Unknown && parsed.Habits.Count == 0)
        {
            return new ImportSummary(false, parsed.Format, 0, 0, parsed.Warnings);
        }

        var existing = await _habits.GetAllActiveAsync(ct);
        var byName = existing.ToDictionary(h => h.Name.Trim(), StringComparer.OrdinalIgnoreCase);
        var lastSortKey = existing.Count > 0
            ? existing.OrderBy(h => h.SortKey, StringComparer.Ordinal).Last().SortKey
            : null;

        var idRemap = new Dictionary<Guid, Habit>(parsed.Habits.Count);
        var habitsImported = 0;

        foreach (var habit in parsed.Habits)
        {
            var key = habit.Name.Trim();
            if (byName.TryGetValue(key, out var existingHabit))
            {
                idRemap[habit.Id] = existingHabit;
                continue;
            }

            lastSortKey = FractionalIndex.After(lastSortKey);
            habit.SortKey = lastSortKey;
            await _habits.InsertAsync(habit, ct);
            byName[key] = habit;
            idRemap[habit.Id] = habit;
            habitsImported++;
        }

        var logsImported = 0;
        foreach (var log in parsed.Logs)
        {
            if (!idRemap.TryGetValue(log.HabitId, out var targetHabit))
            {
                continue;
            }

            var normalized = DayLogRules.Normalize(targetHabit, new DayLog
            {
                HabitId = targetHabit.Id,
                Day = log.Day,
                Value = log.Value,
                Status = log.Status,
                Note = log.Note
            });

            await _logs.UpsertAsync(normalized, ct);
            logsImported++;
        }

        return new ImportSummary(
            Succeeded: habitsImported > 0 || logsImported > 0,
            Format: parsed.Format,
            HabitsImported: habitsImported,
            LogsImported: logsImported,
            Warnings: parsed.Warnings);
    }
}
