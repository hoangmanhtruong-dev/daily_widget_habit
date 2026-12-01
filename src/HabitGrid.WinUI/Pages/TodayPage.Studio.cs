using HabitGrid.Core.Domain;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Controls.Studio;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace HabitGrid.WinUI.Pages;

/// <summary>
/// Obsidian Bento Studio interactions for TodayPage:
/// - 3 View Modes (Tile Bento / Compact Rows / 7-Day Matrix)
/// - Top 3 Daily Priorities (Linear-style borderless capture, max 3)
/// - Inline Gentle Repair Pill
/// </summary>
public sealed partial class TodayPage
{
    private const int MaxDailyPriorities = 3;
    private Dictionary<(Guid HabitId, DateOnly Day), string> _miniMatrixNotes = [];
    private int _miniMatrixNoteVersion;

    public void ApplyTimeFilter(TimeOfDay? slot)
    {
        _timeFilter = _timeFilter == slot ? null : slot;
        RenderStudioView();
    }

    public void RefreshDiscreetVisuals()
    {
        RenderStudioView();
    }

    public void ToggleInspector()
    {
        // Right context stack is always integrated in the 3-Zone Bento layout.
    }

    private bool _viewKeysWired;

    private void ApplyStudioTexts()
    {
        ViewTileBtn.Content = "⊞";
        ToolTipService.SetToolTip(ViewTileBtn, Ui.T("studio.view.tile"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(ViewTileBtn, Ui.T("studio.view.tile"));
        ViewCompactBtn.Content = "☰";
        ToolTipService.SetToolTip(ViewCompactBtn, Ui.T("studio.view.compact"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(ViewCompactBtn, Ui.T("studio.view.compact"));
        ViewMatrixBtn.Content = "▦";
        ToolTipService.SetToolTip(ViewMatrixBtn, Ui.T("studio.view.matrix"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(ViewMatrixBtn, Ui.T("studio.view.matrix"));

        if (!_viewKeysWired)
        {
            _viewKeysWired = true;
            Control[] viewBtns = [ViewTileBtn, ViewCompactBtn, ViewMatrixBtn];
            for (var i = 0; i < viewBtns.Length; i++)
            {
                var idx = i;
                viewBtns[i].KeyDown += (_, e) =>
                {
                    if (e.Key == VirtualKey.Right && idx + 1 < viewBtns.Length)
                    {
                        viewBtns[idx + 1].Focus(FocusState.Keyboard);
                        e.Handled = true;
                    }
                    else if (e.Key == VirtualKey.Left && idx - 1 >= 0)
                    {
                        viewBtns[idx - 1].Focus(FocusState.Keyboard);
                        e.Handled = true;
                    }
                };
            }
        }

        UpdateViewModeButtons();
    }

    private void UpdateViewModeButtons()
    {
        var activeBg = (Brush)Application.Current.Resources["AccentTintBrush"];
        var activeFg = (Brush)Application.Current.Resources["AccentBrandBrush"];
        var idleBg = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        var idleFg = (Brush)Application.Current.Resources["TextSecondaryBrush"];

        void StyleBtn(Button b, bool active)
        {
            b.Background = active ? activeBg : idleBg;
            b.Foreground = active ? activeFg : idleFg;
        }

        StyleBtn(ViewTileBtn, ViewModel.ViewMode == TodayViewMode.Tile);
        StyleBtn(ViewCompactBtn, ViewModel.ViewMode == TodayViewMode.Compact);
        StyleBtn(ViewMatrixBtn, ViewModel.ViewMode == TodayViewMode.Matrix);
    }

    private async void OnViewTileClick(object sender, RoutedEventArgs e) =>
        await Guard(() => ViewModel.SetViewModeAsync(TodayViewMode.Tile));

    private async void OnViewCompactClick(object sender, RoutedEventArgs e) =>
        await Guard(() => ViewModel.SetViewModeAsync(TodayViewMode.Compact));

    private async void OnViewMatrixClick(object sender, RoutedEventArgs e) =>
        await Guard(() => ViewModel.SetViewModeAsync(TodayViewMode.Matrix));

    private void RenderStudioView()
    {
        UpdateViewModeButtons();

        var effectiveMode = ViewModel.ViewMode == TodayViewMode.Tile && _forceCompactFallback
            ? TodayViewMode.Compact
            : ViewModel.ViewMode;

        if (effectiveMode == TodayViewMode.Tile)
        {
            SyncFlatHabits();
            GroupsControl.Visibility = Visibility.Visible;
            StudioViewHost.Visibility = Visibility.Collapsed;
            StudioViewHost.Children.Clear();
            return;
        }

        GroupsControl.Visibility = Visibility.Collapsed;
        StudioViewHost.Visibility = Visibility.Visible;
        StudioViewHost.Children.Clear();

        var groups = _timeFilter is { } filter
            ? ViewModel.Groups.Where(g => g.TimeOfDay == filter).ToList()
            : ViewModel.Groups.ToList();

        if (effectiveMode == TodayViewMode.Compact)
        {
            foreach (var group in groups)
            {
                StudioViewHost.Children.Add(new TextBlock
                {
                    Text = Ui.GroupTitle(group.TimeOfDay),
                    Style = (Style)Application.Current.Resources["SectionHeader"]
                });

                foreach (var item in group.Items)
                {
                    StudioViewHost.Children.Add(new HabitGrid.WinUI.Controls.HabitCard
                    {
                        Item = item,
                        IsCompact = true
                    });
                }
            }
        }
        else if (effectiveMode == TodayViewMode.Tile)
        {
            foreach (var group in groups)
            {
                StudioViewHost.Children.Add(new TextBlock
                {
                    Text = Ui.GroupTitle(group.TimeOfDay),
                    Style = (Style)Application.Current.Resources["SectionHeader"]
                });

                var grid = new Grid { ColumnSpacing = 10, RowSpacing = 10 };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                for (var i = 0; i < group.Items.Count; i++)
                {
                    if (i % 2 == 0)
                    {
                        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    }

                    var card = new HabitTileCard(group.Items[i], OpenHabitDetail);
                    Grid.SetRow(card, i / 2);
                    Grid.SetColumn(card, i % 2);
                    grid.Children.Add(card);
                }

                StudioViewHost.Children.Add(grid);
            }
        }
        else
        {
            // 7-Day Matrix Mini-Board
            var items = groups.SelectMany(g => g.Items).ToList();
            if (items.Count == 0) return;

            var card = new Border
            {
                Style = (Style)Application.Current.Resources["BentoModuleBorder"],
                Padding = new Thickness(14, 12, 14, 12)
            };
            var table = new StackPanel { Spacing = 6 };
            var today = SelectedOrToday();

            var hdr = new Grid { ColumnSpacing = 4 };
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (var d = 0; d < 7; d++)
            {
                hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
                var date = today.AddDays(-(6 - d));
                var tb = new TextBlock
                {
                    Text = date.Day.ToString(),
                    FontSize = 11,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    FontWeight = d == 6 ? Microsoft.UI.Text.FontWeights.Bold : Microsoft.UI.Text.FontWeights.Normal,
                    Foreground = d == 6
                        ? (Brush)Application.Current.Resources["AccentBrandBrush"]
                        : (Brush)Application.Current.Resources["TextMutedBrush"]
                };
                Grid.SetColumn(tb, d + 1);
                hdr.Children.Add(tb);
            }
            table.Children.Add(hdr);

            var privacy = App.Host.Get<Services.PrivacyLockService>();
            foreach (var item in items)
            {
                var row = new Grid { ColumnSpacing = 4, Height = 32 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var captured = item;
                var nameBtn = new Button
                {
                    Content = $"{Ui.IconText(item.Icon)}  {privacy.FormatHabitName(item.Name, item.IsDiscreet)}",
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(4, 2, 4, 2),
                    Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                    BorderThickness = new Thickness(0),
                    FontSize = 12.5
                };
                nameBtn.Click += (_, _) => OpenHabitDetail(captured);
                row.Children.Add(nameBtn);

                var statuses = item.LastSevenDays;
                var displayName = privacy.FormatHabitName(item.Name, item.IsDiscreet);
                for (var d = 0; d < 7; d++)
                {
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
                    var st = d < statuses.Count ? statuses[d] : DayStatus.None;
                    var day = today.AddDays(-(6 - d));
                    _miniMatrixNotes.TryGetValue((captured.Id, day), out var cellNote);
                    var cell = new Button
                    {
                        Width = 22,
                        Height = 22,
                        MinWidth = 0,
                        MinHeight = 0,
                        Padding = new Thickness(0),
                        CornerRadius = new CornerRadius(6),
                        BorderThickness = d == 6 ? new Thickness(1) : new Thickness(0),
                        BorderBrush = d == 6 ? (Brush)Application.Current.Resources["AccentBrandBrush"] : null,
                        IsEnabled = !captured.IsReadOnly && day <= SelectedOrToday(),
                        Content = MatrixCellNoteFlyout.BuildCellContent(st == DayStatus.Skipped, cellNote, 22),
                        Background = st switch
                        {
                            DayStatus.Done => Ui.Brush(item.ColorHue),
                            DayStatus.Partial => Ui.BrushWithAlpha(item.ColorHue, 130),
                            DayStatus.Frozen => Ui.BrushWithAlpha("#0EA5E9", 150),
                            DayStatus.Skipped => Ui.BrushWithAlpha("#94A3B8", 80),
                            _ => (Brush)Application.Current.Resources["HeatEmptyBrush"]
                        }
                    };
                    MatrixCellNoteFlyout.AttachCellInteractions(
                        cell,
                        captured.Id,
                        displayName,
                        day,
                        cellNote,
                        async () =>
                        {
                            if (day == today)
                            {
                                await ViewModel.CheckInAsync(captured);
                            }
                            else
                            {
                                await App.Host.Get<Presentation.Services.CheckInOrchestrator>().ToggleAsync(captured.Id, day);
                                await ViewModel.LoadAsync();
                            }
                        },
                        async () =>
                        {
                            await ReloadMiniMatrixNotesAsync(items.Select(x => x.Id).ToList());
                            await ViewModel.LoadAsync();
                            RenderStudioView();
                        });
                    Grid.SetColumn(cell, d + 1);
                    row.Children.Add(cell);
                }

                table.Children.Add(row);
            }

            card.Child = table;
            StudioViewHost.Children.Add(card);
            _ = RefreshMiniMatrixNotesAsync(items.Select(x => x.Id).ToList());
        }
    }

    private async Task ReloadMiniMatrixNotesAsync(IReadOnlyCollection<Guid> habitIds)
    {
        _miniMatrixNotes = await MatrixCellNoteFlyout.LoadNotesMapAsync(App.Host.Get<IDayLogRepository>(), habitIds);
    }

    private async Task RefreshMiniMatrixNotesAsync(IReadOnlyCollection<Guid> habitIds)
    {
        var version = Interlocked.Increment(ref _miniMatrixNoteVersion);
        if (habitIds.Count == 0)
        {
            return;
        }

        try
        {
            var latest = await MatrixCellNoteFlyout.LoadNotesMapAsync(App.Host.Get<IDayLogRepository>(), habitIds);
            if (version != Volatile.Read(ref _miniMatrixNoteVersion))
            {
                return;
            }

            if (!MatrixCellNoteFlyout.NotesEqual(_miniMatrixNotes, latest))
            {
                _miniMatrixNotes = latest;
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (ViewModel.ViewMode == TodayViewMode.Matrix)
                    {
                        RenderStudioView();
                    }
                });
            }
        }
        catch
        {
            // Keep existing mini-matrix render if background note fetch fails
        }
    }

    private void OpenHabitDetail(HabitTodayItem item)
    {
        Frame?.Navigate(typeof(HabitDetailPage), item.Id);
    }

    private bool _repairDismissed;

    private void UpdateRepairPill()
    {
        var first = ViewModel.AtRiskItems.FirstOrDefault(i => i.CanGentleRepair);

        if (!_repairDismissed && ViewModel.RepairFailed)
        {
            var errHabit = ViewModel.AtRiskItems.FirstOrDefault(i => i.Id == ViewModel.LastRepairHabitId) ?? first;
            RepairCard.BorderBrush = (Brush)Application.Current.Resources["WarningBrush"];
            RepairIconBox.Background = Ui.BrushWithAlpha("#FBBF24", 36);
            RepairIconBox.BorderBrush = (Brush)Application.Current.Resources["WarningBrush"];
            RepairIconText.Text = "⚠";
            RepairTitleText.Text = Ui.T("repair.banner.title");
            if (errHabit is not null)
            {
                RepairHabitBadgeWrap.Visibility = Visibility.Visible;
                RepairHabitBadge.Text = $"{Ui.IconText(errHabit.Icon)} {errHabit.Name}";
                RepairHabitBadge.Foreground = (Brush)Application.Current.Resources["WarningBrush"];
            }
            else
            {
                RepairHabitBadgeWrap.Visibility = Visibility.Collapsed;
            }
            RepairMessageText.Text = Ui.T(ViewModel.RepairStatusMessage ?? "repair.banner.error");
            RepairActionButton.Content = Ui.T("repair.banner.retry");
            RepairActionButton.BorderBrush = (Brush)Application.Current.Resources["WarningBrush"];
            RepairActionButton.Visibility = Visibility.Visible;
            RepairCard.Visibility = Visibility.Visible;
            return;
        }

        if (!_repairDismissed && string.Equals(ViewModel.RepairStatusMessage, "repair.banner.success", StringComparison.Ordinal))
        {
            RepairCard.BorderBrush = (Brush)Application.Current.Resources["SuccessBrush"];
            RepairIconBox.Background = (Brush)Application.Current.Resources["AccentTintBrush"];
            RepairIconBox.BorderBrush = (Brush)Application.Current.Resources["BorderActiveBrush"];
            RepairIconText.Text = "✓";
            RepairTitleText.Text = Ui.T("repair.banner.title");
            RepairHabitBadgeWrap.Visibility = Visibility.Collapsed;
            RepairMessageText.Text = Ui.T("repair.banner.success");
            RepairActionButton.Visibility = Visibility.Collapsed;
            RepairCard.Visibility = Visibility.Visible;
            return;
        }

        if (first is null || _repairDismissed)
        {
            RepairCard.Visibility = Visibility.Collapsed;
            return;
        }

        RepairCard.BorderBrush = Ui.BrushWithAlpha("#F59E0B", 56);
        RepairIconBox.Background = Ui.BrushWithAlpha("#F59E0B", 28);
        RepairIconBox.BorderBrush = Ui.BrushWithAlpha("#F59E0B", 56);
        RepairIconText.Text = "🩹";
        RepairTitleText.Text = Ui.T("repair.banner.title");
        RepairHabitBadgeWrap.Visibility = Visibility.Visible;
        RepairHabitBadgeWrap.Background = Ui.BrushWithAlpha("#F59E0B", 28);
        RepairHabitBadge.Text = $"{Ui.IconText(first.Icon)} {first.Name}";
        RepairHabitBadge.Foreground = (Brush)Application.Current.Resources["WarningBrush"];
        RepairMessageText.Text = string.Format(Ui.CurrentCulture, Ui.T("repair.banner.message"), first.Name);
        RepairActionButton.Content = Ui.T("repair.banner.action");
        RepairActionButton.BorderBrush = Ui.BrushWithAlpha("#F59E0B", 85);
        RepairActionButton.Visibility = Visibility.Visible;
        RepairCard.Visibility = Visibility.Visible;
    }

    private void OnRepairDismissClick(object sender, RoutedEventArgs e)
    {
        _repairDismissed = true;
        ViewModel.ClearRepairStatus();
        RepairCard.Visibility = Visibility.Collapsed;
    }

    private async void OnRepairActionClick(object sender, RoutedEventArgs e)
    {
        var target = (ViewModel.LastRepairHabitId is { } lastId
                ? ViewModel.AtRiskItems.FirstOrDefault(i => i.Id == lastId)
                : null)
            ?? ViewModel.AtRiskItems.FirstOrDefault(i => i.CanGentleRepair);
        if (target is null) return;

        await Guard(async () =>
        {
            _repairDismissed = false;
            await ViewModel.TryRepairStreakAsync(target);
            UpdateRepairPill();
        });
    }

    private void RenderPriorities()
    {
        PriorityList.Children.Clear();
        var items = ViewModel.TodayTodos.Take(MaxDailyPriorities).ToList();
        var doneCount = items.Count(t => t.IsDone);
        PrioritiesCountText.Text = $"{doneCount} / {MaxDailyPriorities}";
        PriorityInputRow.Visibility = items.Count < MaxDailyPriorities ? Visibility.Visible : Visibility.Collapsed;
        NextPriorityIndex.Text = $"0{Math.Min(items.Count + 1, MaxDailyPriorities)}";

        var monoFont = new FontFamily("Consolas");
        var accentBrush = (Brush)Application.Current.Resources["AccentBrandBrush"];
        var strokeBrush = (Brush)Application.Current.Resources["StrokeSubtleBrush"];
        var textPrimary = (Brush)Application.Current.Resources["TextPrimaryBrush"];
        var textMuted = (Brush)Application.Current.Resources["TextMutedBrush"];
        var transparent = new SolidColorBrush(Microsoft.UI.Colors.Transparent);

        for (var i = 0; i < items.Count; i++)
        {
            var todo = items[i];
            var capturedTodo = todo;

            var row = new Grid { ColumnSpacing = 8, Padding = new Thickness(0, 2, 0, 2) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var indexLabel = new TextBlock
            {
                Text = $"0{i + 1}",
                FontFamily = monoFont,
                FontSize = 11,
                Foreground = textMuted,
                Opacity = todo.IsDone ? 0.45 : 0.75,
                VerticalAlignment = VerticalAlignment.Center
            };

            var checkBtn = new Button
            {
                Width = 20,
                Height = 20,
                MinWidth = 20,
                MinHeight = 20,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1.5),
                BorderBrush = todo.IsDone ? accentBrush : strokeBrush,
                Background = todo.IsDone ? accentBrush : transparent,
                Foreground = new SolidColorBrush(Microsoft.UI.Colors.White),
                Content = todo.IsDone ? "✓" : string.Empty,
                FontSize = 10,
                FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(checkBtn, todo.Title);
            checkBtn.Click += async (_, _) => await Guard(() => ViewModel.ToggleQuickTodoAsync(capturedTodo));

            var titleText = new TextBlock
            {
                Text = todo.Title + (todo.Rollover ? " ↻" : ""),
                FontSize = 12.5,
                Foreground = todo.IsDone ? textMuted : textPrimary,
                TextDecorations = todo.IsDone
                    ? Windows.UI.Text.TextDecorations.Strikethrough
                    : Windows.UI.Text.TextDecorations.None,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            titleText.Tapped += async (_, _) => await Guard(() => ViewModel.ToggleQuickTodoAsync(capturedTodo));

            var del = new Button
            {
                Content = "✕",
                Padding = new Thickness(6, 2, 6, 2),
                MinWidth = 0,
                MinHeight = 0,
                FontSize = 10,
                Opacity = 0.65,
                Background = transparent,
                BorderThickness = new Thickness(0),
                Foreground = textMuted,
                VerticalAlignment = VerticalAlignment.Center
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(del, $"Remove {todo.Title}");
            del.Click += async (_, _) => await Guard(() => ViewModel.DeleteQuickTodoAsync(capturedTodo));

            Grid.SetColumn(indexLabel, 0);
            Grid.SetColumn(checkBtn, 1);
            Grid.SetColumn(titleText, 2);
            Grid.SetColumn(del, 3);
            row.Children.Add(indexLabel);
            row.Children.Add(checkBtn);
            row.Children.Add(titleText);
            row.Children.Add(del);
            PriorityList.Children.Add(row);
        }
    }

    private async void OnPriorityAddClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.TodayTodos.Count >= MaxDailyPriorities) return;
        var title = PriorityInput.Text.Trim();
        if (string.IsNullOrEmpty(title)) return;
        PriorityInput.Text = string.Empty;
        await Guard(() => ViewModel.AddQuickTodoAsync(title));
    }

    private void OnPriorityKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            OnPriorityAddClick(sender, new RoutedEventArgs());
            e.Handled = true;
        }
    }
}
