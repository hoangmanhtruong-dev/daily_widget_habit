using System.Globalization;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Insights;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Controls;
using HabitGrid.WinUI.Controls.Studio;
using HabitGrid.WinUI.Plus;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;

namespace HabitGrid.WinUI.Pages;

/// <summary>
/// Trang Insights (Graphite Teal Bento):
/// - Jump links: Overview · Patterns · Per-Habit · Year Heatmap
/// - 4 KPI row -> 8+4 Weekly Trend (opaque #1D2A44 chart card + Y ticks + legend) + Auto Insights &amp; Mood
/// - Patterns (Weekday / Hour / Momentum / Peak Hour / Milestone Forecast) + Drill-down + Scrollable Year Heatmap
/// </summary>
public sealed partial class InsightsPage : Page
{
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons");

    private readonly StackPanel _root = new() { Spacing = 14, Padding = new Thickness(24, 10, 24, 24) };
    private string _activeTab = "analytics";
    private bool? _isCompact;

    private UIElement? _overviewAnchor;
    private UIElement? _patternsAnchor;
    private UIElement? _perHabitAnchor;
    private UIElement? _yearHeatmapAnchor;

    public InsightsPage()
    {
        ViewModel = App.Host.Get<InsightsViewModel>();
        InitializeComponent();
        NavigationCacheMode = NavigationCacheMode.Disabled;
        Scroll.Content = _root;

        SizeChanged += (_, e) =>
        {
            if (e.NewSize.Width <= 0)
            {
                return;
            }

            var compact = e.NewSize.Width < 900;
            if (_isCompact is not null && _isCompact != compact && ViewModel.Report is not null)
            {
                _isCompact = compact;
                Build();
            }
            else
            {
                _isCompact = compact;
            }
        };
    }

    public InsightsViewModel ViewModel { get; }

    public string ActiveTab => _activeTab;

    public Page? EmbeddedBuddyPage => BuddyFrame.Content as Page;

    /// <summary>Hoàn tất khi đã nạp và dựng xong (smoke test chờ).</summary>
    public Task Ready { get; private set; } = Task.CompletedTask;

    private bool IsCompactLayout => ActualWidth > 0 && ActualWidth < 900;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (e.Parameter is string tab && !string.IsNullOrWhiteSpace(tab))
        {
            _activeTab = tab;
        }

