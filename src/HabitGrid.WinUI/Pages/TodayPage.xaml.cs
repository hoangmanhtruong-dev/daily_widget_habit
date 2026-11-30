using System.Collections.ObjectModel;
using System.ComponentModel;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Goals;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Pages.Today;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using IDayProvider = HabitGrid.Core.Services.IDayProvider;

namespace HabitGrid.WinUI.Pages;

public sealed partial class TodayPage : Page, ILocalizablePage
{
    private readonly TodayFilterBar _filterBar;
    private readonly DispatcherQueueTimer _undoTimer;
    private readonly HabitGrid.WinUI.Controls.RingProgress _dailyRing;
    private readonly TextBlock _dailyPercentText;
    private bool _wasAllDone;
    private TimeOfDay? _timeFilter;
    private HabitTodayItem? _nextSprintHabit;
    private bool _forceCompactFallback;
    private int _lastResponsiveBucket = -1;

    public TodayPage()
    {
        ViewModel = App.Host.Get<TodayViewModel>();
        InitializeComponent();
        SizeChanged += OnTodayPageSizeChanged;
        Loaded += (_, _) => ApplyResponsiveLayout(ActualWidth > 0 ? ActualWidth : 1200);
        HabitBoardStack.SizeChanged += (_, args) =>
        {
            if (args.NewSize.Width <= 0) return;
            var fallback = args.NewSize.Width < 460;
            if (fallback != _forceCompactFallback)
            {
                _forceCompactFallback = fallback;
                if (ViewModel.ViewMode == TodayViewMode.Tile)
                {
                    RenderStudioView();
                }
            }
        };

        _dailyPercentText = new TextBlock
        {
            Text = "0%",
            FontSize = 13,
            FontFamily = (Microsoft.UI.Xaml.Media.FontFamily)Application.Current.Resources["DisplayBoldFont"],
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextPrimaryBrush"]
        };
        _dailyRing = new HabitGrid.WinUI.Controls.RingProgress(62, 6, _dailyPercentText);
        DailyRingHost.Children.Add(_dailyRing);

        _filterBar = new TodayFilterBar(ViewModel);
        FilterBarHost.Content = _filterBar;

        _undoTimer = DispatcherQueue.CreateTimer();
        _undoTimer.Interval = TimeSpan.FromSeconds(6);
        _undoTimer.IsRepeating = false;
        _undoTimer.Tick += (_, _) =>
        {
            _undoTimer.Stop();
            ViewModel.ClearUndo();
        };

        UndoBar.CloseButtonClick += (_, _) =>
        {
            _undoTimer.Stop();
            ViewModel.ClearUndo();
        };

        ViewModel.PropertyChanged += OnViewModelChanged;
        ViewModel.Groups.CollectionChanged += (_, _) =>
        {
            UpdateEmpty();
            UpdateHeroBento();
            RenderStudioView();
        };
        ViewModel.Week.CollectionChanged += (_, _) => Strip.Update(ViewModel.Week);
        ViewModel.TodayTodos.CollectionChanged += (_, _) => RenderPriorities();
        ViewModel.AtRiskItems.CollectionChanged += (_, _) => UpdateRepairPill();

        Strip.DaySelected += async (_, day) => await Guard(async () =>
        {
            await ViewModel.SelectDayAsync(day);
            await LoadMoodAsync();
            HabitGrid.WinUI.Controls.Motion.Enter(HabitsHost);
        });

        TodayHeatmap.FilterChanged += async (_, _) => await Guard(LoadHeatmapAndSuggestionsAsync);
        SuggestedHabits.TemplateSelected += async (_, tpl) => await Guard(async () =>
        {
            var name = Ui.T(tpl.NameKey);
            var unit = tpl.UnitKey is not null ? Ui.T(tpl.UnitKey) : null;
            if (await ViewModel.AddSuggestedHabitAsync(tpl, name, unit))
            {
                ApplyTexts();
                await LoadHeatmapAndSuggestionsAsync();
            }
        });
    }

    public TodayViewModel ViewModel { get; }

    public ObservableCollection<HabitTodayItem> FlatHabits { get; } = [];

    private void SyncFlatHabits()
    {
        var next = (_timeFilter is { } filter
                ? ViewModel.Groups.Where(g => g.TimeOfDay == filter)
                : ViewModel.Groups)
            .SelectMany(g => g.Items)
            .ToList();

        if (FlatHabits.Count == next.Count)
        {
            var same = true;
            for (var i = 0; i < next.Count; i++)
            {
                if (!ReferenceEquals(FlatHabits[i], next[i]))
                {
                    same = false;
                    break;
                }
            }
            if (same) return;
        }

        FlatHabits.Clear();
        foreach (var item in next)
        {
            FlatHabits.Add(item);
        }
    }

