using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Integrations;
using HabitGrid.Core.Domain.Planner;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.Theming;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Controls.Studio;
using HabitGrid.WinUI.Plus;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Windows.System;
using Windows.UI;

namespace HabitGrid.WinUI.Pages;

public sealed partial class PlannerHubPage : Page, ILocalizablePage
{
    private const double WideBreakpoint = 960;
    private const int StartHour = 6;
    private const int EndHour = 22;
    private const double PixelsPerHour = 60.0;

    private readonly PlannerViewModel _vm = App.Host.Get<PlannerViewModel>();
    private readonly ThemeService _theme = App.Host.Get<ThemeService>();
    private string _activeTab = "timeblock";
    private int _selectedStartHour = 9;
    private int _selectedDurationMinutes = 30;
    private double _timelineWidth = 580;
    private bool _isNarrow;
    private bool _drawerOpen;

    public PlannerHubPage()
    {
        InitializeComponent();
        PopulateSelectors();
        SizeChanged += OnPageSizeChanged;
        KeyDown += OnPageKeyDown;
    }

    public PlannerViewModel ViewModel => _vm;

    public string ActiveTab => _activeTab;

    public Page? EmbeddedSubPage => SubTabFrame.Content as Page;

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _theme.Changed += OnThemeChanged;
        var tab = e.Parameter as string;
        if (!string.IsNullOrWhiteSpace(tab))
        {
            _activeTab = tab;
        }

