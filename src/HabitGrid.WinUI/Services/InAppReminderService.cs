using HabitGrid.Core.Domain;
using HabitGrid.Presentation.Services;
using Microsoft.UI.Dispatching;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using IDayProvider = HabitGrid.Core.Services.IDayProvider;

namespace HabitGrid.WinUI.Services;

/// <summary>
/// Bộ nhắc nhở dự phòng chạy nhẹ trong app chính (kết hợp với WidgetHost):
/// - Gửi Windows Toast đúng giờ nhắc riêng của từng habit (nếu có).
/// - Tự động gửi thông báo nhắc lúc 21:00 nếu streak đang có nguy cơ mất (còn habit chưa hoàn thành).
/// </summary>
public sealed class InAppReminderService : IDisposable
{
    private const string Last21hKey = "reminder.streakRisk21h.lastDay";
    private readonly IHabitRepository _habits;
    private readonly IDayLogRepository _logs;
    private readonly ISettingsStore _settings;
    private readonly IScheduleCalculator _schedule;
    private readonly IDayProvider _days;
    private readonly IAppLogger _logger;
    private readonly HashSet<string> _sentHabitToday = new(StringComparer.Ordinal);
    private DateOnly _trackedDay;
    private DispatcherQueueTimer? _timer;
    private bool _checking;

    public InAppReminderService(
        IHabitRepository habits,
        IDayLogRepository logs,
        ISettingsStore settings,
        IDayProvider days,
        IAppLogger logger,
        IScheduleCalculator? schedule = null)
    {
        _habits = habits;
        _logs = logs;
        _settings = settings;
        _schedule = schedule ?? new ScheduleCalculator();
        _days = days;
        _logger = logger;
    }

    public void Start(DispatcherQueue queue)
    {
        if (_timer is not null) return;
        _timer = queue.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(60);
        _timer.IsRepeating = true;
        _timer.Tick += async (_, _) => await CheckAsync();
        _timer.Start();
    }

    public async Task CheckAsync()
    {
        if (_checking) return;
        _checking = true;
        try
        {
            if (!await ReminderSettingsStore.RemindersEnabledAsync(_settings))
            {
                return;
            }

            var today = _days.GetToday();
            if (_trackedDay != today)
            {
                _trackedDay = today;
                _sentHabitToday.Clear();
            }

            var now = DateTime.Now;
            var active = await _habits.GetAllActiveAsync();
            if (active.Count == 0) return;

            var ids = active.Select(h => h.Id).ToArray();
            var logsByHabit = await _logs.GetAllForHabitsAsync(ids);

            var pendingHabits = new List<Habit>();
            foreach (var h in active)
            {
                if (!_schedule.IsScheduled(h, today)) continue;
                var doneToday = logsByHabit.TryGetValue(h.Id, out var list) && list.Any(l => l.Day == today && l.Status == DayStatus.Done);
                if (!doneToday)
                {
                    pendingHabits.Add(h);
                }
            }

            if (pendingHabits.Count == 0) return;

            // 1. Nhắc theo giờ riêng từng habit (HH:mm)
            var hhmm = $"{now.Hour:D2}:{now.Minute:D2}";
            foreach (var h in pendingHabits)
            {
                if (h.Reminders.Any(r => r.Time.Hour == now.Hour && r.Time.Minute == now.Minute))
                {
                    var key = $"{h.Id:N}:{hhmm}";
                    if (_sentHabitToday.Add(key))
                    {
                        await ShowToastAsync(
                            $"{Ui.IconText(h.Icon.Value)} {h.Name}",
                            Ui.T("reminder.habit.body"),
                            new HabitGrid.Platform.Ipc.ReminderToastPayload(
                                Title: $"{Ui.IconText(h.Icon.Value)} {h.Name}",
                                Body: Ui.T("reminder.habit.body"),
                                ActionIdsCsv: h.Id.ToString(),
                                Day: today.ToString("yyyy-MM-dd"),
                                Kind: nameof(HabitGrid.Core.Domain.Reminders.ToastKind.Reminder),
                                CanPlusOne: h.Kind == HabitKind.Count,
                                CanSkip: true,
                                IsStreakRescue: false));
                    }
                }
            }

            // 2. Nhắc tự động lúc 21:00 nếu streak sắp mất
            if (now.Hour >= 21)
            {
                var cfg = await ReminderSettingsStore.LoadAsync(_settings);
                if (!cfg.StreakRescue) return;

                var todayStr = today.ToString("yyyy-MM-dd");
                if (await _settings.GetAsync(Last21hKey) == todayStr) return;

                await _settings.SetAsync(Last21hKey, todayStr);
                var title = Ui.T("reminder.streak21h.title");
                var body = Ui.Loc.Format("reminder.streak21h.body", pendingHabits.Count);
                await ShowToastAsync(
                    title,
                    body,
                    new HabitGrid.Platform.Ipc.ReminderToastPayload(
                        Title: title,
                        Body: body,
                        ActionIdsCsv: string.Join(',', pendingHabits.Select(h => h.Id)),
                        Day: todayStr,
                        Kind: nameof(HabitGrid.Core.Domain.Reminders.ToastKind.StreakRescue),
                        CanPlusOne: pendingHabits.Count == 1 && pendingHabits[0].Kind == HabitKind.Count,
                        CanSkip: pendingHabits.Count == 1,
                        IsStreakRescue: true));
            }
        }
        catch (Exception ex)
        {
            _logger.Error("InAppReminderService check failed", ex);
        }
        finally
        {
            _checking = false;
        }
    }

    private async Task ShowToastAsync(string title, string body, HabitGrid.Platform.Ipc.ReminderToastPayload customPayload)
    {
        try
        {
            if (HostLink.IsRunning() && await HostLink.NotifyReminderToastAsync(customPayload))
            {
                return;
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Failed to dispatch Graphite corner notification via WidgetHost", ex);
        }

        try
        {
            var toast = new AppNotificationBuilder()
                .AddText(title)
                .AddText(body)
                .BuildNotification();
            AppNotificationManager.Default.Show(toast);
        }
        catch (Exception ex)
        {
            _logger.Error("Failed to show Windows Toast fallback", ex);
        }
    }

    public void Dispose()
    {
        _timer?.Stop();
        _timer = null;
    }
}
