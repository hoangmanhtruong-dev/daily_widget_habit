using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Calendar;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.Theming;
using HabitGrid.WinUI.Controls;
using HabitGrid.WinUI.Moments;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Xaml.Shapes;
using Windows.System;
using Windows.UI;

namespace HabitGrid.WinUI.Pages;

/// <summary>
/// Trang Lịch Graphite Teal Bento:
/// - Desktop (&gt;= 960 DIP): 8* Trái (Lưới lịch 7 cột nền đặc #1D2A44 + Month Summary strip phía dưới) | 4* Phải (Day Detail Inspector).
/// - Narrow (&lt; 960 DIP): ẩn cột phải; chạm/nhấn ngày mở Day Inspector dạng sheet/overlay có nút Đóng.
/// - Hỗ trợ điều hướng bàn phím Left/Right/Up/Down trên lưới ngày.
/// </summary>
public sealed partial class CalendarPage : Page, ILocalizablePage
{
    private const double SplitFrom = 960;
    private static readonly string[] MoodEmojis = ["", "😞", "😕", "😐", "🙂", "🤩"];

    private readonly ThemeService _theme = App.Host.Get<ThemeService>();
    private readonly Dictionary<DateOnly, Control> _dayCells = [];
    private bool? _isSplit;
    private bool _narrowInspectorOpen;
    private DayMood? _selectedMood;
    private string _selectedNote = string.Empty;
    private int _monthSlideDirection;
    private DateOnly? _flashBackfillDay;
    private DateOnly? _pendingFocusDay;
    private bool _suppressGotFocus;
    private Grid? _narrowSheetHost;

    // Bảng màu Graphite Teal tách biệt 6 trạng thái ô ngày
    private static readonly SolidColorBrush MissedDot = new(Color.FromArgb(0xF0, 0xF8, 0x71, 0x71));
    private static readonly SolidColorBrush TealLow = new(Color.FromArgb(0x38, 0x2D, 0xD4, 0xBF));
    private static readonly SolidColorBrush TealMid = new(Color.FromArgb(0x70, 0x2D, 0xD4, 0xBF));
    private static readonly SolidColorBrush TealHigh = new(Color.FromArgb(0xB8, 0x2D, 0xD4, 0xBF));
    private static readonly SolidColorBrush TealComplete = new(Color.FromArgb(0xFF, 0x94, 0xF5, 0xD3));
    private static readonly SolidColorBrush DarkInkOnTeal = new(Color.FromArgb(0xFF, 0x0B, 0x17, 0x22));
    private static readonly LinearGradientBrush StreakBandBrush = new()
    {
        StartPoint = new Windows.Foundation.Point(0, 0.5),
        EndPoint = new Windows.Foundation.Point(1, 0.5),
        GradientStops =
        {
            new GradientStop { Color = Color.FromArgb(0x33, 0x94, 0xF5, 0xD3), Offset = 0 },
            new GradientStop { Color = Color.FromArgb(0x33, 0x2D, 0xD4, 0xBF), Offset = 1 }
        }
    };

    public CalendarPage()
    {
        Model = App.Host.Get<CalendarModel>();
        InitializeComponent();
        NavigationCacheMode = NavigationCacheMode.Disabled;
        SizeChanged += (_, e) =>
        {
            if (Model.Grid is not null && _isSplit != (e.NewSize.Width <= 0 || e.NewSize.Width >= SplitFrom))
            {
                Build(staggerCells: false);
            }
        };
        KeyDown += OnPageKeyDown;
    }

    public CalendarModel Model { get; }

