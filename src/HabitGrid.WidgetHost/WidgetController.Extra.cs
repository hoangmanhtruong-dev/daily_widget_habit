using System.Globalization;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Momentum;
using HabitGrid.Core.Domain.Monetization;
using HabitGrid.Core.Domain.Widgets;
using HabitGrid.Data.V3;
using HabitGrid.Platform.Desktop;
using HabitGrid.Presentation.Services;
using HabitGrid.Core.Services;

namespace HabitGrid.WidgetHost;

/// <summary>
/// Widget Pro: Buddy, Mục tiêu, Multi Grid, Time-of-Day Smart Widget và Momentum Strip Widget.
/// Hiện khi app chính báo có Pro (<c>plan.isPlus</c> kèm chữ ký DPAPI <see cref="SettingKeys.PlanSignature"/> hợp lệ) và người dùng bật trong Cài đặt.
/// </summary>
public sealed partial class WidgetController
{
    public const string TimeOfDayWidgetEnabledKey = "widgets.timeofday.enabled";
    public const string MomentumWidgetEnabledKey = "widgets.momentum.enabled";
    private const string TimeOfDayPositionKey = "widget.pos.timeofday";
    private const string MomentumPositionKey = "widget.pos.momentum";

    private readonly Dictionary<ExtraWidget, ExtraWidgetWindow> _extras = [];
    private TimeOfDayWidgetWindow? _timeOfDayWidget;
    private MomentumWidgetWindow? _momentumWidget;
    private readonly LiveEntitlements _entitlements = new();
    private WidgetDataService? _data;

    public TimeOfDayWidgetWindow? TimeOfDayWidget => _timeOfDayWidget;

    public MomentumWidgetWindow? MomentumWidget => _momentumWidget;

    private PinChoice? _appliedPin;
    private readonly DesktopPinningMode? _envPin = DesktopHostService.PinOverride;

    /// <summary>Kiểu ghim mặc định khi người dùng chưa chọn (tự kiểm tra trên CI dùng Desktop vì runner có WorkerW thật).</summary>
    public PinChoice DefaultPin { get; init; } = PinChoices.Default;

    /// <summary>
    /// Đọc kiểu ghim từ cài đặt (<c>widgets.pinmode</c>) và áp dụng. Đổi kiểu thì dựng lại toàn bộ cửa sổ (cửa sổ đã là con của lớp desktop
    /// không đổi sang nổi được). Biến môi trường <c>HABITGRID_PIN</c>, nếu có, được ưu tiên.
    /// </summary>
    private async Task ApplyPinChoiceAsync(bool initial)
    {
        var stored = await _settings.GetAsync(PinChoices.SettingKey);
        var choice = stored is null ? DefaultPin : PinChoices.Parse(stored);

        // Giữa mép trên (Dynamic Island) phải luôn nằm trên mọi cửa sổ khác, bất kể kiểu ghim đã chọn.
        if (LayoutMode == WidgetLayoutMode.Hub && _placement == WidgetPlacementMode.TopCenter)
        {
            choice = PinChoice.Top;
        }

        if (_appliedPin == choice)
        {
            return;
        }

        DesktopHostService.PinOverride = _envPin ?? choice switch
        {
            PinChoice.Top => DesktopPinningMode.AlwaysOnTop,
            PinChoice.AboveDesktop => DesktopPinningMode.AboveDesktop,
            _ => null
        };
        var changed = _appliedPin is not null;
        _appliedPin = choice;

        if (changed && !initial)
        {
            await RebuildAllAsync();
        }
    }

    /// <summary>Kích thước danh nghĩa (DIP) của từng widget để xếp vị trí mặc định; widget Plus ở dạng nhỏ gọn.</summary>
    private static (int Width, int Height) NominalSize(string key) => key switch
    {
        "buddy" => (92, 92),
        "goals" => (190, 52),
        "multigrid" => (146, 94),
        "timeofday" => (220, 58),
        "momentum" => (236, 58),
        "moment" => (160, 190),
        "today" => (300, 150),
        "hub" => (WidgetLayout.HubWidth, WidgetLayout.HubHeight),
        _ => (270, 130)
    };