        UpdateSubTabTexts();
        SwitchSubTab(_activeTab);
        Ready = LoadAsync();
    }

    public void SelectSubTab(string tab)
    {
        _activeTab = tab;
        SwitchSubTab(tab);
    }

    private void UpdateSubTabTexts()
    {
        var insightsTitle = Ui.T("nav.insights");
        var buddyTitle = Ui.T("nav.buddy");
        TabAnalytics.Content = insightsTitle;
        TabBuddy.Content = buddyTitle;
        AutomationProperties.SetName(TabAnalytics, insightsTitle);
        AutomationProperties.SetName(TabBuddy, buddyTitle);
    }

    private void SwitchSubTab(string tab)
    {
        _activeTab = tab;
        var activeBg = (Brush)Application.Current.Resources["AccentTintBrush"];
        var activeFg = (Brush)Application.Current.Resources["AccentBrandBrush"];
        var idleBg = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        var idleFg = (Brush)Application.Current.Resources["TextSecondaryBrush"];

        TabAnalytics.Background = tab == "analytics" ? activeBg : idleBg;
        TabAnalytics.Foreground = tab == "analytics" ? activeFg : idleFg;
        TabBuddy.Background = tab == "buddy" ? activeBg : idleBg;
        TabBuddy.Foreground = tab == "buddy" ? activeFg : idleFg;

        Scroll.Visibility = tab == "analytics" ? Visibility.Visible : Visibility.Collapsed;
        BuddyFrame.Visibility = tab == "buddy" ? Visibility.Visible : Visibility.Collapsed;

        if (tab == "buddy" && BuddyFrame.Content is not BuddyPage)
        {
            BuddyFrame.Navigate(typeof(BuddyPage));
        }
    }

    private void OnTabAnalyticsClick(object sender, RoutedEventArgs e) => SwitchSubTab("analytics");
    private void OnTabBuddyClick(object sender, RoutedEventArgs e) => SwitchSubTab("buddy");

    public void RefreshLanguage()
    {
        UpdateSubTabTexts();
        if (ViewModel.Report is not null)
        {
            Build();
        }
        if (BuddyFrame.Content is ILocalizablePage loc)
        {
            loc.RefreshLanguage();
        }
    }

    private async Task LoadAsync()
    {
        try
        {
            await ViewModel.LoadAsync();
            Build();
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Mở trang Insights lỗi", ex);
        }
    }

    private void Build()
    {
        _root.Children.Clear();
        _overviewAnchor = null;
        _patternsAnchor = null;
        _perHabitAnchor = null;
        _yearHeatmapAnchor = null;

        var compact = IsCompactLayout;

        // Header: Title + Wrapping Actions
        var header = new Grid { ColumnSpacing = 12, RowSpacing = 10 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        header.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        header.Children.Add(new TextBlock { Text = Ui.T("insights.title"), Style = Res("PageTitleStyle"), VerticalAlignment = VerticalAlignment.Center });

        var wrapped = new Button
        {
            Style = Res("MonochromePillButton"),
            MinHeight = 32,
            Padding = new Thickness(11, 5, 11, 5),
            Content = IconText("\uE734", Ui.T("wrapped.button"))
        };
        AutomationProperties.SetName(wrapped, Ui.T("wrapped.title"));
        wrapped.Click += async (_, _) => await HabitGrid.WinUI.Moments.WrappedDialog.ShowAsync(XamlRoot);

        var export = new Button
        {
            Style = Res("MonochromePillButton"),
            MinHeight = 32,
            Padding = new Thickness(11, 5, 11, 5),
            Content = IconText(ViewModel.CanExport ? "\uEDE1" : "\uE72E", Ui.T("insights.export"))
        };
        AutomationProperties.SetName(export, Ui.T("insights.export"));
        export.Click += async (_, _) => await ExportAsync();

        var shareCard = new Button
        {
            Style = Res("PrimaryCtaStyle"),
            MinHeight = 32,
            Padding = new Thickness(13, 5, 13, 5),
            FontSize = 12,
            Content = IconText("\uE72D", "Share Bento Card", Brush("OnAccentBrush"))
        };
        AutomationProperties.SetName(shareCard, "Share Bento Card");
        shareCard.Click += async (_, _) => await ExportObsidianBentoCardAsync();

        var actions = new Controls.WrapPanel { HorizontalSpacing = 8, VerticalSpacing = 8, VerticalAlignment = VerticalAlignment.Center };
        actions.Children.Add(BuildRangeChips());
        actions.Children.Add(shareCard);
        actions.Children.Add(wrapped);
        actions.Children.Add(export);

        if (compact)
        {
            Grid.SetRow(actions, 1);
            Grid.SetColumnSpan(actions, 2);
        }
        else
        {
            Grid.SetColumn(actions, 1);
        }
        header.Children.Add(actions);
        _root.Children.Add(header);

        if (ViewModel.Report is not { } report || report.IsEmpty)
        {
            _root.Children.Add(new Border
            {
                Style = Res("BentoModuleBorder"),
                Padding = new Thickness(24, 24, 24, 24),
                Child = new StackPanel
                {
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    MaxWidth = 420,
                    Children =
                    {
                        new TextBlock { Text = "📊", FontSize = 28, HorizontalAlignment = HorizontalAlignment.Center },
                        new TextBlock
                        {
                            Text = Ui.T("insights.empty"),
                            Style = Res("BodySecondaryTextStyle"),
                            TextWrapping = TextWrapping.Wrap,
                            TextAlignment = TextAlignment.Center
                        }
                    }
                }
            });
            return;
        }

        // Quick Section Jump Links bar (Overview · Patterns · Per-Habit · Year Heatmap)
        _root.Children.Add(BuildJumpLinksBar());

        // 1. OVERVIEW: 4-tile KPI row -> 8+4 Weekly Trend + Auto Insights & Mood
        var kpiRow = BuildKpiStrip(report, compact);
        _overviewAnchor = kpiRow;
        _root.Children.Add(kpiRow);

        var rightSummary = new Border
        {
            Style = Res("BentoModuleBorder"),
            Padding = new Thickness(16, 14, 16, 14),
            Child = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    BuildAutoInsights(),
                    Hairline(),
                    BuildMood(report.Mood)
                }
            }
        };

        var weeklyTrendChart = BuildWeeklyTrendCard(report);

        _root.Children.Add(SplitCards(
            weeklyTrendChart,
            rightSummary,
            leftStars: 8.0,
            rightStars: 4.0,
            compact));

        // 2. PATTERNS: Weekdays + Check-in Hours
        var patternsRow = SplitCards(
            BuildWeekdaysCard(report),
            BuildHoursCard(report),
            leftStars: 1.0,
            rightStars: 1.0,
            compact);
        _patternsAnchor = patternsRow;
        _root.Children.Add(patternsRow);

        // 3. PATTERNS (Studio) + PER-HABIT + YEAR HEATMAP (in InsightsPage.Advanced.cs)
        AddAdvanced(_root, BuildHabits(report), compact);
    }

    private UIElement BuildJumpLinksBar()
    {
        var bar = new Controls.WrapPanel { HorizontalSpacing = 6, VerticalSpacing = 6 };

        void AddPill(string label, Func<UIElement?> targetGetter)
        {
            var btn = new Button
            {
                Content = label,
                Style = Res("MonochromePillButton"),
                MinHeight = 28,
                Padding = new Thickness(11, 4, 11, 4),
                FontSize = 11.5
            };
            AutomationProperties.SetName(btn, $"Jump to {label}");
            btn.Click += (_, _) =>
            {
                var target = targetGetter();
                if (target is not null)
                {
                    target.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = true, VerticalOffset = -8 });
                }
            };
            bar.Children.Add(btn);
        }

        var isVi = Ui.Loc.Language == "vi";
        AddPill(isVi ? "Tổng quan" : "Overview", () => _overviewAnchor);
        AddPill(isVi ? "Xu hướng" : "Patterns", () => _patternsAnchor);
        AddPill(isVi ? "Theo thói quen" : "Per-Habit", () => _perHabitAnchor);
        if (ViewModel.Advanced is not null)
        {
            AddPill(isVi ? "Lịch năm" : "Year Heatmap", () => _yearHeatmapAnchor);
        }

        return bar;
    }

    private UIElement BuildWeeklyTrendCard(InsightsReport report)
    {
        var weeks = report.Weeks.TakeLast(26).Select(w => (w.WeekStart.ToString("dd/MM", Ui.CurrentCulture), w.Rate)).ToList();
        var chart = new AreaChart(weeks, height: 124) { MaxHeight = 148 };

        // Y-axis ticks (100%, 50%, 0%) alongside AreaChart
        var chartRow = new Grid { ColumnSpacing = 8 };
        chartRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        chartRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var yTicks = new Grid { Height = 124, VerticalAlignment = VerticalAlignment.Top };
        yTicks.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        yTicks.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        yTicks.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        TextBlock MakeTick(string text, VerticalAlignment va)
        {
            var tb = new TextBlock
            {
                Text = text,
                FontSize = 10,
                Foreground = Brush("TextMutedBrush"),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = va
            };
            Typography.SetNumeralAlignment(tb, FontNumeralAlignment.Tabular);
            return tb;
        }

        var t100 = MakeTick("100%", VerticalAlignment.Top);
        var t50 = MakeTick("50%", VerticalAlignment.Center);
        var t0 = MakeTick("0%", VerticalAlignment.Bottom);
        Grid.SetRow(t100, 0);
        Grid.SetRow(t50, 1);
        Grid.SetRow(t0, 2);
        yTicks.Children.Add(t100);
        yTicks.Children.Add(t50);
        yTicks.Children.Add(t0);

        chartRow.Children.Add(yTicks);
        Grid.SetColumn(chart, 1);
        chartRow.Children.Add(chart);

        var legend = BuildLegendRow(
            (Brush("AccentBrandBrush"), Ui.Loc.Language == "vi" ? "Tỷ lệ hoàn thành tuần" : "Weekly completion %"),
            (Brush("StrokeSubtleBrush"), "50% / 100% guide"));

        var stack = new StackPanel { Spacing = 10 };
        var head = new Grid { ColumnSpacing = 8 };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(new TextBlock { Text = Ui.T("insights.trend").ToUpperInvariant(), Style = Res("SectionHeaderStyle"), VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(legend, 1);
        head.Children.Add(legend);
        stack.Children.Add(head);
        stack.Children.Add(chartRow);

        return OpaqueChartCard(stack);
    }

    private UIElement BuildWeekdaysCard(InsightsReport report)
    {
        var values = report.Weekdays
            .Select(w => (Ui.CurrentCulture.DateTimeFormat.GetAbbreviatedDayName(w.Day), w.Rate))
            .ToList();

        var chartRow = new Grid { ColumnSpacing = 8 };
        chartRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        chartRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var yTicks = new Grid { Height = 104, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 16, 0, 0) };
        yTicks.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        yTicks.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        yTicks.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        TextBlock MakeTick(string text, VerticalAlignment va)
        {
            var tb = new TextBlock { Text = text, FontSize = 10, Foreground = Brush("TextMutedBrush"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = va };
            Typography.SetNumeralAlignment(tb, FontNumeralAlignment.Tabular);
            return tb;
        }

        var t100 = MakeTick("100%", VerticalAlignment.Top);
        var t50 = MakeTick("50%", VerticalAlignment.Center);
        var t0 = MakeTick("0%", VerticalAlignment.Bottom);
        Grid.SetRow(t100, 0);
        Grid.SetRow(t50, 1);
        Grid.SetRow(t0, 2);
        yTicks.Children.Add(t100);
        yTicks.Children.Add(t50);
        yTicks.Children.Add(t0);

        chartRow.Children.Add(yTicks);
        var bars = Bars(values, 104, showValues: true);
        Grid.SetColumn(bars, 1);
        chartRow.Children.Add(bars);

        var legend = BuildLegendRow(
            (Brush("SuccessBrush"), "≥80%"),
            (Brush("AccentBrandBrush"), "<80%"),
            (Brush("HeatEmptyBrush"), "No data"));

        var stack = new StackPanel { Spacing = 10 };
        var head = new Grid { ColumnSpacing = 8 };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(new TextBlock { Text = Ui.T("insights.weekdays").ToUpperInvariant(), Style = Res("SectionHeaderStyle"), VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(legend, 1);
        head.Children.Add(legend);
        stack.Children.Add(head);
        stack.Children.Add(chartRow);

        return OpaqueChartCard(stack);
    }

    private UIElement BuildHoursCard(InsightsReport report)
    {
        var maxCount = Math.Max(1, report.Hours.Max());
        var chartRow = new Grid { ColumnSpacing = 8 };
        chartRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        chartRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var yTicks = new Grid { Height = 104, VerticalAlignment = VerticalAlignment.Top };
        yTicks.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        yTicks.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var tMax = new TextBlock { Text = maxCount.ToString(Ui.CurrentCulture), FontSize = 10, Foreground = Brush("TextMutedBrush"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
        var tZero = new TextBlock { Text = "0", FontSize = 10, Foreground = Brush("TextMutedBrush"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
        Typography.SetNumeralAlignment(tMax, FontNumeralAlignment.Tabular);
        Typography.SetNumeralAlignment(tZero, FontNumeralAlignment.Tabular);
        Grid.SetRow(tMax, 0);
        Grid.SetRow(tZero, 1);
        yTicks.Children.Add(tMax);
        yTicks.Children.Add(tZero);

        chartRow.Children.Add(yTicks);
        var hourBars = HourBars(report.Hours);
        Grid.SetColumn(hourBars, 1);
        chartRow.Children.Add(hourBars);

        var legend = BuildLegendRow(
            (Brush("AccentBrandBrush"), Ui.Loc.Language == "vi" ? "Lượt check-in theo giờ" : "Check-ins by hour"));

        var stack = new StackPanel { Spacing = 10 };
        var head = new Grid { ColumnSpacing = 8 };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(new TextBlock { Text = Ui.T("insights.hours").ToUpperInvariant(), Style = Res("SectionHeaderStyle"), VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(legend, 1);
        head.Children.Add(legend);
        stack.Children.Add(head);
        stack.Children.Add(chartRow);

        return OpaqueChartCard(stack);
    }

    private static Controls.WrapPanel BuildLegendRow(params (Brush Color, string Label)[] items)
    {
        var wrap = new Controls.WrapPanel { HorizontalSpacing = 10, VerticalSpacing = 4, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (color, label) in items)
        {
            var entry = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
            entry.Children.Add(new Border
            {
                Width = 8,
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = color,
                VerticalAlignment = VerticalAlignment.Center
            });
            entry.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 10.5,
                Foreground = Brush("TextMutedBrush"),
                VerticalAlignment = VerticalAlignment.Center
            });
            wrap.Children.Add(entry);
        }
        return wrap;
    }

    private static Border OpaqueChartCard(UIElement child)
    {
        var isDark = App.Host.Get<ThemeService>().Palette.IsDark;
        return new Border
        {
            Background = isDark ? Ui.Brush("#1D2A44") : Brush("Surface1Brush"),
            BorderBrush = Brush("StrokeSubtleBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(16, 14, 16, 14),
            Child = child
        };
    }

    private async Task ExportObsidianBentoCardAsync()
    {
        try
        {
            var share = App.Host.Get<ShareCardService>();
            var habits = await App.Host.Get<IHabitRepository>().GetAllActiveAsync();
            if (habits.Count == 0) return;

            var rendered = await share.BuildObsidianBentoCardAsync(habits[0].Id);
            if (rendered is null) return;

            var outDir = Path.Combine(AppPaths.DataDir, "exports");
            Directory.CreateDirectory(outDir);
            var outFile = Path.Combine(outDir, $"habitgrid-bento-{DateTime.Now:yyyyMMdd-HHmmss}.svg");
            await File.WriteAllTextAsync(outFile, rendered.Svg);

            if (XamlRoot is not null)
            {
                var card = rendered.Card;
                var preview = new Border
                {
                    Background = Ui.Brush("#141E35"),
                    BorderBrush = Brush("BorderActiveBrush"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(16),
                    Padding = new Thickness(16, 14, 16, 14)
                };

                var previewStack = new StackPanel { Spacing = 10 };
                var topRow = new Grid { ColumnSpacing = 8 };
                topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                topRow.Children.Add(new TextBlock
                {
                    Text = card.HabitName,
                    FontSize = 15,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Ui.Brush("#F4F7FB"),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                var badge = new Border
                {
                    Background = Brush("AccentTintBrush"),
                    BorderBrush = Brush("BorderActiveBrush"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(999),
                    Padding = new Thickness(8, 2, 8, 2),
                    Child = new TextBlock
                    {
                        Text = "GRAPHITE BENTO",
                        FontSize = 9.5,
                        FontWeight = FontWeights.Bold,
                        CharacterSpacing = 60,
                        Foreground = Brush("AccentBrandBrush")
                    }
                };
                Grid.SetColumn(badge, 1);
                topRow.Children.Add(badge);
                previewStack.Children.Add(topRow);

                var statsRow = new Grid { ColumnSpacing = 10 };
                statsRow.ColumnDefinitions.Add(new ColumnDefinition());
                statsRow.ColumnDefinitions.Add(new ColumnDefinition());
                statsRow.ColumnDefinitions.Add(new ColumnDefinition());

                void AddStat(int col, string label, string value, bool accent = false)
                {
                    var valBlock = new TextBlock
                    {
                        Text = value,
                        FontSize = 17,
                        FontWeight = FontWeights.Bold,
                        Foreground = accent ? Brush("AccentBrandBrush") : Ui.Brush("#F4F7FB")
                    };
                    Typography.SetNumeralAlignment(valBlock, FontNumeralAlignment.Tabular);

                    var box = new Border
                    {
                        Background = Ui.Brush("#263753"),
                        BorderBrush = Ui.Brush("#22FFFFFF"),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(12),
                        Padding = new Thickness(10, 8, 10, 8),
                        Child = new StackPanel
                        {
                            Spacing = 2,
                            Children =
                            {
                                new TextBlock { Text = label, FontSize = 10, Foreground = Ui.Brush("#90A2BD") },
                                valBlock
                            }
                        }
                    };
                    Grid.SetColumn(box, col);
                    statsRow.Children.Add(box);
                }

                AddStat(0, "STREAK", $"{card.Streak}d", accent: true);
                AddStat(1, "30D RATE", card.Rate30 is { } r ? $"{r}%" : "—");
                AddStat(2, "STRENGTH", $"{Math.Round(card.HabitStrength)}%");
                previewStack.Children.Add(statsRow);

                preview.Child = previewStack;

                var body = new StackPanel { Spacing = 10, MinWidth = 380 };
                body.Children.Add(preview);
                body.Children.Add(new TextBlock
                {
                    Text = $"Exported SVG:\n{outFile}",
                    Style = Res("MetricLabelStyle"),
                    TextWrapping = TextWrapping.Wrap,
                    IsTextSelectionEnabled = true
                });

                var dlg = new ContentDialog
                {
                    XamlRoot = XamlRoot,
                    Title = "✦ Graphite Bento Card",
                    Content = body,
                    PrimaryButtonText = Ui.T("settings.data.openFolder"),
                    SecondaryButtonText = "Copy SVG",
                    CloseButtonText = Ui.T("common.close"),
                    DefaultButton = ContentDialogButton.Primary
                };

                var result = await dlg.ShowAsync();
                if (result == ContentDialogResult.Primary)
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{outFile}\"") { UseShellExecute = true });
                }
                else if (result == ContentDialogResult.Secondary)
                {
                    var pkg = new Windows.ApplicationModel.DataTransfer.DataPackage();
                    pkg.SetText(rendered.Svg);
                    Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(pkg);
                }
            }
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Export Obsidian Bento card failed", ex);
        }
    }

    private UIElement BuildRangeChips()
    {
        var track = new Border
        {
            Style = Res("SubHubSegmentedBar")
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };

        foreach (var (range, key) in new[]
        {
            (InsightsRange.Days30, "insights.range.30"),
            (InsightsRange.Days90, "insights.range.90"),
            (InsightsRange.All, "insights.range.all")
        })
        {
            var locked = !ViewModel.CanUse(range);
            var active = ViewModel.Range == range;

            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(new TextBlock { Text = Ui.T(key), FontSize = 12 });
            if (locked)
            {
                content.Children.Add(GlyphIcon("\uE72E", 10, Brush("TextMutedBrush")));
            }

            var btn = new Button
            {
                Content = content,
                MinHeight = 28,
                Padding = new Thickness(10, 3, 10, 3),
                CornerRadius = new CornerRadius(9),
                BorderThickness = new Thickness(1),
                Background = active ? Brush("AccentTintBrush") : new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderBrush = active ? Brush("BorderActiveBrush") : new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                Foreground = active ? Brush("AccentBrandBrush") : Brush("TextSecondaryBrush"),
                FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal
            };
            AutomationProperties.SetName(btn, Ui.T(key));
            btn.Click += async (_, _) =>
            {
                if (!await ViewModel.SetRangeAsync(range))
                {
                    if (await PaywallDialog.ShowAsync(XamlRoot, PaywallSource.Menu))
                    {
                        await ViewModel.SetRangeAsync(range);
                    }
                }

                Build();
            };
            row.Children.Add(btn);
        }

        track.Child = row;
        return track;
    }

    /// <summary>4-tile KPI row (Completion, Perfect Days, Check-ins, Best Streak) with Tabular numerals.</summary>
    private UIElement BuildKpiStrip(InsightsReport report, bool compact)
    {
        var grid = new Grid { ColumnSpacing = 12, RowSpacing = 12 };
        var cols = compact ? 2 : 4;
        for (var c = 0; c < cols; c++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }
        var rows = (4 + cols - 1) / cols;
        for (var r = 0; r < rows; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        var tiles = new (string Label, string Value, bool Accent)[]
        {
            (Ui.T("insights.rate"), report.OverallRate is { } rate ? $"{Math.Round(rate * 100)}%" : "—", true),
            (Ui.T("insights.perfect"), report.PerfectDays.ToString(Ui.CurrentCulture), false),
            (Ui.T("insights.checkins"), report.CheckIns.ToString(Ui.CurrentCulture), false),
            (Ui.T("insights.beststreak"), report.BestStreak.ToString(Ui.CurrentCulture), false)
        };

        for (var i = 0; i < tiles.Length; i++)
        {
            var stack = new StackPanel { Spacing = 4 };
            stack.Children.Add(new TextBlock
            {
                Text = tiles[i].Label.ToUpperInvariant(),
                Style = Res("SectionHeaderStyle"),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap
            });

            var val = new TextBlock
            {
                Text = tiles[i].Value,
                Style = Res("MetricNumberStyle"),
                FontSize = 26,
                Foreground = tiles[i].Accent ? Brush("AccentBrandBrush") : Brush("TextPrimaryBrush")
            };
            Typography.SetNumeralAlignment(val, FontNumeralAlignment.Tabular);
            stack.Children.Add(val);

            if (i == 0 && report.Weeks.Count(w => w.Rate is not null) >= 2)
            {
                var spark = new AreaChart(
                    report.Weeks.TakeLast(12).Select(w => (string.Empty, w.Rate)).ToList(), height: 22);
                spark.Margin = new Thickness(0, 2, 0, 0);
                stack.Children.Add(spark);
            }

            var cell = new Border
            {
                Style = Res("BentoModuleBorder"),
                Padding = new Thickness(16, 12, 16, 12),
                Child = stack
            };
            AutomationProperties.SetName(cell, $"{tiles[i].Label}: {tiles[i].Value}");
            Grid.SetRow(cell, i / cols);
            Grid.SetColumn(cell, i % cols);
            grid.Children.Add(cell);
        }

        return grid;
    }

    private UIElement BuildAutoInsights()
    {
        var list = new StackPanel { Spacing = 8 };

        if (ViewModel.Insights.Count == 0)
        {
            list.Children.Add(new TextBlock { Text = Ui.T("insights.auto.none"), Style = Res("BodySecondaryTextStyle"), TextWrapping = TextWrapping.Wrap });
        }

        foreach (var insight in ViewModel.Insights)
        {
            var row = new Grid { ColumnSpacing = 12 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(TintedIconBadge("\uEA80", Brush("AccentBrandBrush")));
            var text = new TextBlock
            {
                Text = Describe(insight),
                FontSize = 13,
                Foreground = Brush("TextPrimaryBrush"),
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            list.Children.Add(row);
        }

        return Section(Ui.T("insights.auto"), list);
    }

    /// <summary>Dịch insight: khóa + tham số, thay {tên} bằng giá trị (thứ trong tuần dịch theo ngôn ngữ).</summary>
    public static string Describe(Insight insight)
    {
        var key = insight.Key == "slipping" && string.IsNullOrEmpty(insight.Params.GetValueOrDefault("suggested")) ? "insight.slipping.plain" : "insight." + insight.Key;
        var text = Ui.T(key);

        foreach (var (name, value) in insight.Params)
        {
            var shown = name == "weekday" && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var day)
                ? Ui.CurrentCulture.DateTimeFormat.GetDayName((DayOfWeek)day)
                : value;
            text = text.Replace("{" + name + "}", shown, StringComparison.Ordinal);
        }

        return text;
    }

    private UIElement BuildMood(MoodSummary mood)
    {
        var stack = new StackPanel { Spacing = 6 };

        if (mood.Samples == 0)
        {
            stack.Children.Add(new TextBlock { Text = Ui.T("insights.mood.none"), Style = Res("BodySecondaryTextStyle"), TextWrapping = TextWrapping.Wrap });
        }
        else
        {
            var moodEmoji = mood.Average switch
            {
                >= 4.5 => "🤩",
                >= 3.5 => "😄",
                >= 2.5 => "🙂",
                >= 1.5 => "😐",
                _ => "😔"
            };
            var avg = new TextBlock
            {
                Text = $"{moodEmoji} {Ui.Loc.Format("insights.mood.avg", Format1(mood.Average))}",
                Style = Res("MetricNumberStyle"),
                FontSize = 22,
                LineHeight = 26
            };
            Typography.SetNumeralAlignment(avg, FontNumeralAlignment.Tabular);
            stack.Children.Add(avg);

            if (mood.DoneDaysAverage is not null && mood.OtherDaysAverage is not null)
            {
                var compare = new TextBlock
                {
                    Text = Ui.Loc.Format("insights.mood.compare", Format1(mood.DoneDaysAverage), Format1(mood.OtherDaysAverage)),
                    Style = Res("BodySecondaryTextStyle"),
                    TextWrapping = TextWrapping.Wrap
                };
                Typography.SetNumeralAlignment(compare, FontNumeralAlignment.Tabular);
                stack.Children.Add(compare);
            }
        }

        return Section(Ui.T("insights.mood"), stack);
    }

    private UIElement BuildHabits(InsightsReport report)
    {
        var list = new StackPanel { Spacing = 0 };

        for (var idx = 0; idx < report.Habits.Count; idx++)
        {
            var row = report.Habits[idx];
            var habitBrush = Ui.GradientBrush(HabitGradient.From(row.ColorHue));

            var line = new Grid { ColumnSpacing = 12, Padding = new Thickness(0, 11, 0, 11) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition());
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.55, GridUnitType.Star), MaxWidth = 160 });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });

            line.Children.Add(TintedIconBadge("\uE73E", habitBrush));

            var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = row.Name, Style = Res("CardTitleTextStyle"), FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis });
            var detail = Ui.HabitSubText(row.CurrentStreak, row.StreakUnit, row.Rate is { } rr ? (int)Math.Round(rr * 100) : null);

            if (row.Kind is HabitKind.Count or HabitKind.Duration && row.AveragePerActiveDay is { } avg)
            {
                detail += " · " + Ui.Loc.Format("insights.row.total", row.TotalValue, row.Unit ?? string.Empty, Math.Round(avg, 1), row.BestValue);
            }

            var detailText = new TextBlock { Text = detail, Style = Res("MetricLabelStyle"), TextWrapping = TextWrapping.Wrap };
            Typography.SetNumeralAlignment(detailText, FontNumeralAlignment.Tabular);
            text.Children.Add(detailText);
            Grid.SetColumn(text, 1);
            line.Children.Add(text);

            var track = new Grid
            {
                Height = 6,
                CornerRadius = new CornerRadius(3),
                VerticalAlignment = VerticalAlignment.Center,
                Background = Brush("HeatEmptyBrush")
            };
            var fill = new Border
            {
                CornerRadius = new CornerRadius(3),
                HorizontalAlignment = HorizontalAlignment.Left,
                Background = habitBrush
            };
            track.Children.Add(fill);
            track.SizeChanged += (_, e) => fill.Width = e.NewSize.Width * (row.Rate ?? 0);
            AutomationProperties.SetName(track, Ui.Loc.Format("insights.row.rate", row.Rate is { } r ? Math.Round(r * 100) : 0));
            Grid.SetColumn(track, 2);
            line.Children.Add(track);

            var pct = new TextBlock
            {
                Text = row.Rate is { } rateVal ? $"{Math.Round(rateVal * 100)}%" : "—",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush("TextPrimaryBrush"),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            Typography.SetNumeralAlignment(pct, FontNumeralAlignment.Tabular);
            Grid.SetColumn(pct, 3);
            line.Children.Add(pct);

            var wrapper = new Border
            {
                BorderBrush = Brush("StrokeSubtleBrush"),
                BorderThickness = new Thickness(0, idx == 0 ? 0 : 1, 0, 0),
                Child = line
            };
            list.Children.Add(wrapper);
        }

        return new Border
        {
            Style = Res("BentoModuleBorder"),
            Padding = new Thickness(16, 14, 16, 14),
            Child = Section(Ui.T("insights.habits"), list)
        };
    }

    private async Task ExportAsync()
    {
        if (!ViewModel.CanExport)
        {
            if (!await PaywallDialog.ShowAsync(XamlRoot, PaywallSource.Menu))
            {
                return;
            }

            Build();
        }

        try
        {
            var csv = await ViewModel.ExportCsvAsync();

            if (csv is null)
            {
                return;
            }

            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "HabitGrid");
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, $"habitgrid-{DateTime.Now:yyyyMMdd-HHmm}.csv");
            await File.WriteAllTextAsync(path, csv, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            var open = new Button { Content = Ui.T("settings.data.openFolder"), Style = Res("MonochromePillButton") };
            AutomationProperties.SetName(open, Ui.T("settings.data.openFolder"));
            open.Click += (_, _) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            _root.Children.Insert(1, new StudioToastControl { IsOpen = true, Severity = InfoBarSeverity.Success, Message = Ui.Loc.Format("insights.export.done", path), ActionButton = open });
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Xuất CSV lỗi", ex);
            _root.Children.Insert(1, new StudioToastControl { IsOpen = true, Severity = InfoBarSeverity.Error, Message = Ui.T("insights.export.failed") });
        }
    }

    private static StackPanel Section(string title, UIElement content)
    {
        var stack = new StackPanel { Spacing = 10 };
        stack.Children.Add(new TextBlock { Text = title.ToUpperInvariant(), Style = Res("SectionHeaderStyle") });
        stack.Children.Add(content);
        return stack;
    }

    private static Border Hairline() => new()
    {
        Height = 1,
        Background = Brush("StrokeSubtleBrush"),
        HorizontalAlignment = HorizontalAlignment.Stretch
    };

    private static Grid SplitCards(UIElement left, UIElement right, double leftStars = 1.0, double rightStars = 1.0, bool compact = false)
    {
        var grid = new Grid { ColumnSpacing = 12, RowSpacing = 12 };

        if (compact)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            if (left is FrameworkElement lfe)
            {
                Grid.SetRow(lfe, 0);
                grid.Children.Add(lfe);
            }
            if (right is FrameworkElement rfe)
            {
                Grid.SetRow(rfe, 1);
                grid.Children.Add(rfe);
            }
            return grid;
        }

        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(leftStars, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(rightStars, GridUnitType.Star) });

        if (left is FrameworkElement lfe2)
        {
            Grid.SetColumn(lfe2, 0);
            grid.Children.Add(lfe2);
        }

        if (right is FrameworkElement rfe2)
        {
            Grid.SetColumn(rfe2, 1);
            grid.Children.Add(rfe2);
        }

        return grid;
    }

    private static Border TintedIconBadge(string glyph, Brush accent)
    {
        var color = accent switch
        {
            SolidColorBrush s => s.Color,
            LinearGradientBrush lg when lg.GradientStops.Count > 0 => lg.GradientStops[0].Color,
            _ => Windows.UI.Color.FromArgb(0xFF, 0x94, 0xF5, 0xD3)
        };
        return new Border
        {
            Width = 26,
            Height = 26,
            CornerRadius = new CornerRadius(13),
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0x22, color.R, color.G, color.B)),
            VerticalAlignment = VerticalAlignment.Center,
            Child = GlyphIcon(glyph, 12, new SolidColorBrush(color))
        };
    }

    private static FontIcon GlyphIcon(string glyph, double size, Brush? foreground = null)
    {
        var icon = new FontIcon
        {
            FontFamily = IconFont,
            Glyph = glyph,
            FontSize = size,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (foreground is not null)
        {
            icon.Foreground = foreground;
        }
        return icon;
    }

    private static Grid Bars(IReadOnlyList<(string Label, double? Value)> values, double height, bool showValues)
    {
        var grid = new Grid { Height = height + 36, ColumnSpacing = values.Count > 14 ? 3 : 8 };
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        for (var i = 0; i < values.Count; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            var (label, value) = values[i];
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Spacing = 3 };

            if (showValues)
            {
                var valText = new TextBlock
                {
                    Text = value is { } v ? $"{Math.Round(v * 100)}%" : "–",
                    FontSize = 10.5,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Foreground = Brush("TextSecondaryBrush")
                };
                Typography.SetNumeralAlignment(valText, FontNumeralAlignment.Tabular);
                stack.Children.Add(valText);
            }

            stack.Children.Add(new Border
            {
                Height = Math.Max(3, (value ?? 0) * height),
                MaxWidth = 20,
                CornerRadius = new CornerRadius(4),
                Background = value is null
                    ? Brush("HeatEmptyBrush")
                    : (showValues && value >= 0.8 ? Brush("SuccessBrush") : Brush("AccentBrandBrush"))
            });
            AutomationProperties.SetName(stack, value is { } pv ? $"{label}: {Math.Round(pv * 100)}%" : label);
            Grid.SetColumn(stack, i);
            grid.Children.Add(stack);

            const int spread = 6;

            if (values.Count <= 14 || i % spread == 0 || i == values.Count - 1)
            {
                var caption = new TextBlock
                {
                    Text = label,
                    FontSize = 10,
                    HorizontalAlignment = values.Count <= 14 ? HorizontalAlignment.Center : HorizontalAlignment.Left,
                    Foreground = Brush("TextMutedBrush"),
                    TextWrapping = TextWrapping.NoWrap,
                    Margin = new Thickness(0, 4, 0, 0)
                };
                Typography.SetNumeralAlignment(caption, FontNumeralAlignment.Tabular);
                Grid.SetRow(caption, 1);
                Grid.SetColumn(caption, i);

                if (values.Count > 14 && i != values.Count - 1)
                {
                    Grid.SetColumnSpan(caption, Math.Min(spread, values.Count - i));
                }

                grid.Children.Add(caption);
            }
        }

        return grid;
    }

    private static Grid HourBars(IReadOnlyList<int> hours)
    {
        var max = Math.Max(1, hours.Max());
        return Bars(hours.Select((count, hour) => ($"{hour}h", count == 0 ? (double?)0 : count / (double)max)).ToList(), 104, showValues: false);
    }

    private static StackPanel IconText(string glyph, string text, Brush? iconForeground = null)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(GlyphIcon(glyph, 13, iconForeground));
        panel.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        return panel;
    }

    private static string Format1(double? value) => value is { } v ? v.ToString("0.0", Ui.CurrentCulture) : "—";

    private static Style Res(string key) => (Style)Application.Current.Resources[key];

    private static Brush Brush(string key) => (Brush)Application.Current.Resources[key];
}
