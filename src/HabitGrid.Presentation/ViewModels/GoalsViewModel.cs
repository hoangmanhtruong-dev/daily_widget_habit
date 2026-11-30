using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Goals;
using HabitGrid.Core.Domain.Planner;
using HabitGrid.Core.Domain.Protocols;
using IDayProvider = HabitGrid.Core.Services.IDayProvider;

namespace HabitGrid.Presentation.ViewModels;

/// <summary>Một mục tiêu hiển thị trên trang Goals &amp; Roadmaps kèm milestones, thói quen liên kết và tiến độ tổng hợp.</summary>
public sealed record GoalCardItem(
    LifeGoal Goal,
    IReadOnlyList<GoalMilestone> Milestones,
    IReadOnlyList<Habit> LinkedHabits,
    GoalProgressSummary Progress)
{
    public Guid Id => Goal.Id;

    public string Title => Goal.Title;

    public string Icon => Goal.Icon;

    public string ColorHex => Goal.ColorHex;

    public GoalHorizon Horizon => Goal.Horizon;

    public DateOnly? TargetDate => Goal.TargetDate;
}

/// <summary>
/// ViewModel cho Studio Hub "Goals &amp; Roadmaps" v6.0:
/// quản lý mục tiêu theo tầm nhìn (Month / Quarter / Year / FiveYear), milestones,
/// tính Habit Strength &amp; Goal Progress qua <see cref="GoalProgressCalculator"/>,
/// và áp dụng 1-chạm các gói <see cref="ProtocolPack"/>.
/// </summary>
public sealed partial class GoalsViewModel : ObservableObject
{
    private readonly IGoalRepository _goals;
    private readonly IHabitRepository _habits;
    private readonly IDayLogRepository _logs;
    private readonly IDayProvider _days;
    private readonly ITimeBlockRepository? _timeBlocks;
    private readonly IEntitlements _entitlements;
    private readonly IScheduleCalculator _schedule;

    private List<GoalCardItem> _allItems = [];

    public GoalsViewModel(
        IGoalRepository goals,
        IHabitRepository habits,
        IDayLogRepository logs,
        IDayProvider days,
        ITimeBlockRepository? timeBlocks = null,
        IEntitlements? entitlements = null,
        IScheduleCalculator? schedule = null)
    {
        _goals = goals ?? throw new ArgumentNullException(nameof(goals));
        _habits = habits ?? throw new ArgumentNullException(nameof(habits));
        _logs = logs ?? throw new ArgumentNullException(nameof(logs));
        _days = days ?? throw new ArgumentNullException(nameof(days));
        _timeBlocks = timeBlocks;
        _entitlements = entitlements ?? new UnlimitedEntitlements();
        _schedule = schedule ?? new ScheduleCalculator();
    }

    public ObservableCollection<GoalCardItem> Items { get; } = [];

    public IReadOnlyList<ProtocolPack> Protocols => ProtocolCatalog.All;

    public int MaxActiveGoals => _entitlements.MaxActiveGoals;

    public bool CanUseProProtocols => _entitlements.CanUseProProtocols;

    public bool IsEmpty => Items.Count == 0;

    [ObservableProperty]
    private GoalHorizon? _selectedHorizon;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _paywallRequired;

    [ObservableProperty]
    private string? _paywallFeatureKey;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private double _averageHabitStrength;

    [ObservableProperty]
    private int _activeGoalCount;

    partial void OnSelectedHorizonChanged(GoalHorizon? value)
    {
        ApplyFilter();
    }

