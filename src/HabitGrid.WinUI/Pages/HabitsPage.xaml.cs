using System.ComponentModel;
using HabitGrid.Core.Domain;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Controls;
using HabitGrid.WinUI.Pages.Habits;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using IDayProvider = HabitGrid.Core.Services.IDayProvider;

namespace HabitGrid.WinUI.Pages;

public sealed partial class HabitsPage : Page, ILocalizablePage
{
    private readonly HabitsSummaryStrip _summary;
    private readonly HabitsToolbar _toolbar;
    private readonly HabitsMatrixView _matrix;
    private readonly DispatcherQueueTimer _undoTimer;
    private readonly RoutineStrip _routines = new();
    private readonly ChallengeStrip _challenges = new();
    private bool _extrasWired;

    public HabitsPage()
    {
        ViewModel = App.Host.Get<HabitsViewModel>();
        InitializeComponent();

        _summary = new HabitsSummaryStrip(ViewModel);
        _toolbar = new HabitsToolbar(ViewModel);
        _matrix = new HabitsMatrixView(ViewModel);
        SummaryHost.Content = _summary;
        ToolbarHost.Content = _toolbar;
        MatrixContainer.Content = _matrix;

        _toolbar.ViewModeChanged += (_, _) =>
        {
            UpdateContentVisibility(animate: true);
        };
        _toolbar.TagFilterChanged += (_, tag) =>
        {
            _matrix.TagFilter = tag;
            ApplyTagFilterToList();
            UpdateContentVisibility(animate: false);
        };
        _toolbar.ManageAreasRequested += async (_, _) => await Guard(async () =>
        {
            await AreaManagerDialog.ShowAsync(XamlRoot);
            await ViewModel.LoadAsync();
            RefreshChrome();
        });
        _matrix.OpenHabitRequested += (_, item) => Frame.Navigate(typeof(HabitDetailPage), item.Id);
        _matrix.ActionRequested += OnCardAction;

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
        ViewModel.Items.CollectionChanged += (_, _) =>
        {
            ApplyTagFilterToList();
            if (_toolbar.IsMatrixView)
            {
                _matrix.Refresh();
            }
            UpdateContentVisibility(animate: false);
        };

        // Không dùng hiệu ứng vào/ra mặc định của GridView: nó làm thẻ chớp mờ khi tải lại danh sách.
        List.ItemContainerTransitions = new Microsoft.UI.Xaml.Media.Animation.TransitionCollection();
    }

