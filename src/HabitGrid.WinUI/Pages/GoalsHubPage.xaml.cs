using HabitGrid.Core.Domain.Goals;
using HabitGrid.Core.Domain.Protocols;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Controls;
using HabitGrid.WinUI.Plus;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;

namespace HabitGrid.WinUI.Pages;

public sealed partial class GoalsHubPage : Page, ILocalizablePage
{
    private readonly GoalsViewModel _vm = App.Host.Get<GoalsViewModel>();
    private string _activeTab = "goals";
    private string _activeProtocolFilter = "All";
    private int _goalColumns = 2;
    private int _protocolColumns = 3;
    private bool _feedbackDismissedByUser;
    private string? _lastProtocolOutcomeKind; // null, "success", "warning", "error"
    private string? _lastProtocolOutcomeMessage;

    public GoalsHubPage()
    {
        InitializeComponent();
        UpdateHorizonFilterStyles();
        UpdateProtocolFilterStyles();
    }

    public GoalsViewModel ViewModel => _vm;

    public string ActiveTab => _activeTab;

    public Page? EmbeddedHabitsPage => HabitsSubFrame.Content as Page;

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        var tab = e.Parameter as string;
        if (!string.IsNullOrWhiteSpace(tab))
        {
            _activeTab = tab;
        }