    /// <summary>
    /// Vị trí mặc định (DIP) cho widget chưa có vị trí lưu: xếp theo <see cref="WidgetLayout"/> trên mọi widget đang bật để không chồng nhau.
    /// </summary>
    private async Task<WidgetLayout.Slot> DefaultSlotAsync(string key)
    {
        var plus = await IsPlusAsync();
        var keys = new List<string>();

        if (LayoutMode == WidgetLayoutMode.Hub)
        {
            keys.Add("hub");
            var area = System.Windows.SystemParameters.WorkArea;
            return WidgetLayout.Plan((int)area.Left, (int)area.Top, (int)area.Right, (int)area.Bottom, [new WidgetLayout.Item("hub", WidgetLayout.HubWidth, WidgetLayout.HubHeight)])["hub"];
        }

        foreach (var kind in Enum.GetValues<ExtraWidget>())
        {
            if (WidgetRules.ShouldShow(kind, plus, await _settings.GetAsync(WidgetRules.EnabledKey(kind))))
            {
                keys.Add(kind.ToString().ToLowerInvariant());
            }
        }

        if (plus && await _settings.GetAsync(MomentWidgetEnabledKey) != "0")
        {
            keys.Add("moment");
        }

        keys.Add("today");
        var grids = Math.Min(Math.Min(MaxWidgets, WidgetRules.MaxGrids(plus)), Math.Max(1, _widgets.Count));
        keys.AddRange(Enumerable.Range(0, grids).Select(i => "grid" + i));

        if (!keys.Contains(key))
        {
            keys.Add(key);
        }

        var work = System.Windows.SystemParameters.WorkArea;
        var plan = WidgetLayout.Plan(
            (int)work.Left, (int)work.Top, (int)work.Right, (int)work.Bottom,
            keys.Select(k => new WidgetLayout.Item(k, NominalSize(k).Width, NominalSize(k).Height)));
        return plan[key];
    }

    /// <summary>Các widget Plus đang hiển thị (kiểm tra tự động và ghim lại dùng).</summary>
    public IReadOnlyDictionary<ExtraWidget, ExtraWidgetWindow> Extras => _extras;

    private WidgetDataService Data()
    {
        if (_data is not null)
        {
            return _data;
        }

        var clock = new HlcClock(Environment.MachineName + ":widgets-extra");
        var days = _dayProvider;
        var profile = new ProfileRepository(_database, clock, null);
        var wardrobe = new BuddyWardrobeService(_settings, profile, new AchievementRepository(_database, clock, null), _entitlements, days);
        var challenges = new ChallengeService(_settings, _habits, _logs, _entitlements, days);
        var weekly = new WeeklyRecapService(_habits, _logs, _settings, days);
        return _data = new WidgetDataService(_habits, _logs, profile, wardrobe, challenges, weekly, days);
    }

    /// <summary>
    /// Kiểm tra quyền HabitGrid Pro từ SQLite kèm xác minh chữ ký toàn vẹn DPAPI HMAC-SHA256 (<see cref="SettingKeys.PlanSignature"/>).
    /// Fail-safe về Free nếu bị sửa tay trong SQLite hoặc thiếu chữ ký hợp lệ.
    /// </summary>
    private async Task<bool> IsPlusAsync()
    {
        var rawPlus = await _settings.GetAsync(PlusService.PlusFlagKey);
        if (rawPlus != "1")
        {
            _entitlements.Set(false);
            return false;
        }

        var readOnlyRaw = await _settings.GetAsync(ReadOnlyHabits.Key) ?? string.Empty;
        var signature = await _settings.GetAsync(SettingKeys.PlanSignature);
        var payload = $"{rawPlus}|{readOnlyRaw}";
        var verified = IntegrityStore.Verify(PlusService.PlanSignPurpose, payload, signature);
        _entitlements.Set(verified);
        return verified;
    }