    public HabitsViewModel ViewModel { get; }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);

        try
        {
            RefreshChrome();
            await ViewModel.LoadAsync();
            ApplyTagFilterToList();
            RefreshChrome();
            UpdateContentVisibility(animate: false);
            await BuildExtrasAsync();
        }
        catch (Exception ex)
        {
            Log(ex, "Mở trang Thói quen lỗi");
        }
    }

    /// <summary>Làm mới văn bản khi người dùng đổi ngôn ngữ lúc chạy (trang dùng NavigationCacheMode=Required).</summary>
    public void RefreshLanguage()
    {
        RefreshChrome();
        if (_toolbar.IsMatrixView)
        {
            _matrix.Refresh();
        }
        UpdateContentVisibility(animate: false);
        _ = Guard(ReloadExtrasAsync);
    }

    public void ApplyAreaFilter(Guid? areaId)
    {
        ViewModel.AreaFilterId = areaId;
        RefreshChrome();
    }

    private void ApplyTagFilterToList()
    {
        var tag = _toolbar.SelectedTag;
        if (string.IsNullOrWhiteSpace(tag))
        {
            if (!ReferenceEquals(List.ItemsSource, ViewModel.Items))
            {
                List.ItemsSource = ViewModel.Items;
            }
        }
        else
        {
            List.ItemsSource = ViewModel.Items
                .Where(i => i.Habit.Tags.Any(t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }
    }

    private IReadOnlyList<HabitListItem> VisibleItems =>
        string.IsNullOrWhiteSpace(_toolbar.SelectedTag)
            ? ViewModel.Items
            : ViewModel.Items.Where(i => i.Habit.Tags.Any(t => string.Equals(t, _toolbar.SelectedTag, StringComparison.OrdinalIgnoreCase))).ToList();

    private void OnListContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.InRecycleQueue || args.Item is not HabitListItem item)
        {
            return;
        }

        if (args.ItemContainer.ContentTemplateRoot is not Border outer ||
            outer.Child is not StackPanel stack ||
            stack.Children.Count < 2)
        {
            return;
        }

        // Enable crisp 2-line wrapping on HabitCollectionCard title without modifying HabitCollectionCard.cs
        if (stack.Children[0] is HabitCollectionCard card)
        {
            EnableTwoLineTitle(card, item.Name);
        }

        if (stack.Children[1] is Border footerBorder &&
            footerBorder.Child is Grid footerGrid &&
            footerGrid.Children.Count >= 2 &&
            footerGrid.Children[0] is TextBlock detailText &&
            footerGrid.Children[1] is Button actionBtn)
        {
            var kindText = FormatKindDetails(item.Habit);
            var streakText = item.Habit.Kind == HabitKind.Quit
                ? string.Empty
                : $" · 🔥 {item.Streak}{(item.StreakUnit == StreakUnit.Week ? "w" : item.StreakUnit == StreakUnit.Month ? "mo" : "d")}";
            var tagsText = item.Habit.Tags.Count > 0
                ? " · " + string.Join(", ", item.Habit.Tags.Take(2).Select(t => "#" + t))
                : string.Empty;

            detailText.Text = $"{kindText}{streakText}{tagsText}";

            var actionLabel = item.IsArchived ? Ui.T("habits.unarchive") : Ui.T("habits.archive");
            actionBtn.Content = actionLabel;
            actionBtn.Tag = item;
            AutomationProperties.SetName(actionBtn, $"{actionLabel}: {item.Name}");
        }
    }

    private static void EnableTwoLineTitle(DependencyObject root, string habitName)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is TextBlock tb && tb.Text == habitName)
            {
                tb.TextWrapping = TextWrapping.Wrap;
                tb.MaxLines = 2;
                return;
            }

            EnableTwoLineTitle(child, habitName);
        }
    }

    private static string FormatKindDetails(Habit habit) => habit.Kind switch
    {
        HabitKind.Duration => $"⏱ {habit.EffectiveTarget} {habit.Target.Unit ?? "min"}",
        HabitKind.Count => $"🔢 {habit.EffectiveTarget} {habit.Target.Unit ?? "×"}",
        HabitKind.Quit => "🛡 Quit",
        HabitKind.Dual => $"⚡ ±{habit.EffectiveTarget} {habit.Target.Unit ?? "×"}",
        _ => "✓ Check-in"
    };

    private async void OnCardQuickArchiveClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: HabitListItem item })
        {
            await Guard(async () =>
            {
                if (item.IsArchived)
                {
                    await ViewModel.UnarchiveAsync(item);
                }
                else
                {
                    await ViewModel.ArchiveAsync(item);
                }
            });
        }
    }

    private async void OnEmptyPrimaryCtaClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.HasAnyInTab || !string.IsNullOrWhiteSpace(_toolbar.SelectedTag))
        {
            ViewModel.SearchQuery = string.Empty;
            ViewModel.TimeFilter = null;
            ViewModel.AreaFilterId = null;
            _toolbar.SelectedTag = null;
            RefreshChrome();
            UpdateContentVisibility(animate: false);
            return;
        }

        if (ViewModel.ShowArchived)
        {
            ViewModel.ShowArchived = false;
            RefreshChrome();
            return;
        }

        await Guard(async () =>
        {
            if (await HabitEditorDialog.ShowAsync(XamlRoot) is not null)
            {
                await ViewModel.LoadAsync();
            }
        });
    }

    private async void OnPacksClick(object sender, RoutedEventArgs e)
    {
        await Guard(async () =>
        {
            var panel = new StackPanel { Spacing = 10, MinWidth = 440 };
            panel.Children.Add(new TextBlock
            {
                Text = Ui.T("packs.subtitle"),
                Style = (Style)Application.Current.Resources["BodySecondaryTextStyle"],
                TextWrapping = TextWrapping.Wrap
            });

            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = "📦 " + Ui.T("packs.title"),
                Content = new ScrollViewer { Content = panel, MaxHeight = 460 },
                CloseButtonText = Ui.T("plus.close")
            };

            foreach (var pack in HabitGrid.Presentation.Templates.HabitTemplates.Packs)
            {
                var p = pack;
                var card = new Border
                {
                    Style = (Style)Application.Current.Resources["BentoModuleBorder"],
                    Padding = new Thickness(14, 10, 14, 10)
                };
                var row = new Grid { ColumnSpacing = 12 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var lang = Ui.Loc.Language;
                var info = new StackPanel { Spacing = 2 };
                info.Children.Add(new TextBlock
                {
                    Text = $"{p.Emoji}  {(lang == "vi" ? p.NameVi : p.NameEn)}",
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    FontSize = 14
                });
                info.Children.Add(new TextBlock
                {
                    Text = lang == "vi" ? p.DescriptionVi : p.DescriptionEn,
                    Style = (Style)Application.Current.Resources["BodySecondaryTextStyle"],
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap
                });

                var applyBtn = new Button
                {
                    Content = Ui.T("packs.apply"),
                    Style = (Style)Application.Current.Resources["PrimaryCtaStyle"],
                    MinHeight = 32,
                    Padding = new Thickness(14, 5, 14, 5),
                    FontSize = 12,
                    VerticalAlignment = VerticalAlignment.Center
                };
                AutomationProperties.SetName(applyBtn, $"{Ui.T("packs.apply")}: {(lang == "vi" ? p.NameVi : p.NameEn)}");
                applyBtn.Click += async (_, _) =>
                {
                    applyBtn.IsEnabled = false;
                    await ViewModel.ApplyHabitPackAsync(p, lang);
                    await App.Host.Get<TodayViewModel>().LoadAsync();
                    dialog.Hide();
                };

                row.Children.Add(info);
                Grid.SetColumn(applyBtn, 1);
                row.Children.Add(applyBtn);
                card.Child = row;
                panel.Children.Add(card);
            }

            await dialog.ShowAsync();
        });
    }

    private void RefreshChrome()
    {
        TitleText.Text = Ui.T("habits.title");
        PacksButtonText.Text = Ui.T("packs.title");
        AutomationProperties.SetName(PacksButton, PacksButtonText.Text);
        PacksButton.Visibility = ViewModel.ShowArchived ? Visibility.Collapsed : Visibility.Visible;
        AddButtonText.Text = Ui.T("habits.add");
        AutomationProperties.SetName(AddButton, AddButtonText.Text);
        UndoButton.Content = Ui.T("today.undo");
        AutomationProperties.SetName(UndoButton, Ui.T("today.undo"));
        AddButton.Visibility = ViewModel.ShowArchived ? Visibility.Collapsed : Visibility.Visible;
        Extras.Visibility = ViewModel.ShowArchived ? Visibility.Collapsed : Visibility.Visible;
        List.CanReorderItems = ViewModel.CanReorder && string.IsNullOrWhiteSpace(_toolbar.SelectedTag);

        _summary.Refresh();
        _toolbar.Refresh();
    }

    /// <summary>Hai khối Bento dưới lưới thẻ: Routine (theo hôm nay từ IDayProvider) và Thử thách đang mở.</summary>
    private async Task BuildExtrasAsync()
    {
        if (!_extrasWired)
        {
            _extrasWired = true;
            _routines.Changed += async (_, _) => await ReloadExtrasAsync();
            _challenges.Changed += async (_, _) => await ReloadExtrasAsync();
        }

        await ReloadExtrasAsync();
    }

    private async Task ReloadExtrasAsync()
    {
        try
        {
            var today = App.Host.Get<IDayProvider>().GetToday();
            await _routines.ReloadAsync(today);
            await _challenges.ReloadAsync();
            Extras.Children.Clear();
            Extras.Visibility = ViewModel.ShowArchived ? Visibility.Collapsed : Visibility.Visible;
            Extras.Add(ExtraCard("\uE71B", "routine.title", "habits.routines.hint", "habits.routines.empty", _routines, _routines.HasItems, OnRoutineClick), columns: 2);
            Extras.Add(ExtraCard("\uE7C1", "challenge.title", "habits.challenges.hint", "habits.challenges.empty", _challenges, _challenges.HasItems, OnChallengeClick), columns: 2);
        }
        catch (Exception ex)
        {
            Log(ex, "Nạp routine/thử thách lỗi");
        }
    }

    private static Border ExtraCard(string iconGlyph, string titleKey, string hintKey, string emptyKey, FrameworkElement content, bool hasItems, RoutedEventHandler manage)
    {
        var head = new Grid { ColumnSpacing = 12 };
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        titleRow.Children.Add(new FontIcon
        {
            Glyph = iconGlyph,
            FontSize = 13,
            Foreground = (Brush)Application.Current.Resources["AccentBrandBrush"],
            VerticalAlignment = VerticalAlignment.Center
        });
        titleRow.Children.Add(new TextBlock
        {
            Text = Ui.T(titleKey).ToUpperInvariant(),
            Style = (Style)Application.Current.Resources["SectionHeaderStyle"],
            VerticalAlignment = VerticalAlignment.Center
        });

        var titles = new StackPanel { Spacing = 4 };
        titles.Children.Add(titleRow);
        titles.Children.Add(new TextBlock { Text = Ui.T(hintKey), Style = (Style)Application.Current.Resources["BodySecondaryTextStyle"], TextWrapping = TextWrapping.Wrap });
        head.Children.Add(titles);

        var button = new Button
        {
            Content = Ui.T("habits.manage"),
            Style = (Style)Application.Current.Resources["MonochromePillButton"],
            VerticalAlignment = VerticalAlignment.Top
        };
        AutomationProperties.SetName(button, $"{Ui.T("habits.manage")}: {Ui.T(titleKey)}");
        button.Click += manage;
        Grid.SetColumn(button, 1);
        head.Children.Add(button);

        if (content.Parent is Panel old)
        {
            old.Children.Remove(content);
        }

        var stack = new StackPanel { Spacing = 12 };
        stack.Children.Add(head);
        stack.Children.Add(hasItems ? content : new TextBlock { Text = Ui.T(emptyKey), Style = (Style)Application.Current.Resources["BodySecondaryTextStyle"], TextWrapping = TextWrapping.Wrap });
        return new Border
        {
            Style = (Style)Application.Current.Resources["BentoModuleBorder"],
            Padding = new Thickness(16, 14, 16, 14),
            Child = stack
        };
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(HabitsViewModel.ShowArchived):
                RefreshChrome();
                UpdateContentVisibility(animate: false);
                if (!ViewModel.ShowArchived)
                {
                    _ = Guard(ReloadExtrasAsync);
                }
                break;
            case nameof(HabitsViewModel.IsEmpty):
            case nameof(HabitsViewModel.HasAnyInTab):
                UpdateContentVisibility(animate: false);
                break;
            case nameof(HabitsViewModel.CanReorder):
                List.CanReorderItems = ViewModel.CanReorder && string.IsNullOrWhiteSpace(_toolbar.SelectedTag);
                break;
            case nameof(HabitsViewModel.ActiveCount):
            case nameof(HabitsViewModel.ArchivedCount):
            case nameof(HabitsViewModel.AverageRate30):
            case nameof(HabitsViewModel.BestStreak):
                _summary.Refresh();
                _toolbar.Refresh();
                break;
            case nameof(HabitsViewModel.LastUndo):
                UpdateUndo();
                break;
            case nameof(HabitsViewModel.ErrorMessage):
                ShowError();
                break;
        }
    }

    private void UpdateContentVisibility(bool animate)
    {
        var visibleCount = VisibleItems.Count;
        var isEmpty = visibleCount == 0;
        var showMatrix = _toolbar.IsMatrixView && !isEmpty;

        EmptyPanel.Visibility = isEmpty ? Visibility.Visible : Visibility.Collapsed;
        if (isEmpty)
        {
            var isFiltered = ViewModel.HasAnyInTab || !string.IsNullOrWhiteSpace(_toolbar.SelectedTag);
            EmptyText.Text = isFiltered
                ? Ui.T("habits.filter.empty")
                : Ui.T(ViewModel.ShowArchived ? "habits.empty.archived" : "habits.empty");

            if (isFiltered)
            {
                var clearLabel = Ui.Loc.Language == "vi" ? "Xóa bộ lọc" : "Clear filters";
                EmptyPrimaryCta.Content = clearLabel;
                AutomationProperties.SetName(EmptyPrimaryCta, clearLabel);
                EmptySecondaryCta.Visibility = Visibility.Collapsed;
            }
            else if (ViewModel.ShowArchived)
            {
                var activeLabel = Ui.T("habits.filter.active");
                EmptyPrimaryCta.Content = activeLabel;
                AutomationProperties.SetName(EmptyPrimaryCta, activeLabel);
                EmptySecondaryCta.Visibility = Visibility.Collapsed;
            }
            else
            {
                var addLabel = "+ " + Ui.T("habits.add");
                EmptyPrimaryCta.Content = addLabel;
                AutomationProperties.SetName(EmptyPrimaryCta, Ui.T("habits.add"));
                EmptySecondaryCta.Content = Ui.T("packs.title");
                AutomationProperties.SetName(EmptySecondaryCta, Ui.T("packs.title"));
                EmptySecondaryCta.Visibility = Visibility.Visible;
            }
        }

        List.Visibility = isEmpty || showMatrix ? Visibility.Collapsed : Visibility.Visible;
        MatrixContainer.Visibility = showMatrix ? Visibility.Visible : Visibility.Collapsed;

        if (showMatrix)
        {
            _matrix.Refresh();
            if (animate)
            {
                Motion.Enter(MatrixContainer);
            }
        }
        else if (animate && !isEmpty)
        {
            Motion.Enter(List);
        }
    }

    internal async Task SetMatrixViewForSmokeAsync(bool enabled)
    {
        _toolbar.IsMatrixView = enabled;
        await ViewModel.LoadAsync();
        ApplyTagFilterToList();
        UpdateContentVisibility(animate: false);
        if (enabled)
        {
            await _matrix.RefreshAsync();
        }
    }

    internal int MatrixRowCountForSmoke => _matrix.RowCount;

    private void UpdateUndo()
    {
        _undoTimer.Stop();

        if (ViewModel.LastUndo is { } undo)
        {
            var key = undo.Kind == HabitsUndoKind.Archived ? "habits.undo.archived" : "habits.undo.deleted";
            UndoBar.Message = Ui.Loc.Format(key, undo.HabitName);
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
        var code = ViewModel.ErrorMessage;
        if (string.IsNullOrEmpty(code))
        {
            ErrorBar.IsOpen = false;
            return;
        }

        ErrorBar.Message = code switch
        {
            "limit.habits" or "plan.readonly" or "area.err.limit" => Ui.T(code),
            _ => Ui.T("error.generic")
        };
        ErrorBar.IsOpen = true;
    }

    private async void OnAddClick(object sender, RoutedEventArgs e) =>
        await Guard(async () =>
        {
            if (await HabitEditorDialog.ShowAsync(XamlRoot) is not null)
            {
                await ViewModel.LoadAsync();
            }
        });

    private async void OnChallengeClick(object sender, RoutedEventArgs e) =>
        await Guard(async () =>
        {
            await ChallengeDialog.ShowAsync(XamlRoot);
            await ViewModel.LoadAsync();
            await ReloadExtrasAsync();
        });

    private async void OnRoutineClick(object sender, RoutedEventArgs e) =>
        await Guard(async () =>
        {
            await RoutineManagerDialog.ShowAsync(XamlRoot);
            await ViewModel.LoadAsync();
            await ReloadExtrasAsync();
        });

    private async void OnCardAction(object? sender, CardActionEventArgs e) =>
        await Guard(async () =>
        {
            switch (e.Action)
            {
                case CardAction.Open:
                    Frame.Navigate(typeof(HabitDetailPage), e.Item.Id);
                    break;
                case CardAction.Edit:
                    if (await HabitEditorDialog.ShowAsync(XamlRoot, e.Item.Habit) is not null)
                    {
                        await ViewModel.LoadAsync();
                    }
                    break;
                case CardAction.Duplicate:
                    await ViewModel.DuplicateAsync(e.Item, Ui.T("habits.duplicate.suffix"));
                    break;
                case CardAction.AssignArea:
                    await ViewModel.AssignAreaAsync(e.Item, e.AreaId);
                    break;
                case CardAction.MoveUp:
                    await ViewModel.MoveByAsync(e.Item, -1);
                    break;
                case CardAction.MoveDown:
                    await ViewModel.MoveByAsync(e.Item, 1);
                    break;
                case CardAction.Archive:
                    await ViewModel.ArchiveAsync(e.Item);
                    break;
                case CardAction.Unarchive:
                    await ViewModel.UnarchiveAsync(e.Item);
                    break;
                case CardAction.Delete:
                    var confirm = new ContentDialog
                    {
                        XamlRoot = XamlRoot,
                        Title = Ui.T("habits.delete.title"),
                        Content = new TextBlock { Text = Ui.Loc.Format("habits.delete.body", e.Item.Name), TextWrapping = TextWrapping.Wrap },
                        PrimaryButtonText = Ui.T("habits.delete.confirm"),
                        CloseButtonText = Ui.T("common.cancel"),
                        DefaultButton = ContentDialogButton.Close
                    };
                    if (await confirm.ShowAsync() == ContentDialogResult.Primary)
                    {
                        await ViewModel.DeleteAsync(e.Item);
                    }
                    break;
            }
        });

    private async void OnUndoClick(object sender, RoutedEventArgs e) =>
        await Guard(async () =>
        {
            _undoTimer.Stop();
            await ViewModel.UndoLastAsync();
        });

    /// <summary>Kéo-thả xong: danh sách đã được GridView đổi chỗ; ghi vị trí mới (một dòng nhờ fractional index).</summary>
    private async void OnDragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args) =>
        await Guard(async () =>
        {
            if (!ViewModel.CanReorder || !string.IsNullOrWhiteSpace(_toolbar.SelectedTag))
            {
                return;
            }

            if (args.Items.FirstOrDefault() is HabitListItem item)
            {
                var index = ViewModel.Items.IndexOf(item);
                if (index >= 0)
                {
                    await ViewModel.MoveAsync(item, index);
                }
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
            Log(ex, "Thao tác trên trang Thói quen lỗi");
        }
    }

    private static void Log(Exception ex, string message) =>
        App.Host.Get<IAppLogger>().Error(message, ex);
}