        ApplyTexts();
        SwitchTab(_activeTab);
        await LoadGoalsAsync();
    }

    public void RefreshLanguage()
    {
        ApplyTexts();
        RenderGoals();
        RenderProtocols();
        RefreshProtocolFeedbackBanner();
        if (HabitsSubFrame.Content is ILocalizablePage loc)
        {
            loc.RefreshLanguage();
        }
    }

    public void SelectSubTab(string tab)
    {
        _activeTab = tab;
        SwitchTab(tab);
    }

    private void ApplyTexts()
    {
        var goalsTitle = Ui.T("goals.title");
        var habitsTitle = Ui.T("nav.habits");
        var protocolsTitle = Ui.T("protocols.title");

        TabGoals.Content = goalsTitle;
        TabHabits.Content = habitsTitle;
        TabProtocols.Content = protocolsTitle;
        AutomationProperties.SetName(TabGoals, goalsTitle);
        AutomationProperties.SetName(TabHabits, habitsTitle);
        AutomationProperties.SetName(TabProtocols, protocolsTitle);

        var addGoalLabel = "+ " + Ui.T("goals.add");
        NewGoalBtn.Content = addGoalLabel;
        EmptyNewGoalBtn.Content = addGoalLabel;
        EmptyBrowseProtocolsBtn.Content = protocolsTitle;
        AutomationProperties.SetName(NewGoalBtn, Ui.T("goals.add"));
        AutomationProperties.SetName(EmptyNewGoalBtn, Ui.T("goals.add"));
        AutomationProperties.SetName(EmptyBrowseProtocolsBtn, protocolsTitle);

        AutomationProperties.SetName(FilterAll, Ui.T("goals.horizon.all"));
        AutomationProperties.SetName(FilterM, Ui.T("goals.horizon.month"));
        AutomationProperties.SetName(FilterQ, Ui.T("goals.horizon.quarter"));
        AutomationProperties.SetName(FilterY, Ui.T("goals.horizon.year"));
        AutomationProperties.SetName(Filter5Y, Ui.T("goals.horizon.fiveYear"));

        AutomationProperties.SetName(ProtoFilterAll, "All protocols");
        AutomationProperties.SetName(ProtoFilterFree, "Free protocols");
        AutomationProperties.SetName(ProtoFilterPro, "Pro protocols");
        AutomationProperties.SetName(ProtoFilterFitness, "Fitness protocols");
        AutomationProperties.SetName(ProtoFilterDeepWork, "Deep Work protocols");
        AutomationProperties.SetName(ProtoFilterMindfulness, "Mindfulness protocols");
        AutomationProperties.SetName(ProtocolFeedbackCloseBtn, Ui.T("common.close"));
        ProtocolFeedbackActionBtn.Content = Ui.T("goals.title");
        AutomationProperties.SetName(ProtocolFeedbackActionBtn, Ui.T("goals.title"));

        StatGoalsLabel.Text = goalsTitle.ToUpperInvariant();
        StatStrengthLabel.Text = Ui.Loc.Language == "vi" ? "ĐỘ BỀN THÓI QUEN" : "HABIT STRENGTH";
        StatProtocolsLabel.Text = protocolsTitle.ToUpperInvariant();
        GoalsEmptyTitle.Text = Ui.T("goals.empty.title");
        GoalsEmptyBody.Text = Ui.T("goals.empty.body");
        ProtocolsSubtitle.Text = Ui.T("protocols.subtitle");
    }

    private void OnTopHubBarSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Width <= 0)
        {
            return;
        }

        var stacked = e.NewSize.Width < 860;
        Grid.SetRow(GoalsHeaderControls, stacked ? 1 : 0);
        Grid.SetColumn(GoalsHeaderControls, stacked ? 0 : 2);
        Grid.SetColumnSpan(GoalsHeaderControls, stacked ? 3 : 1);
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

        StyleTab(TabGoals, tab == "goals");
        StyleTab(TabHabits, tab == "habits");
        StyleTab(TabProtocols, tab == "protocols");

        GoalsRoadmapView.Visibility = tab == "goals" ? Visibility.Visible : Visibility.Collapsed;
        GoalsHeaderControls.Visibility = tab == "goals" ? Visibility.Visible : Visibility.Collapsed;
        HabitsSubFrame.Visibility = tab == "habits" ? Visibility.Visible : Visibility.Collapsed;
        ProtocolsView.Visibility = tab == "protocols" ? Visibility.Visible : Visibility.Collapsed;

        if (tab == "habits")
        {
            HabitsSubFrame.Navigate(typeof(HabitsPage));
        }
        else if (tab == "protocols")
        {
            RefreshProtocolFeedbackBanner();
            RenderProtocols();
        }
    }

    private async Task LoadGoalsAsync()
    {
        try
        {
            await _vm.LoadAsync();
            StatGoalsValue.Text = _vm.ActiveGoalCount.ToString(Ui.CurrentCulture);
            StatStrengthValue.Text = $"{_vm.AverageHabitStrength:0}%";
            StatProtocolsValue.Text = $"{_vm.Protocols.Count}";
            RenderGoals();
            RefreshProtocolFeedbackBanner();
            RenderProtocols();
        }
        catch (Exception ex)
        {
            App.Host.Get<HabitGrid.Presentation.Services.IAppLogger>().Error("Load GoalsHub failed", ex);
        }
    }

    private void OnGoalsGridSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var cols = e.NewSize.Width > 0 && e.NewSize.Width < 900 ? 1 : 2;
        if (cols != _goalColumns)
        {
            _goalColumns = cols;
            RenderGoals();
        }
    }

    private void OnProtocolsGridSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Width <= 0)
        {
            return;
        }

        var cols = e.NewSize.Width >= 1120 ? 3 : e.NewSize.Width >= 780 ? 2 : 1;
        if (cols != _protocolColumns)
        {
            _protocolColumns = cols;
            RenderProtocols();
        }
    }

    private void RenderGoals()
    {
        GoalsGrid.Children.Clear();
        GoalsGrid.RowDefinitions.Clear();
        GoalsGrid.ColumnDefinitions.Clear();

        for (var c = 0; c < _goalColumns; c++)
        {
            GoalsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        GoalsEmptyCard.Visibility = _vm.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_vm.Items.Count == 0)
        {
            return;
        }

        var rows = (_vm.Items.Count + _goalColumns - 1) / _goalColumns;
        for (var r = 0; r < rows; r++)
        {
            GoalsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        for (var i = 0; i < _vm.Items.Count; i++)
        {
            var card = BuildGoalCard(_vm.Items[i]);
            Grid.SetRow(card, i / _goalColumns);
            Grid.SetColumn(card, i % _goalColumns);
            GoalsGrid.Children.Add(card);
        }
    }

    private Border BuildGoalCard(GoalCardItem item)
    {
        var captured = item;
        var stack = new StackPanel { Spacing = 10 };

        // Header row: icon + title/countdown pill + progress %
        var hdr = new Grid { ColumnSpacing = 10 };
        hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var iconBox = new Border
        {
            Width = 38,
            Height = 38,
            CornerRadius = new CornerRadius(10),
            Background = Ui.BrushWithAlpha(item.ColorHex, 36),
            BorderBrush = Ui.BrushWithAlpha(item.ColorHex, 80),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Top,
            Child = new TextBlock
            {
                Text = item.Icon,
                FontSize = 18,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        hdr.Children.Add(iconBox);

        var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 3 };
        var titleWrap = new Controls.WrapPanel { HorizontalSpacing = 8, VerticalSpacing = 4 };
        titleWrap.Children.Add(new TextBlock
        {
            Text = item.Title,
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"],
            TextWrapping = TextWrapping.Wrap,
            MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        });

        if (item.TargetDate is { } targetDate)
        {
            var daysLeft = targetDate.DayNumber - DateOnly.FromDateTime(DateTime.Today).DayNumber;
            var isOverdue = daysLeft < 0;
            var isDueSoon = daysLeft is >= 0 and <= 7;
            var dueText = daysLeft > 0
                ? $"Due in {daysLeft}d"
                : daysLeft == 0
                    ? "Due today"
                    : $"{Math.Abs(daysLeft)}d overdue";

            var pillBg = isOverdue
                ? Ui.BrushWithAlpha("#F43F5E", 34)
                : isDueSoon
                    ? Ui.BrushWithAlpha("#FBBF24", 34)
                    : (Brush)Application.Current.Resources["Surface2Brush"];
            var pillBorder = isOverdue
                ? Ui.BrushWithAlpha("#F43F5E", 120)
                : isDueSoon
                    ? Ui.BrushWithAlpha("#FBBF24", 110)
                    : (Brush)Application.Current.Resources["StrokeSubtleBrush"];
            var pillFg = isOverdue
                ? Ui.Brush("#FDA4AF")
                : isDueSoon
                    ? (Brush)Application.Current.Resources["WarningBrush"]
                    : (Brush)Application.Current.Resources["TextSecondaryBrush"];

            var dueLabel = new TextBlock
            {
                Text = isOverdue ? $"⚠ {dueText}" : dueText,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = pillFg
            };
            Typography.SetNumeralAlignment(dueLabel, FontNumeralAlignment.Tabular);

            titleWrap.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(999),
                Padding = new Thickness(8, 2, 8, 2),
                VerticalAlignment = VerticalAlignment.Center,
                Background = pillBg,
                BorderBrush = pillBorder,
                BorderThickness = new Thickness(1),
                Child = dueLabel
            });
        }

        titleStack.Children.Add(titleWrap);
        var metaText = new TextBlock
        {
            Text = $"{item.Horizon} · {item.LinkedHabits.Count} habits · {item.Progress.CompletedMilestones}/{item.Progress.TotalMilestones} milestones",
            FontSize = 11.5,
            Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"]
        };
        Typography.SetNumeralAlignment(metaText, FontNumeralAlignment.Tabular);
        titleStack.Children.Add(metaText);
        Grid.SetColumn(titleStack, 1);
        hdr.Children.Add(titleStack);

        var pctText = new TextBlock
        {
            Text = $"{item.Progress.OverallPercent:0}%",
            FontSize = 20,
            FontWeight = FontWeights.Bold,
            Foreground = Ui.Brush(item.ColorHex),
            VerticalAlignment = VerticalAlignment.Center
        };
        Typography.SetNumeralAlignment(pctText, FontNumeralAlignment.Tabular);
        Grid.SetColumn(pctText, 2);
        hdr.Children.Add(pctText);
        stack.Children.Add(hdr);

        // Sleek progress bar
        var progressTrack = new Grid
        {
            Height = 6,
            CornerRadius = new CornerRadius(3),
            Background = (Brush)Application.Current.Resources["HeatEmptyBrush"]
        };
        var ratio = Math.Clamp(item.Progress.OverallPercent / 100.0, 0.001, 1.0);
        progressTrack.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ratio, GridUnitType.Star) });
        progressTrack.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, 1.0 - ratio), GridUnitType.Star) });
        progressTrack.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(3),
            Background = Ui.Brush(item.ColorHex)
        });
        stack.Children.Add(progressTrack);

        // Linked Habit chips (wrapping) or clean empty badge when 0 habits linked
        if (item.LinkedHabits.Count > 0)
        {
            var chipsWrap = new Controls.WrapPanel { HorizontalSpacing = 6, VerticalSpacing = 6 };
            foreach (var h in item.LinkedHabits)
            {
                chipsWrap.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(999),
                    Padding = new Thickness(9, 3, 9, 3),
                    Background = (Brush)Application.Current.Resources["Surface2Brush"],
                    BorderBrush = Ui.BrushWithAlpha(h.ColorHue, 95),
                    BorderThickness = new Thickness(1),
                    Child = new TextBlock
                    {
                        Text = $"{Ui.IconText(h.Icon.Value)} {h.Name}",
                        FontSize = 11,
                        FontWeight = FontWeights.Medium,
                        Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"],
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        MaxWidth = 175
                    }
                });
            }

            stack.Children.Add(chipsWrap);
        }
        else
        {
            stack.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(999),
                Padding = new Thickness(9, 3, 9, 3),
                HorizontalAlignment = HorizontalAlignment.Left,
                Background = (Brush)Application.Current.Resources["HeatEmptyBrush"],
                BorderBrush = (Brush)Application.Current.Resources["StrokeSubtleBrush"],
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = "0 habits linked · Link in Habit Editor",
                    FontSize = 11,
                    Foreground = (Brush)Application.Current.Resources["TextMutedBrush"]
                }
            });
        }

        // Interactive Milestones with Circular Micro-Ring buttons (gracefully scrolling if many)
        if (item.Milestones.Count > 0)
        {
            var msPanel = new StackPanel { Spacing = 4 };
            foreach (var ms in item.Milestones)
            {
                msPanel.Children.Add(BuildMilestoneRow(ms));
            }

            if (item.Milestones.Count > 4)
            {
                stack.Children.Add(new ScrollViewer
                {
                    MaxHeight = 156,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Content = msPanel
                });
            }
            else
            {
                stack.Children.Add(msPanel);
            }
        }

        // Card footer: Add Milestone + Delete
        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 2, 0, 0)
        };

        var addMsBtn = new Button
        {
            Content = "+ Milestone",
            Style = (Style)Application.Current.Resources["MonochromePillButton"],
            Padding = new Thickness(9, 3, 9, 3),
            MinHeight = 26,
            FontSize = 11
        };
        AutomationProperties.SetName(addMsBtn, $"{Ui.T("goals.milestones.add")}: {item.Title}");
        addMsBtn.Click += async (_, _) => await PromptAddMilestoneAsync(captured.Id);
        footer.Children.Add(addMsBtn);

        var delBtn = new Button
        {
            Content = "✕",
            Style = (Style)Application.Current.Resources["MonochromePillButton"],
            Padding = new Thickness(8, 3, 8, 3),
            MinHeight = 26,
            FontSize = 11
        };
        AutomationProperties.SetName(delBtn, $"{Ui.T("habits.delete")}: {item.Title}");
        delBtn.Click += async (_, _) =>
        {
            await _vm.DeleteGoalAsync(captured.Id);
            await LoadGoalsAsync();
        };
        footer.Children.Add(delBtn);

        stack.Children.Add(footer);

        return new Border
        {
            Style = (Style)Application.Current.Resources["BentoModuleBorder"],
            Padding = new Thickness(16, 14, 16, 14),
            VerticalAlignment = VerticalAlignment.Top,
            Child = stack
        };
    }

    private Button BuildMilestoneRow(GoalMilestone ms)
    {
        var capturedMs = ms;
        var rowGrid = new Grid { ColumnSpacing = 9 };
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var ring = new Border
        {
            Width = 18,
            Height = 18,
            CornerRadius = new CornerRadius(9),
            VerticalAlignment = VerticalAlignment.Center,
            Background = ms.IsDone
                ? (Brush)Application.Current.Resources["AccentBrandBrush"]
                : new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderBrush = ms.IsDone
                ? (Brush)Application.Current.Resources["AccentBrandBrush"]
                : (Brush)Application.Current.Resources["StrokeHighlightBrush"],
            BorderThickness = new Thickness(ms.IsDone ? 0 : 1.5),
            Child = ms.IsDone
                ? new TextBlock
                {
                    Text = "✓",
                    FontSize = 10,
                    FontWeight = FontWeights.Bold,
                    Foreground = (Brush)Application.Current.Resources["OnAccentBrush"],
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
                : null
        };
        rowGrid.Children.Add(ring);

        var titleText = new TextBlock
        {
            Text = ms.Title,
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = ms.IsDone
                ? (Brush)Application.Current.Resources["TextMutedBrush"]
                : (Brush)Application.Current.Resources["TextPrimaryBrush"],
            Opacity = ms.IsDone ? 0.72 : 1.0
        };
        Grid.SetColumn(titleText, 1);
        rowGrid.Children.Add(titleText);

        var rowBtn = new Button
        {
            Content = rowGrid,
            Style = (Style)Application.Current.Resources["LinearNavItemButtonStyle"],
            Height = double.NaN,
            MinHeight = 28,
            Padding = new Thickness(4, 4, 6, 4),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(rowBtn, ms.Title);
        rowBtn.Click += async (_, _) =>
        {
            await _vm.ToggleMilestoneAsync(capturedMs);
            await LoadGoalsAsync();
        };

        return rowBtn;
    }

    private IReadOnlyList<ProtocolPack> GetFilteredProtocols()
    {
        return _activeProtocolFilter switch
        {
            "Free" => _vm.Protocols.Where(p => !p.IsPro).ToList(),
            "PRO" => _vm.Protocols.Where(p => p.IsPro).ToList(),
            "Fitness" => _vm.Protocols.Where(p =>
                p.Category.Equals("Fitness", StringComparison.OrdinalIgnoreCase) ||
                p.Category.Equals("Health", StringComparison.OrdinalIgnoreCase)).ToList(),
            "Deep Work" => _vm.Protocols.Where(p =>
                p.Category.Equals("Productivity", StringComparison.OrdinalIgnoreCase) ||
                p.Category.Equals("Learning", StringComparison.OrdinalIgnoreCase) ||
                p.Category.Equals("Creative", StringComparison.OrdinalIgnoreCase) ||
                p.Title.Contains("Deep Work", StringComparison.OrdinalIgnoreCase)).ToList(),
            "Mindfulness" => _vm.Protocols.Where(p =>
                p.Category.Equals("Mindfulness", StringComparison.OrdinalIgnoreCase) ||
                p.Category.Equals("Biohacking", StringComparison.OrdinalIgnoreCase) ||
                p.Category.Equals("Routine", StringComparison.OrdinalIgnoreCase)).ToList(),
            _ => _vm.Protocols
        };
    }

    private void RenderProtocols()
    {
        ProtocolsGrid.Children.Clear();
        ProtocolsGrid.RowDefinitions.Clear();
        ProtocolsGrid.ColumnDefinitions.Clear();

        var cols = Math.Clamp(_protocolColumns, 1, 3);
        for (var c = 0; c < cols; c++)
        {
            ProtocolsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        var packs = GetFilteredProtocols();
        var rows = (packs.Count + cols - 1) / cols;
        for (var r = 0; r < rows; r++)
        {
            ProtocolsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        for (var i = 0; i < packs.Count; i++)
        {
            var pack = packs[i];
            var card = BuildProtocolCard(pack);
            Grid.SetRow(card, i / cols);
            Grid.SetColumn(card, i % cols);
            ProtocolsGrid.Children.Add(card);
        }
    }

    private Border BuildProtocolCard(ProtocolPack pack)
    {
        var capturedPack = pack;
        var stack = new StackPanel { Spacing = 9 };

        var top = new Grid { ColumnSpacing = 8 };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var catText = new TextBlock
        {
            Text = $"{pack.Icon}  {pack.Category.ToUpperInvariant()} · {pack.DurationDays}D",
            FontSize = 10.5,
            FontWeight = FontWeights.Bold,
            Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"],
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Typography.SetNumeralAlignment(catText, FontNumeralAlignment.Tabular);
        var categoryPill = new Border
        {
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(8, 2, 8, 2),
            HorizontalAlignment = HorizontalAlignment.Left,
            Background = (Brush)Application.Current.Resources["Surface2Brush"],
            BorderBrush = (Brush)Application.Current.Resources["StrokeSubtleBrush"],
            BorderThickness = new Thickness(1),
            Child = catText
        };
        top.Children.Add(categoryPill);

        var badge = new Border
        {
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(8, 2, 8, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Background = pack.IsPro
                ? (Brush)Application.Current.Resources["AccentTintBrush"]
                : (Brush)Application.Current.Resources["Surface2Brush"],
            BorderBrush = pack.IsPro
                ? (Brush)Application.Current.Resources["BorderActiveBrush"]
                : (Brush)Application.Current.Resources["StrokeSubtleBrush"],
            BorderThickness = new Thickness(1),
            Child = new TextBlock
            {
                Text = pack.IsPro ? "PRO" : "FREE",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = pack.IsPro
                    ? (Brush)Application.Current.Resources["AccentBrandBrush"]
                    : (Brush)Application.Current.Resources["TextSecondaryBrush"]
            }
        };
        Grid.SetColumn(badge, 1);
        top.Children.Add(badge);
        stack.Children.Add(top);

        stack.Children.Add(new TextBlock
        {
            Text = pack.Title,
            FontSize = 14.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"],
            TextWrapping = TextWrapping.Wrap,
            MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        stack.Children.Add(new TextBlock
        {
            Text = pack.Subtitle,
            FontSize = 12,
            Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"],
            TextWrapping = TextWrapping.Wrap,
            MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        var countsText = new TextBlock
        {
            Text = $"🎯 1 goal · {pack.Habits.Count} habits · {pack.RecommendedBlocks.Count} blocks",
            FontSize = 11.5,
            Foreground = (Brush)Application.Current.Resources["TextMutedBrush"]
        };
        Typography.SetNumeralAlignment(countsText, FontNumeralAlignment.Tabular);
        stack.Children.Add(countsText);

        var btnRow = new Grid { ColumnSpacing = 8, Margin = new Thickness(0, 2, 0, 0) };
        btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var previewBtn = new Button
        {
            Content = "Preview",
            Style = (Style)Application.Current.Resources["MonochromePillButton"],
            Padding = new Thickness(12, 5, 12, 5),
            MinHeight = 32,
            FontSize = 12
        };
        AutomationProperties.SetName(previewBtn, $"Preview {pack.Title}");
        previewBtn.Click += async (_, _) => await ShowProtocolPreviewDialogAsync(capturedPack);
        btnRow.Children.Add(previewBtn);

        var isLockedPro = pack.IsPro && !_vm.CanUseProProtocols;
        var applyBtn = new Button
        {
            Content = isLockedPro ? "🔒 " + Ui.T("protocols.apply") : Ui.T("protocols.apply"),
            Style = (Style)Application.Current.Resources[isLockedPro ? "MonochromePillButton" : "PrimaryCtaStyle"],
            HorizontalAlignment = HorizontalAlignment.Stretch,
            CornerRadius = new CornerRadius(12),
            MinHeight = 32,
            Padding = new Thickness(12, 5, 12, 5),
            FontSize = 12
        };
        if (isLockedPro)
        {
            applyBtn.BorderBrush = (Brush)Application.Current.Resources["BorderActiveBrush"];
        }
        AutomationProperties.SetName(applyBtn, $"{Ui.T("protocols.apply")}: {pack.Title}");
        applyBtn.Click += async (_, _) => await ApplyProtocolWithFeedbackAsync(capturedPack);
        Grid.SetColumn(applyBtn, 1);
        btnRow.Children.Add(applyBtn);

        stack.Children.Add(btnRow);

        return new Border
        {
            Style = (Style)Application.Current.Resources["BentoModuleBorder"],
            Padding = new Thickness(15, 13, 15, 13),
            Child = stack
        };
    }

    private void RefreshProtocolFeedbackBanner()
    {
        if (_lastProtocolOutcomeKind is not null && !string.IsNullOrWhiteSpace(_lastProtocolOutcomeMessage))
        {
            ProtocolFeedbackBanner.Visibility = Visibility.Visible;
            ProtocolFeedbackText.Text = _lastProtocolOutcomeMessage;
            ProtocolFeedbackActionBtn.Visibility = _lastProtocolOutcomeKind == "success" ? Visibility.Visible : Visibility.Collapsed;

            if (_lastProtocolOutcomeKind == "success")
            {
                ProtocolFeedbackIcon.Glyph = "\uE73E";
                ProtocolFeedbackIcon.Foreground = (Brush)Application.Current.Resources["SuccessBrush"];
                ProtocolFeedbackBanner.BorderBrush = (Brush)Application.Current.Resources["BorderActiveBrush"];
            }
            else if (_lastProtocolOutcomeKind == "warning")
            {
                ProtocolFeedbackIcon.Glyph = "\uE7BA";
                ProtocolFeedbackIcon.Foreground = (Brush)Application.Current.Resources["WarningBrush"];
                ProtocolFeedbackBanner.BorderBrush = Ui.BrushWithAlpha("#FBBF24", 110);
            }
            else
            {
                ProtocolFeedbackIcon.Glyph = "\uEA39";
                ProtocolFeedbackIcon.Foreground = Ui.Brush("#FDA4AF");
                ProtocolFeedbackBanner.BorderBrush = Ui.BrushWithAlpha("#F43F5E", 120);
            }

            return;
        }

        if (_feedbackDismissedByUser)
        {
            ProtocolFeedbackBanner.Visibility = Visibility.Collapsed;
            return;
        }

        ProtocolFeedbackBanner.Visibility = Visibility.Visible;
        ProtocolFeedbackActionBtn.Visibility = Visibility.Collapsed;
        ProtocolFeedbackIcon.Glyph = _vm.CanUseProProtocols ? "\uE735" : "\uE946";
        ProtocolFeedbackIcon.Foreground = (Brush)Application.Current.Resources["AccentBrandBrush"];
        ProtocolFeedbackBanner.BorderBrush = (Brush)Application.Current.Resources["StrokeSubtleBrush"];
        var freeCount = _vm.Protocols.Count(p => !p.IsPro);
        ProtocolFeedbackText.Text = _vm.CanUseProProtocols
            ? $"HabitGrid Pro active — all {_vm.Protocols.Count} curated protocols are unlocked."
            : $"Free plan — {freeCount} Free protocols ready to apply (up to {_vm.MaxActiveGoals} active goals). Pro unlocks all {_vm.Protocols.Count} protocols.";
    }

    private void RestoreProtocolsScrollOffset(double offset)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            ProtocolsView.UpdateLayout();
            ProtocolsView.ChangeView(null, Math.Clamp(offset, 0, ProtocolsView.ScrollableHeight), null, disableAnimation: true);
        });
    }

    private async Task ApplyProtocolWithFeedbackAsync(ProtocolPack pack)
    {
        var savedOffset = ProtocolsView.VerticalOffset;
        _feedbackDismissedByUser = false;

        try
        {
            var result = await _vm.ApplyProtocolAsync(pack);
            if (_vm.PaywallRequired && XamlRoot is not null)
            {
                var errCode = _vm.ErrorMessage;
                var upgraded = await PaywallDialog.ShowAsync(XamlRoot, PaywallSource.Settings);
                _vm.ClearPaywallPrompt();
                if (upgraded)
                {
                    result = await _vm.ApplyProtocolAsync(pack);
                }
                else
                {
                    _lastProtocolOutcomeKind = "warning";
                    _lastProtocolOutcomeMessage = errCode == "limit.goals"
                        ? $"Free plan limit reached ({_vm.MaxActiveGoals} active goals). Archive a goal or upgrade to Pro."
                        : $"'{pack.Title}' requires HabitGrid Pro. You can apply any FREE protocol anytime.";
                    RefreshProtocolFeedbackBanner();
                    RestoreProtocolsScrollOffset(savedOffset);
                    return;
                }
            }

            if (result is not null)
            {
                await App.Host.Get<TodayViewModel>().LoadAsync();
                await LoadGoalsAsync();
                _lastProtocolOutcomeKind = "success";
                _lastProtocolOutcomeMessage = $"Applied '{pack.Title}' — created 1 goal, {result.Habits.Count} habits, {result.TimeBlocks.Count} blocks.";
                RefreshProtocolFeedbackBanner();
                RestoreProtocolsScrollOffset(savedOffset);
            }
            else if (!string.IsNullOrWhiteSpace(_vm.ErrorMessage))
            {
                _lastProtocolOutcomeKind = "error";
                _lastProtocolOutcomeMessage = Ui.T(_vm.ErrorMessage!).StartsWith('[') ? _vm.ErrorMessage : Ui.T(_vm.ErrorMessage!);
                RefreshProtocolFeedbackBanner();
                RestoreProtocolsScrollOffset(savedOffset);
            }
        }
        catch (Exception ex)
        {
            _lastProtocolOutcomeKind = "error";
            _lastProtocolOutcomeMessage = $"Could not apply '{pack.Title}': {ex.Message}";
            RefreshProtocolFeedbackBanner();
            RestoreProtocolsScrollOffset(savedOffset);
        }
    }

    private async Task ShowProtocolPreviewDialogAsync(ProtocolPack pack)
    {
        if (XamlRoot is null) return;
        var savedOffset = ProtocolsView.VerticalOffset;

        var sectionBg = App.Host.Get<ThemeService>().Palette.IsDark
            ? Ui.Brush("#1D2A44")
            : (Brush)Application.Current.Resources["Surface2Brush"];
        var stroke = (Brush)Application.Current.Resources["StrokeSubtleBrush"];
        var textPrimary = (Brush)Application.Current.Resources["TextPrimaryBrush"];
        var textSecondary = (Brush)Application.Current.Resources["TextSecondaryBrush"];
        var textMuted = (Brush)Application.Current.Resources["TextMutedBrush"];

        var body = new StackPanel { Spacing = 12, MinWidth = 420 };

        // Entitlement + subtitle header
        var entitlementPill = new Border
        {
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(9, 3, 9, 3),
            HorizontalAlignment = HorizontalAlignment.Left,
            Background = pack.IsPro ? (Brush)Application.Current.Resources["AccentTintBrush"] : sectionBg,
            BorderBrush = pack.IsPro ? (Brush)Application.Current.Resources["BorderActiveBrush"] : stroke,
            BorderThickness = new Thickness(1),
            Child = new TextBlock
            {
                Text = pack.IsPro
                    ? (_vm.CanUseProProtocols ? "PRO PROTOCOL · UNLOCKED" : "PRO PROTOCOL · UPGRADE REQUIRED")
                    : "FREE PROTOCOL · INCLUDED",
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = pack.IsPro ? (Brush)Application.Current.Resources["AccentBrandBrush"] : textSecondary
            }
        };
        body.Children.Add(entitlementPill);

        body.Children.Add(new TextBlock
        {
            Text = pack.Subtitle,
            FontSize = 12.5,
            Foreground = textSecondary,
            TextWrapping = TextWrapping.Wrap
        });

        // Goal section
        var goalStack = new StackPanel { Spacing = 6 };
        goalStack.Children.Add(new TextBlock
        {
            Text = "LIFE GOAL",
            Style = (Style)Application.Current.Resources["SectionHeaderStyle"]
        });
        goalStack.Children.Add(new TextBlock
        {
            Text = $"{pack.Goal.Icon}  {pack.Goal.Title}  ({pack.Goal.Horizon} · {pack.DurationDays}d)",
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = textPrimary,
            TextWrapping = TextWrapping.Wrap
        });
        if (!string.IsNullOrWhiteSpace(pack.Goal.Description))
        {
            goalStack.Children.Add(new TextBlock
            {
                Text = pack.Goal.Description,
                FontSize = 11.5,
                Foreground = textSecondary,
                TextWrapping = TextWrapping.Wrap
            });
        }
        foreach (var ms in pack.Goal.Milestones)
        {
            var msRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
            msRow.Children.Add(new Border
            {
                Width = 10,
                Height = 10,
                CornerRadius = new CornerRadius(5),
                BorderBrush = Ui.Brush(pack.AccentHex),
                BorderThickness = new Thickness(1.5),
                VerticalAlignment = VerticalAlignment.Center
            });
            msRow.Children.Add(new TextBlock
            {
                Text = ms,
                FontSize = 11.5,
                Foreground = textSecondary,
                TextWrapping = TextWrapping.Wrap
            });
            goalStack.Children.Add(msRow);
        }
        body.Children.Add(new Border
        {
            Background = sectionBg,
            BorderBrush = Ui.BrushWithAlpha(pack.AccentHex, 90),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 10, 12, 10),
            Child = goalStack
        });

        // Habits section
        var habitsStack = new StackPanel { Spacing = 6 };
        habitsStack.Children.Add(new TextBlock
        {
            Text = $"LINKED HABITS ({pack.Habits.Count})",
            Style = (Style)Application.Current.Resources["SectionHeaderStyle"]
        });
        foreach (var h in pack.Habits)
        {
            var hRow = new Grid { ColumnSpacing = 8 };
            hRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            hRow.Children.Add(new TextBlock
            {
                Text = $"{Ui.IconText(h.Icon.Value)}  {h.Name}",
                FontSize = 12.5,
                Foreground = textPrimary,
                VerticalAlignment = VerticalAlignment.Center
            });

            var meta = h.Kind switch
            {
                HabitGrid.Core.Domain.HabitKind.Duration => $"{h.TargetValue} {h.Unit ?? "min"} · {h.TimeOfDay}",
                HabitGrid.Core.Domain.HabitKind.Count => $"{h.TargetValue} {h.Unit ?? "x"} · {h.TimeOfDay}",
                _ => h.TimeOfDay.ToString()
            };
            var metaBlock = new TextBlock
            {
                Text = meta,
                FontSize = 11,
                Foreground = textMuted,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(metaBlock, 1);
            hRow.Children.Add(metaBlock);
            habitsStack.Children.Add(hRow);
        }
        body.Children.Add(new Border
        {
            Background = sectionBg,
            BorderBrush = stroke,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 10, 12, 10),
            Child = habitsStack
        });

        // Recommended Time-Blocks section
        if (pack.RecommendedBlocks.Count > 0)
        {
            var blocksStack = new StackPanel { Spacing = 6 };
            blocksStack.Children.Add(new TextBlock
            {
                Text = $"RECOMMENDED TIME-BLOCKS ({pack.RecommendedBlocks.Count})",
                Style = (Style)Application.Current.Resources["SectionHeaderStyle"]
            });
            foreach (var b in pack.RecommendedBlocks)
            {
                var startStr = $"{b.StartMinute / 60:00}:{b.StartMinute % 60:00}";
                var endMin = b.StartMinute + b.DurationMinutes;
                var endStr = $"{endMin / 60:00}:{endMin % 60:00}";

                var bRow = new Grid { ColumnSpacing = 8 };
                bRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                bRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var timeLabel = new TextBlock
                {
                    Text = $"{startStr}–{endStr} ({b.DurationMinutes}m)",
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Ui.Brush(b.ColorHex)
                };
                Typography.SetNumeralAlignment(timeLabel, FontNumeralAlignment.Tabular);

                bRow.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(6, 2, 6, 2),
                    Background = Ui.BrushWithAlpha(b.ColorHex, 36),
                    Child = timeLabel
                });

                var bTitle = new TextBlock
                {
                    Text = b.Title,
                    FontSize = 12,
                    Foreground = textPrimary,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                Grid.SetColumn(bTitle, 1);
                bRow.Children.Add(bTitle);
                blocksStack.Children.Add(bRow);
            }
            body.Children.Add(new Border
            {
                Background = sectionBg,
                BorderBrush = stroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 10, 12, 10),
                Child = blocksStack
            });
        }

        var dlg = HabitGrid.WinUI.Controls.Studio.StudioDialogs.ApplyTheme(new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = $"{pack.Icon}  {pack.Title}",
            Content = new ScrollViewer
            {
                MaxHeight = 460,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = body
            },
            PrimaryButtonText = pack.IsPro && !_vm.CanUseProProtocols ? "🔒 Apply Protocol" : "Apply Protocol",
            CloseButtonText = Ui.T("common.cancel"),
            DefaultButton = ContentDialogButton.Primary
        });

        var dlgResult = await dlg.ShowAsync();
        if (dlgResult == ContentDialogResult.Primary)
        {
            await ApplyProtocolWithFeedbackAsync(pack);
        }
        else
        {
            RestoreProtocolsScrollOffset(savedOffset);
        }
    }

    private void OnProtocolFeedbackActionClick(object sender, RoutedEventArgs e) => SwitchTab("goals");

    private void OnProtocolFeedbackCloseClick(object sender, RoutedEventArgs e)
    {
        _lastProtocolOutcomeKind = null;
        _lastProtocolOutcomeMessage = null;
        _feedbackDismissedByUser = true;
        ProtocolFeedbackBanner.Visibility = Visibility.Collapsed;
    }

    private void UpdateProtocolFilterStyles()
    {
        var activeBg = (Brush)Application.Current.Resources["AccentTintBrush"];
        var activeBorder = (Brush)Application.Current.Resources["BorderActiveBrush"];
        var activeFg = (Brush)Application.Current.Resources["AccentBrandBrush"];
        var idleBg = (Brush)Application.Current.Resources["Surface1Brush"];
        var idleBorder = (Brush)Application.Current.Resources["StrokeSubtleBrush"];
        var idleFg = (Brush)Application.Current.Resources["TextSecondaryBrush"];

        void StylePill(Button btn, string key)
        {
            var active = string.Equals(_activeProtocolFilter, key, StringComparison.OrdinalIgnoreCase);
            btn.Background = active ? activeBg : idleBg;
            btn.BorderBrush = active ? activeBorder : idleBorder;
            btn.Foreground = active ? activeFg : idleFg;
        }

        StylePill(ProtoFilterAll, "All");
        StylePill(ProtoFilterFree, "Free");
        StylePill(ProtoFilterPro, "PRO");
        StylePill(ProtoFilterFitness, "Fitness");
        StylePill(ProtoFilterDeepWork, "Deep Work");
        StylePill(ProtoFilterMindfulness, "Mindfulness");
    }

    private void UpdateHorizonFilterStyles()
    {
        var activeBg = (Brush)Application.Current.Resources["AccentTintBrush"];
        var activeBorder = (Brush)Application.Current.Resources["BorderActiveBrush"];
        var activeFg = (Brush)Application.Current.Resources["AccentBrandBrush"];
        var idleBg = (Brush)Application.Current.Resources["Surface1Brush"];
        var idleBorder = (Brush)Application.Current.Resources["StrokeSubtleBrush"];
        var idleFg = (Brush)Application.Current.Resources["TextSecondaryBrush"];

        void StyleBtn(Button btn, GoalHorizon? horizon)
        {
            var active = _vm.SelectedHorizon == horizon;
            btn.Background = active ? activeBg : idleBg;
            btn.BorderBrush = active ? activeBorder : idleBorder;
            btn.Foreground = active ? activeFg : idleFg;
        }

        StyleBtn(FilterAll, null);
        StyleBtn(FilterM, GoalHorizon.Month);
        StyleBtn(FilterQ, GoalHorizon.Quarter);
        StyleBtn(FilterY, GoalHorizon.Year);
        StyleBtn(Filter5Y, GoalHorizon.FiveYear);
    }

    private void OnProtocolFilterClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag)
        {
            _activeProtocolFilter = tag;
            UpdateProtocolFilterStyles();
            RenderProtocols();
        }
    }

    private async Task PromptAddMilestoneAsync(Guid goalId)
    {
        if (XamlRoot is null) return;
        var input = new TextBox { PlaceholderText = Ui.T("goals.milestones.add") };
        AutomationProperties.SetName(input, Ui.T("goals.milestones.add"));
        var dlg = HabitGrid.WinUI.Controls.Studio.StudioDialogs.ApplyTheme(new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = Ui.T("goals.milestones.add"),
            Content = input,
            PrimaryButtonText = Ui.T("common.save"),
            CloseButtonText = Ui.T("common.cancel"),
            DefaultButton = ContentDialogButton.Primary
        });
        if (await dlg.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(input.Text))
        {
            await _vm.AddMilestoneAsync(goalId, input.Text);
            await LoadGoalsAsync();
        }
    }

    private async void OnNewGoalClick(object sender, RoutedEventArgs e)
    {
        if (XamlRoot is null) return;

        var titleBox = new TextBox { Header = Ui.T("goals.title"), PlaceholderText = "Launch v6.0 Studio..." };
        var horizonCombo = new ComboBox
        {
            Header = Ui.T("goals.horizon.all"),
            ItemsSource = new[] { GoalHorizon.Month, GoalHorizon.Quarter, GoalHorizon.Year, GoalHorizon.FiveYear },
            SelectedIndex = 1,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var milestoneBox = new TextBox { Header = Ui.T("goals.milestones"), PlaceholderText = "Complete first milestone..." };
        AutomationProperties.SetName(titleBox, Ui.T("goals.title"));
        AutomationProperties.SetName(horizonCombo, Ui.T("goals.horizon.all"));
        AutomationProperties.SetName(milestoneBox, Ui.T("goals.milestones"));

        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(titleBox);
        panel.Children.Add(horizonCombo);
        panel.Children.Add(milestoneBox);

        var dlg = HabitGrid.WinUI.Controls.Studio.StudioDialogs.ApplyTheme(new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = Ui.T("goals.add"),
            Content = panel,
            PrimaryButtonText = Ui.T("common.save"),
            CloseButtonText = Ui.T("common.cancel"),
            DefaultButton = ContentDialogButton.Primary
        });

        if (await dlg.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(titleBox.Text))
        {
            var horizon = horizonCombo.SelectedItem is GoalHorizon h ? h : GoalHorizon.Quarter;
            var milestones = string.IsNullOrWhiteSpace(milestoneBox.Text) ? null : new[] { milestoneBox.Text.Trim() };
            await _vm.CreateGoalAsync(titleBox.Text, horizon, milestoneTitles: milestones);
            if (_vm.PaywallRequired)
            {
                await PaywallDialog.ShowAsync(XamlRoot, PaywallSource.Settings);
                _vm.ClearPaywallPrompt();
                return;
            }

            await LoadGoalsAsync();
        }
    }

    private void OnHorizonFilterClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        var tag = btn.Tag as string;
        _vm.SelectedHorizon = Enum.TryParse<GoalHorizon>(tag, out var h) ? h : null;
        UpdateHorizonFilterStyles();
        RenderGoals();
    }

    private void OnTabGoalsClick(object sender, RoutedEventArgs e) => SwitchTab("goals");
    private void OnTabHabitsClick(object sender, RoutedEventArgs e) => SwitchTab("habits");
    private void OnTabProtocolsClick(object sender, RoutedEventArgs e) => SwitchTab("protocols");
}