    /// <summary>Tạo/đóng từng widget theo quyền + cài đặt rồi cập nhật dữ liệu. Gọi khi khởi động, khi dữ liệu đổi và mỗi ~30 giây.</summary>
    public async Task SyncExtraWidgetsAsync()
    {
        // Chế độ Hub: chỉ có một widget gộp, không có widget Plus riêng lẻ.
        if (LayoutMode == WidgetLayoutMode.Hub)
        {
            ResetExtrasOnly();
            await SyncHubAsync();
            return;
        }

        CloseHub();
        var plus = await IsPlusAsync();

        foreach (var kind in Enum.GetValues<ExtraWidget>())
        {
            var show = WidgetRules.ShouldShow(kind, plus, await _settings.GetAsync(WidgetRules.EnabledKey(kind)));

            if (!show)
            {
                if (_extras.Remove(kind, out var closing))
                {
                    TryClose(closing);
                }

                continue;
            }

            if (!_extras.TryGetValue(kind, out var window))
            {
                window = await CreateExtraAsync(kind);
                _extras[kind] = window;
            }

            switch (window)
            {
                case BuddyWidgetWindow buddy:
                    buddy.Update(await Data().BuddyAsync());
                    break;
                case GoalsWidgetWindow goals:
                    goals.Update(await Data().GoalsAsync());
                    break;
                case MultiGridWidgetWindow grid:
                    grid.GlobalDiscreet = _discreet;
                    grid.Update(await Data().MultiGridAsync());
                    break;
            }
        }

        await SyncProV5WidgetsAsync(plus);
    }

    /// <summary>Đồng bộ 2 widget Pro mới của v5.0: Time-of-Day Smart Widget và Momentum Strip Widget.</summary>
    private async Task SyncProV5WidgetsAsync(bool isPro)
    {
        var showTod = isPro && await _settings.GetAsync(TimeOfDayWidgetEnabledKey) == "1";
        if (!showTod)
        {
            if (_timeOfDayWidget is not null)
            {
                TryClose(_timeOfDayWidget);
                _timeOfDayWidget = null;
            }
        }
        else
        {
            if (_timeOfDayWidget is null)
            {
                _timeOfDayWidget = await CreateTimeOfDayWidgetAsync();
            }

            _timeOfDayWidget.GlobalDiscreet = _discreet;
            _timeOfDayWidget.Update(_quick.Items);
        }

        var showMomentum = isPro && await _settings.GetAsync(MomentumWidgetEnabledKey) == "1";
        if (!showMomentum)
        {
            if (_momentumWidget is not null)
            {
                TryClose(_momentumWidget);
                _momentumWidget = null;
            }
        }
        else
        {
            if (_momentumWidget is null)
            {
                _momentumWidget = await CreateMomentumWidgetAsync();
            }

            var activeHabits = (await _habits.GetAllActiveAsync()).Where(h => h.Kind != HabitKind.Quit).ToList();
            var ids = activeHabits.Select(h => h.Id).ToList();
            var today = CurrentDay();
            var logsByHabit = ids.Count > 0
                ? await _logs.GetRangeForHabitsAsync(ids, today.AddDays(-120), today)
                : new Dictionary<Guid, IReadOnlyList<DayLog>>();
            var logs = logsByHabit.Values.SelectMany(list => list).ToList();
            var momentum = MomentumCalculator.CalculateOverall(activeHabits, logs, today, windowDays: 30);
            var buddy = await Data().BuddyAsync();
            var coinsRaw = await _settings.GetAsync("v4.wallet.coins");
            var coins = int.TryParse(coinsRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var c) ? Math.Max(0, c) : 0;
            _momentumWidget.Update(new MomentumWidgetData(momentum, buddy.Streak, coins));
        }
    }

    private async Task<TimeOfDayWidgetWindow> CreateTimeOfDayWidgetAsync()
    {
        var window = new TimeOfDayWidgetWindow
        {
            EditMode = _editApplied,
            GlobalDiscreet = _discreet,
            OnToggle = item => ActAsync(item, 0)
        };
        window.Show();
        window.Moved += async (_, _) =>
        {
            SnapToGrid(window);
            await SavePositionAsync(TimeOfDayPositionKey, string.Create(CultureInfo.InvariantCulture, $"{(int)window.Left},{(int)window.Top}"));
        };

        var saved = await LoadPositionAsync(TimeOfDayPositionKey);
        if (saved?.Split(',') is [var left, var top] && double.TryParse(left, CultureInfo.InvariantCulture, out var l) && double.TryParse(top, CultureInfo.InvariantCulture, out var t))
        {
            window.Left = l;
            window.Top = t;
        }
        else
        {
            var slot = await DefaultSlotAsync("timeofday");
            window.Left = slot.Left;
            window.Top = slot.Top;
        }

        if (window.Pin(_desktop, DesktopPinningMode.DesktopLevel).UsedFallback)
        {
            _needsRepin = true;
        }

        return window;
    }

