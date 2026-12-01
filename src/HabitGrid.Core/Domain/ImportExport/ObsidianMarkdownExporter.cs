using System.Globalization;
using System.Text;
using HabitGrid.Core.Domain.Focus;
using HabitGrid.Core.Domain.Goals;
using HabitGrid.Core.Domain.Journal;
using HabitGrid.Core.Domain.Planner;

namespace HabitGrid.Core.Domain.ImportExport;

/// <summary>Ngữ cảnh dữ liệu của một ngày để xuất sang Obsidian Daily Note (<c>YYYY-MM-DD.md</c>).</summary>
public sealed record DailyExportContext(
    DateOnly Day,
    IReadOnlyList<Habit> Habits,
    IReadOnlyList<DayLog> DayLogs,
    IReadOnlyList<FocusRecord> FocusRecords,
    JournalEntry? Journal = null,
    DailyRitualRecord? Ritual = null,
    double? AverageHabitStrength = null);

/// <summary>
/// Trình xuất thuần sang định dạng Markdown chuẩn Obsidian Vault (YAML frontmatter + checklist + Focus + Journal + Goals Index).
/// </summary>
public static class ObsidianMarkdownExporter
{
    public const string IndexFileName = "Goals & Habits Index.md";

    public static string DailyNoteFileName(DateOnly day) =>
        $"{day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.md";

    /// <summary>Tạo nội dung tệp Daily Note <c>YYYY-MM-DD.md</c> chuẩn Obsidian với YAML frontmatter.</summary>
    public static string RenderDailyNote(DailyExportContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var activeHabits = context.Habits.Where(h => h.IsActive).ToList();
        var logByHabit = context.DayLogs
            .Where(l => l.Day == context.Day)
            .GroupBy(l => l.HabitId)
            .ToDictionary(g => g.Key, g => g.First());

        var doneCount = activeHabits.Count(h => logByHabit.TryGetValue(h.Id, out var l) && l.Status == DayStatus.Done);
        var totalCount = activeHabits.Count;
        var completionRate = totalCount > 0 ? Math.Round((doneCount * 100.0) / totalCount, 1) : 0.0;

        var dayFocus = context.FocusRecords.Where(f => f.Day == context.Day).ToList();
        var focusMinutes = dayFocus.Sum(f => Math.Max(0, f.Minutes));
        var mood = context.Journal?.Mood;
        var strength = context.AverageHabitStrength is { } s ? Math.Round(Math.Clamp(s, 0, 100), 1) : (double?)null;

        var sb = new StringBuilder();

        // YAML Frontmatter
        sb.AppendLine("---");
        sb.AppendLine($"date: {context.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");
        sb.AppendLine($"habits_done: {doneCount}");
        sb.AppendLine($"habits_total: {totalCount}");
        sb.AppendLine(FormattableString.Invariant($"completion_rate: {completionRate:0.#}"));
        sb.AppendLine($"focus_minutes: {focusMinutes}");
        if (mood is not null)
        {
            sb.AppendLine($"mood: {mood.Value}");
        }

        if (strength is not null)
        {
            sb.AppendLine(FormattableString.Invariant($"habit_strength: {strength.Value:0.#}"));
        }

        if (context.Ritual?.EnergyRating is { } energy)
        {
            sb.AppendLine($"energy: {energy}");
        }

        sb.AppendLine("tags:");
        sb.AppendLine("  - habitgrid");
        sb.AppendLine("  - daily-note");
        sb.AppendLine("---");
        sb.AppendLine();

        // Heading
        sb.AppendLine($"# {context.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");
        sb.AppendLine();

        // Habits checklist
        sb.AppendLine("## Habits");
        if (activeHabits.Count == 0)
        {
            sb.AppendLine("_No active habits recorded._");
        }
        else
        {
            foreach (var habit in activeHabits)
            {
                logByHabit.TryGetValue(habit.Id, out var log);
                var isDone = log?.Status == DayStatus.Done;
                var check = isDone ? "x" : " ";
                var suffix = FormatHabitLogSuffix(habit, log);
                sb.AppendLine($"- [{check}] {EscapeInline(habit.Name)}{suffix}");
            }
        }

        sb.AppendLine();

        // Focus Summary
        sb.AppendLine("## Focus Summary");
        if (dayFocus.Count == 0)
        {
            sb.AppendLine("- Total focus: **0 min**");
        }
        else
        {
            var habitNameMap = context.Habits.ToDictionary(h => h.Id, h => h.Name);
            sb.AppendLine($"- Total focus: **{focusMinutes} min** across {dayFocus.Count} session(s)");
            foreach (var session in dayFocus)
            {
                var label = session.HabitId is { } hid && habitNameMap.TryGetValue(hid, out var hName)
                    ? $" — {EscapeInline(hName)}"
                    : string.Empty;
                sb.AppendLine($"  - {session.Mode}: {session.Minutes} min{label}");
            }
        }

        // Daily Ritual (if present)
        if (context.Ritual is { } ritual &&
            (!string.IsNullOrWhiteSpace(ritual.HighlightText) || !string.IsNullOrWhiteSpace(ritual.WinNote)))
        {
            sb.AppendLine();
            sb.AppendLine("## Daily Ritual");
            if (!string.IsNullOrWhiteSpace(ritual.HighlightText))
            {
                sb.AppendLine($"- **Daily Highlight:** {ritual.HighlightText.Trim()}");
            }

            if (!string.IsNullOrWhiteSpace(ritual.WinNote))
            {
                sb.AppendLine($"- **Win of the Day:** {ritual.WinNote.Trim()}");
            }
        }

        // Journal
        if (context.Journal is { IsEmpty: false } journal)
        {
            sb.AppendLine();
            sb.AppendLine("## Journal");
            if (!string.IsNullOrWhiteSpace(journal.Text))
            {
                sb.AppendLine(journal.Text.Trim());
            }
        }

        return sb.ToString();
    }

