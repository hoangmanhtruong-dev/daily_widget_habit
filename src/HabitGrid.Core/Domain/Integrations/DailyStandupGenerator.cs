using System.Globalization;
using System.Text;

namespace HabitGrid.Core.Domain.Integrations;

/// <summary>
/// Pure formatter that generates clean Slack/Teams-ready Daily Standup Markdown
/// from completed habits/tasks, today's priorities, finished time blocks, and focus minutes.
/// </summary>
public static class DailyStandupGenerator
{
    public static string BuildMarkdown(
        DateOnly day,
        IReadOnlyList<string> yesterdayDone,
        IReadOnlyList<string> todayPlanned,
        IReadOnlyList<string> blocksDone,
        int focusMinutes,
        string? topHighlight = null)
    {
        ArgumentNullException.ThrowIfNull(yesterdayDone);
        ArgumentNullException.ThrowIfNull(todayPlanned);
        ArgumentNullException.ThrowIfNull(blocksDone);

        var sb = new StringBuilder();
        sb.AppendLine(FormattableString.Invariant($"**Daily Standup — {day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}**"));

        if (!string.IsNullOrWhiteSpace(topHighlight))
        {
            sb.AppendLine($"> **Highlight:** {SanitizeInline(topHighlight)}");
        }

        sb.AppendLine();
        AppendSection(sb, "### Yesterday", yesterdayDone, "_No completed items recorded_");

        sb.AppendLine();
        AppendSection(sb, "### Today", todayPlanned, "_No items planned yet_");

        sb.AppendLine();
        sb.AppendLine("### Deep Work");
        var safeFocus = Math.Max(0, focusMinutes);
        sb.AppendLine(FormattableString.Invariant($"- **Focus:** {safeFocus} min"));

        var cleanedBlocks = CleanItems(blocksDone);
        if (cleanedBlocks.Count == 0)
        {
            sb.AppendLine("- _No time blocks completed_");
        }
        else
        {
            foreach (var block in cleanedBlocks)
            {
                sb.AppendLine($"- {block}");
            }
        }

        return sb.ToString().TrimEnd();
    }

    private static void AppendSection(StringBuilder sb, string heading, IReadOnlyList<string> items, string emptyFallback)
    {
        sb.AppendLine(heading);
        var cleaned = CleanItems(items);
        if (cleaned.Count == 0)
        {
            sb.AppendLine($"- {emptyFallback}");
            return;
        }

        foreach (var item in cleaned)
        {
            sb.AppendLine($"- {item}");
        }
    }

    private static List<string> CleanItems(IReadOnlyList<string> items) =>
        items
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Select(SanitizeInline)
            .ToList();

    private static string SanitizeInline(string value) =>
        value.Replace('\r', ' ').Replace('\n', ' ').Trim();
}
