using HabitGrid.Core.Domain;
using HabitGrid.Core.Services;
using HabitGrid.Platform.Webhook;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.ViewModels;

namespace HabitGrid.WinUI.Services;

/// <summary>
/// Bridges <see cref="LocalWebhookServer"/> requests to habit repositories, check-in orchestration,
/// Free/Pro webhook limits (<see cref="IEntitlements.MaxLocalWebhookHabits"/>), and UI-dispatched ViewModel refresh.
/// </summary>
public sealed class WebhookHabitBridge : IWebhookHabitBridge
{
    private readonly IHabitRepository _habits;
    private readonly IDayLogRepository _logs;
    private readonly IDayProvider _days;
    private readonly CheckInOrchestrator _orchestrator;
    private readonly IEntitlements _entitlements;
    private readonly ISettingsStore _settings;
    private readonly IUiDispatcher _dispatcher;
    private readonly TodayViewModel _todayViewModel;
    private readonly IAppLogger _logger;

    public WebhookHabitBridge(
        IHabitRepository habits,
        IDayLogRepository logs,
        IDayProvider days,
        CheckInOrchestrator orchestrator,
        IEntitlements entitlements,
        ISettingsStore settings,
        IUiDispatcher dispatcher,
        TodayViewModel todayViewModel,
        IAppLogger logger)
    {
        _habits = habits ?? throw new ArgumentNullException(nameof(habits));
        _logs = logs ?? throw new ArgumentNullException(nameof(logs));
        _days = days ?? throw new ArgumentNullException(nameof(days));
        _orchestrator = orchestrator ?? throw new ArgumentNullException(nameof(orchestrator));
        _entitlements = entitlements ?? throw new ArgumentNullException(nameof(entitlements));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _todayViewModel = todayViewModel ?? throw new ArgumentNullException(nameof(todayViewModel));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<IReadOnlyList<WebhookHabitSummary>> GetActiveHabitsAsync(CancellationToken ct = default)
    {
        var active = await _habits.GetAllActiveAsync(ct);
        var today = _days.GetToday();
        var logs = await _logs.GetForDayAsync(today, ct);
        var doneSet = logs
            .Where(l => l.Status == DayStatus.Done)
            .Select(l => l.HabitId)
            .ToHashSet();

        return active
            .Select(h => new WebhookHabitSummary(h.Id.ToString("D"), h.Name, doneSet.Contains(h.Id)))
            .ToList();
    }

    public async Task<WebhookCheckInResult> CheckInAsync(string habitIdOrName, string token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(habitIdOrName))
        {
            return WebhookCheckInResult.BadRequest("Habit id or name is required.");
        }

        var active = await _habits.GetAllActiveAsync(ct);
        var query = habitIdOrName.Trim();
        var habit = Guid.TryParse(query, out var parsedId)
            ? active.FirstOrDefault(h => h.Id == parsedId)
            : active.FirstOrDefault(h => string.Equals(h.Name.Trim(), query, StringComparison.OrdinalIgnoreCase));

        if (habit is null)
        {
            return WebhookCheckInResult.NotFound($"Active habit '{query}' not found.");
        }

        // Free tier allows pinning & triggering at most 1 habit via localhost webhook; Pro unlocks all habits.
        if (_entitlements.MaxLocalWebhookHabits <= 1)
        {
            var pinnedRaw = await _settings.GetAsync(SettingKeys.LocalWebhookPinnedHabitId, ct);
            if (Guid.TryParse(pinnedRaw, out var pinnedId) && active.Any(h => h.Id == pinnedId))
            {
                if (pinnedId != habit.Id)
                {
                    return WebhookCheckInResult.FreeLimitExceeded();
                }
            }
            else
            {
                await _settings.SetAsync(SettingKeys.LocalWebhookPinnedHabitId, habit.Id.ToString("D"), ct);
            }
        }

        var today = _days.GetToday();
        var outcome = await _orchestrator.ToggleAsync(habit.Id, today, ct);
        if (!outcome.Succeeded)
        {
            return WebhookCheckInResult.BadRequest(outcome.ErrorCode ?? "Check-in could not be applied.");
        }

        _dispatcher.Post(() => _ = RefreshTodayAsync());
        var doneToday = outcome.NewLog?.Status == DayStatus.Done;
        return WebhookCheckInResult.Ok(habit.Id.ToString("D"), habit.Name, doneToday);
    }

    private async Task RefreshTodayAsync()
    {
        try
        {
            await _todayViewModel.LoadAsync();
        }
        catch (Exception ex)
        {
            _logger.Error("Webhook TodayViewModel refresh failed", ex);
        }
    }
}