    /// <summary>Tạo tệp tổng hợp <c>Goals &amp; Habits Index.md</c> kèm bảng tiến độ Goals và điểm Habit Strength.</summary>
    public static string RenderGoalsAndHabitsIndex(
        IReadOnlyList<LifeGoal> goals,
        IReadOnlyList<Habit> habits,
        IReadOnlyDictionary<Guid, IReadOnlyList<DayLog>> logsByHabit,
        DateOnly asOfDay,
        IScheduleCalculator? schedule = null)
    {
        ArgumentNullException.ThrowIfNull(goals);
        ArgumentNullException.ThrowIfNull(habits);
        ArgumentNullException.ThrowIfNull(logsByHabit);

        schedule ??= new ScheduleCalculator();
        var activeHabits = habits.Where(h => h.IsActive).ToList();
        var visibleGoals = goals.Where(g => g.DeletedAtUtc is null).ToList();
        var avgStrength = GoalProgressCalculator.ComputeAverageHabitStrength(activeHabits, logsByHabit, asOfDay, schedule);

        var sb = new StringBuilder();
        sb.AppendLine("---");
        sb.AppendLine($"updated: {asOfDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");
        sb.AppendLine($"active_goals: {visibleGoals.Count(g => g.IsActive)}");
        sb.AppendLine($"active_habits: {activeHabits.Count}");
        sb.AppendLine(FormattableString.Invariant($"average_habit_strength: {Math.Round(avgStrength, 1):0.#}"));
        sb.AppendLine("tags:");
        sb.AppendLine("  - habitgrid");
        sb.AppendLine("  - index");
        sb.AppendLine("---");
        sb.AppendLine();
        sb.AppendLine("# Goals & Habits Index");
        sb.AppendLine();

        // Goals table
        sb.AppendLine("## Life Goals");
        if (visibleGoals.Count == 0)
        {
            sb.AppendLine("_No goals created yet._");
        }
        else
        {
            sb.AppendLine("| Goal | Horizon | Status | Progress | Milestones | Linked Habits |");
            sb.AppendLine("| :--- | :--- | :--- | ---: | ---: | ---: |");
            foreach (var goal in visibleGoals)
            {
                var linked = activeHabits.Where(h => h.GoalId == goal.Id).ToList();
                var summary = GoalProgressCalculator.ComputeGoalProgress(goal, goal.Milestones, linked, logsByHabit, asOfDay, schedule);
                sb.AppendLine(FormattableString.Invariant(
                    $"| {EscapeTable(goal.Title)} | {goal.Horizon} | {goal.Status} | {summary.OverallPercent:0.#}% | {summary.CompletedMilestones}/{summary.TotalMilestones} | {summary.LinkedHabitCount} |"));
            }
        }

        sb.AppendLine();

        // Habits table
        sb.AppendLine("## Active Habits");
        if (activeHabits.Count == 0)
        {
            sb.AppendLine("_No active habits._");
        }
        else
        {
            var goalTitles = visibleGoals.ToDictionary(g => g.Id, g => g.Title);
            sb.AppendLine("| Habit | Kind | Strength | Linked Goal |");
            sb.AppendLine("| :--- | :--- | ---: | :--- |");
            foreach (var habit in activeHabits)
            {
                var logs = logsByHabit.TryGetValue(habit.Id, out var list) ? list : [];
                var strength = GoalProgressCalculator.ComputeHabitStrength(habit, logs, asOfDay, schedule);
                var goalName = habit.GoalId is { } gid && goalTitles.TryGetValue(gid, out var title)
                    ? EscapeTable(title)
                    : "—";
                sb.AppendLine(FormattableString.Invariant(
                    $"| {EscapeTable(habit.Name)} | {habit.Kind} | {Math.Round(strength, 1):0.#}% | {goalName} |"));
            }
        }

        return sb.ToString();
    }

    private static string FormatHabitLogSuffix(Habit habit, DayLog? log)
    {
        var parts = new List<string>();
        if (habit.Kind is HabitKind.Count or HabitKind.Duration)
        {
            var unit = string.IsNullOrWhiteSpace(habit.Target.Unit)
                ? (habit.Kind == HabitKind.Duration ? "min" : string.Empty)
                : $" {habit.Target.Unit}";
            parts.Add($"({log?.Value ?? 0}/{habit.EffectiveTarget}{unit})");
        }
        else if (log?.Status == DayStatus.Skipped)
        {
            parts.Add("(skipped)");
        }
        else if (log?.Status == DayStatus.Frozen)
        {
            parts.Add("(frozen)");
        }

        if (!string.IsNullOrWhiteSpace(log?.Note))
        {
            parts.Add($"— {EscapeInline(log.Note)}");
        }

        return parts.Count == 0 ? string.Empty : " " + string.Join(" ", parts);
    }

    private static string EscapeInline(string text) =>
        text.Replace("\r", " ").Replace("\n", " ").Trim();

    private static string EscapeTable(string text) =>
        EscapeInline(text).Replace("|", "\\|");
}
