using System.Text;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Goals;
using HabitGrid.Core.Domain.ImportExport;
using HabitGrid.Core.Domain.Journal;
using HabitGrid.Core.Domain.Planner;
using IDayProvider = HabitGrid.Core.Services.IDayProvider;

namespace HabitGrid.Presentation.Services;

/// <summary>Kết quả xuất dữ liệu sang thư mục Obsidian Vault.</summary>
public sealed record ObsidianExportResult(
    bool Succeeded,
    bool PaywallRequired,
    string? DailyNotePath,
    string? IndexPath,
    string? Error);

/// <summary>
/// Dịch vụ tầng Presentation bọc <see cref="ObsidianMarkdownExporter"/>:
/// kiểm tra quyền PRO (<see cref="IEntitlements.CanUseObsidianAndMcp"/>),
/// thu thập dữ liệu ngày &amp; mục tiêu, rồi ghi tệp <c>YYYY-MM-DD.md</c> và <c>Goals &amp; Habits Index.md</c>.
/// </summary>
public sealed class ObsidianExportService
{
    private readonly IHabitRepository _habits;
    private readonly IDayLogRepository _logs;
    private readonly IFocusRepository _focus;
    private readonly IEntitlements _entitlements;
    private readonly IDayProvider _days;
    private readonly IGoalRepository? _goals;
    private readonly IJournalRepository? _journal;
    private readonly IDailyRitualRepository? _rituals;
    private readonly IScheduleCalculator _schedule;

    public ObsidianExportService(
        IHabitRepository habits,
        IDayLogRepository logs,
        IFocusRepository focus,
        IEntitlements entitlements,
        IDayProvider days,
        IGoalRepository? goals = null,
        IJournalRepository? journal = null,
        IDailyRitualRepository? rituals = null,
        IScheduleCalculator? schedule = null)
    {
        _habits = habits ?? throw new ArgumentNullException(nameof(habits));
        _logs = logs ?? throw new ArgumentNullException(nameof(logs));
        _focus = focus ?? throw new ArgumentNullException(nameof(focus));
        _entitlements = entitlements ?? throw new ArgumentNullException(nameof(entitlements));
        _days = days ?? throw new ArgumentNullException(nameof(days));
        _goals = goals;
        _journal = journal;
        _rituals = rituals;
        _schedule = schedule ?? new ScheduleCalculator();
    }

    public bool CanExport => _entitlements.CanUseObsidianAndMcp;

    public async Task<ObsidianExportResult> ExportDayAsync(
        string targetFolder,
        DateOnly? day = null,
        CancellationToken ct = default)
    {
        if (!_entitlements.CanUseObsidianAndMcp)
        {
            return new ObsidianExportResult(
                Succeeded: false,
                PaywallRequired: true,
                DailyNotePath: null,
                IndexPath: null,
                Error: "settings.obsidian.proRequired");
        }

        if (string.IsNullOrWhiteSpace(targetFolder))
        {
            return new ObsidianExportResult(
                Succeeded: false,
                PaywallRequired: false,
                DailyNotePath: null,
                IndexPath: null,
                Error: "settings.obsidian.folderRequired");
        }

        var targetDay = day ?? _days.GetToday();
        var lookbackStart = targetDay.AddDays(-(GoalProgressCalculator.DefaultLookbackDays - 1));

        var allHabits = await _habits.GetAllActiveAsync(ct);
        var habitIds = allHabits.Select(h => h.Id).ToList();
        var logsByHabit = habitIds.Count > 0
            ? await _logs.GetRangeForHabitsAsync(habitIds, lookbackStart, targetDay, ct)
            : new Dictionary<Guid, IReadOnlyList<DayLog>>();

        var dayLogs = await _logs.GetForDayAsync(targetDay, ct);
        var focusRecords = await _focus.GetAllAsync(ct);
        var journalEntry = _journal is not null ? await _journal.GetAsync(targetDay, ct) : null;
        var ritualRecord = _rituals is not null ? await _rituals.GetAsync(targetDay, ct) : null;
        var goalsList = _goals is not null ? await _goals.GetAllAsync(ct) : [];

        var avgStrength = GoalProgressCalculator.ComputeAverageHabitStrength(allHabits, logsByHabit, targetDay, _schedule);

        var dailyContext = new DailyExportContext(
            Day: targetDay,
            Habits: allHabits,
            DayLogs: dayLogs,
            FocusRecords: focusRecords,
            Journal: journalEntry,
            Ritual: ritualRecord,
            AverageHabitStrength: avgStrength);

        var dailyMarkdown = ObsidianMarkdownExporter.RenderDailyNote(dailyContext);
        var indexMarkdown = ObsidianMarkdownExporter.RenderGoalsAndHabitsIndex(
            goalsList, allHabits, logsByHabit, targetDay, _schedule);

        Directory.CreateDirectory(targetFolder);

        var dailyPath = Path.Combine(targetFolder, ObsidianMarkdownExporter.DailyNoteFileName(targetDay));
        var indexPath = Path.Combine(targetFolder, ObsidianMarkdownExporter.IndexFileName);

        var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        await File.WriteAllTextAsync(dailyPath, dailyMarkdown, utf8NoBom, ct);
        await File.WriteAllTextAsync(indexPath, indexMarkdown, utf8NoBom, ct);

        return new ObsidianExportResult(
            Succeeded: true,
            PaywallRequired: false,
            DailyNotePath: dailyPath,
            IndexPath: indexPath,
            Error: null);
    }
}
