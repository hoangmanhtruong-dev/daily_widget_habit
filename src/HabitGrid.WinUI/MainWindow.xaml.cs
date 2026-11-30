using System.Runtime.InteropServices;
using HabitGrid.Core.Domain;
using HabitGrid.Platform.Ipc;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.Theming;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Pages;
using HabitGrid.WinUI.Plus;
using HabitGrid.WinUI.Services;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using WinRT.Interop;

namespace HabitGrid.WinUI;

public sealed partial class MainWindow : Window
{
    private readonly ShellViewModel _shell = App.Host.Get<ShellViewModel>();
    private readonly ThemeService _theme = App.Host.Get<ThemeService>();
    private readonly PrivacyLockService _privacy = App.Host.Get<PrivacyLockService>();
    private readonly Dictionary<string, Page> _cachedPages = [];
    private GamificationCoordinator? _gamification;

    public MainWindow()
    {
        InitializeComponent();

        Title = Ui.T("app.name");
        TitleText.Text = Ui.T("app.name");

        var icoPath = System.IO.Path.Combine(AppContext.BaseDirectory, "HabitGrid.ico");
        if (System.IO.File.Exists(icoPath))
        {
            AppWindow.SetIcon(icoPath);
        }

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleDragLeft);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1220, 780));
        if (AppWindow.Presenter is OverlappedPresenter windowPresenter)
        {
            windowPresenter.IsMaximizable = true;
            windowPresenter.PreferredMinimumWidth = 800;
            windowPresenter.PreferredMinimumHeight = 600;
        }

        BottomDock.Build(_shell.DockItems, _shell.SettingsItem);
        BottomDock.Navigated += (_, key) => Navigate(key);
        BottomDock.AddRequested += async (_, _) => await AddHabitAsync();
        BottomDock.CommandPaletteRequested += async (_, _) => await ShowPaletteAsync();

        RegisterShortcuts();

        _theme.Changed += (_, palette) =>
        {
            ApplyPalette(palette);
            Backdrop.SetAnimated(_theme.AnimationsEnabled);
        };
        _theme.CompositorModeChanged += (_, useOpaqueFallback) => DispatcherQueue.TryEnqueue(() => UpdateCompositorVisuals(useOpaqueFallback));
        _privacy.StateChanged += (_, _) => DispatcherQueue.TryEnqueue(UpdateHeaderBadges);
        App.Host.Get<RewardService>().Changed += (_, _) => DispatcherQueue.TryEnqueue(() => _ = RefreshHeaderStatsAsync());
        App.Host.Get<TodayViewModel>().PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(TodayViewModel.CoinsBalance) or nameof(TodayViewModel.OverallMomentum) or nameof(TodayViewModel.OverallStreak))
            {
                DispatcherQueue.TryEnqueue(UpdateHeaderBadges);
            }
        };

        Activated += (_, e) =>
        {
            var isActive = e.WindowActivationState != WindowActivationState.Deactivated;
            _theme.ApplyCompositorMode(isActive);
            Backdrop.SetAnimated(_theme.AnimationsEnabled && isActive);
        };
        AppWindow.Closing += (_, _) => App.Host.Get<IAppLogger>().Info(
            $"MainWindow closing (visible={AppWindow.IsVisible}, foreground={GetForegroundWindow() == WindowNative.GetWindowHandle(this)})");
        Closed += (_, _) =>
        {
            HostLink.StopListening();
            App.Host.Get<InAppReminderService>().Dispose();
            App.Host.Get<LocalWebhookService>().Dispose();
            App.Host.Get<IAppLogger>().Info("MainWindow closed");
            Closing?.Invoke(this, EventArgs.Empty);
        };

        if (!Environment.GetCommandLineArgs().Contains("--smoke", StringComparer.OrdinalIgnoreCase))
        {
            App.Host.Get<InAppReminderService>().Start(DispatcherQueue);
        }
    }

    public event EventHandler? Closing;

    public string CurrentPageKey => _shell.SelectedKey;

    /// <summary>Đang ở luồng làm quen (ẩn dock điều hướng).</summary>
    public bool IsOnboarding { get; private set; }

    /// <summary>Trang đang hiển thị trong khung nội dung (smoke test).</summary>
    public Page? CurrentPage => ContentFrame.Content as Page;

    public OnboardingPage? CurrentOnboardingPage => ContentFrame.Content as OnboardingPage;

    /// <summary>Bắt đầu Focus trực tiếp từ thanh Studio Header cho một thói quen.</summary>
    public void StartInAppFocus(Guid habitId, string habitName, int? minutes = null) =>
        FocusBar.StartForHabit(habitId, habitName, minutes);

    /// <summary>Starts a 2m Tiny Start focus session in the top Studio Focus capsule.</summary>
    public void StartTinyFocus(Guid? habitId, string label, int minutes = 2) =>
        FocusBar.StartTinyStart(habitId, label, minutes);

    /// <summary>Áp theme, khởi tạo PrivacyLock + IPC listener, rồi quyết định hiện onboarding hay vào thẳng trang Hôm nay.</summary>
    public async Task InitializeAsync()
    {
        var initStart = System.Diagnostics.Stopwatch.GetTimestamp();
        await Task.WhenAll(
            _theme.LoadAsync(),
            _privacy.InitializeAsync(),
            InitializePlusCachedAsync());
        _theme.Apply(Root);

        StartIpcListener();

        var needed = await OnboardingViewModel.IsNeededAsync(
            App.Host.Get<ISettingsStore>(),
            App.Host.Get<IHabitRepository>());

        _gamification = new GamificationCoordinator(
            App.Host.Get<GamificationService>(),
            App.Host.Get<IDataChangeBus>(),
            DispatcherQueue,
            () => Root.XamlRoot);

        if (needed)
        {
            ShowOnboarding();
        }
        else
        {
            Navigate(PageKeys.Today);
            _ = _gamification.StartAsync();
            _ = RunDailyBackupAsync();
            _ = AskToChooseRunningIfNeededAsync();

            if (GamificationCoordinator.DialogsEnabled && Root.IsLoaded && Root.XamlRoot is not null)
            {
                _ = PromptCrashReportSafeAsync();
            }
        }

        _ = RefreshPlusOnlineInBackgroundAsync();
        _ = StartDeferredServicesAsync();
        App.Host.Get<IAppLogger>().Info($"Shell ready in {System.Diagnostics.Stopwatch.GetElapsedTime(initStart).TotalMilliseconds:0}ms");
    }

    private async Task PromptCrashReportSafeAsync()
    {
        try
        {
            if (Root.IsLoaded && Root.XamlRoot is { } xamlRoot)
            {
                await CrashReporting.PromptIfNeededAsync(xamlRoot);
            }
        }
        catch
        {
            // Cửa sổ đã đóng hoặc XamlRoot chưa gắn: bỏ qua an toàn.
        }
    }

    private async Task StartDeferredServicesAsync()
    {
        try
        {
            await App.Host.Get<LocalWebhookService>().StartIfEnabledAsync();
            await RefreshHeaderStatsAsync();
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Khởi chạy dịch vụ nền lỗi", ex);
        }
    }

    private void StartIpcListener()
    {
        HostLink.StartListening(msg =>
        {
            DispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    switch (msg.Kind)
                    {
                        case IpcMessageKinds.DataChanged:
                            App.Host.Get<RollingLogCache>().Invalidate();
                            await App.Host.Get<TodayViewModel>().LoadAsync();
                            await RefreshHeaderStatsAsync();
                            break;
                        case IpcMessageKinds.DiscreetChanged:
                            var on = msg.Payload == "1";
                            await _privacy.SetDiscreetModeAsync(on, notifyPeer: false);
                            break;
                    }
                }
                catch (Exception ex)
                {
                    App.Host.Get<IAppLogger>().Error("Xử lý IPC từ WidgetHost lỗi", ex);
                }
            });
        });
    }

    /// <summary>Kept for backward compatibility with pages that notify after area/routine mutations.</summary>
    public Task RefreshSmartSidebarAsync() => Task.CompletedTask;

    public async Task RefreshHeaderStatsAsync()
    {
        try
        {
            var coins = await App.Host.Get<RewardService>().GetBalanceAsync();
            CoinsChipText.Text = $"🪙 {coins}";
            UpdateHeaderBadges();
        }
        catch
        {
            // ignored
        }
    }

    private void UpdateHeaderBadges()
    {
        var todayVm = App.Host.Get<TodayViewModel>();
        CoinsChipText.Text = $"🪙 {todayVm.CoinsBalance}";
        MomentumChipText.Text = $"⚡ {todayVm.OverallMomentum}";
        var momentumTip = Ui.T("studio.momentum.tooltip");
        var coinsTip = Ui.T("rewards.wallet");
        ToolTipService.SetToolTip(MomentumChip, momentumTip);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(MomentumChip, $"{momentumTip}: {todayVm.OverallMomentum}");
        ToolTipService.SetToolTip(CoinsChip, coinsTip);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(CoinsChip, $"{coinsTip}: {todayVm.CoinsBalance}");

        if (todayVm.OverallStreak > 0)
        {
            StreakDivider.Visibility = Visibility.Visible;
            StreakChip.Visibility = Visibility.Visible;
            StreakChipText.Text = $"🔥 {todayVm.OverallStreak}";
            var streakLabel = Ui.Loc.Format("today.streak", todayVm.OverallStreak);
            ToolTipService.SetToolTip(StreakChip, streakLabel);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(StreakChip, streakLabel);
        }
        else
        {
            StreakDivider.Visibility = Visibility.Collapsed;
            StreakChip.Visibility = Visibility.Collapsed;
        }

        DiscreetToggleIcon.Text = _privacy.IsDiscreetMode ? "🙈" : "👁";
        DiscreetToggleButton.Background = _privacy.IsDiscreetMode
            ? (Brush)Application.Current.Resources["AccentTintBrush"]
            : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        ToolTipService.SetToolTip(DiscreetToggleButton, Ui.T("privacy.discreet.toggle"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(DiscreetToggleButton, Ui.T("privacy.discreet.toggle"));

        var isPro = App.Host.Get<PlusService>().Status.IsPlus;
        ProBadgeText.Text = isPro ? "PRO ✓" : "PRO";
        ProBadgeText.Foreground = (Brush)Application.Current.Resources[isPro ? "TextPrimaryBrush" : "TextSecondaryBrush"];
        var proTip = isPro ? Ui.T("plus.active") : Ui.T("plus.upgrade");
        ToolTipService.SetToolTip(ProBadgeButton, proTip);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(ProBadgeButton, proTip);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(
            StatusCapsule,
            $"{momentumTip}: {todayVm.OverallMomentum}, {coinsTip}: {todayVm.CoinsBalance}, {proTip}");
    }

    private async void OnDiscreetToggleClick(object sender, RoutedEventArgs e)
    {
        try
        {
            await _privacy.ToggleDiscreetModeAsync();
            if (ContentFrame.Content is TodayPage today)
            {
                today.RefreshDiscreetVisuals();
            }
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Bật/tắt Discreet Mode lỗi", ex);
        }
    }

    private async void OnProBadgeClick(object sender, RoutedEventArgs e)
    {
        if (Root.XamlRoot is null)
        {
            return;
        }

        await PaywallDialog.ShowAsync(Root.XamlRoot, PaywallSource.Menu);
        UpdateHeaderBadges();
    }

    /// <summary>Đổi theme lúc chạy (cài đặt, smoke test).</summary>
    public async Task SetThemeAsync(ThemeDefinition theme, ThemeMode mode)
    {
        await _theme.SetAsync(theme, mode, Root);
        await App.Host.Get<GamificationService>().SetFlagAsync("theme_changed");
        _ = HostLink.NotifyThemeOrLanguageChangedAsync();
    }

    /// <summary>Đổi ngôn ngữ lúc chạy: lưu, dịch lại dock, header và toàn bộ trang đang cache qua <see cref="ILocalizablePage"/>.</summary>
    public async Task SetLanguageAsync(string language)
    {
        await App.Host.Get<ISettingsStore>().SetAsync(SettingKeys.Language, language);
        App.Host.Get<ILocalizer>().SetLanguage(language);
        Title = Ui.T("app.name");
        TitleText.Text = Ui.T("app.name");
        FocusBar.RefreshLanguage();
        BottomDock.Build(_shell.DockItems, _shell.SettingsItem);
        BottomDock.Select(_shell.SelectedKey);
        UpdateHeaderBadges();
        _ = HostLink.NotifyThemeOrLanguageChangedAsync(language);

        if (IsOnboarding && ContentFrame.Content is OnboardingPage onboarding)
        {
            onboarding.RefreshLanguage();
            return;
        }

        foreach (var page in _cachedPages.Values)
        {
            if (page is ILocalizablePage locPage)
            {
                locPage.RefreshLanguage();
            }
        }

        if (ContentFrame.Content is ILocalizablePage currentLoc)
        {
            currentLoc.RefreshLanguage();
        }
        else if (ContentFrame.Content is TodayPage today)
        {
            today.RefreshLanguage();
        }
        else if (ContentFrame.Content is HabitsPage habits)
        {
            habits.RefreshLanguage();
        }

        Navigate(_shell.SelectedKey);
    }

    /// <summary>Chuyển tới trang theo khóa (dùng cho dock và smoke test).</summary>
    public void NavigateTo(string key) => Navigate(key);

    private void Navigate(string key)
    {
        if (IsOnboarding)
        {
            return;
        }

        _shell.SelectedKey = key;
        BottomDock.Select(key);

        var transition = new SuppressNavigationTransitionInfo();

        switch (key)
        {
            case PageKeys.Today:
                ContentFrame.Navigate(typeof(TodayPage), null, transition);
                break;
            case PageKeys.Planner:
                ContentFrame.Navigate(typeof(PlannerHubPage), "timeblock", transition);
                break;
            case PageKeys.Calendar:
                ContentFrame.Navigate(typeof(PlannerHubPage), "calendar", transition);
                break;
            case PageKeys.Journal:
                ContentFrame.Navigate(typeof(PlannerHubPage), "journal", transition);
                break;
            case PageKeys.Goals:
                ContentFrame.Navigate(typeof(GoalsHubPage), "goals", transition);
                break;
            case PageKeys.Habits:
                ContentFrame.Navigate(typeof(GoalsHubPage), "habits", transition);
                break;
            case PageKeys.Focus:
                ContentFrame.Navigate(typeof(FocusPage), null, transition);
                break;
            case PageKeys.Insights:
                ContentFrame.Navigate(typeof(InsightsPage), "analytics", transition);
                break;
            case PageKeys.Buddy:
                ContentFrame.Navigate(typeof(InsightsPage), "buddy", transition);
                break;
            case PageKeys.Settings:
                ContentFrame.Navigate(typeof(SettingsPage), null, transition);
                break;
            default:
                ContentFrame.Navigate(typeof(PlaceholderPage), key, transition);
                break;
        }

        if (ContentFrame.Content is Page page)
        {
            _cachedPages[key] = page;
        }

        HabitGrid.WinUI.Controls.Motion.PageTransition(ContentFrame);
    }

    private async Task AddHabitAsync()
    {
        try
        {
            if (await HabitEditorDialog.ShowAsync(Root.XamlRoot) is not null)
            {
                await App.Host.Get<TodayViewModel>().LoadAsync();
                await App.Host.Get<HabitsViewModel>().LoadAsync();
            }
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Thêm thói quen từ dock lỗi", ex);
        }
    }

    private void ApplyGlass(ThemePalette palette)
    {
        var supported = Microsoft.UI.Composition.SystemBackdrops.DesktopAcrylicController.IsSupported();
        var enabled = supported && _theme.IsTransparencyActive;

        if (enabled && SystemBackdrop is not DesktopAcrylicBackdrop)
        {
            SystemBackdrop = new DesktopAcrylicBackdrop();
        }
        else if (!enabled && SystemBackdrop is not null)
        {
            SystemBackdrop = null;
        }

        Backdrop.SetGlassAlpha(enabled ? HabitGrid.Core.Domain.GlassStyle.CanvasAlpha(palette.IsDark, _theme.GlassStrength) : (byte)255);
    }

    private void UpdateCompositorVisuals(bool useOpaqueFallback)
    {
        ApplyGlass(_theme.Palette);
        BottomDock.UpdateCompositorMode(useOpaqueFallback);
        FocusBar.UpdateCompositorMode(useOpaqueFallback);
    }

    private void ApplyPalette(ThemePalette palette)
    {
        ApplyGlass(palette);
        Backdrop.Apply(palette);
        BottomDock.Select(_shell.SelectedKey);

        var titleBar = AppWindow.TitleBar;
        var text = Ui.ParseColor(palette.TextPrimary);
        titleBar.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
        titleBar.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
        titleBar.ButtonForegroundColor = text;
        titleBar.ButtonHoverForegroundColor = text;
        titleBar.ButtonHoverBackgroundColor = Windows.UI.Color.FromArgb(28, text.R, text.G, text.B);
        titleBar.ButtonInactiveForegroundColor = Ui.ParseColor(palette.TextMuted);
    }

    private void ShowOnboarding()
    {
        IsOnboarding = true;
        BottomDock.Visibility = Visibility.Collapsed;
        FooterBand.Visibility = Visibility.Collapsed;
        ContentFrame.Navigate(typeof(OnboardingPage), null, new SuppressNavigationTransitionInfo());

        if (ContentFrame.Content is OnboardingPage page)
        {
            page.Completed += OnOnboardingCompleted;
        }
    }

    private void OnOnboardingCompleted(object? sender, OnboardingResult? result)
    {
        IsOnboarding = false;
        FooterBand.Visibility = Visibility.Visible;
        BottomDock.Visibility = Visibility.Visible;
        Navigate(PageKeys.Today);
        _ = _gamification?.StartAsync();
    }

    /// <summary>Đưa cửa sổ lên trước (khi mở lần hai hoặc kích hoạt từ nơi khác).</summary>
    public void BringToFront()
    {
        var hwnd = WindowNative.GetWindowHandle(this);

        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }

        AppWindow.Show();
        Activate();
        SetForegroundWindow(hwnd);
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
}
