namespace HabitGrid.Core.Domain.Integrations;

/// <summary>Supported external issue/task providers for Power-User pull integration.</summary>
public enum ExternalTaskProvider
{
    GitHub = 0,
    Linear = 1
}

/// <summary>Normalized external issue or PR item pulled from GitHub or Linear.</summary>
public sealed record ExternalIssueItem(
    string Id,
    ExternalTaskProvider Provider,
    string Key,
    string Title,
    string? Url,
    string? RepoOrTeam,
    IReadOnlyList<string> Labels);
