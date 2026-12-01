using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Insights;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Controls;
using HabitGrid.WinUI.Plus;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace HabitGrid.WinUI.Pages;

/// <summary>Insights nâng cao (Graphite Teal Bento): Momentum, Peak Hour, Forecasts, Coach, Multi-Habit, Compare, Month-over-Month, Correlations, Scrollable Year Heatmap.</summary>
public sealed partial class InsightsPage
{
    /// <summary>Cuộn tới phần nâng cao (smoke chụp ảnh phần nằm dưới màn hình).</summary>
    public void ScrollToAdvancedForTest(bool toEnd)
    {
        Scroll.UpdateLayout();
        Scroll.ChangeView(null, toEnd ? Scroll.ScrollableHeight : 0, null, disableAnimation: true);
    }

    private Guid? _compareA;
    private Guid? _compareB;

    private void AddAdvanced(StackPanel root, UIElement habits, bool compact)
    {
        // Momentum Curve + Peak Hour
        var studioTop = BuildMomentumAndPeakRow(compact);
        if (studioTop is not null)
        {
            root.Children.Add(studioTop);
        }

        if (ViewModel.MilestoneForecasts.Count > 0)
        {
            root.Children.Add(BuildMilestoneForecasts());
        }

        if (ViewModel.Advanced is not { } data)
        {
            var perHabitBlock = SplitCards(habits, BuildAdvanced(), 1.0, 1.0, compact);
            _perHabitAnchor = perHabitBlock;
            root.Children.Add(perHabitBlock);
            return;
        }

        // Pro: Smart Local Coach + Multi-Habit Comparison (up to 4)
        if (ViewModel.CoachRecommendations.Count > 0)
        {
            root.Children.Add(BuildCoachSection());
        }

        if (ViewModel.MultiHabitComparison.Count > 0)
        {
            root.Children.Add(BuildMultiHabitComparison());
        }

        var drillDownRow = SplitCards(habits, BuildCompare(), 1.0, 1.0, compact);
        _perHabitAnchor = drillDownRow;
        root.Children.Add(drillDownRow);

        root.Children.Add(SplitCards(BuildMonths(data.Months), BuildCorrelations(data.Correlations), 1.0, 1.0, compact));

        var yearHeatmapCard = BuildYear(data.YearHeatmap);
        _yearHeatmapAnchor = yearHeatmapCard;
        root.Children.Add(yearHeatmapCard);
    }

