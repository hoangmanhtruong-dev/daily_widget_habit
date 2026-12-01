using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Planner;
using IDayProvider = HabitGrid.Core.Services.IDayProvider;

namespace HabitGrid.Presentation.ViewModels;

/// <summary>
/// ViewModel cho Studio Hub "Daily Time-Block Planner &amp; Rituals" v6.0:
/// quản lý khung giờ trong ngày, danh sách thói quen &amp; việc nhanh chưa xếp lịch,
/// tự động xếp lịch (PRO) qua <see cref="TimeBlockAutoScheduler"/>, và nghi thức Morning Plan / Evening Shutdown.
/// </summary>
public sealed partial class PlannerViewModel : ObservableObject
{
    private readonly ITimeBlockRepository _timeBlocks;
    private readonly IDailyRitualRepository _rituals;
    private readonly IHabitRepository _habits;
    private readonly IDayProvider _days;
    private readonly IQuickTodoRepository? _todos;
    private readonly IEntitlements _entitlements;
    private readonly IScheduleCalculator _schedule;

    public PlannerViewModel(
        ITimeBlockRepository timeBlocks,
        IDailyRitualRepository rituals,
        IHabitRepository habits,
        IDayProvider days,
        IQuickTodoRepository? todos = null,
        IEntitlements? entitlements = null,
        IScheduleCalculator? schedule = null)
    {
        _timeBlocks = timeBlocks ?? throw new ArgumentNullException(nameof(timeBlocks));
        _rituals = rituals ?? throw new ArgumentNullException(nameof(rituals));
        _habits = habits ?? throw new ArgumentNullException(nameof(habits));
        _days = days ?? throw new ArgumentNullException(nameof(days));
        _todos = todos;
        _entitlements = entitlements ?? new UnlimitedEntitlements();
        _schedule = schedule ?? new ScheduleCalculator();
        _selectedDay = _days.GetToday();
    }

    public ObservableCollection<TimeBlockItem> Blocks { get; } = [];

    public ObservableCollection<Habit> UnscheduledHabits { get; } = [];

    public ObservableCollection<QuickTodo> UnscheduledTodos { get; } = [];

    public bool CanUseUnlimitedTimeBlocks => _entitlements.CanUseUnlimitedTimeBlocks;

    public int DailyBlockLimit => _entitlements.CanUseUnlimitedTimeBlocks
        ? int.MaxValue
        : FreeEntitlements.FreeMaxDailyTimeBlocks;

    [ObservableProperty]
    private DateOnly _selectedDay;

    [ObservableProperty]
    private DailyRitualRecord? _ritual;

    [ObservableProperty]
    private PlannedVsActualSummary _summary = new(0, 0, 0, 0, 0.0);

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _paywallRequired;

    [ObservableProperty]
    private string? _paywallFeatureKey;

    [ObservableProperty]
    private string? _errorMessage;

    public void ClearPaywallPrompt()
    {
        PaywallRequired = false;
        PaywallFeatureKey = null;
        ErrorMessage = null;
    }