    private async Task<MomentumWidgetWindow> CreateMomentumWidgetAsync()
    {
        var window = new MomentumWidgetWindow { EditMode = _editApplied };
        window.Show();
        window.Moved += async (_, _) =>
        {
            SnapToGrid(window);
            await SavePositionAsync(MomentumPositionKey, string.Create(CultureInfo.InvariantCulture, $"{(int)window.Left},{(int)window.Top}"));
        };

        var saved = await LoadPositionAsync(MomentumPositionKey);
        if (saved?.Split(',') is [var left, var top] && double.TryParse(left, CultureInfo.InvariantCulture, out var l) && double.TryParse(top, CultureInfo.InvariantCulture, out var t))
        {
            window.Left = l;
            window.Top = t;
        }
        else
        {
            var slot = await DefaultSlotAsync("momentum");
            window.Left = slot.Left;
            window.Top = slot.Top;
        }

        if (window.Pin(_desktop, DesktopPinningMode.DesktopLevel).UsedFallback)
        {
            _needsRepin = true;
        }

        return window;
    }

    private async Task<ExtraWidgetWindow> CreateExtraAsync(ExtraWidget kind)
    {
        ExtraWidgetWindow window = kind switch
        {
            ExtraWidget.Buddy => new BuddyWidgetWindow(),
            ExtraWidget.Goals => new GoalsWidgetWindow(),
            _ => new MultiGridWidgetWindow()
        };
        window.EditMode = _editApplied;
        window.Show();

        var key = WidgetRules.PositionKey(kind);
        window.Moved += async (_, _) =>
        {
            SnapToGrid(window);
            await SavePositionAsync(key, string.Create(CultureInfo.InvariantCulture, $"{(int)window.Left},{(int)window.Top}"));
        };

        var saved = await LoadPositionAsync(key);

        if (saved?.Split(',') is [var left, var top] && double.TryParse(left, CultureInfo.InvariantCulture, out var l) && double.TryParse(top, CultureInfo.InvariantCulture, out var t))
        {
            window.Left = l;
            window.Top = t;
        }
        else
        {
            var slot = await DefaultSlotAsync(kind.ToString().ToLowerInvariant());
            window.Left = slot.Left;
            window.Top = slot.Top;
        }

        if (window.Pin(_desktop, DesktopPinningMode.DesktopLevel).UsedFallback)
        {
            _needsRepin = true;
        }

        return window;
    }

    /// <summary>Chữ ký cấu hình màn hình hiện tại (vị trí widget được nhớ theo chữ ký này).</summary>
    private string ScreenSignature() =>
        ScreenLayout.Signature(_screen.GetScreens().Select(s => new ScreenLayout.Monitor(s.DevicePath, s.WorkArea.Left, s.WorkArea.Top, s.WorkArea.Width, s.WorkArea.Height)));

    /// <summary>Đọc vị trí theo cấu hình màn hình hiện tại; chưa có thì dùng vị trí chung gần nhất.</summary>
    private async Task<string?> LoadPositionAsync(string baseKey) =>
        await _settings.GetAsync(ScreenLayout.KeyFor(baseKey, ScreenSignature())) ?? await _settings.GetAsync(baseKey);

    /// <summary>Ghi vị trí cho cấu hình màn hình hiện tại và làm vị trí chung (dự phòng khi gặp cấu hình mới).</summary>
    private async Task SavePositionAsync(string baseKey, string value)
    {
        await _settings.SetAsync(ScreenLayout.KeyFor(baseKey, ScreenSignature()), value);
        await _settings.SetAsync(baseKey, value);
    }