    public void ClearPaywallPrompt()
    {
        PaywallRequired = false;
        PaywallFeatureKey = null;
        ErrorMessage = null;
    }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        IsLoading = true;
        try
        {
            var today = _days.GetToday();
            var lookbackStart = today.AddDays(-(GoalProgressCalculator.DefaultLookbackDays - 1));

            var activeGoals = await _goals.GetActiveAsync(ct);
            var activeHabits = await _habits.GetAllActiveAsync(ct);
            var habitIds = activeHabits.Select(h => h.Id).ToList();
            var logsByHabit = habitIds.Count > 0
                ? await _logs.GetRangeForHabitsAsync(habitIds, lookbackStart, today, ct)
                : new Dictionary<Guid, IReadOnlyList<DayLog>>();

            var built = new List<GoalCardItem>(activeGoals.Count);
            foreach (var goal in activeGoals)
            {
                var repoMilestones = await _goals.GetMilestonesAsync(goal.Id, ct);
                var milestones = repoMilestones.Count > 0 ? repoMilestones : goal.Milestones;
                var orderedMilestones = milestones.OrderBy(m => m.Position).ToList();
                var linked = activeHabits.Where(h => h.GoalId == goal.Id).ToList();
                var progress = GoalProgressCalculator.ComputeGoalProgress(
                    goal, orderedMilestones, linked, logsByHabit, today, _schedule);

                built.Add(new GoalCardItem(goal, orderedMilestones, linked, progress));
            }

            _allItems = built;
            ActiveGoalCount = activeGoals.Count;
            AverageHabitStrength = Math.Round(
                GoalProgressCalculator.ComputeAverageHabitStrength(activeHabits, logsByHabit, today, _schedule),
                1);

            ApplyFilter();
        }
        finally
        {
            IsLoading = false;
        }
    }

    public async Task<LifeGoal?> CreateGoalAsync(
        string title,
        GoalHorizon horizon = GoalHorizon.Quarter,
        string? description = null,
        string icon = "🎯",
        string colorHex = "#10B981",
        DateOnly? targetDate = null,
        IReadOnlyList<string>? milestoneTitles = null,
        CancellationToken ct = default)
    {
        ClearPaywallPrompt();

        if (string.IsNullOrWhiteSpace(title))
        {
            ErrorMessage = "goals.validation.titleRequired";
            return null;
        }

        var activeCount = await _goals.CountActiveAsync(ct);
        if (activeCount >= _entitlements.MaxActiveGoals)
        {
            PaywallRequired = true;
            PaywallFeatureKey = "limit.goals";
            ErrorMessage = "limit.goals";
            return null;
        }

        var nowUtc = DateTime.UtcNow;
        var goalId = Guid.CreateVersion7();
        var milestones = (milestoneTitles ?? [])
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select((t, idx) => new GoalMilestone(
                Id: Guid.CreateVersion7(),
                GoalId: goalId,
                Title: t.Trim(),
                IsDone: false,
                Position: idx,
                CompletedAtUtc: null))
            .ToList();

        var goal = new LifeGoal
        {
            Id = goalId,
            Title = title.Trim(),
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            Icon = string.IsNullOrWhiteSpace(icon) ? "🎯" : icon.Trim(),
            ColorHex = string.IsNullOrWhiteSpace(colorHex) ? "#10B981" : colorHex.Trim(),
            Horizon = horizon,
            TargetDate = targetDate,
            Status = GoalStatus.Active,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc,
            Milestones = milestones
        };

        await _goals.UpsertAsync(goal, ct);
        foreach (var milestone in milestones)
        {
            await _goals.UpsertMilestoneAsync(milestone, ct);
        }

        await LoadAsync(ct);
        return goal;
    }

    public async Task DeleteGoalAsync(Guid goalId, CancellationToken ct = default)
    {
        ClearPaywallPrompt();
        await _goals.SoftDeleteAsync(goalId, ct);
        await LoadAsync(ct);
    }

    public async Task ToggleMilestoneAsync(GoalMilestone milestone, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(milestone);
        ClearPaywallPrompt();

        var nextDone = !milestone.IsDone;
        var updated = milestone with
        {
            IsDone = nextDone,
            CompletedAtUtc = nextDone ? DateTime.UtcNow : null
        };

        await _goals.UpsertMilestoneAsync(updated, ct);
        await LoadAsync(ct);
    }

    public async Task<GoalMilestone?> AddMilestoneAsync(Guid goalId, string title, CancellationToken ct = default)
    {
        ClearPaywallPrompt();
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var existing = await _goals.GetMilestonesAsync(goalId, ct);
        var nextPos = existing.Count > 0 ? existing.Max(m => m.Position) + 1 : 0;
        var created = new GoalMilestone(
            Id: Guid.CreateVersion7(),
            GoalId: goalId,
            Title: title.Trim(),
            IsDone: false,
            Position: nextPos,
            CompletedAtUtc: null);

        await _goals.UpsertMilestoneAsync(created, ct);
        await LoadAsync(ct);
        return created;
    }

    public async Task<ProtocolInstantiation?> ApplyProtocolAsync(ProtocolPack pack, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ClearPaywallPrompt();

        if (pack.IsPro && !_entitlements.CanUseProProtocols)
        {
            PaywallRequired = true;
            PaywallFeatureKey = "protocols.proOnly";
            ErrorMessage = "protocols.proOnly";
            return null;
        }

        var activeCount = await _goals.CountActiveAsync(ct);
        if (activeCount >= _entitlements.MaxActiveGoals)
        {
            PaywallRequired = true;
            PaywallFeatureKey = "limit.goals";
            ErrorMessage = "limit.goals";
            return null;
        }

        var today = _days.GetToday();
        var instantiation = ProtocolCatalog.Instantiate(pack, today);

        await _goals.UpsertAsync(instantiation.Goal, ct);
        foreach (var milestone in instantiation.Milestones)
        {
            await _goals.UpsertMilestoneAsync(milestone, ct);
        }

        var existingHabits = await _habits.GetAllActiveAsync(ct);
        var lastSortKey = existingHabits.Count > 0
            ? existingHabits.OrderBy(h => h.SortKey, StringComparer.Ordinal).Last().SortKey
            : null;

        foreach (var habit in instantiation.Habits)
        {
            lastSortKey = FractionalIndex.After(lastSortKey);
            habit.SortKey = lastSortKey;
            await _habits.InsertAsync(habit, ct);
        }

        if (_timeBlocks is not null)
        {
            foreach (var block in instantiation.TimeBlocks)
            {
                await _timeBlocks.UpsertAsync(block, ct);
            }
        }

        await LoadAsync(ct);
        return instantiation;
    }

    private void ApplyFilter()
    {
        var filtered = SelectedHorizon is { } horizon
            ? _allItems.Where(i => i.Horizon == horizon)
            : _allItems;

        Items.Clear();
        foreach (var item in filtered)
        {
            Items.Add(item);
        }

        OnPropertyChanged(nameof(IsEmpty));
    }
}