    private DateOnly RealToday() =>
        ViewModel.Today != default ? ViewModel.Today : App.Host.Get<IDayProvider>().GetToday();

    private DateOnly SelectedOrToday() =>
        ViewModel.SelectedDay != default ? ViewModel.SelectedDay : RealToday();

    public void RefreshLanguage()
    {
        ApplyTexts();
        _filterBar.Refresh();
        _ = Guard(async () =>
        {
            await UpdateVacationPillAsync();
            await LoadHeatmapAndSuggestionsAsync();
        });
    }

    public async Task CheckRowAsync(int index)
    {
        var items = ViewModel.Groups.SelectMany(g => g.Items).ToList();
        if (index >= 0 && index < items.Count)
        {
            await ViewModel.CheckInAsync(items[index]);
        }
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);

        try
        {
            await Task.WhenAll(LoadLayoutAsync(), ViewModel.LoadAsync());
            ApplyResponsiveLayout(ActualWidth > 0 ? ActualWidth : 1200);
            _wasAllDone = ViewModel.AllDone;
            ApplyTexts();

            // Nạp song song các thẻ phụ sau khi bảng thói quen chính đã hiện ra để rút thời gian mở màn hình đầu tiên.
            DispatcherQueue.TryEnqueue(async () =>
            {
                await Guard(() => Task.WhenAll(
                    UpdateVacationPillAsync(),
                    LoadMoodAsync(),
                    LoadHeatmapAndSuggestionsAsync(),
                    UpdateHabitStrengthAsync()));
            });
        }
        catch (Exception ex)
        {
            Log(ex, "Mở trang Hôm nay lỗi");
        }
    }

    private async Task LoadHeatmapAndSuggestionsAsync()
    {
        var (grid, active) = await ViewModel.LoadHeatmapAsync(TodayHeatmap.PreferredWeeks, TodayHeatmap.SelectedHabitId);
        TodayHeatmap.SetHabits(active);
        TodayHeatmap.Render(grid);
        TodayHeatmap.Visibility = active.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        var showSuggestions = active.Count < 3;
        SuggestedHabits.Visibility = showSuggestions ? Visibility.Visible : Visibility.Collapsed;
        if (showSuggestions)
        {
            SuggestedHabits.Refresh(active.Select(h => h.Name));
        }
    }

    private async Task UpdateHabitStrengthAsync()
    {
        try
        {
            var today = SelectedOrToday();
            var habits = await App.Host.Get<IHabitRepository>().GetAllActiveAsync();
            if (habits.Count == 0)
            {
                HeroStrengthText.Text = Ui.Loc.Format("goals.habitStrength", 0);
                return;
            }

            var ids = habits.Select(h => h.Id).ToList();
            var logs = await App.Host.Get<IDayLogRepository>()
                .GetRangeForHabitsAsync(ids, today.AddDays(-(GoalProgressCalculator.DefaultLookbackDays - 1)), today);
            var avg = (int)Math.Round(GoalProgressCalculator.ComputeAverageHabitStrength(
                habits, logs, today, App.Host.Get<IScheduleCalculator>()));
            HeroStrengthText.Text = Ui.Loc.Format("goals.habitStrength", avg);
        }
        catch
        {
            // non-critical
        }
    }

    private async Task LoadMoodAsync()
    {
        var day = SelectedOrToday();
        Mood.Visibility = day > RealToday() ? Visibility.Collapsed : Visibility.Visible;
        await Mood.LoadAsync(day);
    }

    private async Task UpdateVacationPillAsync()
    {
        var info = await App.Host.Get<VacationService>().CurrentAsync();
        VacationPill.Visibility = info is not null ? Visibility.Visible : Visibility.Collapsed;
        if (info is null) return;

        VacationPillText.Text = Ui.Loc.Format(info.IsAll ? "vacation.banner.all" : "vacation.banner.some", Ui.LongDate(info.To));
        VacationEndButton.Content = Ui.T("vacation.end");
    }

    private async void OnVacationEndClick(object sender, RoutedEventArgs e)
    {
        await Guard(async () =>
        {
            await App.Host.Get<VacationService>().EndAsync();
            await ViewModel.LoadAsync();
            await UpdateVacationPillAsync();
        });
    }

    private void ApplyTexts()
    {
        var day = SelectedOrToday();

        DateText.Text = ViewModel.IsViewingPast
            ? Ui.Loc.Format("today.viewing", Ui.LongDate(day)).ToUpperInvariant()
            : Ui.LongDate(day).ToUpperInvariant();
        BackToTodayButton.Content = Ui.T("today.backToToday");
        BackToTodayButton.Visibility = ViewModel.IsViewingPast ? Visibility.Visible : Visibility.Collapsed;

        HeroRingLabel.Text = Ui.T("nav.today").ToUpperInvariant();
        NextSprintLabel.Text = Ui.T("nav.focus").ToUpperInvariant();
        var sprintName = Ui.T("today.inline.focus");
        StartSprintButton.Content = sprintName.StartsWith("▶") ? sprintName : $"▶ {sprintName}";
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(StartSprintButton, sprintName);
        ToolTipService.SetToolTip(StartSprintButton, sprintName);
        var isVi = Ui.CurrentCulture.TwoLetterISOLanguageName.Equals("vi", StringComparison.OrdinalIgnoreCase);
        PrioritiesTitle.Text = isVi ? "TOP 3 HÔM NAY" : "TODAY'S TOP 3";
        var priorityPlaceholder = isVi ? "Thêm ưu tiên quan trọng nhất..." : "Add a top priority...";
        PriorityInput.PlaceholderText = priorityPlaceholder;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(PriorityInput, priorityPlaceholder);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(PriorityAddBtn, isVi ? "Thêm ưu tiên" : "Add priority");

        EmptyTitle.Text = Ui.T("today.empty.title");
        EmptyBody.Text = Ui.T("today.empty.body");
        EmptyAddButton.Content = Ui.T("habits.add");
        FilterEmptyText.Text = Ui.T("today.filter.empty");
        UndoButton.Content = Ui.T("today.undo");
        StackDoNowButton.Content = Ui.T("today.stack.doNow");

        Strip.Update(ViewModel.Week);
        _filterBar.Refresh();
        ApplyStudioTexts();
        UpdateHeroBento();
        UpdateBuddyCapsule();
        RenderStudioView();
        RenderPriorities();
        UpdateRepairPill();
        UpdateEmpty();
    }

    private void UpdateHeroBento()
    {
        var total = ViewModel.TotalCount;
        var done = ViewModel.DoneCount;
        var pct = total > 0 ? Math.Clamp((double)done / total, 0, 1) : 0;

        _dailyRing.SetFraction(pct);
        _dailyPercentText.Text = $"{(int)Math.Round(pct * 100)}%";
        HeroCountText.Text = $"{done} / {total}";
        HeroStreakText.Text = $"🔥 {ViewModel.OverallStreak}d";

        var allItems = ViewModel.Groups.SelectMany(g => g.Items).ToList();
        _nextSprintHabit = allItems.FirstOrDefault(i => !i.IsDone && !i.IsSkipped)
                           ?? allItems.FirstOrDefault();

        if (_nextSprintHabit is not null)
        {
            NextSprintIcon.Text = Ui.IconText(_nextSprintHabit.Icon);
            NextSprintTitle.Text = _nextSprintHabit.Name;
            var mins = _nextSprintHabit.Kind == HabitKind.Duration && _nextSprintHabit.Target > 0
                ? _nextSprintHabit.Target
                : 25;
            NextSprintMeta.Text = $"{mins}m · {Ui.T("focus.flowmodoro")}";
        }
        else
        {
            NextSprintIcon.Text = "✦";
            NextSprintTitle.Text = Ui.T("nav.focus");
            NextSprintMeta.Text = $"25m · {Ui.T("focus.flowmodoro")}";
        }
    }

    private void UpdateBuddyCapsule()
    {
        var isVi = Ui.CurrentCulture.TwoLetterISOLanguageName.Equals("vi", StringComparison.OrdinalIgnoreCase);
        BuddyNameText.Text = string.IsNullOrWhiteSpace(ViewModel.BuddyName) ? "Mochi" : ViewModel.BuddyName;
        BuddyLevelText.Text = $"Lv. {ViewModel.Level} · {ViewModel.Xp} XP";
        BuddySprite.Mood = ViewModel.BuddyMood switch
        {
            BuddyMood.Ecstatic => HabitGrid.WinUI.Controls.MochiMood.Jump,
            BuddyMood.Happy => HabitGrid.WinUI.Controls.MochiMood.Happy,
            BuddyMood.Sleepy => HabitGrid.WinUI.Controls.MochiMood.Sleep,
            _ => HabitGrid.WinUI.Controls.MochiMood.Idle
        };
        (BuddyMoodEmoji.Text, BuddyMoodText.Text) = ViewModel.BuddyMood switch
        {
            BuddyMood.Ecstatic => ("🌟", isVi ? "Rạng rỡ" : "Ecstatic"),
            BuddyMood.Happy => ("✨", isVi ? "Vui vẻ" : "Happy"),
            BuddyMood.Sleepy => ("🌙", isVi ? "Buồn ngủ" : "Sleepy"),
            _ => ("💫", isVi ? "Bình yên" : "Calm")
        };
    }

    private void OnStartNextSprintClick(object sender, RoutedEventArgs e)
    {
        if (App.MainWindowInstance is not { } win) return;
        if (_nextSprintHabit is not null)
        {
            var mins = _nextSprintHabit.Kind == HabitKind.Duration && _nextSprintHabit.Target > 0
                ? _nextSprintHabit.Target
                : 25;
            win.StartInAppFocus(_nextSprintHabit.Id, _nextSprintHabit.Name, mins);
        }
        else
        {
            win.NavigateTo(PageKeys.Focus);
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(TodayViewModel.DoneCount):
            case nameof(TodayViewModel.TotalCount):
            case nameof(TodayViewModel.OverallStreak):
            case nameof(TodayViewModel.FreezeTokens):
                UpdateHeroBento();
                _filterBar.Refresh();
                _ = Guard(LoadHeatmapAndSuggestionsAsync);
                _ = Guard(UpdateHabitStrengthAsync);
                break;
            case nameof(TodayViewModel.BuddyMood):
            case nameof(TodayViewModel.BuddyName):
            case nameof(TodayViewModel.Xp):
            case nameof(TodayViewModel.Level):
                UpdateBuddyCapsule();
                break;
            case nameof(TodayViewModel.ScheduledCount):
            case nameof(TodayViewModel.PendingCount):
            case nameof(TodayViewModel.DoneFilterCount):
            case nameof(TodayViewModel.Filter):
            case nameof(TodayViewModel.SortUncheckedFirst):
                _filterBar.Refresh();
                UpdateEmpty();
                break;
            case nameof(TodayViewModel.HasVisibleItems):
            case nameof(TodayViewModel.IsEmpty):
                UpdateEmpty();
                break;
            case nameof(TodayViewModel.AllDone):
                OnAllDoneChanged();
                break;
            case nameof(TodayViewModel.SelectedDay):
            case nameof(TodayViewModel.IsViewingPast):
                ApplyTexts();
                break;
            case nameof(TodayViewModel.CanUndo):
            case nameof(TodayViewModel.LastAction):
                UpdateUndo();
                break;
            case nameof(TodayViewModel.ActiveStackSuggestion):
                UpdateStackSuggestion();
                break;
            case nameof(TodayViewModel.ErrorMessage):
                ShowError();
                break;
            case nameof(TodayViewModel.ViewMode):
                UpdateViewModeButtons();
                RenderStudioView();
                break;
            case nameof(TodayViewModel.RepairStatusMessage):
            case nameof(TodayViewModel.RepairFailed):
                UpdateRepairPill();
                break;
        }
    }

    private void OnTodayPageSizeChanged(object sender, SizeChangedEventArgs e)
    {
        ApplyResponsiveLayout(e.NewSize.Width);
    }

    private void ApplyResponsiveLayout(double pageWidth)
    {
        if (pageWidth <= 0)
        {
            return;
        }

        // Breakpoints: >=1200 Wide (12 cols, gap 16) | 960-1199 Standard (8 cols, gap 12) | <960 Narrow (4 cols, gap 12)
        var isWide = pageWidth >= 1200;
        var isStandard = pageWidth >= 960 && pageWidth < 1200;
        var isSingleRowHero = pageWidth >= 1060;
        var gap = isWide ? 16.0 : 12.0;

        var bucket = (isWide ? 4 : isStandard ? 2 : 1) + (isSingleRowHero ? 8 : 0);

        var contentWidth = Math.Min(Math.Max(pageWidth - 36, 320), 1180);
        var boardWidth = isWide
            ? (contentWidth - gap) * (8.0 / 12.0)
            : isStandard
                ? (contentWidth - gap) * (5.0 / 8.0)
                : contentWidth;
        var nextCompactFallback = boardWidth < 460;

        if (bucket != _lastResponsiveBucket)
        {
            _lastResponsiveBucket = bucket;

            BentoCanvas.Spacing = gap;

            // Hero Row
            HeroRow.ColumnDefinitions.Clear();
            if (isSingleRowHero)
            {
                HeroRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
                HeroRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6, GridUnitType.Star) });
                HeroRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
                HeroRow.ColumnSpacing = gap;
                HeroRow.RowSpacing = 0;

                Grid.SetRow(HeroProgressCard, 0);
                Grid.SetColumn(HeroProgressCard, 0);
                Grid.SetColumnSpan(HeroProgressCard, 1);

                Grid.SetRow(HeroWeekCard, 0);
                Grid.SetColumn(HeroWeekCard, 1);
                Grid.SetColumnSpan(HeroWeekCard, 1);

                Grid.SetRow(HeroFocusCard, 0);
                Grid.SetColumn(HeroFocusCard, 2);
                Grid.SetColumnSpan(HeroFocusCard, 1);
            }
            else
            {
                HeroRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                HeroRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                HeroRow.ColumnSpacing = gap;
                HeroRow.RowSpacing = gap;

                Grid.SetRow(HeroProgressCard, 0);
                Grid.SetColumn(HeroProgressCard, 0);
                Grid.SetColumnSpan(HeroProgressCard, 1);

                Grid.SetRow(HeroFocusCard, 0);
                Grid.SetColumn(HeroFocusCard, 1);
                Grid.SetColumnSpan(HeroFocusCard, 1);

                Grid.SetRow(HeroWeekCard, 1);
                Grid.SetColumn(HeroWeekCard, 0);
                Grid.SetColumnSpan(HeroWeekCard, 2);
            }

            // Body Grid: 8*:4* (>=1200) | 5*:3* (960-1199) | 1-col stacked (<960)
            if (isWide)
            {
                LeftBodyCol.Width = new GridLength(8, GridUnitType.Star);
                RightStackCol.Width = new GridLength(4, GridUnitType.Star);
                BodyGrid.ColumnSpacing = 16;
                BodyGrid.RowSpacing = 0;

                Grid.SetRow(HabitBoardStack, 0);
                Grid.SetColumn(HabitBoardStack, 0);
                Grid.SetRow(RightContextStack, 0);
                Grid.SetColumn(RightContextStack, 1);
            }
            else if (isStandard)
            {
                LeftBodyCol.Width = new GridLength(5, GridUnitType.Star);
                RightStackCol.Width = new GridLength(3, GridUnitType.Star);
                BodyGrid.ColumnSpacing = 12;
                BodyGrid.RowSpacing = 0;

                Grid.SetRow(HabitBoardStack, 0);
                Grid.SetColumn(HabitBoardStack, 0);
                Grid.SetRow(RightContextStack, 0);
                Grid.SetColumn(RightContextStack, 1);
            }
            else
            {
                LeftBodyCol.Width = new GridLength(1, GridUnitType.Star);
                RightStackCol.Width = new GridLength(0);
                BodyGrid.ColumnSpacing = 0;
                BodyGrid.RowSpacing = 12;

                Grid.SetRow(HabitBoardStack, 0);
                Grid.SetColumn(HabitBoardStack, 0);
                Grid.SetRow(RightContextStack, 1);
                Grid.SetColumn(RightContextStack, 0);
            }
        }

        if (_forceCompactFallback != nextCompactFallback)
        {
            _forceCompactFallback = nextCompactFallback;
            RenderStudioView();
        }
    }

    private void OnAllDoneChanged()
    {
        if (ViewModel.AllDone && !_wasAllDone && !ViewModel.IsViewingPast)
        {
            if (HabitGrid.WinUI.Controls.Motion.IsFull)
            {
                Confetti.Burst(new Windows.Foundation.Point(ActualWidth * 0.4, 200));
            }

            HabitGrid.WinUI.Controls.HabitCard.TriggerCheckInSound(isCheckIn: false, isCelebrate: true);
        }

        _wasAllDone = ViewModel.AllDone;
        UpdateEmpty();
    }

    private void UpdateEmpty()
    {
        var empty = ViewModel.IsEmpty;
        EmptyPanel.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        BentoCanvas.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;

        var showCelebration = !empty && ViewModel.AllDone && !ViewModel.IsViewingPast && ViewModel.TotalCount > 0;
        CelebrationPanel.Visibility = showCelebration ? Visibility.Visible : Visibility.Collapsed;
        if (showCelebration)
        {
            var nextStreak = Math.Max(1, ViewModel.OverallStreak) + 1;
            CelebrationTitle.Text = Ui.T("today.celebration.title");
            CelebrationSubtitle.Text = Ui.Loc.Format("today.celebration.subtitle", nextStreak);
            CelebrationShareButton.Content = Ui.T("share.streak.button");
        }

        var showFilterEmpty = !empty && !ViewModel.HasVisibleItems && !showCelebration;
        FilterEmptyPanel.Visibility = showFilterEmpty ? Visibility.Visible : Visibility.Collapsed;
        NotTodayPanel.Visibility = !empty && ViewModel.NotToday.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        NotTodayToggle.Content = Ui.T("today.notToday") + $" ({ViewModel.NotToday.Count})";
    }

    private async void OnShareStreakClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var first = ViewModel.Groups.SelectMany(g => g.Items).OrderByDescending(i => i.Streak).FirstOrDefault();
            if (first is null) return;
            await HabitGrid.WinUI.Moments.ShareCardDialog.ShowAsync(XamlRoot, first.Id);
        }
        catch (Exception ex)
        {
            Log(ex, "Mở chia sẻ streak lỗi");
        }
    }

    private void UpdateUndo()
    {
        _undoTimer.Stop();
        if (ViewModel.LastAction is { } action)
        {
            var key = action.Kind switch
            {
                UndoKind.Unchecked => "today.undo.unchecked",
                UndoKind.Adjusted => "today.undo.adjusted",
                UndoKind.Skipped => "today.undo.skipped",
                UndoKind.Unskipped => "today.undo.unskipped",
                _ => "today.checked"
            };
            UndoBar.Message = Ui.Loc.Format(key, action.HabitName);
            UndoBar.IsOpen = true;
            _undoTimer.Start();
        }
        else
        {
            UndoBar.IsOpen = false;
        }
    }

    private void ShowError()
    {
        var message = ViewModel.ErrorMessage;
        if (string.IsNullOrEmpty(message))
        {
            ErrorBar.IsOpen = false;
            return;
        }

        ErrorBar.Message = message switch
        {
            "skip.limit" or "plan.readonly" or "limit.habits" or "name.empty" or "stack.limit" => Ui.T(message),
            _ => Ui.T("error.generic")
        };
        ErrorBar.IsOpen = true;
    }

    private void OnNotTodayToggle(object sender, RoutedEventArgs e) =>
        NotTodayRepeater.Visibility = NotTodayToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

    private async void OnBackToToday(object sender, RoutedEventArgs e) =>
        await Guard(async () =>
        {
            await ViewModel.SelectDayAsync(RealToday());
            await LoadMoodAsync();
        });

    private async void OnUndoClick(object sender, RoutedEventArgs e) =>
        await Guard(async () =>
        {
            _undoTimer.Stop();
            await ViewModel.UndoAsync();
        });

    private void UpdateStackSuggestion()
    {
        if (ViewModel.ActiveStackSuggestion is { } suggestion)
        {
            StackBar.Message = Ui.Loc.Format("today.stack.suggest", suggestion.Trigger.Name, suggestion.Next.Name);
            StackBar.IsOpen = true;
        }
        else
        {
            StackBar.IsOpen = false;
        }
    }

    private async void OnStackDoNowClick(object sender, RoutedEventArgs e) =>
        await Guard(async () =>
        {
            if (ViewModel.ActiveStackSuggestion is { } suggestion)
            {
                var target = ViewModel.Groups.SelectMany(g => g.Items).FirstOrDefault(i => i.Id == suggestion.Next.Id);
                ViewModel.DismissStackSuggestion();
                if (target is not null)
                {
                    await ViewModel.CheckInAsync(target);
                }
            }
        });

    private async void OnAddClick(object sender, RoutedEventArgs e) =>
        await Guard(async () =>
        {
            if (await HabitEditorDialog.ShowAsync(XamlRoot) is not null)
            {
                await ViewModel.LoadAsync();
                ApplyTexts();
            }
        });

    private static async Task Guard(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            Log(ex, "Thao tác trên trang Hôm nay lỗi");
        }
    }

    private static void Log(Exception ex, string message) =>
        App.Host.Get<IAppLogger>().Error(message, ex);
}
