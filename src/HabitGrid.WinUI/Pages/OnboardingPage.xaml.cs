using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.Theming;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Controls;
using HabitGrid.WinUI.Pages.Onboarding;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;

namespace HabitGrid.WinUI.Pages;

/// <summary>
/// Shell điều phối luồng làm quen 5 bước kiểu Split-Screen:
/// cột trái chạy từng view bước độc lập; cột phải hiển thị <see cref="OnboardingPreviewPane"/> cập nhật tức thì.
/// </summary>
public sealed partial class OnboardingPage : Page
{
    private const double SplitFrom = 920;

    private readonly ThemeService _theme = App.Host.Get<ThemeService>();
    private readonly OnboardingPreviewPane _previewPane;
    private readonly WelcomeStepView _welcomeView;
    private readonly GoalsStepView _goalsView;
    private readonly HabitsStepView _habitsView;
    private readonly BuddyStepView _buddyView;
    private readonly ReminderStepView _reminderView;
    private readonly List<Border> _progressPills = [];

    private bool? _isCompact;
    private OnboardingStep? _lastRenderedStep;

    public OnboardingPage()
    {
        ViewModel = App.Host.Get<OnboardingViewModel>();
        InitializeComponent();

        _previewPane = new OnboardingPreviewPane(ViewModel);
        _welcomeView = new WelcomeStepView(ViewModel) { VerticalAlignment = VerticalAlignment.Center };
        _goalsView = new GoalsStepView(ViewModel) { VerticalAlignment = VerticalAlignment.Center };
        _habitsView = new HabitsStepView(ViewModel) { VerticalAlignment = VerticalAlignment.Top };
        _buddyView = new BuddyStepView(ViewModel) { VerticalAlignment = VerticalAlignment.Center };
        _reminderView = new ReminderStepView(ViewModel) { VerticalAlignment = VerticalAlignment.Center };

        BuildChrome();
        WireEvents();
        ApplyLayout(1280);
        ApplyStep(animate: false);
    }

    public OnboardingViewModel ViewModel { get; }

    /// <summary>Phát khi hoàn tất hoặc bỏ qua; <c>null</c> nghĩa là bỏ qua.</summary>
    public event EventHandler<OnboardingResult?>? Completed;

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _theme.Changed += OnThemeChanged;