    /// <summary>Hoàn tất khi đã nạp và dựng xong (smoke test chờ).</summary>
    public Task Ready { get; private set; } = Task.CompletedTask;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _theme.Changed += OnThemeChanged;
        Ready = ReloadAsync(() => Model.LoadAsync(), staggerCells: true);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        _theme.Changed -= OnThemeChanged;
    }

    private void OnThemeChanged(object? sender, ThemePalette palette)
    {
        if (Model.Grid is not null) Build(staggerCells: false);
    }

    public void RefreshLanguage()
    {
        if (Model.Grid is not null) Build(staggerCells: false);
    }

    private static bool IsVi => Ui.CurrentCulture.TwoLetterISOLanguageName.Equals("vi", StringComparison.OrdinalIgnoreCase);

    private static string L(string vi, string en) => IsVi ? vi : en;

    private void OnPageKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape && _narrowInspectorOpen)
        {
            SetNarrowInspectorOpen(false);
            e.Handled = true;
        }
    }

    private async Task ReloadAsync(Func<Task> load, bool staggerCells = false, int slideDir = 0, DateOnly? flashDay = null, DateOnly? focusDay = null)
    {
        try
        {
            _monthSlideDirection = slideDir;
            _flashBackfillDay = flashDay;
            _pendingFocusDay = focusDay;
            await load();
            _selectedMood = await App.Host.Get<DailyMoodService>().GetAsync(Model.SelectedDay);
            _selectedNote = await Model.GetDayNoteAsync(Model.SelectedDay);
            _suppressGotFocus = true;
            try
            {
                Build(staggerCells);
            }
            finally
            {
                _suppressGotFocus = false;
            }

            if (_pendingFocusDay is { } fd)
            {
                _pendingFocusDay = null;
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (_dayCells.TryGetValue(fd, out var cell))
                    {
                        _suppressGotFocus = true;
                        try
                        {
                            cell.Focus(FocusState.Keyboard);
                        }
                        finally
                        {
                            _suppressGotFocus = false;
                        }
                    }
                });
            }
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Mở trang Lịch lỗi", ex);
        }
    }

    private static Brush Res(string key) => (Brush)Application.Current.Resources[key];
    private static Style Sty(string key) => (Style)Application.Current.Resources[key];

    private SolidColorBrush OpaquePanelBrush() => _theme.Palette.IsDark
        ? new SolidColorBrush(Color.FromArgb(0xFF, 0x1D, 0x2A, 0x44))
        : new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));

    private SolidColorBrush OutOfMonthTextBrush() => _theme.Palette.IsDark
        ? new SolidColorBrush(Color.FromArgb(0x4D, 0xFF, 0xFF, 0xFF))
        : new SolidColorBrush(Color.FromArgb(0x4D, 0x0F, 0x17, 0x2A));

    private SolidColorBrush BeforeFirstTextBrush() => _theme.Palette.IsDark
        ? new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF))
        : new SolidColorBrush(Color.FromArgb(0x66, 0x0F, 0x17, 0x2A));

    private SolidColorBrush MissedFillBrush() => _theme.Palette.IsDark
        ? new SolidColorBrush(Color.FromArgb(0xFF, 0x26, 0x37, 0x53))
        : new SolidColorBrush(Color.FromArgb(0xFF, 0xEF, 0xEC, 0xE6));

    private SolidColorBrush FutureFillBrush() => _theme.Palette.IsDark
        ? new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF))
        : new SolidColorBrush(Color.FromArgb(0x0D, 0x0F, 0x17, 0x2A));

    private Border OpaqueBentoCard(UIElement child, Thickness? padding = null) => new()
    {
        Background = OpaquePanelBrush(),
        BorderBrush = Res("StrokeSubtleBrush"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(18),
        Padding = padding ?? new Thickness(20, 18, 20, 18),
        Child = child
    };

    private void Build(bool staggerCells)
    {
        RootGrid.Children.Clear();
        RootGrid.ColumnDefinitions.Clear();
        RootGrid.RowDefinitions.Clear();
        _dayCells.Clear();
        _narrowSheetHost = null;

        var grid = Model.Grid!;
        var split = ActualWidth <= 0 || ActualWidth >= SplitFrom;
        _isSplit = split;

        var filterBar = BuildFilterChips();
        var monthBody = BuildMonth(grid, staggerCells);
        if (_monthSlideDirection != 0)
        {
            Motion.SlideHorizontal(monthBody, _monthSlideDirection > 0 ? 32f : -32f);
            _monthSlideDirection = 0;
        }

        var calendarCard = OpaqueBentoCard(monthBody, new Thickness(22, 18, 22, 18));
        var summaryCard = OpaqueBentoCard(BuildSummary(grid), new Thickness(20, 18, 20, 18));

        var dayContent = BuildDayPanel(includeCloseButton: !split);
        Motion.FadeIn(dayContent, 160);

        if (split)
        {
            var dayCard = OpaqueBentoCard(dayContent, new Thickness(20, 18, 20, 18));
            _narrowInspectorOpen = false;
            RootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8, GridUnitType.Star) });
            RootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4, GridUnitType.Star) });

            var leftStack = new StackPanel { Spacing = 14, Padding = new Thickness(18, 12, 12, 24) };
            leftStack.Children.Add(BuildHeader(grid, showInspectButton: false));
            if (filterBar is not null) leftStack.Children.Add(filterBar);
            leftStack.Children.Add(calendarCard);
            leftStack.Children.Add(summaryCard);

            var leftScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = leftStack };
            Grid.SetColumn(leftScroll, 0);
            RootGrid.Children.Add(leftScroll);

            var rightStack = new StackPanel { Spacing = 14, Padding = new Thickness(4, 12, 18, 24) };
            rightStack.Children.Add(dayCard);

            var rightScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = rightStack };
            Grid.SetColumn(rightScroll, 1);
            RootGrid.Children.Add(rightScroll);
        }
        else
        {
            var stack = new StackPanel { Spacing = 14, Padding = new Thickness(18, 12, 18, 24) };
            stack.Children.Add(BuildHeader(grid, showInspectButton: true));
            if (filterBar is not null) stack.Children.Add(filterBar);
            stack.Children.Add(calendarCard);
            stack.Children.Add(summaryCard);

            var mainScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = stack };
            RootGrid.Children.Add(mainScroll);

            // Narrow (< 960 DIP) Toggleable Day Inspector Overlay Sheet
            _narrowSheetHost = new Grid
            {
                Visibility = _narrowInspectorOpen ? Visibility.Visible : Visibility.Collapsed
            };
            var scrim = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0x88, 0x0B, 0x12, 0x20))
            };
            scrim.Tapped += (_, _) => SetNarrowInspectorOpen(false);
            _narrowSheetHost.Children.Add(scrim);

            var sheetBorder = new Border
            {
                MaxWidth = 440,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Stretch,
                Margin = new Thickness(12, 12, 12, 24),
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(18, 16, 18, 16),
                Background = OpaquePanelBrush(),
                BorderBrush = Res("GlassRimBrush"),
                BorderThickness = new Thickness(1),
                Child = new ScrollViewer
                {
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = dayContent
                }
            };
            _narrowSheetHost.Children.Add(sheetBorder);
            RootGrid.Children.Add(_narrowSheetHost);
        }
    }

    private void SetNarrowInspectorOpen(bool open)
    {
        _narrowInspectorOpen = open && _isSplit == false;
        if (_narrowSheetHost is not null)
        {
            _narrowSheetHost.Visibility = _narrowInspectorOpen ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private FrameworkElement BuildHeader(MonthGrid grid, bool showInspectButton)
    {
        var row = new Grid { ColumnSpacing = 12, RowSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titles = new StackPanel { Spacing = 2 };
        titles.Children.Add(new TextBlock { Text = Ui.T("calendar.title"), Style = Sty("PageTitleStyle"), FontSize = 26, LineHeight = 32 });
        var culture = Ui.CurrentCulture;
        var monthName = grid.Month.ToDateTime(TimeOnly.MinValue).ToString("MMMM yyyy", culture);
        titles.Children.Add(new TextBlock
        {
            Text = char.ToUpper(monthName[0], culture) + monthName[1..],
            Style = Sty("BodySecondaryTextStyle"),
            FontSize = 13.5
        });
        row.Children.Add(titles);

        var nav = new HabitGrid.WinUI.Controls.WrapPanel
        {
            HorizontalSpacing = 6,
            VerticalSpacing = 6,
            VerticalAlignment = VerticalAlignment.Center
        };
        nav.Children.Add(NavButton("\uE76B", "calendar.prev", async () => await ReloadAsync(() => Model.ShiftMonthAsync(-1), slideDir: -1)));

        var todayLabel = Ui.T("calendar.thisMonth");
        var today = new Button { Style = Sty("MonochromePillButton"), MinHeight = 32, Padding = new Thickness(12, 5, 12, 5), Content = todayLabel };
        AutomationProperties.SetName(today, todayLabel);
        today.Click += async (_, _) => await ReloadAsync(() => Model.LoadAsync(Model.Today, Model.Today));
        nav.Children.Add(today);

        if (Model.CanGoNext)
        {
            nav.Children.Add(NavButton("\uE76C", "calendar.next", async () => await ReloadAsync(() => Model.ShiftMonthAsync(1), slideDir: 1)));
        }

        if (showInspectButton)
        {
            var inspectLabel = Model.SelectedDay.ToString("d MMM", Ui.CurrentCulture);
            var inspectBtn = new Button
            {
                Style = Sty("MonochromePillButton"),
                MinHeight = 32,
                Padding = new Thickness(11, 5, 11, 5),
                BorderBrush = Res("BorderActiveBrush"),
                Content = $"📋 {inspectLabel}"
            };
            AutomationProperties.SetName(inspectBtn, L("Mở chi tiết ngày", "Open day inspector"));
            inspectBtn.Click += (_, _) => SetNarrowInspectorOpen(true);
            nav.Children.Add(inspectBtn);
        }

        var shareBtn = new Button
        {
            Style = Sty("PrimaryCtaStyle"),
            Padding = new Thickness(14, 6, 14, 6),
            MinHeight = 32,
            FontSize = 12.5,
            Content = "📤 " + Ui.T("calendar.share.button")
        };
        AutomationProperties.SetName(shareBtn, Ui.T("calendar.share.button"));
        Motion.Interactive(shareBtn);
        shareBtn.Click += async (_, _) => await ShowShareMonthDialogAsync(grid);
        nav.Children.Add(shareBtn);

        Grid.SetColumn(nav, 1);
        row.Children.Add(nav);
        return row;
    }

    private FrameworkElement? BuildFilterChips()
    {
        if (Model.ActiveHabits.Count == 0) return null;

        var wrap = new HabitGrid.WinUI.Controls.WrapPanel { HorizontalSpacing = 8, VerticalSpacing = 8 };

        ToggleButton MakeChip(string text, Guid? habitId)
        {
            var active = Model.FilterHabitId == habitId;
            var chip = new ToggleButton
            {
                Style = Sty("ChipStyle"),
                Content = text,
                IsChecked = active,
                MinHeight = 34,
                Padding = new Thickness(13, 6, 13, 6),
                FontSize = 12.5
            };
            AutomationProperties.SetName(chip, text);
            chip.Click += async (_, _) => await ReloadAsync(() => Model.SetFilterAsync(habitId));
            return chip;
        }

        wrap.Children.Add(MakeChip(Ui.T("calendar.filter.all"), null));
        foreach (var h in Model.ActiveHabits)
        {
            wrap.Children.Add(MakeChip($"{Ui.IconText(h.Icon.Value)} {h.Name}", h.Id));
        }

        return wrap;
    }

    private static Button NavButton(string glyph, string nameKey, Func<Task> click)
    {
        var button = new Button
        {
            Style = Sty("MonochromePillButton"),
            MinHeight = 32,
            Padding = new Thickness(11, 5, 11, 5),
            Content = new FontIcon { Glyph = glyph, FontSize = 12 }
        };
        var label = Ui.T(nameKey);
        AutomationProperties.SetName(button, label);
        ToolTipService.SetToolTip(button, label);
        Motion.Interactive(button);
        button.Click += async (_, _) => await click();
        return button;
    }

    private FrameworkElement BuildMonth(MonthGrid grid, bool staggerCells)
    {
        var culture = Ui.CurrentCulture;
        var stack = new StackPanel { Spacing = 14 };

        var cells = new Grid { RowSpacing = 8, ColumnSpacing = 8 };
        for (var c = 0; c < 7; c++)
        {
            cells.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        cells.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        for (var c = 0; c < 7; c++)
        {
            var day = grid.Weeks[0][c].Day;
            var name = new TextBlock
            {
                Text = culture.DateTimeFormat.GetAbbreviatedDayName(day.DayOfWeek).ToUpperInvariant(),
                Style = Sty("SectionHeaderStyle"),
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 2)
            };
            Grid.SetColumn(name, c);
            cells.Children.Add(name);
        }

        for (var w = 0; w < grid.Weeks.Count; w++)
        {
            cells.RowDefinitions.Add(new RowDefinition { Height = new GridLength(64) });
            var week = grid.Weeks[w];

            // Dải Teal mờ nối các ngày hoàn thành 100% liên tiếp trong tuần
            var col = 0;
            while (col < 7)
            {
                if (week[col].InMonth && !week[col].IsFuture && week[col].IsComplete)
                {
                    var startCol = col;
                    while (col + 1 < 7 && week[col + 1].InMonth && !week[col + 1].IsFuture && week[col + 1].IsComplete)
                    {
                        col++;
                    }

                    if (col > startCol)
                    {
                        var band = new Border
                        {
                            Height = 44,
                            CornerRadius = new CornerRadius(22),
                            Background = StreakBandBrush,
                            VerticalAlignment = VerticalAlignment.Center,
                            IsHitTestVisible = false,
                            Margin = new Thickness(6, 0, 6, 0)
                        };
                        Grid.SetRow(band, w + 1);
                        Grid.SetColumn(band, startCol);
                        Grid.SetColumnSpan(band, col - startCol + 1);
                        cells.Children.Add(band);
                    }
                }

                col++;
            }

            for (var c = 0; c < 7; c++)
            {
                var cellElem = BuildCell(week[c]);
                Grid.SetRow(cellElem, w + 1);
                Grid.SetColumn(cellElem, c);
                cells.Children.Add(cellElem);

                if (staggerCells)
                {
                    Motion.StaggerFade(cellElem, delayMs: (w + c) * 14);
                }

                if (_flashBackfillDay == week[c].Day)
                {
                    Motion.SpringPop(cellElem, fromScale: 0.90f);
                }
            }
        }

        _flashBackfillDay = null;
        stack.Children.Add(cells);
        stack.Children.Add(BuildLegend());
        return stack;
    }

    private FrameworkElement BuildLegend()
    {
        var wrap = new HabitGrid.WinUI.Controls.WrapPanel
        {
            HorizontalSpacing = 14,
            VerticalSpacing = 8,
            Margin = new Thickness(0, 2, 0, 0)
        };

        var scale = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        scale.Children.Add(LegendText(Ui.T("calendar.legend.less")));
        foreach (var brush in new Brush[] { MissedFillBrush(), TealLow, TealMid, TealHigh, TealComplete })
        {
            scale.Children.Add(new Border { Width = 13, Height = 13, CornerRadius = new CornerRadius(4), Background = brush });
        }

        scale.Children.Add(LegendText(Ui.T("calendar.legend.more")));
        wrap.Children.Add(scale);

        var todayLegend = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        todayLegend.Children.Add(new Border
        {
            Width = 13,
            Height = 13,
            CornerRadius = new CornerRadius(4),
            Background = Res("Surface2Brush"),
            BorderBrush = Res("AccentBrandBrush"),
            BorderThickness = new Thickness(2)
        });
        todayLegend.Children.Add(LegendText(Ui.T("calendar.legend.today")));
        wrap.Children.Add(todayLegend);

        var missedLegend = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        var missedSwatch = new Grid { Width = 13, Height = 13 };
        missedSwatch.Children.Add(new Border { CornerRadius = new CornerRadius(4), Background = MissedFillBrush() });
        missedSwatch.Children.Add(new Ellipse
        {
            Width = 5,
            Height = 5,
            Fill = MissedDot,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 1.5, 1.5)
        });
        missedLegend.Children.Add(missedSwatch);
        missedLegend.Children.Add(LegendText(Ui.T("calendar.legend.missed")));
        wrap.Children.Add(missedLegend);

        return wrap;
    }

    private static TextBlock LegendText(string text) => new()
    {
        Text = text,
        Style = Sty("BodySecondaryTextStyle"),
        FontSize = 11.5,
        VerticalAlignment = VerticalAlignment.Center
    };

    private FrameworkElement BuildCell(CalendarCell cell)
    {
        var selected = cell.Day == Model.SelectedDay;
        var transparent = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));

        Brush fill;
        Brush dayForeground;
        Brush subForeground = Res("TextSecondaryBrush");
        var showMissedDot = false;

        if (!cell.InMonth)
        {
            fill = transparent;
            dayForeground = OutOfMonthTextBrush();
        }
        else if (cell.IsFuture)
        {
            fill = FutureFillBrush();
            dayForeground = Res("TextMutedBrush");
        }
        else if (cell.IsBeforeFirstHabit || cell.Due == 0)
        {
            fill = transparent;
            dayForeground = BeforeFirstTextBrush();
        }
        else if (cell.Done == 0)
        {
            fill = MissedFillBrush();
            dayForeground = Res("TextPrimaryBrush");
            showMissedDot = cell.IsMissed;
        }
        else if (cell.IsComplete)
        {
            fill = TealComplete;
            dayForeground = DarkInkOnTeal;
            subForeground = DarkInkOnTeal;
        }
        else if (cell.Fraction >= 0.70)
        {
            fill = TealHigh;
            dayForeground = DarkInkOnTeal;
            subForeground = DarkInkOnTeal;
        }
        else
        {
            fill = cell.Fraction >= 0.35 ? TealMid : TealLow;
            dayForeground = Res("TextPrimaryBrush");
            subForeground = Res("TextSecondaryBrush");
        }

        Brush borderBrush = cell.IsToday
            ? Res("AccentBrandBrush")
            : selected
                ? Res("TextPrimaryBrush")
                : cell.InMonth && !cell.IsBeforeFirstHabit && (cell.Due > 0 || cell.IsFuture)
                    ? Res("StrokeSubtleBrush")
                    : transparent;

        var outer = new Border
        {
            Height = 64,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            CornerRadius = new CornerRadius(14),
            Background = fill,
            BorderThickness = new Thickness(selected || cell.IsToday ? 2 : 1),
            BorderBrush = borderBrush,
            IsTapEnabled = !cell.IsFuture && cell.InMonth
        };

        var inner = new Grid();
        var content = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Spacing = 2
        };

        var dayText = new TextBlock
        {
            Text = cell.Day.Day.ToString(Ui.CurrentCulture),
            FontFamily = (FontFamily)Application.Current.Resources["UiVariableFont"],
            FontWeight = cell.IsToday || selected ? FontWeights.Bold : FontWeights.SemiBold,
            FontSize = 14,
            HorizontalAlignment = HorizontalAlignment.Center,
            Foreground = dayForeground
        };
        Typography.SetNumeralAlignment(dayText, FontNumeralAlignment.Tabular);
        content.Children.Add(dayText);

        if (cell.InMonth && !cell.IsFuture && !cell.IsBeforeFirstHabit && cell.Due > 0)
        {
            var ratioText = new TextBlock
            {
                Text = $"{cell.Done}/{cell.Due}",
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = subForeground
            };
            Typography.SetNumeralAlignment(ratioText, FontNumeralAlignment.Tabular);
            content.Children.Add(ratioText);
        }

        inner.Children.Add(content);

        if (showMissedDot)
        {
            inner.Children.Add(new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = MissedDot,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 7, 6)
            });
        }

        var dateShort = cell.Day.ToString("dd/MM", Ui.CurrentCulture);
        var tip = cell.IsFuture || cell.IsBeforeFirstHabit || cell.Due == 0
            ? dateShort
            : $"{dateShort} · {cell.Done}/{cell.Due}";

        if (!cell.IsFuture && cell.InMonth)
        {
            var btn = new Button
            {
                Style = Sty("MacSidebarItemButtonStyle"),
                Height = 64,
                MinHeight = 64,
                Padding = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch,
                CornerRadius = new CornerRadius(14),
                Background = fill,
                BorderThickness = new Thickness(selected || cell.IsToday ? 2 : 1),
                BorderBrush = borderBrush,
                Content = inner
            };
            ToolTipService.SetToolTip(btn, tip);
            AutomationProperties.SetName(btn, $"{Ui.LongDate(cell.Day)}, {cell.Done}/{cell.Due}");

            _dayCells[cell.Day] = btn;
            var restBrush = btn.BorderBrush;
            Motion.Interactive(btn, hoverScale: 1.04f, pressScale: 0.97f);
            btn.PointerEntered += (_, _) =>
            {
                if (!selected && !cell.IsToday)
                {
                    btn.BorderBrush = Res("StrokeHighlightBrush");
                }
            };
            btn.PointerExited += (_, _) => btn.BorderBrush = restBrush;
            btn.Click += async (_, _) =>
            {
                if (_isSplit == false) _narrowInspectorOpen = true;
                await ReloadAsync(() => Model.SelectDayAsync(cell.Day));
            };
            btn.GotFocus += async (_, _) =>
            {
                if (!_suppressGotFocus && Model.SelectedDay != cell.Day)
                {
                    await ReloadAsync(() => Model.SelectDayAsync(cell.Day), focusDay: cell.Day);
                }
            };
            btn.KeyDown += async (_, e) =>
            {
                if (IsDayNavigationKey(e.Key))
                {
                    e.Handled = true;
                    await HandleDayNavigationKeyAsync(cell.Day, e.Key);
                }
            };
            return btn;
        }

        outer.Child = inner;
        ToolTipService.SetToolTip(outer, tip);
        AutomationProperties.SetName(outer, $"{Ui.LongDate(cell.Day)}, {cell.Done}/{cell.Due}");
        return outer;
    }

    private static bool IsDayNavigationKey(VirtualKey key) =>
        key is VirtualKey.Left or VirtualKey.Right or VirtualKey.Up or VirtualKey.Down;

    private async Task HandleDayNavigationKeyAsync(DateOnly currentDay, VirtualKey key)
    {
        var offset = key switch
        {
            VirtualKey.Left => -1,
            VirtualKey.Right => 1,
            VirtualKey.Up => -7,
            VirtualKey.Down => 7,
            _ => 0
        };

        if (offset == 0)
        {
            return;
        }

        var target = currentDay.AddDays(offset);
        if (target <= Model.Today)
        {
            if (target.Year != Model.Month.Year || target.Month != Model.Month.Month)
            {
                await ReloadAsync(() => Model.LoadAsync(target, target), slideDir: offset > 0 ? 1 : -1, focusDay: target);
            }
            else
            {
                await ReloadAsync(() => Model.SelectDayAsync(target), focusDay: target);
            }
        }
    }

    internal async Task NavigateDayByKeyForSmokeAsync(VirtualKey key)
    {
        if (_dayCells.TryGetValue(Model.SelectedDay, out var cell))
        {
            _suppressGotFocus = true;
            try
            {
                cell.Focus(FocusState.Keyboard);
            }
            finally
            {
                _suppressGotFocus = false;
            }

            await Task.Delay(50);
        }

        await HandleDayNavigationKeyAsync(Model.SelectedDay, key);
    }

    private FrameworkElement BuildSummary(MonthGrid grid)
    {
        var analytics = Model.Analytics;
        var percent = (int)Math.Round(grid.AverageFraction * 100);
        var center = new StackPanel { Spacing = 0 };
        var pctText = new TextBlock
        {
            Text = $"{percent}%",
            Style = Sty("MetricNumberStyle"),
            FontSize = 22,
            LineHeight = 26,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        center.Children.Add(pctText);
        center.Children.Add(new TextBlock
        {
            Text = Ui.T("calendar.summary.rate"),
            Style = Sty("BodySecondaryTextStyle"),
            FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Center
        });

        var ring = new RingProgress(102, 9, center);
        ring.SetFraction(grid.AverageFraction);
        var rateDetail = Ui.Loc.Format("calendar.summary.rateDetail", percent, grid.TotalDone, grid.TotalDue);
        ToolTipService.SetToolTip(ring, Ui.T("calendar.summary.rateTooltip"));
        AutomationProperties.SetName(ring, rateDetail);

        var numbers = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        numbers.Children.Add(new TextBlock
        {
            Text = rateDetail,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = Res("TextPrimaryBrush"),
            TextWrapping = TextWrapping.Wrap
        });
        numbers.Children.Add(new TextBlock
        {
            Text = "⭐ " + Ui.Loc.Plural(grid.PerfectDays, "calendar.summary.perfect.one", "calendar.summary.perfect.many"),
            FontSize = 12,
            Foreground = Res("TextSecondaryBrush")
        });
        numbers.Children.Add(new TextBlock
        {
            Text = "📅 " + Ui.Loc.Plural(grid.ActiveDays, "calendar.summary.active.one", "calendar.summary.active.many"),
            FontSize = 12,
            Foreground = Res("TextSecondaryBrush")
        });

        if (analytics?.DeltaVsPreviousMonthPercent is int delta)
        {
            var prevName = analytics.PreviousMonth.ToDateTime(TimeOnly.MinValue).ToString("MMM", Ui.CurrentCulture);
            var signed = delta >= 0 ? $"+{delta}%" : $"{delta}%";
            numbers.Children.Add(new TextBlock
            {
                Text = (delta >= 0 ? "📈 " : "📉 ") + Ui.Loc.Format("calendar.summary.vsPrev", signed, prevName),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = delta >= 0 ? Res("SuccessBrush") : MissedDot
            });
        }

        var leftSummary = new Grid { ColumnSpacing = 14 };
        leftSummary.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        leftSummary.ColumnDefinitions.Add(new ColumnDefinition());
        leftSummary.Children.Add(ring);
        Grid.SetColumn(numbers, 1);
        leftSummary.Children.Add(numbers);

        var stack = new StackPanel { Spacing = 12 };
        stack.Children.Add(new TextBlock { Text = Ui.T("calendar.summary").ToUpperInvariant(), Style = Sty("SectionHeaderStyle") });

        if (analytics is not null)
        {
            var detailsCol = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center };

            var streakRow = new Grid();
            streakRow.ColumnDefinitions.Add(new ColumnDefinition());
            streakRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            streakRow.Children.Add(new TextBlock
            {
                Text = "🔥 " + Ui.T("calendar.summary.longestStreak"),
                FontSize = 12,
                Foreground = Res("TextSecondaryBrush")
            });
            var streakVal = new TextBlock
            {
                Text = Ui.Loc.FormatDays(analytics.LongestStreakInMonth),
                FontSize = 12.5,
                FontWeight = FontWeights.Bold,
                Foreground = Res("TextPrimaryBrush")
            };
            Typography.SetNumeralAlignment(streakVal, FontNumeralAlignment.Tabular);
            Grid.SetColumn(streakVal, 1);
            streakRow.Children.Add(streakVal);
            detailsCol.Children.Add(streakRow);

            if (analytics.BestHabit is { } best)
            {
                detailsCol.Children.Add(HabitRankRow("🏆 " + Ui.T("calendar.summary.bestHabit"), best, Res("SuccessBrush")));
            }

            if (analytics.NeedsFocusHabit is { } worst && worst.HabitId != analytics.BestHabit?.HabitId)
            {
                detailsCol.Children.Add(HabitRankRow("🎯 " + Ui.T("calendar.summary.worstHabit"), worst, Res("WarningBrush")));
            }

            detailsCol.Children.Add(BuildWeekdayMiniChart(analytics.WeekdayRates));

            // Bento strip: side-by-side summary ring/KPIs + weekday/habit ranks
            var strip = new Grid { ColumnSpacing = 20, RowSpacing = 14 };
            strip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            strip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            strip.Children.Add(leftSummary);
            Grid.SetColumn(detailsCol, 1);
            strip.Children.Add(detailsCol);
            stack.Children.Add(strip);
        }
        else
        {
            stack.Children.Add(leftSummary);
        }

        return stack;
    }

    private static FrameworkElement HabitRankRow(string label, HabitMonthRate rate, Brush accent)
    {
        var g = new Grid { ColumnSpacing = 8 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        g.Children.Add(new TextBlock { Text = label, FontSize = 12, Foreground = Res("TextSecondaryBrush"), VerticalAlignment = VerticalAlignment.Center });

        var habitLbl = new TextBlock
        {
            Text = $"{Ui.IconText(rate.Emoji)} {rate.Name}",
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = Res("TextPrimaryBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(habitLbl, 1);
        g.Children.Add(habitLbl);

        var pct = new TextBlock
        {
            Text = $"{rate.Percent}%",
            FontSize = 12,
            FontWeight = FontWeights.Bold,
            Foreground = accent,
            VerticalAlignment = VerticalAlignment.Center
        };
        Typography.SetNumeralAlignment(pct, FontNumeralAlignment.Tabular);
        Grid.SetColumn(pct, 2);
        g.Children.Add(pct);
        return g;
    }

    private static FrameworkElement BuildWeekdayMiniChart(IReadOnlyList<double> rates)
    {
        var wrap = new StackPanel { Spacing = 6, Margin = new Thickness(0, 2, 0, 0) };
        wrap.Children.Add(new TextBlock
        {
            Text = Ui.T("calendar.summary.weekdays"),
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = Res("TextSecondaryBrush")
        });

        string[] labels = [Ui.T("day.mon"), Ui.T("day.tue"), Ui.T("day.wed"), Ui.T("day.thu"), Ui.T("day.fri"), Ui.T("day.sat"), Ui.T("day.sun")];
        var chart = new Grid { ColumnSpacing = 6, Height = 58 };
        for (var i = 0; i < 7; i++)
        {
            chart.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var ratio = i < rates.Count ? Math.Clamp(rates[i], 0, 1) : 0;
            var pct = (int)Math.Round(ratio * 100);

            var col = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Spacing = 3 };
            var bar = new Border
            {
                Height = Math.Max(4, 38 * ratio),
                CornerRadius = new CornerRadius(4),
                Background = ratio >= 0.8 ? Res("AccentBrandBrush") : TealMid
            };
            ToolTipService.SetToolTip(bar, $"{labels[i]}: {pct}%");
            col.Children.Add(bar);
            col.Children.Add(new TextBlock
            {
                Text = labels[i],
                FontSize = 10,
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = Res("TextSecondaryBrush")
            });
            Grid.SetColumn(col, i);
            chart.Children.Add(col);
        }

        wrap.Children.Add(chart);
        return wrap;
    }

    private FrameworkElement BuildDayPanel(bool includeCloseButton)
    {
        var stack = new StackPanel { Spacing = 10 };

        var headerRow = new Grid { ColumnSpacing = 8 };
        headerRow.ColumnDefinitions.Add(new ColumnDefinition());
        headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        headerRow.Children.Add(new TextBlock
        {
            Text = Ui.LongDate(Model.SelectedDay).ToUpperInvariant(),
            Style = Sty("SectionHeaderStyle"),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        });

        if (includeCloseButton)
        {
            var closeBtn = new Button
            {
                Content = "✕",
                Style = Sty("MonochromePillButton"),
                Padding = new Thickness(8, 4, 8, 4),
                MinWidth = 30,
                MinHeight = 28
            };
            AutomationProperties.SetName(closeBtn, L("Đóng chi tiết ngày", "Close day inspector"));
            closeBtn.Click += (_, _) => SetNarrowInspectorOpen(false);
            Grid.SetColumn(closeBtn, 1);
            headerRow.Children.Add(closeBtn);
        }

        stack.Children.Add(headerRow);

        var items = Model.DayItems;
        var due = items.Count(i => !i.IsSkipped);
        var done = items.Count(i => i.IsDone);
        var progressText = new TextBlock
        {
            Text = due == 0 ? Ui.T("calendar.empty") : Ui.Loc.Format("calendar.dayProgress", done, due),
            Style = Sty("BodySecondaryTextStyle"),
            TextWrapping = TextWrapping.Wrap
        };
        Typography.SetNumeralAlignment(progressText, FontNumeralAlignment.Tabular);
        stack.Children.Add(progressText);

        if (!Model.CanBackfillSelectedDay)
        {
            stack.Children.Add(new TextBlock
            {
                Text = "🔒 " + Ui.T("calendar.backfill.locked"),
                FontSize = 11.5,
                Foreground = Res("TextSecondaryBrush"),
                TextWrapping = TextWrapping.Wrap
            });
        }

        // Hiển thị tâm trạng của ngày nếu đã lưu (kèm chữ mô tả rõ ràng)
        if (_selectedMood is { Mood: >= 1 and <= 5 } mood)
        {
            var moodRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 2, 0, 2) };
            moodRow.Children.Add(new TextBlock { Text = MoodEmojis[mood.Mood], FontSize = 18, VerticalAlignment = VerticalAlignment.Center });
            moodRow.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(mood.Note) ? Ui.T("calendar.mood.label") : mood.Note,
                FontSize = 12.5,
                Foreground = Res("TextSecondaryBrush"),
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            });
            stack.Children.Add(moodRow);
        }

        var list = new StackPanel { Spacing = 0, Margin = new Thickness(0, 4, 0, 0) };
        for (var i = 0; i < items.Count; i++)
        {
            var row = BuildItemRow(items[i]);
            list.Children.Add(new Border
            {
                BorderBrush = Res("StrokeSubtleBrush"),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(0, 10, 0, 10),
                Child = row
            });
        }

        if (items.Count > 0)
        {
            stack.Children.Add(list);
        }

        // Ô ghi chú ngắn cho ngày được chọn
        var noteLabel = new TextBlock
        {
            Text = Ui.T("calendar.note.title"),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = Res("TextSecondaryBrush"),
            Margin = new Thickness(0, 8, 0, 0)
        };
        var noteBox = new TextBox
        {
            Text = _selectedNote,
            PlaceholderText = Ui.T("calendar.note.placeholder"),
            AcceptsReturn = false,
            MaxLength = 200,
            CornerRadius = new CornerRadius(10),
            Background = Res("SurfaceBrush")
        };
        AutomationProperties.SetName(noteBox, Ui.T("calendar.note.title"));
        var capturedDay = Model.SelectedDay;
        noteBox.LostFocus += async (_, _) =>
        {
            _selectedNote = noteBox.Text;
            await Model.SaveDayNoteAsync(capturedDay, noteBox.Text);
        };
        stack.Children.Add(noteLabel);
        stack.Children.Add(noteBox);

        return stack;
    }

    private FrameworkElement BuildItemRow(QuickItem item)
    {
        var canEdit = Model.CanBackfillSelectedDay && !item.IsSkipped;
        var row = new Grid { ColumnSpacing = 10, MinHeight = 34 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var check = new Button
        {
            Width = 24,
            Height = 24,
            MinWidth = 24,
            MinHeight = 24,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(12),
            VerticalAlignment = VerticalAlignment.Center,
            Background = item.IsDone ? Res("AccentBrandBrush") : Res("Surface2Brush"),
            BorderBrush = item.IsDone ? Res("AccentBrandBrush") : Res("StrokeHighlightBrush"),
            BorderThickness = new Thickness(1.5),
            Content = item.IsDone ? new FontIcon { Glyph = "\uE73E", FontSize = 11, Foreground = Res("OnAccentBrush") } : null,
            IsEnabled = canEdit
        };
        AutomationProperties.SetName(check, item.Name);
        check.Click += async (_, _) => await ReloadAsync(() => Model.ToggleAsync(item), flashDay: Model.SelectedDay);
        row.Children.Add(check);

        var icon = new TextBlock
        {
            Text = Ui.IconText(item.Habit.Icon.Value),
            FontSize = 17,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(icon, 1);
        row.Children.Add(icon);

        var name = new TextBlock
        {
            Text = item.Name,
            FontSize = 13.5,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = item.IsDone ? Res("TextSecondaryBrush") : Res("TextPrimaryBrush")
        };

        if (item.IsDone)
        {
            name.TextDecorations = Windows.UI.Text.TextDecorations.Strikethrough;
        }

        Grid.SetColumn(name, 2);
        row.Children.Add(name);

        if (item.IsNumeric && canEdit)
        {
            var controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            controls.Children.Add(StepButton("\uE738", item, -1));
            var countText = new TextBlock
            {
                Text = $"{item.Value}/{item.Target}",
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Res("TextPrimaryBrush"),
                FontSize = 12
            };
            Typography.SetNumeralAlignment(countText, FontNumeralAlignment.Tabular);
            controls.Children.Add(countText);
            controls.Children.Add(StepButton("\uE710", item, 1));
            Grid.SetColumn(controls, 3);
            row.Children.Add(controls);
        }

        return row;
    }

    private Button StepButton(string glyph, QuickItem item, int delta)
    {
        var button = new Button
        {
            Style = Sty("MonochromePillButton"),
            MinHeight = 28,
            MinWidth = 28,
            Padding = new Thickness(7, 4, 7, 4),
            Content = new FontIcon { Glyph = glyph, FontSize = 11 }
        };
        AutomationProperties.SetName(button, (delta > 0 ? "+" : "−") + " " + item.Name);
        button.Click += async (_, _) => await ReloadAsync(() => Model.AdjustAsync(item, delta), flashDay: Model.SelectedDay);
        return button;
    }

    /// <summary>Xuất PNG 1080×1350 lịch tháng: lưới lịch Graphite Teal, % hoàn thành, streak dài nhất tháng.</summary>
    private async Task ShowShareMonthDialogAsync(MonthGrid grid)
    {
        try
        {
            var analytics = Model.Analytics;
            var percent = (int)Math.Round(grid.AverageFraction * 100);
            var monthTitle = grid.Month.ToDateTime(TimeOnly.MinValue).ToString("MMMM yyyy", Ui.CurrentCulture);
            monthTitle = char.ToUpper(monthTitle[0], Ui.CurrentCulture) + monthTitle[1..];

            var lightInk = new SolidColorBrush(Color.FromArgb(0xFF, 0xF4, 0xF7, 0xFB));
            var card = new Border
            {
                Width = 360,
                Height = 450,
                CornerRadius = new CornerRadius(24),
                Padding = new Thickness(24),
                Background = new LinearGradientBrush
                {
                    StartPoint = new Windows.Foundation.Point(0, 0),
                    EndPoint = new Windows.Foundation.Point(1, 1),
                    GradientStops =
                    {
                        new GradientStop { Color = Color.FromArgb(0xFF, 0x14, 0x1E, 0x35), Offset = 0 },
                        new GradientStop { Color = Color.FromArgb(0xFF, 0x1D, 0x2A, 0x44), Offset = 0.55 },
                        new GradientStop { Color = Color.FromArgb(0xFF, 0x26, 0x37, 0x53), Offset = 1 }
                    }
                }
            };

            var body = new StackPanel { Spacing = 14 };
            body.Children.Add(new TextBlock
            {
                Text = monthTitle,
                FontSize = 22,
                FontWeight = FontWeights.Bold,
                Foreground = lightInk
            });

            var stats = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
            stats.Children.Add(new TextBlock
            {
                Text = $"✨ {percent}% ({grid.TotalDone}/{grid.TotalDue})",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = TealComplete
            });
            stats.Children.Add(new TextBlock
            {
                Text = $"🔥 {Ui.Loc.FormatDays(analytics?.LongestStreakInMonth ?? 0)}",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = lightInk
            });
            body.Children.Add(stats);

            var miniGrid = new Grid { RowSpacing = 5, ColumnSpacing = 5 };
            for (var c = 0; c < 7; c++) miniGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (var w = 0; w < grid.Weeks.Count; w++)
            {
                miniGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
                for (var c = 0; c < 7; c++)
                {
                    var cell = grid.Weeks[w][c];
                    var cellBg = !cell.InMonth || cell.IsBeforeFirstHabit || cell.IsFuture
                        ? new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF))
                        : cell.IsComplete ? TealComplete
                        : cell.Done > 0 ? TealMid
                        : new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
                    var tile = new Border
                    {
                        CornerRadius = new CornerRadius(8),
                        Background = cellBg,
                        Child = new TextBlock
                        {
                            Text = cell.InMonth ? cell.Day.Day.ToString() : string.Empty,
                            FontSize = 11,
                            FontWeight = cell.IsComplete ? FontWeights.Bold : FontWeights.Normal,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center,
                            Foreground = cell.IsComplete ? DarkInkOnTeal : lightInk,
                            Opacity = cell.InMonth ? 0.95 : 0.25
                        }
                    };
                    Grid.SetRow(tile, w);
                    Grid.SetColumn(tile, c);
                    miniGrid.Children.Add(tile);
                }
            }

            body.Children.Add(miniGrid);

            body.Children.Add(new TextBlock
            {
                Text = "✦ HabitGrid",
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Right,
                Foreground = TealComplete,
                Margin = new Thickness(0, 8, 0, 0)
            });

            card.Child = body;
            var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
            var container = new StackPanel { Spacing = 12, HorizontalAlignment = HorizontalAlignment.Center };
            container.Children.Add(card);
            container.Children.Add(status);

            var dialog = HabitGrid.WinUI.Controls.Studio.StudioDialogs.ApplyTheme(new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = Ui.T("calendar.share.title"),
                Content = container,
                PrimaryButtonText = Ui.T("share.save"),
                SecondaryButtonText = Ui.T("share.copy"),
                CloseButtonText = Ui.T("plus.close")
            });

            dialog.PrimaryButtonClick += async (_, args) =>
            {
                args.Cancel = true;
                var def = args.GetDeferral();
                try
                {
                    var bytes = await MomentCapture.RenderPngAsync(card, 1080, 1350);
                    var folder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "HabitGrid");
                    Directory.CreateDirectory(folder);
                    var path = System.IO.Path.Combine(folder, $"habitgrid-month-{grid.Month:yyyy-MM}.png");
                    await File.WriteAllBytesAsync(path, bytes);
                    status.Text = Ui.Loc.Format("share.saved", path);
                    status.Visibility = Visibility.Visible;
                }
                finally { def.Complete(); }
            };

            dialog.SecondaryButtonClick += async (_, args) =>
            {
                args.Cancel = true;
                var def = args.GetDeferral();
                try
                {
                    var bytes = await MomentCapture.RenderPngAsync(card, 1080, 1350);
                    var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
                    await stream.WriteAsync(System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.AsBuffer(bytes));
                    stream.Seek(0);
                    var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
                    package.SetBitmap(Windows.Storage.Streams.RandomAccessStreamReference.CreateFromStream(stream));
                    Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
                    status.Text = Ui.T("share.copied");
                    status.Visibility = Visibility.Visible;
                }
                finally { def.Complete(); }
            };

            await dialog.ShowAsync();
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Chia sẻ lịch tháng lỗi", ex);
        }
    }
}