    public async Task LoadAsync(DateOnly? day = null, CancellationToken ct = default)
    {
        IsLoading = true;
        try
        {
            var targetDay = day ?? (SelectedDay == default ? _days.GetToday() : SelectedDay);
            SelectedDay = targetDay;

            var blocks = (await _timeBlocks.GetForDayAsync(targetDay, ct))
                .OrderBy(b => b.StartMinute)
                .ThenBy(b => b.EndMinute)
                .ToList();

            Blocks.Clear();
            foreach (var block in blocks)
            {
                Blocks.Add(block);
            }

            Summary = TimeBlockAutoScheduler.ComputePlannedVsActual(blocks);
            Ritual = await _rituals.GetAsync(targetDay, ct);

            var scheduledHabitIds = blocks
                .Where(b => b.HabitId is not null)
                .Select(b => b.HabitId!.Value)
                .ToHashSet();

            var activeHabits = await _habits.GetAllActiveAsync(ct);
            UnscheduledHabits.Clear();
            foreach (var habit in activeHabits)
            {
                if (_schedule.IsScheduled(habit, targetDay) && !scheduledHabitIds.Contains(habit.Id))
                {
                    UnscheduledHabits.Add(habit);
                }
            }

            UnscheduledTodos.Clear();
            if (_todos is not null)
            {
                var scheduledTodoIds = blocks
                    .Where(b => b.TodoId is not null)
                    .Select(b => b.TodoId!.Value)
                    .ToHashSet();

                var dayTodos = await _todos.GetForDayAsync(targetDay, ct);
                foreach (var todo in dayTodos)
                {
                    if (!todo.IsDone && !scheduledTodoIds.Contains(todo.Id))
                    {
                        UnscheduledTodos.Add(todo);
                    }
                }
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    public Task SelectDayAsync(DateOnly day, CancellationToken ct = default) => LoadAsync(day, ct);

    public Task ShiftDayAsync(int deltaDays, CancellationToken ct = default) => LoadAsync(SelectedDay.AddDays(deltaDays), ct);

    public async Task<TimeBlockItem?> AddBlockAsync(
        string title,
        int startMinute,
        int durationMinutes,
        Guid? habitId = null,
        Guid? todoId = null,
        string colorHex = "#10B981",
        CancellationToken ct = default)
    {
        ClearPaywallPrompt();

        if (string.IsNullOrWhiteSpace(title) || durationMinutes <= 0)
        {
            ErrorMessage = "planner.validation.invalidBlock";
            return null;
        }

        var existingForDay = await _timeBlocks.GetForDayAsync(SelectedDay, ct);
        if (!_entitlements.CanUseUnlimitedTimeBlocks && existingForDay.Count >= FreeEntitlements.FreeMaxDailyTimeBlocks)
        {
            PaywallRequired = true;
            PaywallFeatureKey = "limit.timeblocks";
            ErrorMessage = "limit.timeblocks";
            return null;
        }

        var clampedStart = Math.Clamp(startMinute, 0, 1435);
        var clampedDuration = Math.Clamp(durationMinutes, 5, 1440 - clampedStart);

        var block = new TimeBlockItem(
            Id: Guid.CreateVersion7(),
            Day: SelectedDay,
            StartMinute: clampedStart,
            DurationMinutes: clampedDuration,
            Title: title.Trim(),
            HabitId: habitId,
            TodoId: todoId,
            ColorHex: string.IsNullOrWhiteSpace(colorHex) ? "#10B981" : colorHex.Trim(),
            IsDone: false,
            ActualSeconds: 0,
            CreatedAtUtc: DateTime.UtcNow);

        await _timeBlocks.UpsertAsync(block, ct);
        await LoadAsync(SelectedDay, ct);
        return block;
    }

    public async Task<TimeBlockItem?> MoveBlockAsync(
        Guid blockId,
        int newStartMinute,
        int? newDurationMinutes = null,
        CancellationToken ct = default)
    {
        ClearPaywallPrompt();

        var current = Blocks.FirstOrDefault(b => b.Id == blockId)
                      ?? (await _timeBlocks.GetForDayAsync(SelectedDay, ct)).FirstOrDefault(b => b.Id == blockId);
        if (current is null)
        {
            return null;
        }

        var clampedStart = Math.Clamp(newStartMinute, 0, 1435);
        var requestedDuration = newDurationMinutes ?? current.DurationMinutes;
        var clampedDuration = Math.Clamp(requestedDuration, 5, 1440 - clampedStart);

        var updated = current with
        {
            StartMinute = clampedStart,
            DurationMinutes = clampedDuration
        };

        await _timeBlocks.UpsertAsync(updated, ct);
        await LoadAsync(SelectedDay, ct);
        return updated;
    }

    public async Task CompleteBlockAsync(Guid blockId, bool isDone, int? actualSeconds = null, CancellationToken ct = default)
    {
        ClearPaywallPrompt();

        var current = Blocks.FirstOrDefault(b => b.Id == blockId)
                      ?? (await _timeBlocks.GetForDayAsync(SelectedDay, ct)).FirstOrDefault(b => b.Id == blockId);
        if (current is null)
        {
            return;
        }

        var recordedSeconds = actualSeconds ?? (isDone ? Math.Max(current.ActualSeconds, current.PlannedSeconds) : current.ActualSeconds);
        await _timeBlocks.SetDoneAsync(blockId, isDone, Math.Max(0, recordedSeconds), ct);
        await LoadAsync(SelectedDay, ct);
    }

    public async Task DeleteBlockAsync(Guid blockId, CancellationToken ct = default)
    {
        ClearPaywallPrompt();
        await _timeBlocks.DeleteAsync(blockId, ct);
        await LoadAsync(SelectedDay, ct);
    }

    public async Task<IReadOnlyList<TimeBlockItem>> AutoScheduleAsync(CancellationToken ct = default)
    {
        ClearPaywallPrompt();

        if (!_entitlements.CanUseUnlimitedTimeBlocks)
        {
            PaywallRequired = true;
            PaywallFeatureKey = "planner.autoSchedulePro";
            ErrorMessage = "planner.autoSchedulePro";
            return [];
        }

        var existing = await _timeBlocks.GetForDayAsync(SelectedDay, ct);
        var requests = new List<AutoScheduleRequest>();

        foreach (var habit in UnscheduledHabits)
        {
            var duration = habit.DefaultDurationMinutes is > 0
                ? habit.DefaultDurationMinutes.Value
                : (habit.Kind == HabitKind.Duration && habit.EffectiveTarget > 0 ? habit.EffectiveTarget : 30);

            requests.Add(new AutoScheduleRequest(
                Title: habit.Name,
                DurationMinutes: Math.Clamp(duration, 10, 240),
                HabitId: habit.Id,
                TodoId: null,
                ColorHex: string.IsNullOrWhiteSpace(habit.ColorHue) ? "#10B981" : habit.ColorHue,
                PreferredTimeOfDay: habit.TimeOfDay));
        }

        foreach (var todo in UnscheduledTodos)
        {
            requests.Add(new AutoScheduleRequest(
                Title: todo.Title,
                DurationMinutes: 30,
                HabitId: null,
                TodoId: todo.Id,
                ColorHex: "#0EA5E9",
                PreferredTimeOfDay: TimeOfDay.Anytime));
        }

        if (requests.Count == 0)
        {
            return [];
        }

        var scheduled = TimeBlockAutoScheduler.AutoSchedule(SelectedDay, existing, requests);
        foreach (var block in scheduled)
        {
            await _timeBlocks.UpsertAsync(block, ct);
        }

        await LoadAsync(SelectedDay, ct);
        return scheduled;
    }

    public async Task<DailyRitualRecord> SaveMorningPlanAsync(string? highlightText, CancellationToken ct = default)
    {
        ClearPaywallPrompt();

        var existing = await _rituals.GetAsync(SelectedDay, ct);
        var updated = (existing ?? new DailyRitualRecord(SelectedDay)) with
        {
            MorningPlannedAtUtc = DateTime.UtcNow,
            HighlightText = string.IsNullOrWhiteSpace(highlightText) ? null : highlightText.Trim()
        };

        await _rituals.UpsertAsync(updated, ct);
        Ritual = updated;
        return updated;
    }

    public async Task<DailyRitualRecord> SaveEveningShutdownAsync(string? winNote, int? energyRating = null, CancellationToken ct = default)
    {
        ClearPaywallPrompt();

        var existing = await _rituals.GetAsync(SelectedDay, ct);
        var updated = (existing ?? new DailyRitualRecord(SelectedDay)) with
        {
            EveningShutdownAtUtc = DateTime.UtcNow,
            WinNote = string.IsNullOrWhiteSpace(winNote) ? null : winNote.Trim(),
            EnergyRating = energyRating is { } rating ? Math.Clamp(rating, 1, 5) : existing?.EnergyRating
        };

        await _rituals.UpsertAsync(updated, ct);
        Ritual = updated;
        return updated;
    }
}
