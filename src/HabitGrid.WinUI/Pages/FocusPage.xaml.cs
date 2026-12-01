using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.AntiProcrastination;
using HabitGrid.Core.Domain.Focus;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.Theming;
using HabitGrid.WinUI.Controls;
using HabitGrid.WinUI.Controls.Studio;
using HabitGrid.WinUI.Focus;
using HabitGrid.WinUI.Services;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;

namespace HabitGrid.WinUI.Pages;

/// <summary>
/// Trang Focus &amp; Deep Work Studio (Graphite Teal Bento):
/// - Desktop (&gt;= 960 DIP): tỉ lệ 12 cột 7* : 5* — Trái (7*): Hero Timer + Status Chip + Primary CTA + Modes/Presets/TinyStart/Habit;
///   Phải (5*): Ambient &amp; Binaural (PRO) + Deep Work Score.
/// - Narrow (&lt; 960 DIP): xếp dọc Timer -&gt; Audio -&gt; Deep Work Stats.
/// </summary>
public sealed partial class FocusPage : Page, ILocalizablePage
{
    private static readonly int[] WorkChoices = [15, 25, 45, 60];
    private static readonly int[] BreakChoices = [5, 10, 15];
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons");
    private const double WideBreakpoint = 960;
    private const int WaveBars = 28;
    private const double RingSize = 192;
    private const double RingRadius = 88;

    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _tick;
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _wave;
    private readonly ThemeService _theme = App.Host.Get<ThemeService>();
    private readonly List<Rectangle> _bars = [];
    private readonly List<(string Id, Button Btn)> _presetButtons = [];
    private readonly Dictionary<AmbientKind, Slider> _channelSliders = [];

    private bool _stacked;
    private bool _refreshing;

    private FocusMode _mode = FocusMode.Pomodoro;
    private int _workMinutes = 25;
    private int _breakMinutes = 5;
    private ComboBox? _habit;
    private Microsoft.UI.Xaml.Shapes.Path? _arc;
    private TextBlock? _time;
    private TextBlock? _phase;
    private Border? _statusChip;
    private Border? _statusDot;
    private TextBlock? _statusChipText;
    private TextBlock? _linkedBadgeText;
    private Button? _primary;
    private Button? _stop;
    private StackPanel? _setup;
    private FrameworkElement? _workRow;
    private FrameworkElement? _breakRow;
    private Border? _celebrationBanner;
    private TextBlock? _celebrationTitle;
    private TextBlock? _celebrationSub;
    private Button? _play;
    private Button? _autoPlayBtn;
    private Border? _audioErrorBanner;
    private TextBlock? _audioErrorText;
    private string? _audioErrorMessage;
    private StackPanel? _slidersPanel;
    private bool _slidersExpanded;
    private bool _wasActive;
    private int _lastActiveMinutes = 25;
    private Guid? _lastActiveHabitId;
    private bool _autoStartedAmbient;
    private bool _showCelebration;
    private bool _built;

    public FocusPage()
    {
        Model = App.Host.Get<FocusPageModel>();
        InitializeComponent();
        NavigationCacheMode = NavigationCacheMode.Disabled;
        SizeChanged += OnPageSizeChanged;

        _tick = DispatcherQueue.CreateTimer();
        _tick.Interval = TimeSpan.FromMilliseconds(500);
        _tick.Tick += async (_, _) => await RefreshAsync();

        _wave = DispatcherQueue.CreateTimer();
        _wave.Interval = TimeSpan.FromMilliseconds(90);
        _wave.Tick += (_, _) => DrawWave();
    }

    public FocusPageModel Model { get; }

