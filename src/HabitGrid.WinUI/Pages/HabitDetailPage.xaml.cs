using HabitGrid.Core.Domain;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.Theming;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Xaml.Shapes;

namespace HabitGrid.WinUI.Pages;

/// <summary>Chi tiết một thói quen: hero chuỗi, thống kê, lịch 52 tuần sửa được từng ngày, biểu đồ, nhật ký.</summary>
public sealed partial class HabitDetailPage : Page
{
    private const double MinCell = 9;
    private const double MaxCell = 18;
    private readonly ThemeService _theme = App.Host.Get<ThemeService>();

    public HabitDetailPage()
    {
        ViewModel = App.Host.Get<HabitDetailViewModel>();
        InitializeComponent();
    }

    public HabitDetailViewModel ViewModel { get; }

    /// <summary>Id của thói quen đang xem (để smoke test và điều hướng).</summary>
    public Guid HabitId { get; private set; }

    /// <summary>Gọi sau khi dữ liệu nạp xong (smoke test chờ tín hiệu này).</summary>
    public Task Loaded2 { get; private set; } = Task.CompletedTask;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _theme.Changed += OnThemeChanged;
        RefreshLanguage();

        if (e.Parameter is Guid id)
        {
            HabitId = id;
            Loaded2 = LoadAsync();
        }
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        _theme.Changed -= OnThemeChanged;
    }

    private void OnThemeChanged(object? sender, ThemePalette palette)
    {
        if (ViewModel.Habit is not null)
        {
            Render();
        }
    }

    public void RefreshLanguage()
    {
        BackText.Text = Ui.T("detail.back");
        EditText.Text = Ui.T("habits.edit");
        FocusText.Text = Ui.T("detail.focus");
        PauseText.Text = Ui.T("vacation.pause.habit");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(PauseButton, PauseText.Text);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(BackButton, BackText.Text);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(EditButton, EditText.Text);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(FocusButton, FocusText.Text);
        BestLabel.Text = Ui.T("detail.streak.best");
        RateLabel.Text = Ui.T("detail.rate30");
        TotalLabel.Text = Ui.T("detail.total");
        HeatmapTitle.Text = Ui.T("detail.heatmap").ToUpperInvariant();
        MonthsTitle.Text = Ui.T("detail.months").ToUpperInvariant();
        WeekdaysTitle.Text = Ui.T("detail.weekdays").ToUpperInvariant();
        JournalTitle.Text = Ui.T("detail.journal").ToUpperInvariant();
        JournalEmpty.Text = Ui.T("detail.journal.empty");
        NotFoundText.Text = Ui.T("detail.notfound");

        if (ViewModel.Habit is not null)
        {
            Render();
        }
    }

    private async Task LoadAsync()
    {
        try
        {
            await ViewModel.LoadAsync(HabitId);
            Render();
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Mở chi tiết thói quen lỗi", ex);
        }
    }

    public void Render()
    {
        var found = ViewModel.Habit is not null && !ViewModel.NotFound;
        Body.Visibility = found ? Visibility.Visible : Visibility.Collapsed;
        NotFoundText.Visibility = found ? Visibility.Collapsed : Visibility.Visible;
        EditButton.Visibility = found ? Visibility.Visible : Visibility.Collapsed;

        if (ViewModel.Habit is not { } habit || !found)
        {
            return;
        }

        var habitColor = Ui.ParseColor(habit.ColorHue, Microsoft.UI.Colors.SteelBlue);
        HeroColorDot.Fill = new SolidColorBrush(habitColor);
        HeroIconBox.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(31, habitColor.R, habitColor.G, habitColor.B));
        HeroIconGlyph.Glyph = HabitCollectionCard.ResolveGlyph(habit.Icon.Value, habit.Name);
        HeroIconGlyph.Foreground = new SolidColorBrush(habitColor);
        HeroName.Text = habit.Name;
        HeroCaption.Text = Ui.T("detail.streak.current");
        HeroStreak.Text = ViewModel.CurrentStreak.ToString(Ui.CurrentCulture);
        HeroUnit.Text = Ui.StreakText(ViewModel.CurrentStreak, ViewModel.StreakUnit).Replace(ViewModel.CurrentStreak.ToString(Ui.CurrentCulture), string.Empty).Trim();

        ApplyHeroStatusBadge(habit, isPaused: false);
        _ = RefreshHeroVacationStatusAsync(habit);

        var isDone = ViewModel.IsTodayDone;
        HeroTodayCheckIcon.Glyph = isDone ? "\uE73E" : "\uEA3A";
        HeroTodayCheckText.Text = isDone ? Ui.T("detail.today.done") : Ui.T("detail.today.check");
        HeroTodayCheckButton.Style = (Style)Application.Current.Resources[isDone ? "MacSecondaryButtonStyle" : "MacPrimaryButtonStyle"];
        if (isDone)
        {
            HeroTodayCheckButton.BorderBrush = (Brush)Application.Current.Resources["BorderActiveBrush"];
            HeroTodayCheckButton.Foreground = (Brush)Application.Current.Resources["SuccessBrush"];
        }
        else
        {
            HeroTodayCheckButton.ClearValue(BorderBrushProperty);
            HeroTodayCheckButton.ClearValue(ForegroundProperty);
        }
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(HeroTodayCheckButton, HeroTodayCheckText.Text);

        BestValue.Text = Ui.StreakText(ViewModel.BestStreak, ViewModel.StreakUnit);
        RateValue.Text = ViewModel.Rate30 is { } rate ? $"{rate}%" : "—";
        RateDelta.Text = ViewModel.RateDelta switch
        {
            > 0 and var d => Ui.Loc.Format("detail.delta.up", d),
            < 0 and var d => Ui.Loc.Format("detail.delta.down", -d),
            0 => Ui.T("detail.delta.same"),
            _ => string.Empty
        };
        RateDelta.Foreground = ViewModel.RateDelta switch
        {
            > 0 => (Brush)Application.Current.Resources["SuccessBrush"],
            < 0 => (Brush)Application.Current.Resources["WarningBrush"],
            _ => (Brush)Application.Current.Resources["TextSecondaryBrush"]
        };
        TotalValue.Text = ViewModel.TotalDone.ToString(Ui.CurrentCulture);

        if (!string.IsNullOrEmpty(ViewModel.TotalQuantity))
        {
            TotalQuantityValue.Text = ViewModel.TotalQuantity;
            TotalQuantityValue.Visibility = Visibility.Visible;
        }
        else
        {
            TotalQuantityValue.Visibility = Visibility.Collapsed;
        }

        Heatmap.ColorHue = SuccessHex();
        Heatmap.Data = ViewModel.Heatmap;
        FitHeatmap(HeatmapHost.ActualWidth);

        BuildBars(MonthsChart, ViewModel.Months.Select(m =>
            (Ui.CurrentCulture.DateTimeFormat.GetAbbreviatedMonthName(m.Month), m.Percent)).ToList());
        BuildBars(WeekdaysChart, ViewModel.Weekdays.Select(w =>
            (Ui.CurrentCulture.DateTimeFormat.GetAbbreviatedDayName(w.Day), w.Percent)).ToList());
        BuildJournal();
        BuildMoments();
        BuildTimeline();
    }

    private async Task RefreshHeroVacationStatusAsync(Habit habit)
    {
        try
        {
            var vacation = App.Host.Get<VacationService>();
            var activeVacation = await vacation.CurrentAsync();
            if (ViewModel.Habit?.Id != habit.Id)
            {
                return;
            }

            var isPaused = activeVacation is not null && activeVacation.Covers(ViewModel.Today) && activeVacation.Covers(habit.Id);
            if (isPaused)
            {
                ApplyHeroStatusBadge(habit, isPaused: true);
            }
        }
        catch
        {
            // non-critical UI status
        }
    }

    private void ApplyHeroStatusBadge(Habit habit, bool isPaused)
    {
        HeroStatusText.Text = isPaused
            ? Ui.T("detail.status.paused")
            : (habit.IsArchived ? Ui.T("habits.filter.archived") : Ui.T("detail.status.active"));

        if (isPaused)
        {
            var warningBrush = (Brush)Application.Current.Resources["WarningBrush"];
            HeroStatusBadge.Background = (Brush)Application.Current.Resources["Surface2Brush"];
            HeroStatusBadge.BorderBrush = warningBrush;
            HeroStatusDot.Fill = warningBrush;
            HeroStatusText.Foreground = warningBrush;
        }
        else if (habit.IsArchived)
        {
            var secondaryBrush = (Brush)Application.Current.Resources["TextSecondaryBrush"];
            HeroStatusBadge.Background = (Brush)Application.Current.Resources["Surface2Brush"];
            HeroStatusBadge.BorderBrush = (Brush)Application.Current.Resources["BorderSubtleBrush"];
            HeroStatusDot.Fill = secondaryBrush;
            HeroStatusText.Foreground = secondaryBrush;
        }
        else
        {
            var successBrush = (Brush)Application.Current.Resources["SuccessBrush"];
            HeroStatusBadge.Background = (Brush)Application.Current.Resources["AccentTintBrush"];
            HeroStatusBadge.BorderBrush = (Brush)Application.Current.Resources["BorderActiveBrush"];
            HeroStatusDot.Fill = successBrush;
            HeroStatusText.Foreground = (Brush)Application.Current.Resources["AccentBrandBrush"];
        }
    }

    private static string SuccessHex()
    {
        if (Application.Current.Resources.TryGetValue("SuccessBrush", out var raw) && raw is SolidColorBrush brush)
        {
            var c = brush.Color;
            return $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        }

        return "#34C759";
    }

    private void BuildTimeline()
    {
        TimelineTitle.Text = Ui.T("detail.timeline").ToUpperInvariant();
        TimelineList.Children.Clear();
        var runs = ViewModel.StreakTimeline;
        TimelineEmpty.Text = Ui.T("detail.timeline.empty");
        TimelineEmpty.Visibility = runs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        if (runs.Count == 0)
        {
            return;
        }

        var maxLen = Math.Max(1, runs.Max(r => r.Length));
        var fillBrush = (Brush)Application.Current.Resources["AccentBrandBrush"];

        foreach (var run in runs)
        {
            var row = new Grid { ColumnSpacing = 12 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(165) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var dateText = new TextBlock
            {
                Text = $"{run.StartDay:dd/MM} – {run.EndDay:dd/MM}",
                Style = (Style)Application.Current.Resources["BodySecondaryTextStyle"],
                VerticalAlignment = VerticalAlignment.Center
            };
            Microsoft.UI.Xaml.Documents.Typography.SetNumeralAlignment(dateText, FontNumeralAlignment.Tabular);
            row.Children.Add(dateText);

            var track = new Grid { Height = 8, CornerRadius = new CornerRadius(4), Background = (Brush)Application.Current.Resources["HeatEmptyBrush"], VerticalAlignment = VerticalAlignment.Center };
            var ratio = Math.Max(0.08, (double)run.Length / maxLen);
            var bar = new Border { CornerRadius = new CornerRadius(4), Background = fillBrush, HorizontalAlignment = HorizontalAlignment.Left };
            track.Children.Add(bar);
            track.SizeChanged += (_, e) => bar.Width = e.NewSize.Width * ratio;
            Grid.SetColumn(track, 1);
            row.Children.Add(track);

            var badge = new TextBlock
            {
                Text = Ui.Loc.FormatDays(run.Length),
                FontSize = 12,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"],
                VerticalAlignment = VerticalAlignment.Center
            };
            Microsoft.UI.Xaml.Documents.Typography.SetNumeralAlignment(badge, FontNumeralAlignment.Tabular);
            Grid.SetColumn(badge, 2);
            row.Children.Add(badge);

            TimelineList.Children.Add(row);
        }
    }

    /// <summary>Chọn cỡ ô sao cho 52 tuần vừa khung; quá hẹp thì để cuộn ngang.</summary>
    private void FitHeatmap(double available)
    {
        if (ViewModel.Heatmap is not { } data || available <= 0)
        {
            return;
        }

        var weeks = data.Weeks.Count;
        var cell = Math.Clamp(Math.Floor((available - 30 + 3) / weeks - 3), MinCell, MaxCell);
        Heatmap.CellSize = cell;
    }

    private void OnHeatmapHostSizeChanged(object sender, SizeChangedEventArgs e) => FitHeatmap(e.NewSize.Width);

    private static void BuildBars(Grid host, IReadOnlyList<(string Label, int? Percent)> values)
    {
        host.Children.Clear();
        host.ColumnDefinitions.Clear();
        host.RowDefinitions.Clear();
        host.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        host.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        const double maxBar = 96;

        for (var i = 0; i < values.Count; i++)
        {
            host.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var (label, percent) = values[i];
            var fraction = Math.Clamp((percent ?? 0) / 100.0, 0, 1);

            var column = new Grid { VerticalAlignment = VerticalAlignment.Bottom, RowSpacing = 4 };
            column.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            column.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var value = new TextBlock
            {
                Text = percent is { } p ? $"{p}" : "–",
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"]
            };
            Microsoft.UI.Xaml.Documents.Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);

            var bar = new Border
            {
                Height = Math.Max(4, fraction * maxBar),
                CornerRadius = new CornerRadius(4),
                VerticalAlignment = VerticalAlignment.Bottom,
                Background = percent is null
                    ? (Brush)Application.Current.Resources["HeatEmptyBrush"]
                    : (Brush)Application.Current.Resources["AccentBrandBrush"]
            };

            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Spacing = 4 };
            stack.Children.Add(value);
            stack.Children.Add(bar);
            Grid.SetRow(stack, 0);
            column.Children.Add(stack);
            ToolTipService.SetToolTip(column, percent is { } v ? $"{label}: {v}%" : label);

            Grid.SetColumn(column, i);
            host.Children.Add(column);

            var caption = new TextBlock
            {
                Text = label,
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = (Brush)Application.Current.Resources["TextMutedBrush"]
            };
            Grid.SetRow(caption, 1);
            Grid.SetColumn(caption, i);
            host.Children.Add(caption);
        }
    }

    private void BuildJournal()
    {
        JournalList.Children.Clear();
        var hasEntries = ViewModel.Journal.Count > 0;
        JournalEmpty.Visibility = hasEntries ? Visibility.Collapsed : Visibility.Visible;
        JournalGroup.Visibility = hasEntries ? Visibility.Visible : Visibility.Collapsed;
        Windows.UI.Color[] moodColors =
        [
            Windows.UI.Color.FromArgb(0xFF, 0xEF, 0x44, 0x44),
            Windows.UI.Color.FromArgb(0xFF, 0xF9, 0x73, 0x16),
            Windows.UI.Color.FromArgb(0xFF, 0x94, 0xA3, 0xB8),
            Windows.UI.Color.FromArgb(0xFF, 0x3B, 0x82, 0xF6),
            Windows.UI.Color.FromArgb(0xFF, 0x22, 0xC5, 0x5E)
        ];

        var dividerBrush = (Brush)Application.Current.Resources["BorderSubtleBrush"];

        for (var i = 0; i < ViewModel.Journal.Count; i++)
        {
            var entry = ViewModel.Journal[i];
            var row = new Grid
            {
                ColumnSpacing = 10,
                Padding = new Thickness(0, 10, 0, 10),
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }
                }
            };
            UIElement iconBadge = entry.Mood is >= 1 and <= 5
                ? new Border
                {
                    Width = 24,
                    Height = 24,
                    CornerRadius = new CornerRadius(12),
                    Background = new SolidColorBrush(Windows.UI.Color.FromArgb(31, moodColors[entry.Mood.Value - 1].R, moodColors[entry.Mood.Value - 1].G, moodColors[entry.Mood.Value - 1].B)),
                    VerticalAlignment = VerticalAlignment.Top,
                    Child = new Ellipse
                    {
                        Width = 9,
                        Height = 9,
                        Fill = new SolidColorBrush(moodColors[entry.Mood.Value - 1]),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                }
                : new Border
                {
                    Width = 24,
                    Height = 24,
                    CornerRadius = new CornerRadius(12),
                    Background = (Brush)Application.Current.Resources["Surface2Brush"],
                    VerticalAlignment = VerticalAlignment.Top,
                    Child = new FontIcon { Glyph = "\uE70B", FontSize = 11, Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"] }
                };
            var text = new StackPanel { Spacing = 2 };
            text.Children.Add(new TextBlock { Text = Ui.LongDate(entry.Day), Style = (Style)Application.Current.Resources["MetricLabelStyle"] });
            text.Children.Add(new TextBlock { Text = entry.Note, FontSize = 13, Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"], TextWrapping = TextWrapping.Wrap });
            row.Children.Add(iconBadge);
            Grid.SetColumn(text, 1);
            row.Children.Add(text);

            JournalList.Children.Add(new Border
            {
                BorderBrush = dividerBrush,
                BorderThickness = new Thickness(0, i == 0 ? 0 : 1, 0, 0),
                Child = row
            });
        }
    }

    private async void OnCellTapped(object? sender, HeatCellTappedEventArgs e)
    {
        try
        {
            await DayEditorFlyout.ShowAsync(e.Anchor, ViewModel, e.Cell.Day, Render);
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Mở trình sửa ngày lỗi", ex);
        }
    }

    private async void OnTodayCheckClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var ok = await ViewModel.ToggleTodayAsync();
            if (ok)
            {
                Render();
            }
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Check-in thói quen lỗi", ex);
        }
    }

    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        if (Frame.CanGoBack)
        {
            Frame.GoBack();
        }
        else
        {
            Frame.Navigate(typeof(HabitsPage));
        }
    }

    /// <summary>Tạm nghỉ riêng thói quen này (F3).</summary>
    private async void OnPauseClick(object sender, RoutedEventArgs e)
    {
        try
        {
            if (ViewModel.Habit is { } habit && await VacationDialog.ShowAsync(XamlRoot, habit.Id, habit.Name))
            {
                await LoadAsync();
            }
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Tạm nghỉ từ trang chi tiết lỗi", ex);
        }
    }

    /// <summary>Bắt đầu Focus gắn với thói quen này (WidgetHost chạy đồng hồ và cộng phút khi xong).</summary>
    private async void OnFocusClick(object sender, RoutedEventArgs e)
    {
        try
        {
            if (ViewModel.Habit is { } habit && !await HostLink.StartFocusAsync(habit.Id))
            {
                await HabitGrid.WinUI.Controls.Studio.StudioDialogs.ShowMessageAsync(
                    XamlRoot,
                    Ui.T("focus.title"),
                    Ui.T("focus.host.missing"),
                    HabitGrid.WinUI.Controls.Studio.StatusKind.Error,
                    Ui.T("celebrate.close"));
            }
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Bắt đầu Focus từ trang chi tiết lỗi", ex);
        }
    }

    private async void OnEditClick(object sender, RoutedEventArgs e)
    {
        try
        {
            if (ViewModel.Habit is { } habit && await HabitEditorDialog.ShowAsync(XamlRoot, habit) is not null)
            {
                await LoadAsync();
            }
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Sửa thói quen từ trang chi tiết lỗi", ex);
        }
    }
}