        try
        {
            await ViewModel.RestoreAsync();
            RebuildAll(animate: false);
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Mở onboarding lỗi", ex);
        }
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        _theme.Changed -= OnThemeChanged;
    }

    // ------------------------------------------------------------------ dựng shell & nối sự kiện

    private void BuildChrome()
    {
        PreviewHost.Content = _previewPane;

        StepHost.Children.Add(_welcomeView);
        StepHost.Children.Add(_goalsView);
        StepHost.Children.Add(_habitsView);
        StepHost.Children.Add(_buddyView);
        StepHost.Children.Add(_reminderView);

        for (var i = 0; i < OnboardingViewModel.StepCount; i++)
        {
            ProgressPills.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var pill = new Border { Height = 4, CornerRadius = new CornerRadius(2) };
            Grid.SetColumn(pill, i);
            ProgressPills.Children.Add(pill);
            _progressPills.Add(pill);
        }

        Motion.Interactive(NextButton);
        SizeChanged += (_, e) => ApplyLayout(e.NewSize.Width);
    }

    private void WireEvents()
    {
        _welcomeView.LanguageSelected += async (_, lang) =>
            await Guard(async () =>
            {
                if (App.MainWindowInstance is { } window)
                {
                    await window.SetLanguageAsync(lang);
                }
            });

        _welcomeView.ThemeModeSelected += async (_, mode) =>
            await Guard(async () =>
            {
                if (App.MainWindowInstance is { } window)
                {
                    await window.SetThemeAsync(_theme.Theme, mode);
                }
            });

        _welcomeView.StartRequested += async (_, _) => await Guard(GoNextAsync);
        _welcomeView.SkipRequested += async (_, _) => await Guard(SkipAsync);

        _goalsView.StateChanged += OnStepStateChanged;
        _habitsView.StateChanged += OnStepStateChanged;
        _buddyView.StateChanged += OnStepStateChanged;
        _reminderView.StateChanged += OnStepStateChanged;

        _buddyView.TryCheckInRequested += (_, _) =>
        {
            ViewModel.TogglePreviewCheckIn(0);
            _buddyView.Refresh();
            _previewPane.Refresh();
        };

        _previewPane.PreviewCheckInToggled += (_, _) =>
        {
            _buddyView.Refresh();
            _previewPane.Refresh();
        };
    }

    private void OnStepStateChanged(object? sender, EventArgs e)
    {
        _previewPane.Refresh();
        UpdateButtons();
    }

    private void OnThemeChanged(object? sender, ThemePalette palette)
    {
        RefreshAllViews();
        UpdateProgressPills();
    }

    // ------------------------------------------------------------------ bố cục & hiển thị

    private void ApplyLayout(double width)
    {
        if (width <= 0)
        {
            return;
        }

        var compact = width < SplitFrom;
        if (_isCompact == compact)
        {
            return;
        }

        _isCompact = compact;
        LayoutRoot.ColumnDefinitions.Clear();
        LayoutRoot.RowDefinitions.Clear();

        if (compact)
        {
            LayoutRoot.Padding = new Thickness(0);
            LayoutRoot.ColumnSpacing = 0;
            LayoutRoot.RowSpacing = 0;
            LayoutRoot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            LayoutRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            LayoutRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            LayoutRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            WizardPane.Padding = new Thickness(20, 14, 20, 14);
            Grid.SetRow(WizardPane, 0);
            Grid.SetColumn(WizardPane, 0);

            SplitDivider.Width = double.NaN;
            SplitDivider.Height = 1;
            SplitDivider.HorizontalAlignment = HorizontalAlignment.Stretch;
            SplitDivider.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetRow(SplitDivider, 1);
            Grid.SetColumn(SplitDivider, 0);

            Grid.SetRow(PreviewHost, 2);
            Grid.SetColumn(PreviewHost, 0);

            PreviewHost.Padding = new Thickness(20, 14, 20, 16);
            PreviewHost.MaxHeight = 270;
            _previewPane.VerticalAlignment = VerticalAlignment.Top;
            _previewPane.SetCompact(true);
        }
        else
        {
            LayoutRoot.Padding = new Thickness(0);
            LayoutRoot.ColumnSpacing = 0;
            LayoutRoot.RowSpacing = 0;
            LayoutRoot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(11, GridUnitType.Star) });
            LayoutRoot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            LayoutRoot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(13, GridUnitType.Star) });
            LayoutRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            WizardPane.Padding = new Thickness(40, 28, 36, 28);
            Grid.SetRow(WizardPane, 0);
            Grid.SetColumn(WizardPane, 0);

            SplitDivider.Width = 1;
            SplitDivider.Height = double.NaN;
            SplitDivider.HorizontalAlignment = HorizontalAlignment.Center;
            SplitDivider.VerticalAlignment = VerticalAlignment.Stretch;
            Grid.SetRow(SplitDivider, 0);
            Grid.SetColumn(SplitDivider, 1);

            Grid.SetRow(PreviewHost, 0);
            Grid.SetColumn(PreviewHost, 2);

            PreviewHost.Padding = new Thickness(32, 28, 36, 28);
            PreviewHost.MaxHeight = double.PositiveInfinity;
            _previewPane.VerticalAlignment = VerticalAlignment.Center;
            _previewPane.SetCompact(false);
        }
    }

    private void ApplyChromeTexts()
    {
        var back = Ui.T("onboarding.back");
        var skip = Ui.T("onboarding.haveData");
        var next = Ui.T(ViewModel.IsLastStep ? "onboarding.finish" : "onboarding.next");

        BackButton.Content = back;
        AutomationProperties.SetName(BackButton, back);
        TopSkipButton.Content = skip;
        AutomationProperties.SetName(TopSkipButton, skip);
        NextButton.Content = next;
        AutomationProperties.SetName(NextButton, next);
        StepText.Text = Ui.Loc.Format("onboarding.step", ViewModel.StepIndex + 1, OnboardingViewModel.StepCount);
    }

    private void RebuildAll(bool animate)
    {
        RefreshAllViews();
        ApplyStep(animate);
    }

    private void RefreshAllViews()
    {
        _welcomeView.Refresh();
        _goalsView.Refresh();
        _habitsView.Refresh();
        _buddyView.Refresh();
        _reminderView.Refresh();
        _previewPane.Refresh();
    }

    private void ApplyStep(bool animate)
    {
        _welcomeView.Visibility = Show(OnboardingStep.Welcome);
        _goalsView.Visibility = Show(OnboardingStep.Goals);
        _habitsView.Visibility = Show(OnboardingStep.Habits);
        _buddyView.Visibility = Show(OnboardingStep.Buddy);
        _reminderView.Visibility = Show(OnboardingStep.Reminder);
        StepHost.VerticalAlignment = ViewModel.Step == OnboardingStep.Habits ? VerticalAlignment.Top : VerticalAlignment.Center;

        var showChrome = ViewModel.Step != OnboardingStep.Welcome ? Visibility.Visible : Visibility.Collapsed;
        TopBar.Visibility = showChrome;
        Footer.Visibility = showChrome;

        ApplyChromeTexts();
        UpdateProgressPills();
        UpdateButtons();

        if (_lastRenderedStep != ViewModel.Step)
        {
            _lastRenderedStep = ViewModel.Step;
            StepScroll.ChangeView(null, 0, null, disableAnimation: true);

            if (animate)
            {
                Motion.Enter(StepViewFor(ViewModel.Step));
            }
        }
    }

    private void UpdateProgressPills()
    {
        var active = (Brush)Application.Current.Resources["AccentBrandBrush"];
        var idle = (Brush)Application.Current.Resources["BorderSubtleBrush"];

        for (var i = 0; i < _progressPills.Count; i++)
        {
            _progressPills[i].Background = i <= ViewModel.StepIndex ? active : idle;
            _progressPills[i].Opacity = i < ViewModel.StepIndex ? 0.65 : 1.0;
        }
    }

    private Visibility Show(OnboardingStep step) => ViewModel.Step == step ? Visibility.Visible : Visibility.Collapsed;

    private UIElement StepViewFor(OnboardingStep step) => step switch
    {
        OnboardingStep.Welcome => _welcomeView,
        OnboardingStep.Goals => _goalsView,
        OnboardingStep.Habits => _habitsView,
        OnboardingStep.Buddy => _buddyView,
        _ => _reminderView
    };

    private void UpdateButtons()
    {
        BackButton.IsEnabled = ViewModel.CanGoBack;
        NextButton.IsEnabled = ViewModel.CanGoNext && !ViewModel.IsBusy;
    }

    // ------------------------------------------------------------------ API công khai (MainWindow & SmokeRunner)

    /// <summary>Đổi ngôn ngữ ngay trong lúc đang onboarding mà không thoát khỏi luồng.</summary>
    public void RefreshLanguage()
    {
        ViewModel.RefreshLocalization();
        ApplyChromeTexts();
        RefreshAllViews();
        UpdateButtons();
    }

    /// <summary>Bước nào đang hiển thị (cho smoke test kiểm tra giao diện thật sự đổi bước).</summary>
    public bool IsPanelVisible(OnboardingStep step) => StepViewFor(step).Visibility == Visibility.Visible;

    /// <summary>Dựng lại giao diện theo ViewModel (smoke test đổi ViewModel trực tiếp rồi gọi hàm này).</summary>
    public void RefreshForSmoke() => RebuildAll(animate: false);

    /// <summary>Sang bước kế (dùng cho nút và smoke test).</summary>
    public async Task GoNextAsync()
    {
        if (ViewModel.IsLastStep)
        {
            await FinishAsync();
            return;
        }

        if (await ViewModel.NextAsync())
        {
            RefreshAllViews();
            ApplyStep(animate: true);
        }
    }

    public async Task GoBackAsync()
    {
        await ViewModel.BackAsync();
        RefreshAllViews();
        ApplyStep(animate: true);
    }

    public async Task FinishAsync()
    {
        _reminderView.ShowError(null);
        var result = await ViewModel.FinishAsync();

        if (result.Succeeded)
        {
            Completed?.Invoke(this, result);
            return;
        }

        var message = string.Join(" ", result.Errors.Select(e => ValidationText.For(Ui.Loc, e)).Distinct());
        _reminderView.ShowError(message);
        UpdateButtons();
    }

    // ------------------------------------------------------------------ sự kiện nút shell

    private async Task SkipAsync()
    {
        await ViewModel.SkipAsync();
        Completed?.Invoke(this, null);
    }

    private async void OnNextClick(object sender, RoutedEventArgs e) => await Guard(GoNextAsync);

    private async void OnBackClick(object sender, RoutedEventArgs e) => await Guard(GoBackAsync);

    private async void OnSkipClick(object sender, RoutedEventArgs e) => await Guard(SkipAsync);

    /// <summary>Mọi handler async phải bắt lỗi: một lỗi ở đây không được làm app thoát.</summary>
    private static async Task Guard(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Onboarding lỗi", ex);
        }
    }
}