    /// <summary>Hoàn tất khi đã nạp và dựng xong (smoke test chờ).</summary>
    public Task Ready { get; private set; } = Task.CompletedTask;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _theme.Changed += OnThemeChanged;
        Ready = LoadAsync();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        _theme.Changed -= OnThemeChanged;
        _tick.Stop();
        _wave.Stop();
        AmbientMixer.Instance.Changed -= OnMixerChanged;
    }

    private void OnThemeChanged(object? sender, ThemePalette palette)
    {
        if (_built)
        {
            Build();
            _ = RefreshAsync();
            OnMixerChanged(this, EventArgs.Empty);
        }
    }

    private async Task LoadAsync()
    {
        try
        {
            var settings = App.Host.Get<ISettingsStore>();
            await Model.LoadAsync();
            await SafeLoadMixerAsync(settings);

            _mode = Model.Choice.Mode;
            _workMinutes = Math.Max(1, Model.Choice.WorkMinutes);
            _breakMinutes = Math.Max(0, Model.Choice.BreakMinutes);
            Build();
            await RefreshAsync();
            _tick.Start();
            AmbientMixer.Instance.Changed += OnMixerChanged;
            OnMixerChanged(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Mở trang Focus lỗi", ex);
        }
    }

    public void RefreshLanguage()
    {
        if (_built)
        {
            Build();
            _ = RefreshAsync();
            OnMixerChanged(this, EventArgs.Empty);
        }
    }

    private static bool IsVi => Ui.CurrentCulture.TwoLetterISOLanguageName.Equals("vi", StringComparison.OrdinalIgnoreCase);

    private static string L(string vi, string en) => IsVi ? vi : en;

    private static Style Sty(string key) => (Style)Application.Current.Resources[key];

    private static Brush Res(string key) => (Brush)Application.Current.Resources[key];

    private static LinearGradientBrush BreakGradientBrush() => new()
    {
        StartPoint = new Windows.Foundation.Point(0, 0),
        EndPoint = new Windows.Foundation.Point(1, 0),
        GradientStops =
        {
            new GradientStop { Color = Color.FromArgb(0xFF, 0x38, 0xBD, 0xF8), Offset = 0 },
            new GradientStop { Color = Color.FromArgb(0xFF, 0x2D, 0xD4, 0xBF), Offset = 1 }
        }
    };

    private static Border BentoCard(UIElement child, Thickness? padding = null) => new()
    {
        Style = Sty("BentoModuleBorder"),
        CornerRadius = new CornerRadius(18),
        Padding = padding ?? new Thickness(20, 16, 20, 16),
        Child = child
    };

    private static FontIcon GlyphIcon(string glyph, double size, Brush? foreground = null)
    {
        var icon = new FontIcon { FontFamily = IconFont, Glyph = glyph, FontSize = size };
        if (foreground is not null)
        {
            icon.Foreground = foreground;
        }
        return icon;
    }

    private void OnPageSizeChanged(object sender, SizeChangedEventArgs e)
    {
        ApplyResponsiveLayout(e.NewSize.Width);
    }

    private void ApplyResponsiveLayout(double width)
    {
        var shouldStack = width > 0 && width < WideBreakpoint;
        if (shouldStack == _stacked && ColumnsGrid.ColumnDefinitions.Count > 0)
        {
            return;
        }

        _stacked = shouldStack;
        ColumnsGrid.ColumnDefinitions.Clear();
        ColumnsGrid.RowDefinitions.Clear();

        if (shouldStack)
        {
            ColumnsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ColumnsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ColumnsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumn(LeftColumnHost, 0);
            Grid.SetRow(LeftColumnHost, 0);
            Grid.SetColumn(RightColumnHost, 0);
            Grid.SetRow(RightColumnHost, 1);
        }
        else
        {
            ColumnsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7, GridUnitType.Star) });
            ColumnsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5, GridUnitType.Star) });
            ColumnsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumn(LeftColumnHost, 0);
            Grid.SetRow(LeftColumnHost, 0);
            Grid.SetColumn(RightColumnHost, 1);
            Grid.SetRow(RightColumnHost, 0);
        }
    }

    private void Build()
    {
        _bars.Clear();
        _presetButtons.Clear();
        _channelSliders.Clear();

        // Compact 1-line Studio Header
        var header = new Grid { ColumnSpacing = 12 };
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center
        };
        titleRow.Children.Add(new TextBlock
        {
            Text = Ui.T("focus.title"),
            Style = Sty("PageTitleStyle"),
            FontSize = 26,
            LineHeight = 32,
            VerticalAlignment = VerticalAlignment.Center
        });
        titleRow.Children.Add(new TextBlock
        {
            Text = L("· Flowmodoro & Sóng não Binaural", "· Flowmodoro & Binaural Studio"),
            Style = Sty("MetadataTextStyle"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0)
        });
        header.Children.Add(titleRow);

        var minimize = new Button
        {
            Style = Sty("MonochromePillButton"),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12, 6, 12, 6),
            MinHeight = 32,
            VerticalAlignment = VerticalAlignment.Center,
            Content = IconLabel("\uE921", Ui.T("focus.minimize"))
        };
        AutomationProperties.SetName(minimize, Ui.T("focus.minimize"));
        ToolTipService.SetToolTip(minimize, Ui.T("focus.minimize.hint"));
        Motion.Interactive(minimize);
        minimize.Click += (_, _) =>
        {
            if (App.MainWindowInstance?.AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
            {
                presenter.Minimize();
            }
        };
        Grid.SetColumn(minimize, 1);
        header.Children.Add(minimize);

        HeaderHost.Content = header;
        LeftColumnHost.Content = BuildHeroTimerCard();
        RightColumnHost.Content = BuildStudioRightColumn();

        _stacked = false;
        ApplyResponsiveLayout(ActualWidth > 0 ? ActualWidth : 1080);
        _built = true;
    }

    // ---------- Left Column (7*): Hero Focus Timer Card ----------

    private FrameworkElement BuildHeroTimerCard()
    {
        var stack = new StackPanel
        {
            Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        // Top meta strip: Linked habit pill + explicit Status Chip (Ready / Running / Paused / Break / Finished)
        var topStrip = new Grid { ColumnSpacing = 8 };
        topStrip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topStrip.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _linkedBadgeText = new TextBlock
        {
            Text = L("🎯 Tập trung sâu", "🎯 Deep Work"),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = Res("TextPrimaryBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var badge = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(12, 5, 12, 5),
            Background = Res("AccentTintBrush"),
            BorderBrush = Res("BorderActiveBrush"),
            BorderThickness = new Thickness(1),
            Child = _linkedBadgeText
        };
        Grid.SetColumn(badge, 0);
        topStrip.Children.Add(badge);

        _statusDot = new Border
        {
            Width = 8,
            Height = 8,
            CornerRadius = new CornerRadius(4),
            Background = Res("AccentBrandBrush"),
            VerticalAlignment = VerticalAlignment.Center
        };
        _statusChipText = new TextBlock
        {
            Text = L("Sẵn sàng", "Ready"),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = Res("TextPrimaryBrush"),
            VerticalAlignment = VerticalAlignment.Center
        };
        var statusRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center
        };
        statusRow.Children.Add(_statusDot);
        statusRow.Children.Add(_statusChipText);

        _statusChip = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(12, 5, 12, 5),
            Background = Res("Surface2Brush"),
            BorderBrush = Res("StrokeSubtleBrush"),
            BorderThickness = new Thickness(1),
            Child = statusRow
        };
        AutomationProperties.SetName(_statusChip, L("Trạng thái Focus", "Focus status"));
        Grid.SetColumn(_statusChip, 1);
        topStrip.Children.Add(_statusChip);
        stack.Children.Add(topStrip);

        // Circular Progress Ring (192x192, 7px Teal gradient arc)
        var track = new Ellipse
        {
            Width = RingSize - 16,
            Height = RingSize - 16,
            StrokeThickness = 7,
            Stroke = Res("HeatEmptyBrush"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _arc = new Microsoft.UI.Xaml.Shapes.Path
        {
            Stroke = Res("AccentGradientBrush"),
            StrokeThickness = 7,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };

        _time = new TextBlock
        {
            Style = Sty("NumberXLTextStyle"),
            Foreground = Res("TextPrimaryBrush"),
            FontSize = 44,
            LineHeight = 48,
            CharacterSpacing = -20,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        Typography.SetNumeralAlignment(_time, FontNumeralAlignment.Tabular);

        _phase = new TextBlock
        {
            Style = Sty("SectionHeaderStyle"),
            Foreground = Res("TextSecondaryBrush"),
            FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        var center = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Spacing = 3
        };
        center.Children.Add(_time);
        center.Children.Add(_phase);

        var ringHost = new Grid
        {
            Width = RingSize,
            Height = RingSize,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 2)
        };
        ringHost.Children.Add(track);
        ringHost.Children.Add(_arc);
        ringHost.Children.Add(center);
        AutomationProperties.SetName(ringHost, Ui.T("focus.title"));
        stack.Children.Add(ringHost);

        // Celebration Banner (shown after completing a session)
        _celebrationBanner = BuildCelebrationBanner();
        _celebrationBanner.Visibility = _showCelebration ? Visibility.Visible : Visibility.Collapsed;
        stack.Children.Add(_celebrationBanner);

        // Single prominent Teal #94F5D3 Primary CTA + secondary Stop button
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _primary = new Button
        {
            Style = Sty("PrimaryCtaStyle"),
            MinWidth = 156,
            MinHeight = 40,
            Padding = new Thickness(24, 9, 24, 9),
            FontSize = 14,
            FontWeight = FontWeights.Bold
        };
        AutomationProperties.SetName(_primary, Ui.T("focus.start"));
        Motion.Interactive(_primary);
        _primary.Click += async (_, _) => await OnPrimaryAsync();

        _stop = new Button
        {
            Style = Sty("MacSecondaryButtonStyle"),
            Content = Ui.T("focus.stop"),
            CornerRadius = new CornerRadius(999),
            MinWidth = 96,
            MinHeight = 40,
            Padding = new Thickness(18, 8, 18, 8),
            Visibility = Visibility.Collapsed
        };
        AutomationProperties.SetName(_stop, Ui.T("focus.stop"));
        Motion.Interactive(_stop);
        _stop.Click += async (_, _) =>
        {
            try
            {
                await Model.StopAsync();
                if (_autoStartedAmbient && AmbientMixer.Instance.IsPlaying)
                {
                    SafePauseMixer();
                    _autoStartedAmbient = false;
                }
                await Task.Delay(500);
                await ReloadStatsAsync();
            }
            catch (Exception ex)
            {
                App.Host.Get<IAppLogger>().Error("Dừng phiên Focus lỗi", ex);
            }
        };

        buttons.Children.Add(_primary);
        buttons.Children.Add(_stop);
        stack.Children.Add(buttons);

        stack.Children.Add(BuildSetup());
        return BentoCard(stack, new Thickness(20, 16, 20, 18));
    }

    private Border BuildCelebrationBanner()
    {
        var inner = new StackPanel { Spacing = 10 };
        var topRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center };
        topRow.Children.Add(new TextBlock { Text = "🥳", FontSize = 22, VerticalAlignment = VerticalAlignment.Center });

        var textCol = new StackPanel { Spacing = 2 };
        _celebrationTitle = new TextBlock
        {
            Text = L("Hoàn thành phiên tập trung!", "Focus session complete!"),
            FontSize = 14,
            FontWeight = FontWeights.Bold,
            Foreground = Res("TextPrimaryBrush")
        };
        _celebrationSub = new TextBlock
        {
            Text = L("+25 phút đã ghi nhận · Tuyệt vời!", "+25 min logged · Awesome work!"),
            FontSize = 12,
            Foreground = Res("TextSecondaryBrush")
        };
        textCol.Children.Add(_celebrationTitle);
        textCol.Children.Add(_celebrationSub);
        topRow.Children.Add(textCol);
        inner.Children.Add(topRow);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
        var breakBtn = new Button
        {
            Style = Sty("MacSecondaryButtonStyle"),
            Content = L("☕ Nghỉ 5 phút", "☕ 5 min break"),
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(14, 6, 14, 6),
            FontSize = 12
        };
        AutomationProperties.SetName(breakBtn, L("Nghỉ 5 phút", "5 min break"));
        breakBtn.Click += async (_, _) =>
        {
            _showCelebration = false;
            if (_celebrationBanner is not null) _celebrationBanner.Visibility = Visibility.Collapsed;
            await Model.StartAsync(new FocusChoice(FocusMode.Countdown, 5, 0, null), DateTime.UtcNow);
            await RefreshAsync();
        };

        var dismissBtn = new Button
        {
            Style = Sty("MacSecondaryButtonStyle"),
            Content = L("Đóng", "Dismiss"),
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(14, 6, 14, 6),
            FontSize = 12
        };
        AutomationProperties.SetName(dismissBtn, L("Đóng thông báo", "Dismiss celebration"));
        dismissBtn.Click += (_, _) =>
        {
            _showCelebration = false;
            if (_celebrationBanner is not null) _celebrationBanner.Visibility = Visibility.Collapsed;
            UpdateStatusChip(FocusDisplay.Idle);
        };

        actions.Children.Add(breakBtn);
        actions.Children.Add(dismissBtn);
        inner.Children.Add(actions);

        return new Border
        {
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(16, 12, 16, 12),
            Background = Res("AccentTintBrush"),
            BorderBrush = Res("BorderActiveBrush"),
            BorderThickness = new Thickness(1),
            Child = inner
        };
    }

    /// <summary>Chọn chế độ, số phút, Tiny Start và thói quen liên kết; đặt gọn dưới đồng hồ khi chưa có phiên.</summary>
    private StackPanel BuildSetup()
    {
        _setup = new StackPanel
        {
            Spacing = 10,
            MaxWidth = 480,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 4, 0, 0)
        };

        // Mode segmented bar (Pomodoro | Flowmodoro | Stopwatch)
        var modeTrack = new Border
        {
            Style = Sty("SubHubSegmentedBar"),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(3)
        };
        var modeGrid = new Grid { ColumnSpacing = 4 };
        var modeDefs = new[]
        {
            (FocusMode.Pomodoro, "focus.mode.pomodoro"),
            (FocusMode.Flowmodoro, "focus.flowmodoro"),
            (FocusMode.Stopwatch, "focus.mode.stopwatch")
        };
        var modeButtons = new List<Button>();

        for (var i = 0; i < modeDefs.Length; i++)
        {
            var (mode, key) = modeDefs[i];
            modeGrid.ColumnDefinitions.Add(new ColumnDefinition());
            var btn = new Button
            {
                Content = Ui.T(key),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                MinHeight = 32,
                Padding = new Thickness(8, 4, 8, 4),
                FontSize = 12.5,
                CornerRadius = new CornerRadius(9),
                BorderThickness = new Thickness(0)
            };
            AutomationProperties.SetName(btn, Ui.T(key));
            ApplyModePillVisual(btn, _mode == mode);
            btn.Click += async (_, _) =>
            {
                _mode = mode;
                for (var j = 0; j < modeButtons.Count; j++)
                {
                    ApplyModePillVisual(modeButtons[j], modeDefs[j].Item1 == _mode);
                }
                ApplyModeVisibility();
                await RefreshAsync();
            };
            modeButtons.Add(btn);
            Grid.SetColumn(btn, i);
            modeGrid.Children.Add(btn);
        }

        modeTrack.Child = modeGrid;
        _setup.Children.Add(modeTrack);

        // Duration presets (15m · 25m · 45m · 60m)
        _workRow = CompactMinuteRow(Ui.T("focus.minutes"), WorkChoices, () => _workMinutes, v => _workMinutes = v);
        _setup.Children.Add(_workRow);

        // Break duration row (Pomodoro only)
        _breakRow = CompactMinuteRow(Ui.T("focus.break"), BreakChoices, () => _breakMinutes, v => _breakMinutes = v, compact: true);
        _setup.Children.Add(_breakRow);

        // Bottom controls row: ⚡ 2m Tiny Start + Habit picker
        var footerSetup = new Grid { ColumnSpacing = 8 };
        footerSetup.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footerSetup.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var tinyStartBtn = new Button
        {
            Style = Sty("MonochromePillButton"),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 6, 12, 6),
            MinHeight = 34,
            Background = Res("AccentTintBrush"),
            BorderBrush = Res("BorderActiveBrush"),
            Content = new TextBlock
            {
                Text = "⚡ " + Ui.T("tinystart.cta"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = Res("TextPrimaryBrush")
            }
        };
        AutomationProperties.SetName(tinyStartBtn, Ui.T("tinystart.title"));
        ToolTipService.SetToolTip(tinyStartBtn, Ui.T("tinystart.subtitle"));
        Motion.Interactive(tinyStartBtn);
        tinyStartBtn.Click += async (_, _) =>
        {
            if (XamlRoot is null) return;
            var selectedId = (_habit?.SelectedItem as ComboBoxItem)?.Tag as Guid?;
            var linkedHabit = selectedId is { } id ? Model.Candidates.FirstOrDefault(h => h.Id == id) : null;
            await TinyStartDialog.ShowAsync(XamlRoot, linkedHabit);
        };
        Grid.SetColumn(tinyStartBtn, 0);
        footerSetup.Children.Add(tinyStartBtn);

        _habit = new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            MinHeight = 34,
            FontSize = 12.5
        };
        _habit.Items.Add(new ComboBoxItem { Content = "🎯 " + Ui.T("focus.habit.none"), Tag = null });

        foreach (var habit in Model.Candidates)
        {
            var emoji = habit.Icon.Value.StartsWith(HabitIcon.EmojiPrefix, StringComparison.Ordinal)
                ? habit.Icon.Value[HabitIcon.EmojiPrefix.Length..] + " "
                : "✨ ";
            _habit.Items.Add(new ComboBoxItem { Content = emoji + habit.Name, Tag = habit.Id });
        }

        _habit.SelectedIndex = Math.Max(0, Model.Candidates.ToList().FindIndex(h => h.Id == Model.Choice.HabitId) + 1);
        _habit.SelectionChanged += (_, _) => UpdateLinkedBadge(null);
        AutomationProperties.SetName(_habit, Ui.T("focus.habit"));
        Grid.SetColumn(_habit, 1);
        footerSetup.Children.Add(_habit);

        _setup.Children.Add(footerSetup);

        ApplyModeVisibility();
        return _setup;
    }

    private static void ApplyModePillVisual(Button btn, bool active)
    {
        btn.Background = active ? Res("AccentBrandBrush") : new SolidColorBrush(Colors.Transparent);
        btn.Foreground = active ? Res("OnAccentBrush") : Res("TextSecondaryBrush");
        btn.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
    }

    private FrameworkElement CompactMinuteRow(string label, int[] choices, Func<int> get, Action<int> set, bool compact = false)
    {
        var row = new HabitGrid.WinUI.Controls.WrapPanel
        {
            HorizontalSpacing = 6,
            VerticalSpacing = 6,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        row.Children.Add(new TextBlock
        {
            Text = (compact ? "☕ " : "") + label + ":",
            Style = Sty("MetadataTextStyle"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 2, 0)
        });

        var values = choices.Contains(get()) ? choices : [.. choices, get()];
        var buttons = new List<(int Val, Button Btn)>();

        foreach (var value in values.Order())
        {
            var text = $"{value}m";
            var btn = new Button
            {
                Content = text,
                MinWidth = compact ? 44 : 56,
                MinHeight = 30,
                Padding = new Thickness(10, 4, 10, 4),
                FontSize = 12,
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1)
            };
            AutomationProperties.SetName(btn, $"{label}: {Ui.Loc.Format("focus.min", value)}");
            ApplyDurationPillVisual(btn, value == get());
            btn.Click += async (_, _) =>
            {
                set(value);
                foreach (var (v, b) in buttons)
                {
                    ApplyDurationPillVisual(b, v == value);
                }
                await RefreshAsync();
            };
            buttons.Add((value, btn));
            row.Children.Add(btn);
        }

        return row;
    }

    private static void ApplyDurationPillVisual(Button btn, bool active)
    {
        btn.Background = active ? Res("AccentTintBrush") : Res("Surface2Brush");
        btn.BorderBrush = active ? Res("BorderActiveBrush") : Res("StrokeSubtleBrush");
        btn.Foreground = active ? Res("AccentBrandBrush") : Res("TextSecondaryBrush");
        btn.FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
    }

    public async Task StartTinyStartAsync(TinyStartPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var minutes = Math.Max(1, (int)Math.Ceiling(plan.DurationSeconds / 60.0));
        _mode = FocusMode.Pomodoro;
        _workMinutes = minutes;
        _breakMinutes = 0;
        _lastActiveMinutes = minutes;
        _lastActiveHabitId = plan.HabitId;
        _showCelebration = false;
        if (_celebrationBanner is not null)
        {
            _celebrationBanner.Visibility = Visibility.Collapsed;
        }

        if (_habit is not null && plan.HabitId is { } hid)
        {
            var idx = Model.Candidates.ToList().FindIndex(h => h.Id == hid);
            if (idx >= 0)
            {
                _habit.SelectedIndex = idx + 1;
            }
        }

        await Model.StartAsync(new FocusChoice(FocusMode.Pomodoro, minutes, 0, plan.HabitId), DateTime.UtcNow);
        await RefreshAsync();
    }

    private void ApplyModeVisibility()
    {
        if (_workRow is not null)
        {
            _workRow.Visibility = _mode is FocusMode.Stopwatch or FocusMode.Flowmodoro ? Visibility.Collapsed : Visibility.Visible;
        }

        if (_breakRow is not null)
        {
            _breakRow.Visibility = _mode == FocusMode.Pomodoro ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private async Task OnPrimaryAsync()
    {
        var display = await Model.DisplayAsync(DateTime.UtcNow);
        var mixer = AmbientMixer.Instance;

        if (display.IsActive)
        {
            await Model.ToggleAsync(DateTime.UtcNow);
            if (_autoStartedAmbient)
            {
                if (!display.IsPaused && mixer.IsPlaying)
                {
                    SafePauseMixer();
                }
                else if (display.IsPaused && mixer.AutoPlayWithFocus && mixer.HasActiveChannel)
                {
                    await SafePlayMixerAsync();
                }
            }
            await RefreshAsync();
            return;
        }

        _showCelebration = false;
        if (_celebrationBanner is not null)
        {
            _celebrationBanner.Visibility = Visibility.Collapsed;
        }

        var habit = (_habit?.SelectedItem as ComboBoxItem)?.Tag as Guid?;
        _lastActiveMinutes = _workMinutes;
        _lastActiveHabitId = habit;
        await Model.StartAsync(new FocusChoice(_mode, _workMinutes, _breakMinutes, habit), DateTime.UtcNow);

        // Auto-play ambient soundscape if enabled & not muted (never blocks or crashes timer if audio device fails)
        if (mixer.AutoPlayWithFocus && mixer.HasActiveChannel && !mixer.IsPlaying)
        {
            var settings = App.Host.Get<ISettingsStore>();
            var muted = string.Equals(await settings.GetAsync("v4.audio.muted"), "1", StringComparison.Ordinal);
            if (!muted)
            {
                _autoStartedAmbient = true;
                await SafePlayMixerAsync();
            }
        }

        await RefreshAsync();
    }

    // ---------- Right Column (5*): Ambient & Binaural (PRO) + Deep Work Score ----------

    private StackPanel BuildStudioRightColumn()
    {
        var right = new StackPanel { Spacing = 12 };
        right.Children.Add(BuildAmbientCard());
        right.Children.Add(BuildStatsAndChartCard());
        return right;
    }

    private FrameworkElement BuildAmbientCard()
    {
        var mixer = AmbientMixer.Instance;
        var settings = App.Host.Get<ISettingsStore>();
        var stack = new StackPanel { Spacing = 10 };

        var head = new Grid { ColumnSpacing = 6 };
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        titleRow.Children.Add(new TextBlock
        {
            Text = "🎧 " + L("ÂM NỀN & BINAURAL", "AMBIENT & BINAURAL"),
            Style = Sty("SectionHeaderStyle"),
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center
        });
        titleRow.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(6, 2, 6, 2),
            Background = Res("AccentTintBrush"),
            BorderBrush = Res("BorderActiveBrush"),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = "PRO",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Res("AccentBrandBrush")
            }
        });
        head.Children.Add(titleRow);

        _autoPlayBtn = new Button
        {
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(10, 4, 10, 4),
            MinHeight = 30,
            FontSize = 11.5,
            BorderThickness = new Thickness(1),
            Content = L("Tự phát", "Auto-play")
        };
        ToolTipService.SetToolTip(_autoPlayBtn, L("Tự động phát âm thanh nền khi bắt đầu Focus", "Auto-play ambient sound when starting Focus"));
        AutomationProperties.SetName(_autoPlayBtn, L("Tự phát cùng Focus", "Auto-play with Focus"));
        ApplyAutoPlayVisual();
        _autoPlayBtn.Click += async (_, _) =>
        {
            try
            {
                await mixer.SetAutoPlayAsync(!mixer.AutoPlayWithFocus, settings);
                ApplyAutoPlayVisual();
            }
            catch (Exception ex)
            {
                ReportAudioFailure(ex);
            }
        };
        Grid.SetColumn(_autoPlayBtn, 1);
        head.Children.Add(_autoPlayBtn);

        _play = new Button
        {
            Style = Sty("MonochromePillButton"),
            CornerRadius = new CornerRadius(999),
            MinWidth = 78,
            MinHeight = 30,
            Padding = new Thickness(14, 4, 14, 4),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold
        };
        AutomationProperties.SetName(_play, Ui.T("focus.ambient.play"));
        _play.Click += async (_, _) =>
        {
            _autoStartedAmbient = false;
            if (mixer.IsPlaying)
            {
                SafePauseMixer();
            }
            else
            {
                await SafePlayMixerAsync();
            }
        };
        Grid.SetColumn(_play, 2);
        head.Children.Add(_play);
        stack.Children.Add(head);

        // Inline non-crashing audio fallback notice
        _audioErrorText = new TextBlock
        {
            Text = _audioErrorMessage ?? string.Empty,
            FontSize = 11.5,
            Foreground = Res("WarningBrush"),
            TextWrapping = TextWrapping.Wrap
        };
        _audioErrorBanner = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10, 6, 10, 6),
            Background = Res("Surface2Brush"),
            BorderBrush = Res("WarningBrush"),
            BorderThickness = new Thickness(1),
            Visibility = string.IsNullOrEmpty(_audioErrorMessage) ? Visibility.Collapsed : Visibility.Visible,
            Child = _audioErrorText
        };
        stack.Children.Add(_audioErrorBanner);

        // 4 One-tap curated presets (crisp 2x2 grid)
        var presets = new (string Id, string Label)[]
        {
            ("rain", L("🌧️ Mưa đêm", "🌧️ Night Rain")),
            ("cafe", L("☕ Nâu ấm", "☕ Warm Cafe")),
            ("ocean", L("🌊 Sóng biển", "🌊 Ocean")),
            ("silent", L("🔇 Tĩnh lặng", "🔇 Silent"))
        };
        var presetGrid = new Grid { ColumnSpacing = 6, RowSpacing = 6 };
        presetGrid.ColumnDefinitions.Add(new ColumnDefinition());
        presetGrid.ColumnDefinitions.Add(new ColumnDefinition());
        presetGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        presetGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var i = 0; i < presets.Length; i++)
        {
            var (pid, label) = presets[i];
            var btn = new Button
            {
                Content = label,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 5, 10, 5),
                MinHeight = 32,
                FontSize = 12,
                BorderThickness = new Thickness(1)
            };
            AutomationProperties.SetName(btn, label);
            btn.Click += async (_, _) =>
            {
                try
                {
                    ClearAudioError();
                    await mixer.ApplyPresetAsync(pid, settings);
                    SyncMixerControls();
                }
                catch (Exception ex)
                {
                    ReportAudioFailure(ex);
                }
            };
            _presetButtons.Add((pid, btn));
            Grid.SetRow(btn, i / 2);
            Grid.SetColumn(btn, i % 2);
            presetGrid.Children.Add(btn);
        }
        stack.Children.Add(presetGrid);

        // Binaural Beats (PRO Stereo Synth, crisp 2x2 grid)
        var entitlements = App.Host.Get<IEntitlements>();
        var binauralGrid = new Grid { ColumnSpacing = 6, RowSpacing = 6 };
        binauralGrid.ColumnDefinitions.Add(new ColumnDefinition());
        binauralGrid.ColumnDefinitions.Add(new ColumnDefinition());
        binauralGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        binauralGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var binaurals = new (AmbientKind Kind, string Key)[]
        {
            (AmbientKind.BinauralAlpha, "focus.binaural.alpha"),
            (AmbientKind.BinauralBeta, "focus.binaural.beta"),
            (AmbientKind.BinauralTheta, "focus.binaural.theta"),
            (AmbientKind.BinauralGamma, "focus.binaural.gamma")
        };
        for (var i = 0; i < binaurals.Length; i++)
        {
            var (capturedKind, key) = binaurals[i];
            var locked = !entitlements.CanUseBinauralAudio;
            var active = mixer.VolumeOf(capturedKind) > 0.05;
            var labelText = (locked ? "🔒 " : "🧠 ") + Ui.T(key);
            var btn = new Button
            {
                Content = labelText,
                Style = Sty("MonochromePillButton"),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(8, 4, 8, 4),
                MinHeight = 30,
                FontSize = 11.5,
                Background = active ? Res("AccentTintBrush") : Res("Surface2Brush"),
                BorderBrush = active ? Res("BorderActiveBrush") : Res("StrokeSubtleBrush")
            };
            AutomationProperties.SetName(btn, Ui.T(key));
            btn.Click += async (_, _) =>
            {
                if (!App.Host.Get<IEntitlements>().CanUseBinauralAudio)
                {
                    if (XamlRoot is not null)
                    {
                        await HabitGrid.WinUI.Plus.PaywallDialog.ShowAsync(XamlRoot, HabitGrid.Presentation.ViewModels.PaywallSource.Settings);
                    }
                    return;
                }

                try
                {
                    ClearAudioError();
                    var nextVol = mixer.VolumeOf(capturedKind) > 0.05 ? 0.0 : 0.45;
                    await mixer.SetVolumeAsync(capturedKind, nextVol, settings);
                    if (nextVol > 0 && !mixer.IsPlaying)
                    {
                        await SafePlayMixerAsync();
                    }

                    btn.Background = nextVol > 0 ? Res("AccentTintBrush") : Res("Surface2Brush");
                    btn.BorderBrush = nextVol > 0 ? Res("BorderActiveBrush") : Res("StrokeSubtleBrush");
                }
                catch (Exception ex)
                {
                    ReportAudioFailure(ex);
                }
            };
            Grid.SetRow(btn, i / 2);
            Grid.SetColumn(btn, i % 2);
            binauralGrid.Children.Add(btn);
        }
        stack.Children.Add(binauralGrid);

        // Live Audio Waveform Visualizer (compact)
        var waveBox = new Border
        {
            Background = Res("CanvasBrush"),
            BorderBrush = Res("StrokeSubtleBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 6, 8, 6)
        };
        var wave = new Grid { Height = 26, ColumnSpacing = 3 };
        var waveBrush = Res("AccentGradientBrush");
        for (var i = 0; i < WaveBars; i++)
        {
            wave.ColumnDefinitions.Add(new ColumnDefinition());
            var bar = new Rectangle
            {
                RadiusX = 2,
                RadiusY = 2,
                Height = 4,
                VerticalAlignment = VerticalAlignment.Center,
                Fill = waveBrush,
                Opacity = 0.88
            };
            Grid.SetColumn(bar, i);
            wave.Children.Add(bar);
            _bars.Add(bar);
        }
        waveBox.Child = wave;
        stack.Children.Add(waveBox);

        // Collapsible fine-tune 5-channel sliders
        var toggleSliders = new Button
        {
            Style = Sty("MonochromePillButton"),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 4, 10, 4),
            FontSize = 11.5,
            HorizontalAlignment = HorizontalAlignment.Left,
            Content = L(_slidersExpanded ? "▾ Ẩn tinh chỉnh kênh" : "▸ Tinh chỉnh 5 kênh âm thanh", _slidersExpanded ? "▾ Hide fine-tune mixer" : "▸ Fine-tune 5 sound channels")
        };
        AutomationProperties.SetName(toggleSliders, L("Tinh chỉnh âm thanh nền", "Fine-tune ambient channels"));

        _slidersPanel = new StackPanel
        {
            Spacing = 6,
            Visibility = _slidersExpanded ? Visibility.Visible : Visibility.Collapsed
        };

        toggleSliders.Click += (_, _) =>
        {
            _slidersExpanded = !_slidersExpanded;
            _slidersPanel.Visibility = _slidersExpanded ? Visibility.Visible : Visibility.Collapsed;
            toggleSliders.Content = L(_slidersExpanded ? "▾ Ẩn tinh chỉnh kênh" : "▸ Tinh chỉnh 5 kênh âm thanh", _slidersExpanded ? "▾ Hide fine-tune mixer" : "▸ Fine-tune 5 sound channels");
        };
        stack.Children.Add(toggleSliders);

        foreach (var kind in Enum.GetValues<AmbientKind>())
        {
            var row = new Grid { ColumnSpacing = 10 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(126) });
            row.ColumnDefinitions.Add(new ColumnDefinition());

            var labelRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            labelRow.Children.Add(GlyphIcon(AmbientGlyph(kind), 13, Res("TextSecondaryBrush")));
            labelRow.Children.Add(new TextBlock
            {
                Text = Ui.T("focus.ambient." + kind),
                FontSize = 12,
                Foreground = Res("TextPrimaryBrush"),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            row.Children.Add(labelRow);

            var slider = new Slider
            {
                Minimum = 0,
                Maximum = 100,
                Value = mixer.VolumeOf(kind) * 100,
                StepFrequency = 5,
                VerticalAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(slider, Ui.T("focus.ambient." + kind));
            var capturedKind = kind;
            slider.ValueChanged += async (_, e) =>
            {
                if (Math.Abs((mixer.VolumeOf(capturedKind) * 100) - e.NewValue) > 0.5)
                {
                    try
                    {
                        await mixer.SetVolumeAsync(capturedKind, e.NewValue / 100, settings);
                        UpdatePresetHighlights();
                    }
                    catch (Exception ex)
                    {
                        ReportAudioFailure(ex);
                    }
                }
            };
            _channelSliders[kind] = slider;
            Grid.SetColumn(slider, 1);
            row.Children.Add(slider);
            _slidersPanel.Children.Add(row);
        }

        stack.Children.Add(_slidersPanel);
        UpdatePresetHighlights();
        return BentoCard(stack, new Thickness(16, 14, 16, 14));
    }

    private async Task SafeLoadMixerAsync(ISettingsStore settings)
    {
        try
        {
            await AmbientMixer.Instance.LoadAsync(settings);
        }
        catch (Exception ex)
        {
            ReportAudioFailure(ex);
        }
    }

    private async Task SafePlayMixerAsync()
    {
        try
        {
            ClearAudioError();
            await AmbientMixer.Instance.PlayAsync();
        }
        catch (Exception ex)
        {
            ReportAudioFailure(ex);
        }
    }

    private void SafePauseMixer()
    {
        try
        {
            AmbientMixer.Instance.Pause();
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Tạm dừng âm nền Focus lỗi", ex);
        }
    }

    private void ClearAudioError()
    {
        _audioErrorMessage = null;
        if (_audioErrorBanner is not null)
        {
            _audioErrorBanner.Visibility = Visibility.Collapsed;
        }
    }

    private void ReportAudioFailure(Exception ex)
    {
        App.Host.Get<IAppLogger>().Error("Thiết bị âm thanh Focus gặp sự cố (tiếp tục bộ đếm giờ an toàn)", ex);
        _audioErrorMessage = L(
            "Không thể phát âm thanh trên thiết bị này — bộ đếm Focus vẫn chạy bình thường.",
            "Audio playback unavailable on this device — Focus timer continues normally.");
        if (_audioErrorText is not null && _audioErrorBanner is not null)
        {
            _audioErrorText.Text = _audioErrorMessage;
            _audioErrorBanner.Visibility = Visibility.Visible;
        }
        if (_play is not null)
        {
            _play.Content = Ui.T("focus.ambient.play");
        }
    }

    private void ApplyAutoPlayVisual()
    {
        if (_autoPlayBtn is null) return;
        var on = AmbientMixer.Instance.AutoPlayWithFocus;
        _autoPlayBtn.Background = on ? Res("AccentTintBrush") : Res("Surface2Brush");
        _autoPlayBtn.BorderBrush = on ? Res("BorderActiveBrush") : Res("StrokeSubtleBrush");
        _autoPlayBtn.Foreground = on ? Res("AccentBrandBrush") : Res("TextSecondaryBrush");
    }

    private void UpdatePresetHighlights()
    {
        var active = AmbientMixer.Instance.ActivePresetId;
        foreach (var (id, btn) in _presetButtons)
        {
            var isMatch = id == active;
            btn.Background = isMatch ? Res("AccentTintBrush") : Res("Surface2Brush");
            btn.BorderBrush = isMatch ? Res("BorderActiveBrush") : Res("StrokeSubtleBrush");
            btn.Foreground = isMatch ? Res("AccentBrandBrush") : Res("TextSecondaryBrush");
            btn.FontWeight = isMatch ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }

    private void SyncMixerControls()
    {
        var mixer = AmbientMixer.Instance;
        foreach (var (kind, slider) in _channelSliders)
        {
            var target = mixer.VolumeOf(kind) * 100;
            if (Math.Abs(slider.Value - target) > 0.5)
            {
                slider.Value = target;
            }
        }
        UpdatePresetHighlights();
    }

    // 2) Compact Deep Work Score & Today Focus Minutes Bento Tile
    private FrameworkElement BuildStatsAndChartCard()
    {
        var s = Model.Stats;
        var stack = new StackPanel { Spacing = 10 };

        var deepWorkScore = s.TodayMinutes <= 0
            ? 0
            : Math.Clamp((int)Math.Round(s.TodayMinutes * 100.0 / 90.0), 15, 100);

        var head = new Grid { ColumnSpacing = 8 };
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        head.Children.Add(new TextBlock
        {
            Text = "⚡ " + L("ĐIỂM DEEP WORK", "DEEP WORK SCORE"),
            Style = Sty("SectionHeaderStyle"),
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center
        });

        var scoreText = new TextBlock
        {
            Text = $"{deepWorkScore} / 100",
            FontSize = 11.5,
            FontWeight = FontWeights.Bold,
            Foreground = Res("AccentBrandBrush")
        };
        Typography.SetNumeralAlignment(scoreText, FontNumeralAlignment.Tabular);
        var scorePill = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 3, 8, 3),
            Background = Res("AccentTintBrush"),
            BorderBrush = Res("BorderActiveBrush"),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = scoreText
        };
        Grid.SetColumn(scorePill, 1);
        head.Children.Add(scorePill);
        stack.Children.Add(head);

        var kpis = new Grid { ColumnSpacing = 8 };
        var items = new (string Label, string Value, bool Accent)[]
        {
            (Ui.T("focus.today"), Duration(s.TodayMinutes), true),
            (Ui.T("focus.week"), Duration(s.WeekMinutes), false),
            (L("Phiên", "Sessions"), s.Sessions.ToString(), false)
        };

        for (var i = 0; i < items.Length; i++)
        {
            kpis.ColumnDefinitions.Add(new ColumnDefinition());
            var tile = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 8, 10, 8),
                Background = items[i].Accent ? Res("AccentTintBrush") : Res("CanvasBrush"),
                BorderBrush = items[i].Accent ? Res("BorderActiveBrush") : Res("StrokeSubtleBrush"),
                BorderThickness = new Thickness(1)
            };
            var inner = new StackPanel { Spacing = 2 };
            inner.Children.Add(new TextBlock
            {
                Text = items[i].Label.ToUpperInvariant(),
                Style = Sty("SectionHeaderStyle"),
                FontSize = 10
            });
            var valText = new TextBlock
            {
                Text = items[i].Value,
                Style = Sty("MetricNumberStyle"),
                FontSize = 18,
                LineHeight = 22,
                Foreground = Res("TextPrimaryBrush")
            };
            Typography.SetNumeralAlignment(valText, FontNumeralAlignment.Tabular);
            inner.Children.Add(valText);
            tile.Child = inner;
            AutomationProperties.SetName(tile, $"{items[i].Label}: {items[i].Value}");
            Grid.SetColumn(tile, i);
            kpis.Children.Add(tile);
        }
        stack.Children.Add(kpis);
        stack.Children.Add(BuildBars(s));

        return BentoCard(stack, new Thickness(16, 14, 16, 14));
    }

    private static FrameworkElement BuildBars(FocusStatsData s)
    {
        var max = Math.Max(1, s.Last7Days.Max(d => d.Minutes));
        var bars = new Grid { ColumnSpacing = 6, Height = 64, Margin = new Thickness(0, 2, 0, 0) };
        var culture = Ui.CurrentCulture;
        var accent = Res("AccentGradientBrush");

        for (var i = 0; i < s.Last7Days.Count; i++)
        {
            bars.ColumnDefinitions.Add(new ColumnDefinition());
            var (day, minutes) = s.Last7Days[i];
            var column = new Grid { RowSpacing = 4 };
            column.RowDefinitions.Add(new RowDefinition());
            column.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var bar = new Rectangle
            {
                Width = 16,
                Height = Math.Max(minutes == 0 ? 4 : 8, 42.0 * minutes / max),
                RadiusX = 4,
                RadiusY = 4,
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Center,
                Fill = minutes == 0 ? Res("HeatEmptyBrush") : accent
            };
            ToolTipService.SetToolTip(bar, $"{Ui.LongDate(day)}: {Ui.Loc.Format("focus.min", minutes)}");
            column.Children.Add(bar);

            var label = new TextBlock
            {
                Text = culture.DateTimeFormat.GetAbbreviatedDayName(day.DayOfWeek),
                FontSize = 10.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                Style = Sty("MetricLabelStyle")
            };
            Grid.SetRow(label, 1);
            column.Children.Add(label);
            AutomationProperties.SetName(column, $"{Ui.LongDate(day)}: {Ui.Loc.Format("focus.min", minutes)}");
            Grid.SetColumn(column, i);
            bars.Children.Add(column);
        }

        return bars;
    }

    private static string Duration(int minutes)
    {
        var (h, m) = FocusStats.Split(minutes);
        return h > 0 ? Ui.Loc.Format("focus.hm", h, m) : Ui.Loc.Format("focus.min", m);
    }

    private static string AmbientGlyph(AmbientKind kind) => kind switch
    {
        AmbientKind.White => "\uE753",
        AmbientKind.Pink => "\uE9CA",
        AmbientKind.Brown => "\uE706",
        AmbientKind.Rain => "\uE9C0",
        _ => "\uE774"
    };

    private static StackPanel IconLabel(string glyph, string text)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(GlyphIcon(glyph, 13));
        panel.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        return panel;
    }

    private void OnMixerChanged(object? sender, EventArgs e)
    {
        var playing = AmbientMixer.Instance.IsPlaying;

        if (_play is not null)
        {
            _play.Content = Ui.T(playing ? "focus.ambient.pause" : "focus.ambient.play");
            _play.Background = playing ? Res("AccentTintBrush") : Res("Surface2Brush");
            _play.BorderBrush = playing ? Res("BorderActiveBrush") : Res("StrokeSubtleBrush");
            _play.Foreground = playing ? Res("AccentBrandBrush") : Res("TextPrimaryBrush");
            AutomationProperties.SetName(_play, _play.Content.ToString() ?? string.Empty);
        }

        UpdatePresetHighlights();
        ApplyAutoPlayVisual();

        if (playing)
        {
            _wave.Start();
        }
        else
        {
            _wave.Stop();
            DrawWave();
        }
    }

    private void DrawWave()
    {
        var mixer = AmbientMixer.Instance;
        for (var i = 0; i < _bars.Count; i++)
        {
            var level = mixer.LevelAt(-(_bars.Count - i) * 0.06);
            _bars[i].Height = Math.Max(4, level * 24);
        }
    }

    private void UpdateLinkedBadge(Guid? activeHabitId)
    {
        if (_linkedBadgeText is null) return;
        var habitId = activeHabitId ?? (_habit?.SelectedItem as ComboBoxItem)?.Tag as Guid?;
        var matched = habitId is { } id ? Model.Candidates.FirstOrDefault(h => h.Id == id) : null;
        if (matched is not null)
        {
            var emoji = matched.Icon.Value.StartsWith(HabitIcon.EmojiPrefix, StringComparison.Ordinal)
                ? matched.Icon.Value[HabitIcon.EmojiPrefix.Length..]
                : "✨";
            _linkedBadgeText.Text = $"{emoji} {matched.Name}";
        }
        else
        {
            _linkedBadgeText.Text = L("🎯 Tập trung sâu", "🎯 Deep Work");
        }
    }

    private void UpdateStatusChip(FocusDisplay display)
    {
        if (_statusChip is null || _statusDot is null || _statusChipText is null) return;

        string label;
        Brush dotBrush;
        Brush borderBrush;
        Brush bgBrush;

        if (!display.IsActive && _showCelebration)
        {
            label = L("Hoàn thành", "Finished");
            dotBrush = Res("SuccessBrush");
            borderBrush = Res("BorderActiveBrush");
            bgBrush = Res("AccentTintBrush");
        }
        else if (display.Phase == FocusPhase.Break)
        {
            label = L("Nghỉ giải lao", "Break");
            dotBrush = Res("FreezeBrush");
            borderBrush = Res("StrokeHighlightBrush");
            bgBrush = Res("Surface2Brush");
        }
        else if (display.Phase == FocusPhase.Work && display.IsPaused)
        {
            label = L("Tạm dừng", "Paused");
            dotBrush = Res("WarningBrush");
            borderBrush = Res("StrokeHighlightBrush");
            bgBrush = Res("Surface2Brush");
        }
        else if (display.Phase == FocusPhase.Work)
        {
            label = L("Đang chạy", "Running");
            dotBrush = Res("SuccessBrush");
            borderBrush = Res("BorderActiveBrush");
            bgBrush = Res("AccentTintBrush");
        }
        else
        {
            label = L("Sẵn sàng", "Ready");
            dotBrush = Res("AccentBrandBrush");
            borderBrush = Res("StrokeSubtleBrush");
            bgBrush = Res("Surface2Brush");
        }

        _statusChipText.Text = label;
        _statusDot.Background = dotBrush;
        _statusChip.BorderBrush = borderBrush;
        _statusChip.Background = bgBrush;
        AutomationProperties.SetName(_statusChip, $"{L("Trạng thái Focus", "Focus status")}: {label}");
    }

    private async Task ReloadStatsAsync()
    {
        try
        {
            await Model.LoadAsync();
            Build();
            await RefreshAsync();
            OnMixerChanged(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Nạp lại thống kê Focus lỗi", ex);
        }
    }

    /// <summary>Làm mới đồng hồ (mỗi 0,5 giây). Phiên vừa kết thúc thì hiện thẻ ăn mừng &amp; nạp lại thống kê.</summary>
    public async Task RefreshAsync()
    {
        if (_refreshing || !_built || _time is null || _arc is null || _phase is null || _primary is null || _stop is null || _setup is null)
        {
            return;
        }

        _refreshing = true;
        try
        {
            var display = await Model.DisplayAsync(DateTime.UtcNow);
            var span = display.Remaining ?? display.Elapsed;
            var shownSpan = display.IsActive ? span : DefaultSpan();
            _time.FontSize = shownSpan.TotalHours >= 1 ? 36 : 44;
            _time.LineHeight = shownSpan.TotalHours >= 1 ? 42 : 48;
            _time.Text = FormatSpan(shownSpan);
            _arc.Data = ArcGeometry(display.Fraction, RingRadius);
            _arc.Stroke = display.Phase == FocusPhase.Break ? BreakGradientBrush() : Res("AccentGradientBrush");

            UpdateLinkedBadge(display.IsActive ? display.HabitId : null);

            _phase.Text = (display.Phase switch
            {
                FocusPhase.Work when display.IsPaused => Ui.T("focus.phase.paused"),
                FocusPhase.Work => Ui.T("focus.phase.work"),
                FocusPhase.Break => Ui.T("focus.phase.break"),
                _ => Ui.T("focus.phase.ready")
            }).ToUpperInvariant();

            _primary.Content = display.IsActive
                ? (display.Phase == FocusPhase.Break ? Ui.T("focus.skipBreak") : display.IsPaused ? Ui.T("focus.resume") : Ui.T("focus.pause"))
                : Ui.T("focus.start");
            AutomationProperties.SetName(_primary, _primary.Content.ToString() ?? string.Empty);
            _stop.Visibility = display.IsActive ? Visibility.Visible : Visibility.Collapsed;
            _setup.Visibility = display.IsActive ? Visibility.Collapsed : Visibility.Visible;

            if (display.IsActive)
            {
                _lastActiveHabitId = display.HabitId;
            }

            if (_wasActive && !display.IsActive)
            {
                _wasActive = false;
                _showCelebration = true;

                if (_autoStartedAmbient && AmbientMixer.Instance.IsPlaying)
                {
                    SafePauseMixer();
                    _autoStartedAmbient = false;
                }

                try
                {
                    App.Host.Get<IAudioFeedbackService>().PlayCelebrate();
                }
                catch (Exception)
                {
                    // An toàn khi chạy smoke/headless hoặc thiếu audio device.
                }

                UpdateStatusChip(display);
                _refreshing = false;
                await ReloadStatsAsync();
                if (_celebrationTitle is not null && _celebrationSub is not null)
                {
                    var mins = Model.Recent.FirstOrDefault()?.Minutes ?? _lastActiveMinutes;
                    var xp = Math.Max(10, mins);
                    var habitName = _lastActiveHabitId is { } hid ? Model.Candidates.FirstOrDefault(h => h.Id == hid)?.Name : null;
                    _celebrationTitle.Text = L($"Xong {mins} phút tập trung! (+{xp} XP)", $"{mins} min focused! (+{xp} XP)");
                    _celebrationSub.Text = habitName is not null
                        ? L($"Đã cộng vào thói quen \"{habitName}\"", $"Logged to \"{habitName}\"")
                        : L("Tuyệt vời! Nghỉ nhẹ 5 phút hoặc bắt đầu phiên mới.", "Awesome! Take a 5-min break or start another.");
                }
                return;
            }

            _wasActive = display.IsActive;
            UpdateStatusChip(display);
        }
        finally
        {
            _refreshing = false;
        }
    }

    private static Geometry? ArcGeometry(double fraction, double radius)
    {
        var f = Math.Clamp(fraction, 0, 0.9999);
        if (f <= 0.001)
        {
            return null;
        }

        var middle = RingSize / 2;
        var angle = f * 2 * Math.PI;
        var figure = new PathFigure { StartPoint = new Windows.Foundation.Point(middle, middle - radius) };
        figure.Segments.Add(new ArcSegment
        {
            Point = new Windows.Foundation.Point(middle + (radius * Math.Sin(angle)), middle - (radius * Math.Cos(angle))),
            Size = new Windows.Foundation.Size(radius, radius),
            IsLargeArc = f > 0.5,
            SweepDirection = SweepDirection.Clockwise
        });
        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        return geometry;
    }

    private TimeSpan DefaultSpan() => _mode == FocusMode.Stopwatch ? TimeSpan.Zero : TimeSpan.FromMinutes(_workMinutes);

    private static string FormatSpan(TimeSpan span) =>
        span.TotalHours >= 1 ? $"{(int)span.TotalHours}:{span.Minutes:00}:{span.Seconds:00}" : $"{span.Minutes:00}:{span.Seconds:00}";
}