        ApplyThemeSurfaces();
        ApplyResponsiveLayout(ActualWidth > 0 ? ActualWidth : 1080);
        ApplyTexts();
        SwitchTab(_activeTab);
        await LoadTimeBlocksAsync();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        _theme.Changed -= OnThemeChanged;
    }

    private void OnThemeChanged(object? sender, ThemePalette palette)
    {
        ApplyThemeSurfaces();
        RenderTimeline();
    }

    private void ApplyThemeSurfaces()
    {
        // Opaque #1D2A44 readable surface for dense timeline text in dark mode; solid #FFFFFF in light mode
        var darkOpaque = new SolidColorBrush(Color.FromArgb(0xFF, 0x1D, 0x2A, 0x44));
        var lightOpaque = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));
        TimelineCard.Background = _theme.Palette.IsDark ? darkOpaque : lightOpaque;
    }

    public void RefreshLanguage()
    {
        ApplyTexts();
        RenderUnscheduled();
        RenderTimeline();
        if (SubTabFrame.Content is ILocalizablePage loc)
        {
            loc.RefreshLanguage();
        }
    }

    public void SelectSubTab(string tab)
    {
        _activeTab = tab;
        SwitchTab(tab);
    }

    private static bool IsVi => Ui.CurrentCulture.TwoLetterISOLanguageName.Equals("vi", StringComparison.OrdinalIgnoreCase);

    private static string L(string vi, string en) => IsVi ? vi : en;

    private void OnPageSizeChanged(object sender, SizeChangedEventArgs e)
    {
        ApplyResponsiveLayout(e.NewSize.Width);
    }

    private void OnPageKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape && _drawerOpen)
        {
            SetDrawerOpen(false);
            e.Handled = true;
        }
    }

    private void ApplyResponsiveLayout(double width)
    {
        if (width <= 0) return;
        var narrow = width < WideBreakpoint;
        if (narrow == _isNarrow && TimeBlockColumns.ColumnDefinitions.Count > 0)
        {
            return;
        }

        _isNarrow = narrow;

        // Top header bar wraps TimeBlockHeaderControls to Row 1 when narrow so nothing clips
        if (narrow)
        {
            Grid.SetRow(TimeBlockHeaderControls, 1);
            Grid.SetColumn(TimeBlockHeaderControls, 0);
            Grid.SetColumnSpan(TimeBlockHeaderControls, 3);
            TimeBlockHeaderControls.HorizontalAlignment = HorizontalAlignment.Left;
            ToolsToggleBtn.Visibility = Visibility.Visible;
        }
        else
        {
            Grid.SetRow(TimeBlockHeaderControls, 0);
            Grid.SetColumn(TimeBlockHeaderControls, 2);
            Grid.SetColumnSpan(TimeBlockHeaderControls, 1);
            TimeBlockHeaderControls.HorizontalAlignment = HorizontalAlignment.Right;
            ToolsToggleBtn.Visibility = Visibility.Collapsed;
            SetDrawerOpen(false);
        }

        // Move LeftRailContent cleanly between LeftRailHost (4* Desktop) and DrawerRailHost (Narrow)
        if (narrow)
        {
            if (ReferenceEquals(LeftRailHost.Content, LeftRailContent))
            {
                LeftRailHost.Content = null;
                DrawerRailHost.Content = LeftRailContent;
            }
            LeftRailHost.Visibility = Visibility.Collapsed;
            RailColDef.Width = new GridLength(0);
            TimelineColDef.Width = new GridLength(1, GridUnitType.Star);
            TimeBlockColumns.ColumnSpacing = 0;
        }
        else
        {
            if (ReferenceEquals(DrawerRailHost.Content, LeftRailContent))
            {
                DrawerRailHost.Content = null;
                LeftRailHost.Content = LeftRailContent;
            }
            LeftRailHost.Visibility = Visibility.Visible;
            RailColDef.Width = new GridLength(4, GridUnitType.Star);
            TimelineColDef.Width = new GridLength(8, GridUnitType.Star);
            TimeBlockColumns.ColumnSpacing = 14;
        }
    }

    private void SetDrawerOpen(bool open)
    {
        _drawerOpen = open && _isNarrow;
        NarrowDrawerOverlay.Visibility = _drawerOpen ? Visibility.Visible : Visibility.Collapsed;
    }

    private void PopulateSelectors()
    {
        StartTimeFlyout.Items.Clear();
        for (var h = StartHour; h < EndHour; h++)
        {
            var capturedHour = h;
            var item = new MenuFlyoutItem { Text = $"{h:00}:00" };
            item.Click += (_, _) => SelectStartHour(capturedHour, focusInput: false);
            StartTimeFlyout.Items.Add(item);
        }

        SelectStartHour(_selectedStartHour, focusInput: false);
        UpdateDurationPillStyles();
    }

    private void SelectStartHour(int hour, bool focusInput)
    {
        _selectedStartHour = Math.Clamp(hour, StartHour, EndHour - 1);
        StartTimeChipBtn.Content = $"{_selectedStartHour:00}:00";
        StartTimeChipBtn.BorderBrush = (Brush)Application.Current.Resources[focusInput ? "BorderActiveBrush" : "StrokeSubtleBrush"];
        if (focusInput)
        {
            if (_isNarrow && !_drawerOpen)
            {
                SetDrawerOpen(true);
            }
            NewBlockTitleInput.Focus(FocusState.Programmatic);
        }
    }

    private void UpdateDurationPillStyles()
    {
        var activeBg = (Brush)Application.Current.Resources["AccentTintBrush"];
        var activeBorder = (Brush)Application.Current.Resources["BorderActiveBrush"];
        var activeFg = (Brush)Application.Current.Resources["AccentBrandBrush"];
        var idleBg = (Brush)Application.Current.Resources["Surface2Brush"];
        var idleBorder = (Brush)Application.Current.Resources["StrokeSubtleBrush"];
        var idleFg = (Brush)Application.Current.Resources["TextSecondaryBrush"];

        void StylePill(Button btn, int mins)
        {
            var active = _selectedDurationMinutes == mins;
            btn.Background = active ? activeBg : idleBg;
            btn.BorderBrush = active ? activeBorder : idleBorder;
            btn.Foreground = active ? activeFg : idleFg;
        }

        StylePill(Dur30Btn, 30);
        StylePill(Dur60Btn, 60);
        StylePill(Dur90Btn, 90);
    }

    private void ApplyTexts()
    {
        TabTimeBlock.Content = Ui.T("planner.title");
        TabCalendar.Content = Ui.T("nav.calendar");
        TabJournal.Content = Ui.T("nav.journal");

        AutoScheduleBtn.Content = "✨ " + Ui.T("planner.autoSchedule");
        MorningPlanBtn.Content = "☀ " + L("Sáng", "Morning");
        EveningShutdownBtn.Content = "🌙 " + L("Đóng ngày", "Shutdown");

        var pullLabel = Ui.T("integrations.pull");
        PullIssuesBtn.Content = new TextBlock
        {
            Text = "⚡ " + pullLabel,
            FontSize = 11.5,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        AutomationProperties.SetName(PullIssuesBtn, pullLabel);
        ToolTipService.SetToolTip(PullIssuesBtn, Ui.T("integrations.title"));

        var standupLabel = Ui.T("integrations.standup");
        StandupBtn.Content = new TextBlock
        {
            Text = "📋 " + standupLabel,
            FontSize = 11.5,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        AutomationProperties.SetName(StandupBtn, standupLabel);
        ToolTipService.SetToolTip(StandupBtn, Ui.T("integrations.title"));

        RitualsHeader.Text = L("NGHI THỨC NGÀY", "DAILY RITUALS");
        UnscheduledHeader.Text = Ui.T("planner.unscheduled").ToUpperInvariant();
        QuickBlockHeader.Text = Ui.T("planner.addBlock").ToUpperInvariant();
        NewBlockTitleInput.PlaceholderText = Ui.T("planner.addBlock");

        DrawerTitle.Text = L("Công cụ & Chưa xếp lịch", "Tools & Unscheduled");
        UpdateToolsToggleLabel();
        AutomationProperties.SetName(CloseDrawerBtn, L("Đóng ngăn công cụ", "Close tools drawer"));

        EmptyDayTitle.Text = L("Chưa có khối thời gian nào cho ngày này", "No time blocks scheduled for this day");
        EmptyDayHint.Text = L("Nhấp vào bất kỳ mốc giờ nào (06:00–22:00) hoặc chọn từ danh sách Chưa xếp lịch.", "Click any hour row (06:00–22:00) or schedule from the Unscheduled queue.");
        EmptyDayAutoBtn.Content = "✨ " + Ui.T("planner.autoSchedule");
    }

    private void UpdateToolsToggleLabel()
    {
        var count = _vm.UnscheduledHabits.Count + _vm.UnscheduledTodos.Count;
        var baseLabel = L("Công cụ / Chưa xếp", "Tools / Unscheduled");
        ToolsToggleBtn.Content = count > 0 ? $"☰ {baseLabel} ({count})" : $"☰ {baseLabel}";
        AutomationProperties.SetName(ToolsToggleBtn, baseLabel);
    }

    private void SwitchTab(string tab)
    {
        _activeTab = tab;
        var activeBg = (Brush)Application.Current.Resources["AccentTintBrush"];
        var activeFg = (Brush)Application.Current.Resources["AccentBrandBrush"];
        var idleBg = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        var idleFg = (Brush)Application.Current.Resources["TextSecondaryBrush"];

        void StyleTab(Button btn, bool active)
        {
            btn.Background = active ? activeBg : idleBg;
            btn.Foreground = active ? activeFg : idleFg;
        }

        StyleTab(TabTimeBlock, tab == "timeblock");
        StyleTab(TabCalendar, tab == "calendar");
        StyleTab(TabJournal, tab == "journal");

        var isTimeBlock = tab == "timeblock";
        TimeBlockView.Visibility = isTimeBlock ? Visibility.Visible : Visibility.Collapsed;
        TimeBlockHeaderControls.Visibility = isTimeBlock ? Visibility.Visible : Visibility.Collapsed;
        SubTabFrame.Visibility = isTimeBlock ? Visibility.Collapsed : Visibility.Visible;

        if (!isTimeBlock)
        {
            SetDrawerOpen(false);
        }

        if (tab == "calendar")
        {
            SubTabFrame.Navigate(typeof(CalendarPage));
        }
        else if (tab == "journal")
        {
            SubTabFrame.Navigate(typeof(JournalPage));
        }
    }

    private async Task LoadTimeBlocksAsync()
    {
        try
        {
            await _vm.LoadAsync();
            SelectedDayLabel.Text = _vm.SelectedDay.ToString("ddd, d MMM", Ui.CurrentCulture);
            PlannedActualPill.Text = $"{_vm.Summary.CompletedBlocks}/{_vm.Summary.TotalBlocks} · {_vm.Summary.ActualMinutes}m/{_vm.Summary.PlannedMinutes}m";
            UpdateToolsToggleLabel();
            RenderRitualSummary();
            RenderUnscheduled();
            RenderTimeline();
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Load PlannerHub failed", ex);
        }
    }

    private void RenderRitualSummary()
    {
        if (_vm.Ritual is { } r && (!string.IsNullOrWhiteSpace(r.HighlightText) || !string.IsNullOrWhiteSpace(r.WinNote)))
        {
            var lines = new List<string>();
            if (!string.IsNullOrWhiteSpace(r.HighlightText)) lines.Add($"☀ {r.HighlightText}");
            if (!string.IsNullOrWhiteSpace(r.WinNote)) lines.Add($"🌙 {r.WinNote}");
            RitualSummaryText.Text = string.Join("\n", lines);
            RitualSummaryText.Visibility = Visibility.Visible;
        }
        else
        {
            RitualSummaryText.Visibility = Visibility.Collapsed;
        }
    }

    private void RenderUnscheduled()
    {
        UnscheduledList.Children.Clear();

        foreach (var habit in _vm.UnscheduledHabits)
        {
            var captured = habit;
            var duration = habit.DefaultDurationMinutes is > 0 ? habit.DefaultDurationMinutes.Value : 30;
            UnscheduledList.Children.Add(BuildQueueCard(
                $"{Ui.IconText(habit.Icon.Value)} {habit.Name}",
                $"{duration}m",
                habit.ColorHue,
                async () => await QuickScheduleAsync(captured.Name, duration, captured.Id, null, captured.ColorHue)));
        }

        foreach (var todo in _vm.UnscheduledTodos)
        {
            var captured = todo;
            UnscheduledList.Children.Add(BuildQueueCard(
                $"✓ {todo.Title}",
                "30m",
                "#38BDF8",
                async () => await QuickScheduleAsync(captured.Title, 30, null, captured.Id, "#38BDF8")));
        }

        var empty = UnscheduledList.Children.Count == 0;
        UnscheduledEmptyText.Text = Ui.T("planner.subtitle");
        UnscheduledEmptyText.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
    }

    private Border BuildQueueCard(string title, string durationText, string colorHex, Func<Task> onSchedule)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var label = new TextBlock
        {
            Text = title,
            FontSize = 12.5,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"]
        };
        grid.Children.Add(label);

        var addBtn = new Button
        {
            Content = $"+ {durationText}",
            Style = (Style)Application.Current.Resources["MonochromePillButton"],
            Padding = new Thickness(9, 3, 9, 3),
            MinHeight = 26,
            FontSize = 11.5
        };
        AutomationProperties.SetName(addBtn, $"{title} + {durationText}");
        addBtn.Click += async (_, _) => await onSchedule();
        Grid.SetColumn(addBtn, 1);
        grid.Children.Add(addBtn);

        return new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10, 7, 10, 7),
            Background = (Brush)Application.Current.Resources["Surface2Brush"],
            BorderBrush = Ui.BrushWithAlpha(colorHex, 100),
            BorderThickness = new Thickness(1),
            Child = grid
        };
    }

    private async Task QuickScheduleAsync(string title, int duration, Guid? habitId, Guid? todoId, string colorHex)
    {
        var existing = _vm.Blocks.ToList();
        var nextSlot = TimeBlockAutoScheduler.FindNextOpenSlot(existing, duration, StartHour * 60, EndHour * 60)
                       ?? Math.Clamp(DateTime.Now.Hour * 60, StartHour * 60, (EndHour - 1) * 60);

        await _vm.AddBlockAsync(title, nextSlot, duration, habitId, todoId, colorHex);
        if (_vm.PaywallRequired && XamlRoot is not null)
        {
            await PaywallDialog.ShowAsync(XamlRoot, PaywallSource.Settings);
            _vm.ClearPaywallPrompt();
            return;
        }

        await LoadTimeBlocksAsync();
    }

    private void RenderTimeline()
    {
        TimelineHoursLayer.Children.Clear();
        TimelineBlocksLayer.Children.Clear();

        var stroke = (Brush)Application.Current.Resources["StrokeSubtleBrush"];
        var muted = (Brush)Application.Current.Resources["TextMutedBrush"];
        var hoverBrush = (Brush)Application.Current.Resources["HoverOverlayBrush"];
        var accentBrush = (Brush)Application.Current.Resources["AccentBrandBrush"];
        var transparent = new SolidColorBrush(Microsoft.UI.Colors.Transparent);

        EmptyDayBanner.Visibility = _vm.Blocks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        for (var h = StartHour; h < EndHour; h++)
        {
            var capturedHour = h;
            var row = new Grid { Height = PixelsPerHour };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var label = new TextBlock
            {
                Text = $"{h:00}:00",
                FontSize = 11.5,
                Foreground = muted,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -6, 6, 0)
            };
            Typography.SetNumeralAlignment(label, FontNumeralAlignment.Tabular);
            row.Children.Add(label);

            var slotGrid = new Grid();
            slotGrid.Children.Add(new Border
            {
                Height = 1,
                Background = stroke,
                VerticalAlignment = VerticalAlignment.Top
            });

            var hintText = new TextBlock
            {
                Text = $"+ {h:00}:00",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = accentBrush,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0),
                Opacity = 0
            };
            slotGrid.Children.Add(hintText);

            var slotBorder = new Border
            {
                Background = transparent,
                CornerRadius = new CornerRadius(8),
                Child = slotGrid
            };
            AutomationProperties.SetName(slotBorder, L($"Xếp lịch lúc {h:00}:00", $"Schedule at {h:00}:00"));
            slotBorder.PointerEntered += (_, _) =>
            {
                slotBorder.Background = hoverBrush;
                hintText.Opacity = 0.9;
            };
            slotBorder.PointerExited += (_, _) =>
            {
                slotBorder.Background = transparent;
                hintText.Opacity = 0;
            };
            slotBorder.PointerPressed += (_, _) => SelectStartHour(capturedHour, focusInput: true);

            Grid.SetColumn(slotBorder, 1);
            row.Children.Add(slotBorder);

            TimelineHoursLayer.Children.Add(row);
        }

        // Live Teal Now-Line (clamped to 06:00–22:00 when viewing Today)
        var now = DateTime.Now;
        if (_vm.SelectedDay == DateOnly.FromDateTime(DateTime.Today))
        {
            var clampedMinutes = Math.Clamp(now.Hour * 60 + now.Minute, StartHour * 60, EndHour * 60);
            var top = (clampedMinutes - StartHour * 60) / 60.0 * PixelsPerHour;
            NowLineContainer.Margin = new Thickness(0, Math.Max(0, top - 8), 0, 0);
            NowLineContainer.Visibility = Visibility.Visible;
        }
        else
        {
            NowLineContainer.Visibility = Visibility.Collapsed;
        }

        var totalAvailWidth = Math.Max(260, (TimelineCanvas.ActualWidth > 100 ? TimelineCanvas.ActualWidth : _timelineWidth) - 58);
        var placements = ComputeBlockLanes(_vm.Blocks);
        var opaqueCardBase = _theme.Palette.IsDark
            ? Color.FromArgb(0xFF, 0x26, 0x37, 0x53)
            : Color.FromArgb(0xFF, 0xF7, 0xF6, 0xF2);
        var onAccentInk = (Brush)Application.Current.Resources["OnAccentBrush"];

        const double laneGap = 6;
        foreach (var (block, lane, laneCount) in placements)
        {
            var top = Math.Max(0, (block.StartMinute - StartHour * 60) / 60.0 * PixelsPerHour);
            var height = Math.Max(30, block.DurationMinutes / 60.0 * PixelsPerHour - 3);
            var laneWidth = Math.Max(110, (totalAvailWidth - (laneCount - 1) * laneGap) / laneCount);
            var left = 54 + lane * (laneWidth + laneGap);
            var captured = block;

            var accentColor = Ui.ParseColor(block.ColorHex, Color.FromArgb(0xFF, 0x94, 0xF5, 0xD3));
            var tintOpacity = block.IsDone ? 0.24 : 0.16;
            var blendedBg = BlendOver(opaqueCardBase, accentColor, tintOpacity);

            var cardGrid = new Grid { ColumnSpacing = 8 };
            cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Left accent stripe makes overlapping blocks unmistakably distinct
            var stripe = new Border
            {
                Width = 3.5,
                CornerRadius = new CornerRadius(2),
                Background = new SolidColorBrush(accentColor),
                Margin = new Thickness(0, 2, 0, 2)
            };
            cardGrid.Children.Add(stripe);

            var checkBtn = new Button
            {
                Content = block.IsDone ? "✓" : "○",
                Padding = new Thickness(6, 2, 6, 2),
                MinWidth = 26,
                MinHeight = 26,
                CornerRadius = new CornerRadius(13),
                Background = block.IsDone ? new SolidColorBrush(accentColor) : (Brush)Application.Current.Resources["Surface2Brush"],
                Foreground = block.IsDone ? onAccentInk : (Brush)Application.Current.Resources["TextSecondaryBrush"],
                BorderThickness = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(checkBtn, block.Title);
            checkBtn.Click += async (_, _) =>
            {
                await _vm.CompleteBlockAsync(captured.Id, !captured.IsDone);
                await LoadTimeBlocksAsync();
            };
            Grid.SetColumn(checkBtn, 1);
            cardGrid.Children.Add(checkBtn);

            var startTime = $"{block.StartMinute / 60:00}:{block.StartMinute % 60:00}";
            var endMin = block.StartMinute + block.DurationMinutes;
            var endTime = $"{endMin / 60:00}:{endMin % 60:00}";
            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock
            {
                Text = block.Title,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"],
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            if (height >= 42)
            {
                var timeMeta = new TextBlock
                {
                    Text = $"{startTime} – {endTime} ({block.DurationMinutes}m)",
                    FontSize = 11,
                    Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"]
                };
                Typography.SetNumeralAlignment(timeMeta, FontNumeralAlignment.Tabular);
                info.Children.Add(timeMeta);
            }
            Grid.SetColumn(info, 2);
            cardGrid.Children.Add(info);

            var delBtn = new Button
            {
                Content = "✕",
                Padding = new Thickness(6, 2, 6, 2),
                MinWidth = 26,
                MinHeight = 24,
                FontSize = 10.5,
                Background = transparent,
                BorderThickness = new Thickness(0),
                Foreground = muted,
                VerticalAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(delBtn, L($"Xóa {block.Title}", $"Delete {block.Title}"));
            delBtn.Click += async (_, _) =>
            {
                await _vm.DeleteBlockAsync(captured.Id);
                await LoadTimeBlocksAsync();
            };
            Grid.SetColumn(delBtn, 3);
            cardGrid.Children.Add(delBtn);

            var border = new Border
            {
                Height = height,
                Width = laneWidth,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(6, 4, 6, 4),
                Background = new SolidColorBrush(blendedBg),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0xB0, accentColor.R, accentColor.G, accentColor.B)),
                BorderThickness = new Thickness(1),
                Child = cardGrid
            };
            Canvas.SetLeft(border, left);
            Canvas.SetTop(border, top);
            TimelineBlocksLayer.Children.Add(border);
        }
    }

    /// <summary>Xếp cột song song cho các TimeBlockItem trùng giờ để không đè khuất chữ.</summary>
    private static List<(TimeBlockItem Block, int Lane, int LaneCount)> ComputeBlockLanes(IReadOnlyList<TimeBlockItem> blocks)
    {
        if (blocks.Count == 0) return [];

        var sorted = blocks
            .OrderBy(b => b.StartMinute)
            .ThenByDescending(b => b.DurationMinutes)
            .ToList();

        var result = new List<(TimeBlockItem Block, int Lane, int LaneCount)>(sorted.Count);
        var cluster = new List<(TimeBlockItem Block, int Lane)>();
        var laneEnds = new List<int>();
        var clusterMaxEnd = int.MinValue;

        void FlushCluster()
        {
            if (cluster.Count == 0) return;
            var count = Math.Max(1, laneEnds.Count);
            foreach (var (blk, l) in cluster)
            {
                result.Add((blk, l, count));
            }
            cluster.Clear();
            laneEnds.Clear();
            clusterMaxEnd = int.MinValue;
        }

        foreach (var block in sorted)
        {
            var end = block.StartMinute + Math.Max(15, block.DurationMinutes);
            if (cluster.Count > 0 && block.StartMinute >= clusterMaxEnd)
            {
                FlushCluster();
            }

            var assignedLane = -1;
            for (var i = 0; i < laneEnds.Count; i++)
            {
                if (laneEnds[i] <= block.StartMinute)
                {
                    assignedLane = i;
                    laneEnds[i] = end;
                    break;
                }
            }

            if (assignedLane < 0)
            {
                assignedLane = laneEnds.Count;
                laneEnds.Add(end);
            }

            cluster.Add((block, assignedLane));
            if (end > clusterMaxEnd) clusterMaxEnd = end;
        }

        FlushCluster();
        return result;
    }

    private static Color BlendOver(Color baseColor, Color tintColor, double alpha)
    {
        var inv = 1.0 - alpha;
        return Color.FromArgb(
            0xFF,
            (byte)Math.Clamp(Math.Round(baseColor.R * inv + tintColor.R * alpha), 0, 255),
            (byte)Math.Clamp(Math.Round(baseColor.G * inv + tintColor.G * alpha), 0, 255),
            (byte)Math.Clamp(Math.Round(baseColor.B * inv + tintColor.B * alpha), 0, 255));
    }

    private void OnTimelineCanvasSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (Math.Abs(e.NewSize.Width - _timelineWidth) > 4 && e.NewSize.Width > 100)
        {
            _timelineWidth = e.NewSize.Width;
            RenderTimeline();
        }
    }

    private void OnDurationPillClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag && int.TryParse(tag, out var mins))
        {
            _selectedDurationMinutes = mins;
            UpdateDurationPillStyles();
        }
    }

    private void OnNewBlockTitleKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            OnAddCustomBlockClick(sender, new RoutedEventArgs());
        }
    }

    private void OnTabTimeBlockClick(object sender, RoutedEventArgs e) => SwitchTab("timeblock");
    private void OnTabCalendarClick(object sender, RoutedEventArgs e) => SwitchTab("calendar");
    private void OnTabJournalClick(object sender, RoutedEventArgs e) => SwitchTab("journal");

    private void OnToolsToggleClick(object sender, RoutedEventArgs e) => SetDrawerOpen(!_drawerOpen);
    private void OnCloseDrawerClick(object sender, RoutedEventArgs e) => SetDrawerOpen(false);
    private void OnDrawerScrimTapped(object sender, TappedRoutedEventArgs e) => SetDrawerOpen(false);

    private async void OnPrevDayClick(object sender, RoutedEventArgs e)
    {
        await _vm.ShiftDayAsync(-1);
        await LoadTimeBlocksAsync();
    }

    private async void OnNextDayClick(object sender, RoutedEventArgs e)
    {
        await _vm.ShiftDayAsync(1);
        await LoadTimeBlocksAsync();
    }

    private async void OnAutoScheduleClick(object sender, RoutedEventArgs e)
    {
        await _vm.AutoScheduleAsync();
        if (_vm.PaywallRequired && XamlRoot is not null)
        {
            await PaywallDialog.ShowAsync(XamlRoot, PaywallSource.Settings);
            _vm.ClearPaywallPrompt();
            return;
        }

        SetDrawerOpen(false);
        await LoadTimeBlocksAsync();
    }

    private async void OnAddCustomBlockClick(object sender, RoutedEventArgs e)
    {
        var title = NewBlockTitleInput.Text.Trim();
        if (string.IsNullOrEmpty(title)) return;

        NewBlockTitleInput.Text = string.Empty;
        await _vm.AddBlockAsync(title, _selectedStartHour * 60, _selectedDurationMinutes);
        if (_vm.PaywallRequired && XamlRoot is not null)
        {
            await PaywallDialog.ShowAsync(XamlRoot, PaywallSource.Settings);
            _vm.ClearPaywallPrompt();
            return;
        }

        SetDrawerOpen(false);
        await LoadTimeBlocksAsync();
    }

    private async void OnMorningPlanClick(object sender, RoutedEventArgs e)
    {
        if (XamlRoot is null) return;
        var input = new TextBox
        {
            PlaceholderText = Ui.T("planner.morningPlan.placeholder"),
            Text = _vm.Ritual?.HighlightText ?? string.Empty
        };
        var dlg = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "☀ " + Ui.T("planner.morningPlan"),
            Content = input,
            PrimaryButtonText = Ui.T("common.save"),
            CloseButtonText = Ui.T("common.cancel"),
            DefaultButton = ContentDialogButton.Primary
        };
        if (await dlg.ShowAsync() == ContentDialogResult.Primary)
        {
            await _vm.SaveMorningPlanAsync(input.Text);
            RenderRitualSummary();
        }
    }

    private async void OnEveningShutdownClick(object sender, RoutedEventArgs e)
    {
        if (XamlRoot is null) return;
        var input = new TextBox
        {
            PlaceholderText = Ui.T("planner.eveningShutdown.placeholder"),
            Text = _vm.Ritual?.WinNote ?? string.Empty
        };
        var dlg = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "🌙 " + Ui.T("planner.eveningShutdown"),
            Content = input,
            PrimaryButtonText = Ui.T("common.save"),
            CloseButtonText = Ui.T("common.cancel"),
            DefaultButton = ContentDialogButton.Primary
        };
        if (await dlg.ShowAsync() == ContentDialogResult.Primary)
        {
            await _vm.SaveEveningShutdownAsync(input.Text, energyRating: 4);
            RenderRitualSummary();
        }
    }

    private async void OnPullIssuesClick(object sender, RoutedEventArgs e)
    {
        if (XamlRoot is null) return;

        await IntegrationsDialogs.ShowExternalIssuesAsync(
            XamlRoot,
            onScheduleBlock: async issue =>
            {
                var color = issue.Provider == ExternalTaskProvider.GitHub ? "#2DD4BF" : "#38BDF8";
                await QuickScheduleAsync($"[{issue.Key}] {issue.Title}", 45, null, null, color);
            },
            onAddToTop3: async issue =>
            {
                var todoTitle = $"[{issue.Key}] {issue.Title}";
                await App.Host.Get<QuickTodoService>().AddAsync(todoTitle, _vm.SelectedDay);
                await App.Host.Get<TodayViewModel>().LoadAsync();
                await LoadTimeBlocksAsync();
            });
    }

    private async void OnStandupClick(object sender, RoutedEventArgs e)
    {
        if (XamlRoot is null) return;
        await IntegrationsDialogs.ShowStandupAsync(XamlRoot, _vm.SelectedDay);
    }
}