    /// <summary>Căn widget Plus vào lưới 8 px của màn hình đang chứa nó (giống widget lưới); đổi giữa DIP của WPF và pixel vật lý.</summary>
    private void SnapToGrid(ExtraWidgetWindow window)
    {
        var scale = System.Windows.Media.VisualTreeHelper.GetDpi(window).DpiScaleX;
        var left = (int)Math.Round(window.Left * scale);
        var top = (int)Math.Round(window.Top * scale);

        if (_screen.GetScreenAt(left, top) is not { } screen)
        {
            return;
        }

        var (snappedLeft, snappedTop) = WidgetPlacement.Snap(left, top, screen, (int)Math.Round(window.Width * scale), (int)Math.Round(window.Height * scale));
        window.Left = snappedLeft / scale;
        window.Top = snappedTop / scale;
    }

    /// <summary>Đổi cấu hình màn hình (rút/cắm): đưa widget Plus về vị trí đã nhớ cho cấu hình đó, hoặc về màn hình chính nếu đang nằm ngoài.</summary>
    private async Task RepositionExtrasAsync()
    {
        await PositionHubAsync();

        foreach (var (kind, window) in _extras)
        {
            var saved = await LoadPositionAsync(WidgetRules.PositionKey(kind));

            if (saved?.Split(',') is [var left, var top] && double.TryParse(left, CultureInfo.InvariantCulture, out var l) && double.TryParse(top, CultureInfo.InvariantCulture, out var t) && IsPointVisible((int)l, (int)t))
            {
                window.Left = l;
                window.Top = t;
            }
            else if (!IsOnAnyScreen(new System.Windows.Interop.WindowInteropHelper(window).Handle))
            {
                var slot = await DefaultSlotAsync(kind.ToString().ToLowerInvariant());
                window.Left = slot.Left;
                window.Top = slot.Top;
            }
        }
    }

    private bool ReattachExtras()
    {
        var ok = true;

        if (_hub is not null)
        {
            ok &= !_hub.Pin(_desktop, DesktopPinningMode.DesktopLevel).UsedFallback;
        }

        foreach (var window in _extras.Values)
        {
            ok &= !window.Pin(_desktop, DesktopPinningMode.DesktopLevel).UsedFallback;
        }

        if (_timeOfDayWidget is not null)
        {
            ok &= !_timeOfDayWidget.Pin(_desktop, DesktopPinningMode.DesktopLevel).UsedFallback;
        }

        if (_momentumWidget is not null)
        {
            ok &= !_momentumWidget.Pin(_desktop, DesktopPinningMode.DesktopLevel).UsedFallback;
        }

        return ok;
    }

    /// <summary>Explorer khởi động lại: đóng widget cũ để lần đồng bộ sau dựng lại.</summary>
    private void ResetExtras()
    {
        ResetExtrasOnly();
        CloseHub();
    }

    private void ResetExtrasOnly()
    {
        foreach (var window in _extras.Values)
        {
            TryClose(window);
        }

        _extras.Clear();

        if (_timeOfDayWidget is not null)
        {
            TryClose(_timeOfDayWidget);
            _timeOfDayWidget = null;
        }

        if (_momentumWidget is not null)
        {
            TryClose(_momentumWidget);
            _momentumWidget = null;
        }
    }

    /// <summary>Đặt cờ Pro kèm chữ ký DPAPI hợp lệ (chỉ dùng cho tự kiểm tra trên CI).</summary>
    public async Task Settings_SetPlusForTestAsync(bool plus)
    {
        var flag = plus ? "1" : "0";
        await _settings.SetAsync(PlusService.PlusFlagKey, flag);
        var readOnlyRaw = await _settings.GetAsync(ReadOnlyHabits.Key) ?? string.Empty;
        var sig = IntegrityStore.Sign(PlusService.PlanSignPurpose, $"{flag}|{readOnlyRaw}");
        await _settings.SetAsync(SettingKeys.PlanSignature, sig);
    }

    /// <summary>Bật cả ba widget Pro chuẩn (chỉ dùng cho tự kiểm tra trên CI).</summary>
    public async Task EnableExtrasForTestAsync()
    {
        await Settings_SetPlusForTestAsync(true);

        foreach (var kind in Enum.GetValues<ExtraWidget>())
        {
            await _settings.SetAsync(WidgetRules.EnabledKey(kind), "1");
        }

        await SyncExtraWidgetsAsync();
    }
}
