namespace HabitGrid.Platform.Mcp;

/// <summary>
/// Data abstraction consumed by <see cref="LocalMcpServer"/> so WinUI/Presentation can plug in
/// real SQLite repositories without coupling <c>HabitGrid.Platform</c> to <c>HabitGrid.Data</c>.
/// </summary>
public interface IMcpDataProvider
{
    /// <summary>True when the user holds an active HabitGrid Pro entitlement.</summary>
    bool IsProUnlocked { get; }

    /// <summary>Returns the Today Bento summary (habits, completion rate, momentum, focus minutes, coins).</summary>
    Task<McpTodayBentoSummary> GetTodayBentoSummaryAsync(DateOnly? date = null, CancellationToken ct = default);

    /// <summary>Returns active (and optionally completed) goals with roadmap milestones and linked habits.</summary>
    Task<McpGoalsOverview> GetGoalsAndRoadmapsAsync(bool includeCompleted = false, CancellationToken ct = default);

    /// <summary>Returns focus session analytics over the requested rolling window of days.</summary>
    Task<McpFocusAnalytics> GetFocusAnalyticsAsync(int days = 7, CancellationToken ct = default);

    /// <summary>Records a habit check-in for the specified habit and date.</summary>
    Task<McpCheckInResult> LogHabitCheckInAsync(McpCheckInRequest request, CancellationToken ct = default);

    /// <summary>Schedules a focused time block on the user's daily timeline.</summary>
    Task<McpTimeBlockResult> ScheduleTimeBlockAsync(McpScheduleTimeBlockRequest request, CancellationToken ct = default);
}

public sealed record McpHabitSummary(
    string Id,
    string Title,
    string HabitType,
    bool IsCompleted,
    double CurrentValue,
    double TargetValue,
    int CurrentStreak,
    double MomentumScore);

public sealed record McpTodayBentoSummary(
    string Date,
    int CompletedCount,
    int TotalCount,
    double CompletionRate,
    double OverallMomentum,
    int FocusMinutesToday,
    int CoinsBalance,
    IReadOnlyList<McpHabitSummary> Habits);

public sealed record McpGoalMilestone(
    string Id,
    string Title,
    bool IsCompleted,
    string? TargetDate);

public sealed record McpGoalRoadmap(
    string Id,
    string Title,
    string Status,
    double ProgressPercent,
    string? TargetDate,
    IReadOnlyList<string> LinkedHabitIds,
    IReadOnlyList<McpGoalMilestone> Milestones);

public sealed record McpGoalsOverview(
    int TotalGoals,
    int ActiveGoals,
    int CompletedGoals,
    IReadOnlyList<McpGoalRoadmap> Goals);

public sealed record McpDailyFocusMetric(
    string Date,
    int Minutes,
    int Sessions);

public sealed record McpFocusAnalytics(
    int WindowDays,
    int TotalMinutes,
    int TotalSessions,
    double AverageSessionMinutes,
    int? PeakFocusHour,
    IReadOnlyList<McpDailyFocusMetric> DailyBreakdown);

public sealed record McpCheckInRequest(
    string HabitId,
    double Value = 1.0,
    DateOnly? Date = null,
    string? Note = null);

public sealed record McpCheckInResult(
    bool Success,
    string HabitId,
    string Date,
    double NewValue,
    bool IsCompleted,
    int NewStreak,
    int XpAwarded,
    string Message);

public sealed record McpScheduleTimeBlockRequest(
    string Title,
    DateOnly? Date,
    string StartTime,
    int DurationMinutes,
    string? HabitId = null,
    string? GoalId = null);

public sealed record McpTimeBlockResult(
    bool Success,
    string BlockId,
    string Title,
    string Date,
    string StartTime,
    int DurationMinutes,
    string Message);