    private UIElement? BuildMomentumAndPeakRow(bool compact)
    {
        if (ViewModel.OverallMomentum is null && ViewModel.PeakCheckInHour is null)
        {
            return null;
        }

        var left = new StackPanel { Spacing = 10 };
        if (ViewModel.OverallMomentum is { } mom)
        {
            var head = new Grid { ColumnSpacing = 8 };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var scoreText = new TextBlock
            {
                Text = $"⚡ {mom.CurrentScore}/100 ({mom.Trend})",
                FontSize = 22,
                FontWeight = FontWeights.Bold,
                Foreground = Brush("AccentBrandBrush")
            };
            Typography.SetNumeralAlignment(scoreText, FontNumeralAlignment.Tabular);
            head.Children.Add(scoreText);

            var momLegend = BuildLegendRow((Brush("AccentBrandBrush"), "Momentum (0–100)"));
            Grid.SetColumn(momLegend, 1);
            head.Children.Add(momLegend);
            left.Children.Add(head);

            // Momentum Curve bar chart with Y ticks (100 / 50 / 0) and date range ticks
            var pts = mom.Curve.TakeLast(21).ToList();
            if (pts.Count > 0)
            {
                var chartRow = new Grid { ColumnSpacing = 8 };
                chartRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                chartRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var yTicks = new Grid { Height = 64 };
                yTicks.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                yTicks.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                yTicks.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                TextBlock Tick(string s, VerticalAlignment va)
                {
                    var tb = new TextBlock { Text = s, FontSize = 9.5, Foreground = Brush("TextMutedBrush"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = va };
                    Typography.SetNumeralAlignment(tb, FontNumeralAlignment.Tabular);
                    return tb;
                }
                var t100 = Tick("100", VerticalAlignment.Top);
                var t50 = Tick("50", VerticalAlignment.Center);
                var t0 = Tick("0", VerticalAlignment.Bottom);
                Grid.SetRow(t100, 0);
                Grid.SetRow(t50, 1);
                Grid.SetRow(t0, 2);
                yTicks.Children.Add(t100);
                yTicks.Children.Add(t50);
                yTicks.Children.Add(t0);
                chartRow.Children.Add(yTicks);

                var bars = new Grid { Height = 64, ColumnSpacing = 3 };
                for (var i = 0; i < pts.Count; i++)
                {
                    bars.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    var bar = new Border
                    {
                        Height = Math.Max(4, pts[i].Score / 100.0 * 60),
                        VerticalAlignment = VerticalAlignment.Bottom,
                        CornerRadius = new CornerRadius(3),
                        Background = Brush("AccentBrandBrush"),
                        Opacity = 0.4 + 0.6 * (i / (double)Math.Max(1, pts.Count - 1))
                    };
                    ToolTipService.SetToolTip(bar, $"{pts[i].Day:dd/MM}: {pts[i].Score}/100");
                    Grid.SetColumn(bar, i);
                    bars.Children.Add(bar);
                }
                Grid.SetColumn(bars, 1);
                chartRow.Children.Add(bars);
                left.Children.Add(chartRow);

                var dateAxis = new Grid { Margin = new Thickness(26, 0, 0, 0) };
                dateAxis.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                dateAxis.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var dStart = new TextBlock { Text = pts[0].Day.ToString("dd/MM", Ui.CurrentCulture), FontSize = 10, Foreground = Brush("TextMutedBrush") };
                var dEnd = new TextBlock { Text = pts[^1].Day.ToString("dd/MM", Ui.CurrentCulture), FontSize = 10, Foreground = Brush("TextMutedBrush") };
                Typography.SetNumeralAlignment(dStart, FontNumeralAlignment.Tabular);
                Typography.SetNumeralAlignment(dEnd, FontNumeralAlignment.Tabular);
                Grid.SetColumn(dEnd, 1);
                dateAxis.Children.Add(dStart);
                dateAxis.Children.Add(dEnd);
                left.Children.Add(dateAxis);
            }
        }

        var right = new StackPanel { Spacing = 8 };
        var peakVal = new TextBlock
        {
            Text = ViewModel.PeakCheckInHour is { } h ? $"{h:00}:00 – {(h + 1) % 24:00}:00" : "—",
            FontSize = 24,
            FontWeight = FontWeights.Bold,
            Foreground = Brush("TextPrimaryBrush")
        };
        Typography.SetNumeralAlignment(peakVal, FontNumeralAlignment.Tabular);
        right.Children.Add(peakVal);
        right.Children.Add(new TextBlock
        {
            Text = Ui.T("insights.peakHour.hint"),
            Style = Res("BodySecondaryTextStyle"),
            TextWrapping = TextWrapping.Wrap
        });

        var leftCard = OpaqueChartCard(Section(Ui.T("insights.momentum.title"), left));
        var rightCard = new Border
        {
            Style = Res("BentoModuleBorder"),
            Padding = new Thickness(16, 14, 16, 14),
            Child = Section(Ui.T("insights.peakHour.title"), right)
        };

        return SplitCards(leftCard, rightCard, 1.4, 1.0, compact);
    }

    private UIElement BuildMultiHabitComparison()
    {
        var stack = new StackPanel { Spacing = 10 };
        var legendItems = ViewModel.MultiHabitComparison
            .Select(s => ((Brush)Ui.Brush(s.ColorHue), s.HabitName))
            .ToArray();
        if (legendItems.Length > 0)
        {
            stack.Children.Add(BuildLegendRow(legendItems));
        }

        foreach (var s in ViewModel.MultiHabitComparison)
        {
            var row = new Grid { ColumnSpacing = 12 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            row.Children.Add(new TextBlock
            {
                Text = s.HabitName,
                FontSize = 13,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            });

            var barHost = new Grid { Height = 10, CornerRadius = new CornerRadius(5), Background = Brush("HeatEmptyBrush") };
            barHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.01, s.CurrentMomentum / 100.0), GridUnitType.Star) });
            barHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.01, 1.0 - s.CurrentMomentum / 100.0), GridUnitType.Star) });
            barHost.Children.Add(new Border { CornerRadius = new CornerRadius(5), Background = Ui.Brush(s.ColorHue) });
            Grid.SetColumn(barHost, 1);
            row.Children.Add(barHost);

            var metric = new TextBlock
            {
                Text = $"⚡ {s.CurrentMomentum} · {s.CompletionRatePercent}%",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush("TextSecondaryBrush"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Typography.SetNumeralAlignment(metric, FontNumeralAlignment.Tabular);
            Grid.SetColumn(metric, 2);
            row.Children.Add(metric);
            stack.Children.Add(row);
        }

        return OpaqueChartCard(Section(Ui.T("insights.multiCompare.title"), stack));
    }

    private UIElement BuildMilestoneForecasts()
    {
        var stack = new StackPanel { Spacing = 8 };
        foreach (var f in ViewModel.MilestoneForecasts.Take(5))
        {
            var row = new Grid { ColumnSpacing = 10 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var nameText = new TextBlock
            {
                Text = $"🎯 {f.HabitName} ({f.CurrentCompletions}/{f.TargetMilestone})",
                FontSize = 13,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Typography.SetNumeralAlignment(nameText, FontNumeralAlignment.Tabular);
            row.Children.Add(nameText);

            var eta = new TextBlock
            {
                Text = f.EstimatedDate is { } d ? d.ToString("dd/MM/yyyy", Ui.CurrentCulture) : "—",
                FontSize = 12,
                Foreground = Brush("AccentBrandBrush"),
                FontWeight = FontWeights.SemiBold
            };
            Typography.SetNumeralAlignment(eta, FontNumeralAlignment.Tabular);
            Grid.SetColumn(eta, 1);
            row.Children.Add(eta);
            stack.Children.Add(row);
        }

        return new Border
        {
            Style = Res("BentoModuleBorder"),
            Padding = new Thickness(16, 14, 16, 14),
            Child = Section(Ui.T("insights.milestones.title"), stack)
        };
    }

    private UIElement BuildCoachSection()
    {
        var stack = new StackPanel { Spacing = 8 };
        foreach (var rec in ViewModel.CoachRecommendations.Take(4))
        {
            var card = new Border
            {
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(14, 10, 14, 10),
                Background = Brush("AccentTintBrush"),
                BorderBrush = Brush("BorderActiveBrush"),
                BorderThickness = new Thickness(1),
                Child = new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        new TextBlock { Text = "🧠 " + Ui.T(rec.TitleKey), FontWeight = FontWeights.Bold, FontSize = 13 },
                        new TextBlock { Text = Ui.T(rec.DescriptionKey), Style = Res("BodySecondaryTextStyle"), TextWrapping = TextWrapping.Wrap }
                    }
                }
            };
            stack.Children.Add(card);
        }

        return new Border
        {
            Style = Res("BentoModuleBorder"),
            Padding = new Thickness(16, 14, 16, 14),
            Child = Section(Ui.T("insights.coach.title"), stack)
        };
    }

    private UIElement BuildAdvanced()
    {
        var teaser = new StackPanel { Spacing = 12 };

        if (ViewModel.Advanced is null)
        {
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            titleRow.Children.Add(TintedIconBadge("\uE72E", Brush("AccentBrandBrush")));
            titleRow.Children.Add(new TextBlock { Text = Ui.T("adv.locked.title"), Style = Res("CardTitleTextStyle"), VerticalAlignment = VerticalAlignment.Center });
            teaser.Children.Add(titleRow);
            teaser.Children.Add(new TextBlock { Text = Ui.T("adv.locked.body"), Style = Res("BodySecondaryTextStyle"), TextWrapping = TextWrapping.Wrap });
            var unlock = new Button
            {
                Content = Ui.T("adv.unlock"),
                Style = Res("PrimaryCtaStyle"),
                MinHeight = 34,
                Padding = new Thickness(16, 6, 16, 6),
                FontSize = 12.5,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            AutomationProperties.SetName(unlock, Ui.T("adv.unlock"));
            unlock.Click += async (_, _) =>
            {
                if (await PaywallDialog.ShowAsync(XamlRoot, PaywallSource.Menu))
                {
                    await ViewModel.LoadAsync();
                    Build();
                }
            };
            teaser.Children.Add(unlock);
        }

        return new Border
        {
            Style = Res("BentoModuleBorder"),
            Padding = new Thickness(16, 14, 16, 14),
            Child = teaser
        };
    }

    private UIElement BuildMonths(MonthComparison months)
    {
        var stack = new StackPanel { Spacing = 8 };
        var culture = Ui.CurrentCulture;
        var rangeText = new TextBlock
        {
            Text = Ui.Loc.Format("adv.months.range", months.ThisFrom.ToString("dd/MM", culture), months.ThisTo.ToString("dd/MM", culture), months.LastFrom.ToString("dd/MM", culture), months.LastTo.ToString("dd/MM", culture)),
            Style = Res("MetricLabelStyle")
        };
        Typography.SetNumeralAlignment(rangeText, FontNumeralAlignment.Tabular);
        stack.Children.Add(rangeText);

        var overall = new TextBlock
        {
            Text = Ui.Loc.Format("adv.months.overall", Percent(months.OverallThis), Percent(months.OverallLast), Arrow(months.OverallPoints)),
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("TextPrimaryBrush"),
            TextWrapping = TextWrapping.Wrap
        };
        Typography.SetNumeralAlignment(overall, FontNumeralAlignment.Tabular);
        stack.Children.Add(overall);

        var checkInsText = new TextBlock
        {
            Text = Ui.Loc.Format("adv.months.checkins", months.CheckInsThis, months.CheckInsLast),
            Style = Res("BodySecondaryTextStyle")
        };
        Typography.SetNumeralAlignment(checkInsText, FontNumeralAlignment.Tabular);
        stack.Children.Add(checkInsText);

        for (var idx = 0; idx < months.Habits.Count; idx++)
        {
            var row = months.Habits[idx];
            var line = new Grid { ColumnSpacing = 10, Padding = new Thickness(0, 8, 0, 8) };
            line.ColumnDefinitions.Add(new ColumnDefinition());
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var nameRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            nameRow.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse
            {
                Width = 8,
                Height = 8,
                Fill = Brush("AccentBrandBrush"),
                VerticalAlignment = VerticalAlignment.Center
            });
            nameRow.Children.Add(new TextBlock
            {
                Text = row.Name,
                FontSize = 13,
                Foreground = Brush("TextPrimaryBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            line.Children.Add(nameRow);

            var delta = new TextBlock
            {
                Text = $"{Percent(row.ThisMonth)} · {Percent(row.LastMonth)}  {Arrow(row.Points)}",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = row.Points switch
                {
                    > 0 => Brush("SuccessBrush"),
                    < 0 => Brush("WarningBrush"),
                    _ => Brush("TextSecondaryBrush")
                }
            };
            Typography.SetNumeralAlignment(delta, FontNumeralAlignment.Tabular);
            Grid.SetColumn(delta, 1);
            line.Children.Add(delta);
            stack.Children.Add(new Border
            {
                BorderBrush = Brush("StrokeSubtleBrush"),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Child = line
            });
        }

        return new Border
        {
            Style = Res("BentoModuleBorder"),
            Padding = new Thickness(16, 14, 16, 14),
            Child = Section(Ui.T("adv.months"), stack)
        };
    }

    private UIElement BuildCorrelations(IReadOnlyList<HabitCorrelation> found)
    {
        var stack = new StackPanel { Spacing = 10 };
        stack.Children.Add(new TextBlock { Text = Ui.T("adv.corr.hint"), Style = Res("MetricLabelStyle"), TextWrapping = TextWrapping.Wrap });

        if (found.Count == 0)
        {
            stack.Children.Add(new TextBlock { Text = Ui.T("adv.corr.none"), Style = Res("BodySecondaryTextStyle"), TextWrapping = TextWrapping.Wrap });
        }

        foreach (var c in found)
        {
            var row = new Grid { ColumnSpacing = 12 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(TintedIconBadge("\uE71B", Brush("AccentBrandBrush")));
            var text = new TextBlock
            {
                Text = Ui.Loc.Format("adv.corr.line", c.A.Name, c.B.Name, (int)Math.Round(c.BGivenA * 100), (int)Math.Round(c.BGivenNotA * 100)),
                FontSize = 13,
                Foreground = Brush("TextPrimaryBrush"),
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            Typography.SetNumeralAlignment(text, FontNumeralAlignment.Tabular);
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            stack.Children.Add(row);
        }

        return new Border
        {
            Style = Res("BentoModuleBorder"),
            Padding = new Thickness(16, 14, 16, 14),
            Child = Section(Ui.T("adv.corr"), stack)
        };
    }

    private UIElement BuildCompare()
    {
        var stack = new StackPanel { Spacing = 12 };
        var habits = ViewModel.Habits;

        if (habits.Count < 2)
        {
            stack.Children.Add(new TextBlock { Text = Ui.T("adv.compare.need2"), Style = Res("BodySecondaryTextStyle"), TextWrapping = TextWrapping.Wrap });
            return OpaqueChartCard(Section(Ui.T("adv.compare"), stack));
        }

        _compareA ??= habits[0].Id;
        _compareB ??= habits[1].Id;
        var result = new StackPanel { Spacing = 8 };

        ComboBox Picker(Guid selected, Action<Guid> onChange, string header)
        {
            var box = new ComboBox { Header = header, MinWidth = 170 };
            AutomationProperties.SetName(box, header);

            foreach (var habit in habits)
            {
                box.Items.Add(new ComboBoxItem { Content = habit.Name, Tag = habit.Id });
            }

            box.SelectedIndex = habits.ToList().FindIndex(h => h.Id == selected);
            box.SelectionChanged += (_, _) =>
            {
                if (box.SelectedItem is ComboBoxItem { Tag: Guid id })
                {
                    onChange(id);
                    RenderComparison(result);
                }
            };
            return box;
        }

        var pickers = new Controls.WrapPanel { HorizontalSpacing = 12, VerticalSpacing = 8 };
        pickers.Children.Add(Picker(_compareA.Value, id => _compareA = id, Ui.T("adv.compare.a")));
        pickers.Children.Add(Picker(_compareB.Value, id => _compareB = id, Ui.T("adv.compare.b")));
        stack.Children.Add(pickers);
        stack.Children.Add(result);
        RenderComparison(result);
        return OpaqueChartCard(Section(Ui.T("adv.compare"), stack));
    }

    private void RenderComparison(StackPanel host)
    {
        host.Children.Clear();

        if (_compareA is not { } a || _compareB is not { } b || ViewModel.Compare(a, b) is not { } c)
        {
            host.Children.Add(new TextBlock { Text = Ui.T("adv.compare.same"), Style = Res("BodySecondaryTextStyle") });
            return;
        }

        host.Children.Add(BuildLegendRow(
            (Ui.GradientBrush(HabitGradient.From(c.A.ColorHue)), c.A.Name),
            (Ui.GradientBrush(HabitGradient.From(c.B.ColorHue)), c.B.Name)));

        void Row(string label, string left, string right, bool isHeader = false)
        {
            var row = new Grid { ColumnSpacing = 12, Padding = new Thickness(0, 6, 0, 6) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(132) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(new TextBlock { Text = label, Style = Res("MetricLabelStyle") });
            var l = new TextBlock { Text = left, FontSize = 13, FontWeight = isHeader ? FontWeights.SemiBold : FontWeights.Normal, Foreground = Brush("TextPrimaryBrush"), TextTrimming = TextTrimming.CharacterEllipsis };
            var r = new TextBlock { Text = right, FontSize = 13, FontWeight = isHeader ? FontWeights.SemiBold : FontWeights.Normal, Foreground = Brush("TextPrimaryBrush"), TextTrimming = TextTrimming.CharacterEllipsis };
            Typography.SetNumeralAlignment(l, FontNumeralAlignment.Tabular);
            Typography.SetNumeralAlignment(r, FontNumeralAlignment.Tabular);
            Grid.SetColumn(l, 1);
            Grid.SetColumn(r, 2);
            row.Children.Add(l);
            row.Children.Add(r);
            host.Children.Add(new Border
            {
                BorderBrush = Brush("StrokeSubtleBrush"),
                BorderThickness = new Thickness(0, isHeader ? 0 : 1, 0, 0),
                Child = row
            });
        }

        Row(string.Empty, c.A.Name, c.B.Name, isHeader: true);
        Row(Ui.T("insights.rate"), Percent(c.RateA), Percent(c.RateB));
        Row(Ui.T("adv.compare.streak"), c.StreakA.ToString(Ui.CurrentCulture), c.StreakB.ToString(Ui.CurrentCulture));
        Row(Ui.T("insights.beststreak"), c.BestA.ToString(Ui.CurrentCulture), c.BestB.ToString(Ui.CurrentCulture));
        Row(Ui.T("insights.checkins"), c.DoneA.ToString(Ui.CurrentCulture), c.DoneB.ToString(Ui.CurrentCulture));
        var bothText = new TextBlock { Text = Ui.Loc.Format("adv.compare.both", c.BothDone), Style = Res("MetricLabelStyle"), Margin = new Thickness(0, 4, 0, 4) };
        Typography.SetNumeralAlignment(bothText, FontNumeralAlignment.Tabular);
        host.Children.Add(bothText);

        var chartRow = new Grid { ColumnSpacing = 8 };
        chartRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        chartRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var yTicks = new Grid { Height = 100 };
        yTicks.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        yTicks.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var yTop = new TextBlock { Text = "100%", FontSize = 9.5, Foreground = Brush("TextMutedBrush"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
        var yBot = new TextBlock { Text = "0%", FontSize = 9.5, Foreground = Brush("TextMutedBrush"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
        Typography.SetNumeralAlignment(yTop, FontNumeralAlignment.Tabular);
        Typography.SetNumeralAlignment(yBot, FontNumeralAlignment.Tabular);
        Grid.SetRow(yTop, 0);
        Grid.SetRow(yBot, 1);
        yTicks.Children.Add(yTop);
        yTicks.Children.Add(yBot);
        chartRow.Children.Add(yTicks);

        var chart = new Grid { Height = 100, ColumnSpacing = 4 };
        for (var i = 0; i < c.Weeks.Count; i++)
        {
            chart.ColumnDefinitions.Add(new ColumnDefinition());
            var pair = new Grid { VerticalAlignment = VerticalAlignment.Bottom, ColumnSpacing = 1 };
            pair.ColumnDefinitions.Add(new ColumnDefinition());
            pair.ColumnDefinitions.Add(new ColumnDefinition());

            foreach (var (rate, hue, column) in new[] { (c.Weeks[i].RateA, c.A.ColorHue, 0), (c.Weeks[i].RateB, c.B.ColorHue, 1) })
            {
                var bar = new Border
                {
                    Height = Math.Max(3, (rate ?? 0) * 96),
                    CornerRadius = new CornerRadius(2),
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Background = rate is null ? Brush("HeatEmptyBrush") : Ui.GradientBrush(HabitGradient.From(hue))
                };
                Grid.SetColumn(bar, column);
                pair.Children.Add(bar);
            }

            AutomationProperties.SetName(pair, $"{c.Weeks[i].WeekStart:dd/MM}: {Percent(c.Weeks[i].RateA)} / {Percent(c.Weeks[i].RateB)}");
            ToolTipService.SetToolTip(pair, $"{c.Weeks[i].WeekStart:dd/MM}: {Percent(c.Weeks[i].RateA)} / {Percent(c.Weeks[i].RateB)}");
            Grid.SetColumn(pair, i);
            chart.Children.Add(pair);
        }

        Grid.SetColumn(chart, 1);
        chartRow.Children.Add(chart);
        host.Children.Add(chartRow);
    }

    private UIElement BuildYear(HeatmapData data)
    {
        var successHex = Brush("SuccessBrush") is SolidColorBrush sb
            ? $"#{sb.Color.R:X2}{sb.Color.G:X2}{sb.Color.B:X2}"
            : "#94F5D3";
        var scroll = new ScrollViewer
        {
            Content = new HeatmapGrid { Data = data, ColorHue = successHex, CellSize = 15, IsInteractive = true, HorizontalAlignment = HorizontalAlignment.Left },
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollMode = ScrollMode.Enabled,
            Padding = new Thickness(0, 2, 0, 6)
        };
        scroll.Loaded += (_, _) =>
        {
            scroll.UpdateLayout();
            if (scroll.ScrollableWidth > 0)
            {
                scroll.ChangeView(scroll.ScrollableWidth, null, null, disableAnimation: true);
            }
        };

        var legend = BuildLegendRow(
            (Brush("HeatEmptyBrush"), "0%"),
            (Ui.BrushWithAlpha(successHex, 100), "Low"),
            (Ui.BrushWithAlpha(successHex, 180), "Mid"),
            (Ui.Brush(successHex), "100%"),
            (Brush("FreezeBrush"), "Frozen"));

        var head = new Grid { ColumnSpacing = 10 };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(new TextBlock { Text = Ui.T("adv.year.hint"), Style = Res("MetricLabelStyle"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(legend, 1);
        head.Children.Add(legend);

        var stack = new StackPanel { Spacing = 10 };
        stack.Children.Add(head);
        stack.Children.Add(scroll);
        return OpaqueChartCard(Section(Ui.T("adv.year"), stack));
    }

    private static string Percent(double? value) => value is { } v ? $"{Math.Round(v * 100)}%" : "—";

    private static string Arrow(int? points) => points switch
    {
        > 0 => $"▲ {points}",
        < 0 => $"▼ {-points}",
        0 => "—",
        _ => string.Empty
    };
}
