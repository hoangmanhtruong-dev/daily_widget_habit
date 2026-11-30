using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using CommunityToolkit.WinUI.Notifications;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Services;
using HabitGrid.Data;
using HabitGrid.Data.V3;
using HabitGrid.Platform.Desktop;
using HabitGrid.Platform.Ipc;
using HabitGrid.Platform.Security;
using HabitGrid.Presentation.Services;
using HabitGrid.UI.Widgets;
using V1 = HabitGrid.Core.Models;

namespace HabitGrid.WidgetHost;

/// <summary>
/// Quản lý các widget ghim desktop: đọc CSDL v6, dựng/làm mới cửa sổ, ghi check-in qua cùng repository với app chính.
/// Nhận tín hiệu tức thì (<10ms) qua Named Pipe IPC (<see cref="HabitGridIpcChannel"/>) và chạy timer 60s thuần RAM khi nghỉ.
/// </summary>
public sealed partial class WidgetController : IDisposable
{
    public const int MaxWidgets = 3;

    private readonly HabitGridDatabase _database;
    private readonly HabitRepository _habits;
    private readonly DayLogRepository _logs;
    private readonly SettingsStore _settings;
    private readonly CheckInService _checkIn;
    private readonly DynamicDayProvider _dayProvider = new();
    private readonly IScreenProvider _screen = new WindowsScreenProvider();
    private readonly DesktopHostService _desktop;
    private readonly PaletteGenerator _palette = new();
    private readonly Dictionary<Guid, (WidgetWindow Window, WidgetViewModel Model)> _widgets = [];
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(60) };
    private HabitGridIpcChannel? _ipcServer;
    private HabitGridIpcChannel? _winUiIpcClient;
    private DpapiIntegrityStore? _integrity;
    private Dispatcher? _dispatcher;
    private DateOnly _today;
    private bool _refreshing;
    private bool _visible = true;
    private bool _discreet;
    private bool _appliedDiscreet;
    private TimeOfDay _lastTimeOfDaySlot = TimeOfDayWidgetWindow.SlotFor(DateTime.Now);
    private readonly QuickCheckInModel _quick;
    private readonly WidgetAudio _audio;
    private readonly CornerToastManager _cornerToasts = new();
    private TodayListWindow? _todayList;
    private HotKey? _hotKey;
    private HotKey? _focusHotKey;
    private ShellEvents? _shell;
    private readonly AutoStart _autoStart = new("HabitGridWidgets");
    private bool _rebuildRequested;
    private bool _replaceRequested;
    private bool _needsRepin;
    private int _pinRetries;
    private DateTime _rebuildNotBefore = DateTime.MinValue;

    public WidgetController(HabitGridDatabase database)
    {
        _database = database;
        var clock = new HlcClock(Environment.MachineName + ":widgets");
        var bus = new DataChangeBus();
        _habits = new HabitRepository(database, clock, bus);
        _logs = new DayLogRepository(database, clock, bus);
        _settings = new SettingsStore(database);
        _checkIn = new CheckInService(_logs, _settings);
        _quick = new QuickCheckInModel(_habits, _logs, settings: _settings, quickTodos: new QuickTodoRepository(database, clock, bus));
        _audio = new WidgetAudio(_settings);
        _desktop = new DesktopHostService(_screen);
        _timer.Tick += async (_, _) => await OnMinuteTickAsync();

        Toasts = new ToastScheduler(_habits, _logs, _settings);
        var focusService = new FocusService(_habits, _logs, new FocusRepository(database, clock, bus), _dayProvider, _settings);
        FocusService = focusService;
        Focus = new FocusController(focusService, _settings);
        Focus.Completed += async (_, _) =>
        {
            _audio.Play(SoundCueKind.Celebrate);
            await RefreshAsync();
            _ = NotifyWinUiAsync(IpcMessageKinds.DataChanged);
        };
    }

    private string EffectiveDataDir => !string.IsNullOrWhiteSpace(DataDir)
        ? DataDir!
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HabitGrid");

    private DpapiIntegrityStore IntegrityStore => _integrity ??= new DpapiIntegrityStore(EffectiveDataDir);

    /// <summary>Gọi khi App chính gửi lệnh <see cref="IpcMessageKinds.ShutdownForErase"/> để giải phóng khóa SQLite.</summary>
    public Action? ShutdownRequested { get; init; }

    /// <summary>Trạng thái Discreet Mode hiện tại (ẩn tên thói quen nhạy cảm trên màn hình nền).</summary>
    public bool IsDiscreet => _discreet;

    /// <summary>Áp dụng ngay chế độ chỉnh sửa (kéo thả) cho toàn bộ widget mà không cần chờ timer.</summary>
    public void ApplyEditMode(bool edit)
    {
        _editApplied = edit;

        foreach (var (window, _) in _widgets.Values)
        {
            window.SetEditMode(edit);
        }

        if (_todayList is not null)
        {
            _todayList.EditMode = edit;
        }

        if (_momentWidget is not null)
        {
            _momentWidget.EditMode = edit;
        }

        foreach (var extra in _extras.Values)
        {
            extra.EditMode = edit;
        }

        if (_timeOfDayWidget is not null)
        {
            _timeOfDayWidget.EditMode = edit;
        }

        if (_momentumWidget is not null)
        {
            _momentumWidget.EditMode = edit;
        }

        if (_hub is not null)
        {
            _hub.EditMode = edit;
        }
    }

    /// <summary>Bật/tắt nhanh chế độ Kín đáo từ khay hệ thống, lưu CSDL và báo sang App chính qua IPC.</summary>
    public async Task ToggleDiscreetModeAsync()
    {
        _discreet = !_discreet;
        await _settings.SetAsync(SettingKeys.DiscreetMode, _discreet ? "1" : "0");
        await RefreshAsync();
        _ = NotifyWinUiAsync(IpcMessageKinds.DiscreetChanged, _discreet ? "1" : "0");
    }

    private Task NotifyWinUiAsync(string kind, string? payload = null) =>
        _winUiIpcClient?.SendAsync(kind, payload) ?? Task.CompletedTask;

    /// <summary>Lịch toast nhắc nhở (SPEC-V2-09 §1).</summary>
    public ToastScheduler Toasts { get; }

    /// <summary>Bộ hẹn giờ Focus (SPEC-V2-09 §2).</summary>
    public FocusController Focus { get; }

    public FocusService FocusService { get; }

    public FocusWindow? FocusWindow { get; private set; }

    /// <summary>Phím tắt Focus đã đăng ký (Win+Alt+F hoặc Ctrl+Alt+F); null nếu tắt hoặc bị chiếm.</summary>
    public string? FocusHotKeyDescription => _focusHotKey?.Description;

    /// <summary>Mở app chính (nút "Mở HabitGrid" trên toast).</summary>
    public Action? OpenMainApp { get; init; }

    public IReadOnlyCollection<WidgetWindow> Windows => _widgets.Values.Select(w => w.Window).ToList();

    public IReadOnlyCollection<WidgetViewModel> Models => _widgets.Values.Select(w => w.Model).ToList();

    public DateOnly Today => _today;

    public TodayListWindow? TodayList => _todayList;

    public QuickCheckInWindow? QuickWindow { get; private set; }

    /// <summary>Phím tắt Quick check-in đã đăng ký được (Win+Alt+H hoặc Ctrl+Alt+H); null nếu bị chiếm.</summary>
    public string? HotKeyDescription => _hotKey?.Description;

    /// <summary>Nguồn trạng thái "chế độ sắp xếp" (menu khay); đọc mỗi nhịp làm mới.</summary>
    public Func<bool>? EditMode { get; init; }

    private bool _editApplied;

    public async Task StartAsync()
    {
        _dispatcher = Dispatcher.CurrentDispatcher;

        if (!HostText.LockedForShots)
        {
            var savedLang = await _settings.GetAsync(HabitGrid.Core.Domain.SettingKeys.Language);
            if (!string.IsNullOrWhiteSpace(savedLang))
            {
                HostText.SetLanguage(savedLang);
            }
        }

        await ReloadDayStartHourAsync();
        _discreet = await _settings.GetAsync(SettingKeys.DiscreetMode) == "1";
        _appliedDiscreet = _discreet;

        await _audio.ReloadAsync();

        await ApplyPlacementAsync(initial: true);
        await ApplyLayoutModeAsync(initial: true);
        await ApplyPinChoiceAsync(initial: true);
        await ApplyGlassAsync(initial: true);
        _today = CurrentDay();
        await _quick.LoadAsync(_today);
        await CreateAuxiliaryWindowsAsync();
        await RefreshAsync();

        _shell = new ShellEvents();
        _shell.ExplorerRestarted += (_, _) =>
        {
            // Explorer vừa dựng lại WorkerW; chờ vài giây cho xong rồi dựng lại toàn bộ widget (cái cũ đã bị hủy cùng WorkerW).
            _rebuildRequested = true;
            _rebuildNotBefore = DateTime.UtcNow.AddSeconds(2);
            _ = _dispatcher?.InvokeAsync(async () =>
            {
                await Task.Delay(2100);
                if (_rebuildRequested)
                {
                    await RebuildAllAsync();
                }
            });
        };
        _shell.DisplayChanged += (_, _) =>
        {
            _replaceRequested = true;
            _ = _dispatcher?.InvokeAsync(ReplaceAllAsync);
        };
        await ApplyAutoStartAsync();

        await Focus.LoadAsync();
        FocusWindow = new FocusWindow(Focus, () => FocusService.CandidatesAsync());
        FocusWindow.ApplyTheme(IsSystemDark());

        if (Focus.Timer is { Phase: HabitGrid.Core.Domain.Focus.FocusPhase.Work })
        {
            // Đang có phiên dở (WidgetHost vừa khởi động lại): hiện lại mini-player.
            await FocusWindow.PresentAsync();
        }

        await ApplyHotKeysAsync();
        await Toasts.ReplanAsync(DateTime.Now);
        await SyncMomentWidgetAsync();
        await SyncExtraWidgetsAsync();

        // Kênh Named Pipe IPC nhận lệnh tức thì (<10ms) từ HabitGrid.WinUI, thay thế polling SQLite 2 giây.
        _ipcServer = new HabitGridIpcChannel(EffectiveDataDir);
        _ipcServer.StartListening(OnIpcMessage);
        _winUiIpcClient = new HabitGridIpcChannel(EffectiveDataDir + "|winui");

        _timer.Start();
        StartFullscreenWatch();
    }

    private async Task ReloadDayStartHourAsync(string? overridePayload = null)
    {
        var raw = !string.IsNullOrWhiteSpace(overridePayload)
            ? overridePayload
            : await _settings.GetAsync(SettingKeys.DayStartHour);
        var hour = int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : 0;
        _dayProvider.UpdateDayStartHour(hour);
    }

    private void OnIpcMessage(IpcMessage message)
    {
        var dispatcher = _dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted)
        {
            return;
        }

        _ = dispatcher.InvokeAsync(async () =>
        {
            try
            {
                await HandleIpcMessageAsync(message);
            }
            catch (Exception ex)
            {
                HostLog.Error($"IPC handle failed ({message.Kind})", ex);
            }
        });
    }

    private async Task HandleIpcMessageAsync(IpcMessage message)
    {
        switch (message.Kind)
        {
            case IpcMessageKinds.DataChanged:
                await RefreshAsync();
                break;

            case IpcMessageKinds.FocusSync:
                if (!string.IsNullOrWhiteSpace(message.Payload))
                {
                    await ExecuteHostCommandAsync(message.Payload);
                }
                else
                {
                    await ProcessHostCommandAsync();
                    await Focus.LoadAsync();
                }

                await RefreshAsync();
                break;

            case IpcMessageKinds.ThemeOrLanguageChanged:
                await ApplyAutoStartAsync();
                await ApplyHotKeysAsync();
                await ApplyPlacementAsync(initial: false);
                await ApplyLayoutModeAsync(initial: false);
                await ApplyPinChoiceAsync(initial: false);
                await ApplyGlassAsync(initial: false);
                await RefreshAsync();
                break;

            case IpcMessageKinds.DayStartChanged:
                await ReloadDayStartHourAsync(message.Payload);
                await RefreshAsync();
                break;

            case IpcMessageKinds.DiscreetChanged:
                _discreet = !string.IsNullOrWhiteSpace(message.Payload)
                    ? message.Payload == "1"
                    : await _settings.GetAsync(SettingKeys.DiscreetMode) == "1";
                await RefreshAsync();
                break;

            case IpcMessageKinds.ReminderToast:
                if (!string.IsNullOrWhiteSpace(message.Payload))
                {
                    var payload = System.Text.Json.JsonSerializer.Deserialize<ReminderToastPayload>(message.Payload);
                    if (payload is not null)
                    {
                        ShowCornerToast(payload);
                    }
                }
                break;

            case IpcMessageKinds.ShutdownForErase:
                HostLog.Info("Received ShutdownForErase IPC; shutting down cleanly.");
                ShutdownRequested?.Invoke();
                break;
        }
    }

    /// <summary>Giả lập Explorer khởi động lại (tự kiểm tra trên CI): coi như nhận được TaskbarCreated.</summary>
    public void SimulateExplorerRestart() => _rebuildRequested = true;

    public void ToggleVisibility()
    {
        _visible = !_visible;
        ApplyVisibility();
    }

    /// <summary>Ghim lại mọi widget; trả về true nếu tất cả ghim đúng lớp desktop (không phải dự phòng).</summary>
    public bool ReattachAll()
    {
        var ok = true;

        foreach (var (window, _) in _widgets.Values)
        {
            ok &= !window.ApplyPinning(DesktopPinningMode.DesktopLevel).UsedFallback;
        }

        if (_todayList is not null)
        {
            ok &= !_todayList.Pin(_desktop, DesktopPinningMode.DesktopLevel).UsedFallback;
        }

        if (_momentWidget is not null)
        {
            ok &= !_momentWidget.Pin(_desktop, DesktopPinningMode.DesktopLevel).UsedFallback;
        }

        ok &= ReattachExtras();

        _needsRepin = !ok;
        return ok;
    }

    /// <summary>Số cửa sổ widget còn sống trên tổng số đang quản lý (gồm Today List).</summary>
    public (int Alive, int Total) WindowHealth()
    {
        var handles = _widgets.Values.Select(w => new WindowInteropHelper(w.Window).Handle).ToList();

        if (_todayList is not null)
        {
            handles.Add(new WindowInteropHelper(_todayList).Handle);
        }

        return (handles.Count(h => h != IntPtr.Zero && IsWindow(h)), handles.Count);
    }

    /// <summary>Mọi widget lưới đều là cửa sổ con của lớp desktop (WorkerW/Progman).</summary>
    public bool AllPinnedToDesktop() =>
        _widgets.Values.Select(w => new WindowInteropHelper(w.Window).Handle)
            .All(h => h != IntPtr.Zero && GetParent(h) != IntPtr.Zero);

    /// <summary>Dựng lại toàn bộ widget từ đầu: dùng khi Explorer khởi động lại làm các cửa sổ con bị hủy.</summary>
    public async Task RebuildAllAsync()
    {
        _rebuildRequested = false;

        foreach (var (window, _) in _widgets.Values)
        {
            TryClose(window);
        }

        _widgets.Clear();

        if (_todayList is not null)
        {
            TryClose(_todayList);
            _todayList = null;
        }

        ResetMomentWidget();
        ResetExtras();
        await CreateTodayListAsync();
        await RefreshAsync();
        await SyncMomentWidgetAsync();
        _pinRetries = 0;
        ReattachAll();
    }

    private static void TryClose(System.Windows.Window window)
    {
        try
        {
            window.Close();
        }
        catch (Exception)
        {
            // Cửa sổ đã bị hủy cùng Explorer.
        }
    }

    /// <summary>Đưa widget ngoài vùng nhìn thấy (rút màn hình phụ) về màn hình chính; cắm lại thì về vị trí đã lưu.</summary>
    private async Task ReplaceAllAsync()
    {
        _replaceRequested = false;

        foreach (var (habitId, entry) in _widgets.ToList())
        {
            var saved = await LoadPositionAsync(PositionKey(habitId));
            var window = entry.Window;
            var handle = new WindowInteropHelper(window).Handle;

            if (saved?.Split(',') is [var left, var top] && int.TryParse(left, out var l) && int.TryParse(top, out var t) && IsPointVisible(l, t))
            {
                window.SetScreenPosition(l, t);
            }
            else if (!IsOnAnyScreen(handle))
            {
                window.SetScreenPosition(60, 80);
            }
        }

        await RepositionExtrasAsync();

        if (_todayList is { } list)
        {
            var saved = await _settings.GetAsync(TodayListKey);

            if (saved?.Split(',') is [var left, var top] && double.TryParse(left, CultureInfo.InvariantCulture, out var l) && double.TryParse(top, CultureInfo.InvariantCulture, out var t) && IsPointVisible((int)l, (int)t))
            {
                list.Left = l;
                list.Top = t;
            }
            else if (!IsOnAnyScreen(new WindowInteropHelper(list).Handle))
            {
                var slot = await DefaultSlotAsync("today");
                list.Left = slot.Left;
                list.Top = slot.Top;
            }
        }
    }

    /// <summary>Khớp <c>TaskId</c> trong AppxManifest.WinUI.xml.</summary>
    public const string PackagedStartupTaskId = "HabitGridWidgetsStartup";

    private async Task ApplyAutoStartAsync()
    {
        try
        {
            // Mặc định bật; cài đặt "widgets.autostart" = "0" (do app chính ghi) thì gỡ.
            var enabled = await _settings.GetAsync("widgets.autostart") != "0";

            // Trong gói MSIX: dùng StartupTask của gói (khóa Run trỏ vào WindowsApps sẽ chạy KHÔNG có danh tính gói và đọc nhầm CSDL).
            if (HabitGrid.Core.Services.PackageIdentity.IsPackaged)
            {
                var task = await global::Windows.ApplicationModel.StartupTask.GetAsync(PackagedStartupTaskId);

                if (enabled && task.State == global::Windows.ApplicationModel.StartupTaskState.Disabled)
                {
                    await task.RequestEnableAsync();
                }
                else if (!enabled && task.State == global::Windows.ApplicationModel.StartupTaskState.Enabled)
                {
                    task.Disable();
                }

                return;
            }

            var exe = Environment.ProcessPath;

            if (exe is not null)
            {
                _autoStart.Apply(enabled, exe);
            }
        }
        catch (Exception)
        {
            // Đăng ký khởi động là tiện ích, không được làm hỏng widget.
        }
    }

    private static bool IsOnAnyScreen(IntPtr hwnd) =>
        hwnd != IntPtr.Zero && GetWindowRect(hwnd, out var rect) && MonitorFromRect(ref rect, 0) != IntPtr.Zero;

    private static bool IsPointVisible(int x, int y)
    {
        var rect = new NativeRect { Left = x, Top = y, Right = x + 40, Bottom = y + 40 };
        return MonitorFromRect(ref rect, 0) != IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetParent(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect rect);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromRect(ref NativeRect rect, uint flags);

    public void Dispose()
    {
        _timer.Stop();
        _fullscreenTimer.Stop();
        _ipcServer?.Dispose();
        _winUiIpcClient?.Dispose();
        _shell?.Dispose();
        _hotKey?.Dispose();
        _focusHotKey?.Dispose();
        _cornerToasts.Dispose();
        Focus.Dispose();
        FocusWindow?.Close();
        _todayList?.Close();
        _momentWidget?.Close();
        ResetExtras();
        QuickWindow?.Close();

        foreach (var (window, _) in _widgets.Values)
        {
            window.Close();
        }

        _widgets.Clear();
    }

    /// <summary>Gọi khi cần làm mới ngay (sau check-in, sau khi thức dậy từ sleep).</summary>
    public async Task RefreshAsync()
    {
        if (_refreshing)
        {
            return;
        }

        _refreshing = true;

        try
        {
            await ReloadDayStartHourAsync();
            _discreet = await _settings.GetAsync(SettingKeys.DiscreetMode) == "1";
            var discreetChanged = _discreet != _appliedDiscreet;
            _appliedDiscreet = _discreet;

            var today = CurrentDay();
            var dayChanged = today != _today;
            _today = today;

            // Free: một widget lưới; Pro: tối đa ba (WidgetRules).
            // Chế độ Hub không có widget lưới riêng.
            var maxGrids = LayoutMode == HabitGrid.Core.Domain.Widgets.WidgetLayoutMode.Hub ? 0 : HabitGrid.Core.Domain.Widgets.WidgetRules.MaxGrids(await IsPlusAsync());
            var habits = (await _habits.GetAllActiveAsync())
                .Where(h => h.Kind != HabitKind.Quit)
                .OrderBy(h => h.SortKey, StringComparer.Ordinal)
                .Take(Math.Min(MaxWidgets, maxGrids))
                .ToList();

            foreach (var stale in _widgets.Keys.Where(id => habits.All(h => h.Id != id)).ToList())
            {
                _widgets[stale].Window.Close();
                _widgets.Remove(stale);
            }

            var dark = IsSystemDark();
            _cornerToasts.ApplyTheme(dark);
            await _audio.ReloadAsync();
            if (!HostText.LockedForShots)
            {
                var savedLang = await _settings.GetAsync(SettingKeys.Language);
                if (!string.IsNullOrWhiteSpace(savedLang))
                {
                    HostText.SetLanguage(savedLang);
                }
            }

            await _quick.LoadAsync(today);
            if (_todayList is not null)
            {
                var buddyData = await Data().BuddyAsync();
                _todayList.CurrentStreak = buddyData.Streak;
                _todayList.GlobalDiscreet = _discreet;
                _todayList.ApplyTheme(dark);
            }

            FocusWindow?.ApplyTheme(dark);
            if (QuickWindow is not null)
            {
                QuickWindow.GlobalDiscreet = _discreet;
                QuickWindow.ApplyTheme(dark);
                QuickWindow.Refresh();
            }

            // Truy vấn theo lô thay cho vòng lặp N+1 GetAllForHabitAsync.
            var habitIds = habits.Select(h => h.Id).ToList();
            var logsByHabit = habitIds.Count > 0
                ? await _logs.GetRangeForHabitsAsync(habitIds, today.AddDays(-370), today)
                : new Dictionary<Guid, IReadOnlyList<DayLog>>();

            for (var index = 0; index < habits.Count; index++)
            {
                var habit = habits[index];
                var logs = logsByHabit.TryGetValue(habit.Id, out var list) ? list : [];
                var values = WidgetMapper.ToValues(habit, logs);

                if (_widgets.TryGetValue(habit.Id, out var existing))
                {
                    if (!dayChanged && !discreetChanged)
                    {
                        existing.Model.UpdateValues(values);
                        continue;
                    }

                    existing.Window.Close();
                }

                await CreateAsync(habit, values, dark, index);
            }

            // Dữ liệu đổi (check-in, sửa thói quen, qua ngày): lập lại lịch nhắc; xong trước giờ nhắc thì toast bị gỡ.
            await Toasts.ReplanAsync(DateTime.Now);

            // Check-in/đổi dữ liệu: widget Pro & Moments cũng phải cập nhật ngay.
            await SyncMomentWidgetAsync();
            await SyncExtraWidgetsAsync();
        }
        finally
        {
            _refreshing = false;
        }
    }

    /// <summary>Thao tác từ Today List/Quick check-in/Hub: delta 0 = bật-tắt/đếm +1, khác 0 = tăng/giảm.</summary>
    public async Task ActAsync(QuickItem item, int delta)
    {
        var wasAllDone = _quick.DueCount > 0 && _quick.DoneCount == _quick.DueCount;
        var wasDone = item.IsDone;

        if (delta == 0)
        {
            await _quick.ToggleAsync(item);
        }
        else
        {
            await _quick.AdjustAsync(item, delta);
        }

        await RefreshAsync();
        _ = NotifyWinUiAsync(IpcMessageKinds.DataChanged);

        var nowAllDone = _quick.DueCount > 0 && _quick.DoneCount == _quick.DueCount;
        if (!wasAllDone && nowAllDone)
        {
            _audio.Play(SoundCueKind.Celebrate);
        }
        else if (delta < 0 || (delta == 0 && wasDone && !item.IsNumeric))
        {
            _audio.Play(SoundCueKind.Pop);
        }
        else if (item.IsNumeric)
        {
            _audio.Play(SoundCueKind.Increment);
        }
        else
        {
            _audio.Play(SoundCueKind.CheckIn);
        }
    }

    private async Task CreateTodayListAsync()
    {
        if (LayoutMode == HabitGrid.Core.Domain.Widgets.WidgetLayoutMode.Hub)
        {
            return;
        }

        var list = new TodayListWindow(_quick, ActAsync);
        _todayList = list;
        list.ApplyTheme(IsSystemDark());
        list.Show();
        list.Moved += async (_, _) =>
            await _settings.SetAsync(TodayListKey, string.Create(CultureInfo.InvariantCulture, $"{(int)list.Left},{(int)list.Top}"));

        var saved = await _settings.GetAsync(TodayListKey);

        if (saved?.Split(',') is [var left, var top] && double.TryParse(left, CultureInfo.InvariantCulture, out var l) && double.TryParse(top, CultureInfo.InvariantCulture, out var t))
        {
            list.Left = l;
            list.Top = t;
        }
        else
        {
            var slot = await DefaultSlotAsync("today");
            list.Left = slot.Left;
            list.Top = slot.Top;
        }

        if (list.Pin(_desktop, DesktopPinningMode.DesktopLevel).UsedFallback)
        {
            _needsRepin = true;
        }
        else
        {
            await _settings.SetAsync("flag.widget_pinned", "1");
        }
    }

    private async Task CreateAuxiliaryWindowsAsync()
    {
        await CreateTodayListAsync();

        QuickWindow = new QuickCheckInWindow(_quick, day => _quick.LoadAsync(day), async (item, delta) =>
        {
            await ActAsync(item, delta);
            await _settings.SetAsync("flag.quick_checkin_used", "1");
        });
        QuickWindow.ApplyTheme(IsSystemDark());
        QuickWindow.Prewarm();
    }

    /// <summary>Đăng ký/gỡ phím tắt toàn cục theo cài đặt (tắt được trong Cài đặt của app chính).</summary>
    private async Task ApplyHotKeysAsync()
    {
        var quick = await _settings.GetAsync(ReminderSettingsStore.QuickHotKeyEnabledKey) != "0";
        var focus = await _settings.GetAsync(ReminderSettingsStore.FocusHotKeyEnabledKey) != "0";

        if (quick && _hotKey is null)
        {
            _hotKey = new HotKey('H');
            _hotKey.Pressed += async (_, _) =>
            {
                try
                {
                    if (QuickWindow is not null)
                    {
                        await QuickWindow.PresentAsync(CurrentDay());
                    }
                }
                catch (Exception)
                {
                    // Không để lỗi hiển thị làm sập tiến trình nền.
                }
            };
        }
        else if (!quick && _hotKey is not null)
        {
            _hotKey.Dispose();
            _hotKey = null;
        }

        if (focus && _focusHotKey is null)
        {
            _focusHotKey = new HotKey('F');
            _focusHotKey.Pressed += async (_, _) => await ToggleFocusAsync();
        }
        else if (!focus && _focusHotKey is not null)
        {
            _focusHotKey.Dispose();
            _focusHotKey = null;
        }

        await _settings.SetAsync("hotkey.quick.registered", _hotKey?.Description ?? string.Empty);
        await _settings.SetAsync("hotkey.focus.registered", _focusHotKey?.Description ?? string.Empty);
    }

    /// <summary>Win+Alt+F: hiện mini-player và bắt đầu/tạm dừng/tiếp tục.</summary>
    public async Task ToggleFocusAsync()
    {
        try
        {
            await Focus.ToggleAsync();

            if (FocusWindow is not null)
            {
                await FocusWindow.PresentAsync();
            }
        }
        catch (Exception)
        {
            // Không để lỗi Focus làm sập tiến trình nền.
        }
    }

    /// <summary>Nút bấm trên toast (kể cả khi Windows vừa khởi động WidgetHost chỉ để xử lý nút).</summary>
    public async Task HandleToastAsync(ToastArguments args)
    {
        if (await Toasts.HandleAsync(args, OpenMainApp))
        {
            await RefreshAsync();
        _ = NotifyWinUiAsync(IpcMessageKinds.DataChanged);
        }
    }

    public Task OnSuspendAsync() => Focus.OnSuspendAsync();

    public async Task OnResumeAsync()
    {
        await RefreshAsync();

        if (Focus.PausedBySleep && FocusWindow is not null)
        {
            await FocusWindow.PresentAsync();
        }
    }

    /// <summary>Lệnh dự phòng từ bảng settings (tương thích ngược): đọc rồi xóa.</summary>
    private async Task ProcessHostCommandAsync()
    {
        var command = await _settings.GetAsync(ReminderSettingsStore.HostCommandKey);

        if (string.IsNullOrWhiteSpace(command))
        {
            return;
        }

        await _settings.RemoveAsync(ReminderSettingsStore.HostCommandKey);
        await ExecuteHostCommandAsync(command);
    }

    private async Task ExecuteHostCommandAsync(string command)
    {
        var parts = command.Split('|');

        switch (parts[0])
        {
            case "focus.start":
                Guid? habit = parts.Length > 1 && Guid.TryParse(parts[1], out var id) ? id : null;
                int? minutes = parts.Length > 2 && int.TryParse(parts[2], CultureInfo.InvariantCulture, out var m) ? m : null;
                // Trường tùy chọn thêm từ trang Focus của app: chế độ (tên enum) và số phút nghỉ.
                HabitGrid.Core.Domain.Focus.FocusMode? mode = parts.Length > 3 && Enum.TryParse<HabitGrid.Core.Domain.Focus.FocusMode>(parts[3], ignoreCase: true, out var fm) ? fm : null;
                int? breakMinutes = parts.Length > 4 && int.TryParse(parts[4], CultureInfo.InvariantCulture, out var bm) && bm is >= 0 and <= 120 ? bm : null;
                await Focus.StartAsync(mode: mode, minutes: minutes, habitId: habit, keepHabit: false, breakMinutes: breakMinutes);

                if (FocusWindow is not null)
                {
                    await FocusWindow.PresentAsync();
                }

                break;
            case "focus.toggle":
                await ToggleFocusAsync();
                break;
            case "focus.stop":
                await Focus.StopAsync();
                break;
            case "focus.show":
                if (FocusWindow is not null)
                {
                    await FocusWindow.PresentAsync();
                }

                break;
            case "quick.show":
                if (QuickWindow is not null)
                {
                    await QuickWindow.PresentAsync(CurrentDay());
                }

                break;
        }
    }

    private const string TodayListKey = "widget.pos.todaylist";

    /// <summary>Check-in một ngày rồi làm mới. Dùng cho widget bấm ô.</summary>
    public async Task CheckInAsync(Guid habitId, DateOnly day)
    {
        await _checkIn.ToggleAsync(habitId, day);
        await RefreshAsync();
        _ = NotifyWinUiAsync(IpcMessageKinds.DataChanged);
    }

    private async Task CreateAsync(Habit habit, Dictionary<DateOnly, int> values, bool dark, int index)
    {
        var shades = _palette.GenerateFromHex(habit.ColorHue, dark);
        var model = new WidgetViewModel(WidgetMapper.ToWidgetHabit(habit, _discreet), values, shades, _today, V1.WidgetSize.Small, dark);
        var window = new WidgetWindow(_screen);

        window.Bind(model);
        window.UseDesktopHost(_desktop);
        window.ApplyThemeColors(dark);
        window.Show();

        model.MarkRequested += async (_, day) => await CheckInAsync(habit.Id, day);
        model.CloseRequested += (_, _) => window.Hide();
        window.PositionChanged += async (_, args) =>
            await SavePositionAsync(PositionKey(habit.Id), string.Create(CultureInfo.InvariantCulture, $"{args.Left},{args.Top}"));

        var saved = await LoadPositionAsync(PositionKey(habit.Id));

        if (saved?.Split(',') is [var left, var top] && int.TryParse(left, out var l) && int.TryParse(top, out var t))
        {
            window.SetScreenPosition(l, t);
        }
        else
        {
            var slot = await DefaultSlotAsync("grid" + index);
            var scale = System.Windows.Media.VisualTreeHelper.GetDpi(window).DpiScaleX;
            window.SetScreenPosition((int)Math.Round(slot.Left * scale), (int)Math.Round(slot.Top * scale));
        }

        if (window.ApplyPinning(DesktopPinningMode.DesktopLevel).UsedFallback)
        {
            _needsRepin = true;
        }

        _widgets[habit.Id] = (window, model);
    }

    private static string PositionKey(Guid id) => "widget.pos." + id.ToString("N");

    /// <summary>
    /// Nhịp 60 giây thuần RAM (0 truy vấn SQLite khi nghỉ): chỉ kiểm tra mốc chuyển ngày logic,
    /// khung giờ Time-of-Day, nhắc nhở đã lên lịch trên RAM, sức khỏe handle WorkerW và vị trí Island.
    /// </summary>
    private async Task OnMinuteTickAsync()
    {
        try
        {
            if (EditMode?.Invoke() is { } edit && edit != _editApplied)
            {
                ApplyEditMode(edit);
            }

            // Explorer khởi động lại: kiểm tra handle trên RAM (Win32 IsWindow, 0 truy vấn SQLite).
            var (alive, total) = WindowHealth();

            if ((_rebuildRequested && DateTime.UtcNow >= _rebuildNotBefore) || alive < total)
            {
                await RebuildAllAsync();
                return;
            }

            // WorkerW chưa sẵn sàng lúc ghim (Explorer vừa khởi động): thử lại vài lần.
            if (_needsRepin && _pinRetries < 15)
            {
                _pinRetries++;
                ReattachAll();
            }

            if (_replaceRequested)
            {
                await ReplaceAllAsync();
            }

            await EnsureIslandPositionAsync();
            await ShowDueIslandRemindersAsync(DateTime.Now);

            var nowSlot = TimeOfDayWidgetWindow.SlotFor(DateTime.Now);
            if (nowSlot != _lastTimeOfDaySlot)
            {
                _lastTimeOfDaySlot = nowSlot;
                _timeOfDayWidget?.Update(_quick.Items);
            }

            if (CurrentDay() != _today)
            {
                await RefreshAsync();
            }
        }
        catch (Exception)
        {
            // Lần sau thử lại; widget giữ nguyên nội dung cũ.
        }
    }

    private DateOnly CurrentDay() => _dayProvider.GetToday();

    private static bool IsSystemDark()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
    }
}
