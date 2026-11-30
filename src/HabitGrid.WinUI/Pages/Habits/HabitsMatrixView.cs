using HabitGrid.Core.Domain;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Controls;
using HabitGrid.WinUI.Controls.Studio;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace HabitGrid.WinUI.Pages.Habits;

/// <summary>
/// Bảng ma trận Sticky-Name (Graphite Teal):
/// - Cột tên thói quen cố định bên trái (pinned) + nút menu Lưu trữ / Khôi phục / Sửa
/// - Khu vực ô ngày cuộn ngang trên nền đặc #1D2A44 (synced row heights)
/// - Cột tổng kết cố định bên phải: Streak, Momentum, %
/// - Hỗ trợ Inline Cell Notes (dot + right-click / Ctrl+click flyout), Zoom Density, Tag Filter
/// </summary>
public sealed class HabitsMatrixView : UserControl
{
    private readonly HabitsViewModel _vm;
    private readonly StackPanel _pinnedRows = new() { Spacing = 0 };
    private readonly StackPanel _dayRows = new() { Spacing = 0 };
    private readonly StackPanel _metricRows = new() { Spacing = 0 };
    private readonly StackPanel _container = new() { Spacing = 10 };
    private readonly Slider _zoomSlider;
    private readonly TextBlock _zoomLabel;
    private readonly TextBlock _legendText;
    private readonly ScrollViewer _scroll;
    private readonly Border _matrixFrame;
    private Dictionary<(Guid HabitId, DateOnly Day), string> _notes = [];
    private int _noteLoadVersion;
    private string? _tagFilter;

    public HabitsMatrixView(HabitsViewModel vm)
    {
        _vm = vm;
        IsTabStop = false;

        // Top Matrix Bar: Legend + Zoom Density Slider
        var topBar = new Grid { ColumnSpacing = 12 };
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _legendText = new TextBlock
        {
            Text = "● Done   ◐ Partial   ╱ Skip   🟡 Note (right-click)",
            FontSize = 11.5,
            Foreground = (Brush)Application.Current.Resources["TextMutedBrush"],
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        topBar.Children.Add(_legendText);

        var zoomBar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        _zoomLabel = new TextBlock
        {
            FontSize = 12,
            Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"],
            VerticalAlignment = VerticalAlignment.Center
        };
        _zoomSlider = new Slider
        {
            Minimum = 0,
            Maximum = 2,
            StepFrequency = 1,
            Value = (int)vm.MatrixDensity,
            Width = 116,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(_zoomSlider, Ui.T("matrix.density"));
        _zoomSlider.ValueChanged += async (_, e) =>
        {
            var density = (MatrixDensity)(int)Math.Clamp(Math.Round(e.NewValue), 0, 2);
            if (_vm.MatrixDensity != density)
            {
                await _vm.SetMatrixDensityAsync(density);
                Refresh();
            }
        };
        zoomBar.Children.Add(_zoomLabel);
        zoomBar.Children.Add(_zoomSlider);
        Grid.SetColumn(zoomBar, 1);
        topBar.Children.Add(zoomBar);

        _scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollMode = ScrollMode.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollMode = ScrollMode.Disabled,
            Content = _dayRows
        };

        var splitGrid = new Grid { ColumnSpacing = 0 };
        splitGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(216) });
        splitGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        splitGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var leftPane = new Border
        {
            BorderBrush = (Brush)Application.Current.Resources["StrokeSubtleBrush"],
            BorderThickness = new Thickness(0, 0, 1, 0),
            Padding = new Thickness(0, 0, 8, 0),
            Child = _pinnedRows
        };
        Grid.SetColumn(leftPane, 0);
        splitGrid.Children.Add(leftPane);

        Grid.SetColumn(_scroll, 1);
        splitGrid.Children.Add(_scroll);

        var rightPane = new Border
        {
            BorderBrush = (Brush)Application.Current.Resources["StrokeSubtleBrush"],
            BorderThickness = new Thickness(1, 0, 0, 0),
            Padding = new Thickness(8, 0, 0, 0),
            Child = _metricRows
        };
        Grid.SetColumn(rightPane, 2);
        splitGrid.Children.Add(rightPane);

        _matrixFrame = new Border
        {
            CornerRadius = new CornerRadius(18),
            BorderBrush = (Brush)Application.Current.Resources["StrokeSubtleBrush"],
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 12, 14, 12),
            Child = splitGrid
        };

        _container.Children.Add(topBar);
        _container.Children.Add(_matrixFrame);

        Content = _container;
    }

    public int RowCount => _pinnedRows.Children.Count;

    public string? TagFilter
    {
        get => _tagFilter;
        set
        {
            _tagFilter = string.IsNullOrWhiteSpace(value) ? null : value;
            RenderRows();
        }
    }

    public event EventHandler<HabitListItem>? OpenHabitRequested;

    public event EventHandler<CardActionEventArgs>? ActionRequested;

    public void Refresh()
    {
        RenderRows();
        ScrollToLatest();
        _ = RefreshNotesAsync();
    }

    public async Task RefreshAsync()
    {
        await LoadNotesAsync();
        RenderRows();
        ScrollToLatest();
    }

    private void ScrollToLatest()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            _scroll.UpdateLayout();
            if (_scroll.ScrollableWidth > 0)
            {
                _scroll.ChangeView(_scroll.ScrollableWidth, null, null, disableAnimation: true);
            }
        });
    }

    private async Task RefreshNotesAsync()
    {
        var version = Interlocked.Increment(ref _noteLoadVersion);
        var ids = _vm.Items.Select(i => i.Id).ToList();
        if (ids.Count == 0)
        {
            return;
        }

        try
        {
            var latest = await MatrixCellNoteFlyout.LoadNotesMapAsync(App.Host.Get<IDayLogRepository>(), ids);
            if (version != Volatile.Read(ref _noteLoadVersion))
            {
                return;
            }

            if (!MatrixCellNoteFlyout.NotesEqual(_notes, latest))
            {
                _notes = latest;
                DispatcherQueue.TryEnqueue(RenderRows);
            }
        }
        catch
        {
            // Keep existing render if background note fetch fails
        }
    }

    private async Task LoadNotesAsync()
    {
        var ids = _vm.Items.Select(i => i.Id).ToList();
        _notes = await MatrixCellNoteFlyout.LoadNotesMapAsync(App.Host.Get<IDayLogRepository>(), ids);
    }

    private IReadOnlyList<HabitListItem> VisibleItems()
    {
        if (string.IsNullOrWhiteSpace(_tagFilter))
        {
            return _vm.Items;
        }

        return _vm.Items
            .Where(i => i.Habit.Tags.Any(t => string.Equals(t, _tagFilter, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    private void RenderRows()
    {
        _pinnedRows.Children.Clear();
        _dayRows.Children.Clear();
        _metricRows.Children.Clear();

        var isDark = App.Host.Get<ThemeService>().Palette.IsDark;
        _matrixFrame.Background = isDark
            ? Ui.Brush("#1D2A44")
            : (Brush)Application.Current.Resources["Surface1Brush"];

        _zoomLabel.Text = Ui.T("matrix.density") + ": " + _vm.MatrixDensity switch
        {
            MatrixDensity.Compact => Ui.T("matrix.density.compact"),
            MatrixDensity.Comfortable => Ui.T("matrix.density.comfortable"),
            _ => Ui.T("matrix.density.medium")
        };
        if ((int)_zoomSlider.Value != (int)_vm.MatrixDensity)
        {
            _zoomSlider.Value = (int)_vm.MatrixDensity;
        }

        var items = VisibleItems();
        if (items.Count == 0)
        {
            return;
        }

        var today = _vm.Today;
        var days = _vm.MatrixDays;
        var cellSize = _vm.MatrixDensity switch
        {
            MatrixDensity.Compact => 22.0,
            MatrixDensity.Comfortable => 38.0,
            _ => 30.0
        };
        var cellColWidth = new GridLength(cellSize + 5);
        const double headerHeight = 46.0;
        var rowHeight = Math.Max(44.0, cellSize + 14.0);

        var emptyBrush = (Brush)Application.Current.Resources["HeatEmptyBrush"];
        var borderSubtle = (Brush)Application.Current.Resources["StrokeSubtleBrush"];
        var accentBrush = (Brush)Application.Current.Resources["AccentBrandBrush"];
        var onAccentBrush = (Brush)Application.Current.Resources["OnAccentBrush"];
        var privacy = App.Host.Get<Services.PrivacyLockService>();

        // 1. Synced Header Row (Height = headerHeight across all 3 columns)
        var leftHead = new Grid { Height = headerHeight };
        leftHead.Children.Add(new TextBlock
        {
            Text = Ui.T("habits.title").ToUpperInvariant(),
            Style = (Style)Application.Current.Resources["SectionHeaderStyle"],
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(4, 0, 0, 10)
        });
        _pinnedRows.Children.Add(WrapRowBorder(leftHead, headerHeight, borderSubtle));

        var dayHead = new Grid { Height = headerHeight, ColumnSpacing = 4, Padding = new Thickness(8, 0, 8, 8) };
        for (var i = 0; i < days; i++)
        {
            dayHead.ColumnDefinitions.Add(new ColumnDefinition { Width = cellColWidth });
            var d = today.AddDays(-(days - 1 - i));
            var isToday = d == today;
            var colHead = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Spacing = 1 };
            colHead.Children.Add(new TextBlock
            {
                Text = DayShort(d.DayOfWeek),
                FontSize = 10,
                FontWeight = isToday ? FontWeights.Bold : FontWeights.Normal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = isToday ? onAccentBrush : (Brush)Application.Current.Resources["TextMutedBrush"]
            });
            var dayNum = new TextBlock
            {
                Text = d.Day.ToString(Ui.CurrentCulture),
                FontSize = 11,
                FontWeight = isToday ? FontWeights.Bold : FontWeights.Normal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = isToday ? onAccentBrush : (Brush)Application.Current.Resources["TextSecondaryBrush"]
            };
            Typography.SetNumeralAlignment(dayNum, FontNumeralAlignment.Tabular);
            colHead.Children.Add(dayNum);

            FrameworkElement headVisual = isToday
                ? new Border
                {
                    Background = accentBrush,
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(5, 2, 5, 2),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Child = colHead
                }
                : colHead;

            Grid.SetColumn(headVisual, i);
            dayHead.Children.Add(headVisual);
        }
        _dayRows.Children.Add(WrapRowBorder(dayHead, headerHeight, borderSubtle));

        var metricHead = new Grid { Height = headerHeight, ColumnSpacing = 4, Padding = new Thickness(0, 0, 0, 10) };
        AddRightHeader(metricHead, 0, 50, Ui.T("habits.matrix.streak"));
        AddRightHeader(metricHead, 1, 40, "⚡");
        AddRightHeader(metricHead, 2, 44, "%");
        _metricRows.Children.Add(WrapRowBorder(metricHead, headerHeight, borderSubtle));

        // 2. Synced Data Rows (Height = rowHeight across all 3 columns)
        foreach (var item in items)
        {
            var capturedItem = item;
            var displayName = privacy.FormatHabitName(item.Name, item.Habit.IsDiscreet);
            var rowOpacity = item.IsArchived ? 0.65 : item.IsReadOnly ? 0.55 : 1.0;

            // Left Pinned Habit Name + Menu
            var leftRow = new Grid { Height = rowHeight, ColumnSpacing = 4, Opacity = rowOpacity };
            leftRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            leftRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var nameStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            nameStack.Children.Add(HabitCollectionCard.CreateIconBadge(item.Icon, item.ColorHue, size: 22, fontSize: 11, habitName: item.Name));
            nameStack.Children.Add(new TextBlock
            {
                Text = displayName,
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 144,
                Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"]
            });

            var nameBtn = new Button
            {
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(2, 2, 4, 2),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Content = nameStack
            };
            AutomationProperties.SetName(nameBtn, $"{Ui.T("habits.open")}: {item.Name}");
            nameBtn.Click += (_, _) => OpenHabitRequested?.Invoke(this, capturedItem);
            leftRow.Children.Add(nameBtn);

            var menuBtn = new Button
            {
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(5, 4, 5, 4),
                MinWidth = 24,
                MinHeight = 24,
                VerticalAlignment = VerticalAlignment.Center,
                Content = new FontIcon
                {
                    Glyph = "\uE712",
                    FontSize = 12,
                    Foreground = (Brush)Application.Current.Resources["TextMutedBrush"]
                }
            };
            AutomationProperties.SetName(menuBtn, $"{Ui.T("habits.edit")}: {item.Name}");
            var flyout = new MenuFlyout();
            flyout.Opening += (_, _) => PopulateRowMenu(flyout, capturedItem);
            menuBtn.Flyout = flyout;
            Grid.SetColumn(menuBtn, 1);
            leftRow.Children.Add(menuBtn);

            _pinnedRows.Children.Add(WrapRowBorder(leftRow, rowHeight, borderSubtle));

            // Middle Horizontally Scrollable Day Cells
            var dayRow = new Grid { Height = rowHeight, ColumnSpacing = 4, Padding = new Thickness(8, 0, 8, 0), Opacity = rowOpacity };
            var cells = item.MatrixCells;
            var consecutive = 0;

            for (var i = 0; i < cells.Count; i++)
            {
                dayRow.ColumnDefinitions.Add(new ColumnDefinition { Width = cellColWidth });
                var cell = cells[i];
                var isToday = cell.Day == today;
                if (cell.Status == DayStatus.Done) consecutive++;
                else if (cell.Status == DayStatus.None) consecutive = 0;

                byte alpha = cell.Status switch
                {
                    DayStatus.Done => (byte)Math.Min(255, 165 + consecutive * 18),
                    DayStatus.Partial => 120,
                    DayStatus.Frozen => 170,
                    DayStatus.Skipped => 70,
                    _ => 0
                };

                var bg = cell.Status switch
                {
                    DayStatus.Done => Ui.BrushWithAlpha(item.ColorHue, alpha),
                    DayStatus.Partial => Ui.BrushWithAlpha(item.ColorHue, 120),
                    DayStatus.Frozen => Ui.BrushWithAlpha("#38BDF8", 170),
                    DayStatus.Skipped => CreateHatchedSkipBrush(),
                    _ => emptyBrush
                };

                _notes.TryGetValue((capturedItem.Id, cell.Day), out var cellNote);
                var btn = new Button
                {
                    Width = cellSize,
                    Height = cellSize,
                    MinWidth = 0,
                    MinHeight = 0,
                    Padding = new Thickness(0),
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    CornerRadius = new CornerRadius(cellSize >= 34 ? 8 : 5),
                    Background = bg,
                    BorderBrush = isToday ? accentBrush : new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                    BorderThickness = new Thickness(isToday ? 1.5 : 0),
                    IsEnabled = !item.IsReadOnly && !item.IsArchived && cell.Day <= today,
                    Content = MatrixCellNoteFlyout.BuildCellContent(cell.Status == DayStatus.Skipped, cellNote, cellSize)
                };
                var targetDay = cell.Day;
                MatrixCellNoteFlyout.AttachCellInteractions(
                    btn,
                    capturedItem.Id,
                    displayName,
                    targetDay,
                    cellNote,
                    async () =>
                    {
                        await _vm.ToggleMatrixDayAsync(capturedItem, targetDay);
                        await RefreshAsync();
                    },
                    async () => await RefreshAsync());
                Grid.SetColumn(btn, i);
                dayRow.Children.Add(btn);
            }
            _dayRows.Children.Add(WrapRowBorder(dayRow, rowHeight, borderSubtle));

            // Right Pinned Summary Metrics (Streak, Momentum, Rate %)
            var metricRow = new Grid { Height = rowHeight, ColumnSpacing = 4, Opacity = rowOpacity };
            AddRightMetric(metricRow, 0, 50, item.Streak > 0 ? $"🔥{item.Streak}" : "—", "TextPrimaryBrush");
            AddRightMetric(metricRow, 1, 40, $"{item.MomentumScore}", "AccentBrandBrush");
            AddRightMetric(metricRow, 2, 44, item.Rate30.HasValue ? $"{item.Rate30}%" : "—", "TextSecondaryBrush");
            _metricRows.Children.Add(WrapRowBorder(metricRow, rowHeight, borderSubtle));
        }
    }

    private void PopulateRowMenu(MenuFlyout menu, HabitListItem item)
    {
        menu.Items.Clear();

        void AddItem(string key, string glyph, CardAction action)
        {
            var entry = new MenuFlyoutItem { Text = Ui.T(key), Icon = new FontIcon { Glyph = glyph } };
            entry.Click += (_, _) => ActionRequested?.Invoke(this, new CardActionEventArgs(item, action));
            menu.Items.Add(entry);
        }

        AddItem("habits.open", "\uE8A7", CardAction.Open);
        AddItem("habits.edit", "\uE70F", CardAction.Edit);
        if (item.IsArchived)
        {
            AddItem("habits.unarchive", "\uE7B7", CardAction.Unarchive);
        }
        else
        {
            AddItem("habits.archive", "\uE7B8", CardAction.Archive);
        }
    }

    private static Border WrapRowBorder(UIElement child, double height, Brush borderBrush) => new()
    {
        Height = height,
        BorderBrush = borderBrush,
        BorderThickness = new Thickness(0, 0, 0, 1),
        Child = child
    };

    private static void AddRightHeader(Grid header, int col, double width, string text)
    {
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
        var tb = new TextBlock
        {
            Text = text.ToUpperInvariant(),
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            CharacterSpacing = 60,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Foreground = (Brush)Application.Current.Resources["TextMutedBrush"]
        };
        Grid.SetColumn(tb, col);
        header.Children.Add(tb);
    }

    private static void AddRightMetric(Grid row, int col, double width, string text, string brushKey)
    {
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
        var tb = new TextBlock
        {
            Text = text,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = (Brush)Application.Current.Resources[brushKey]
        };
        Typography.SetNumeralAlignment(tb, FontNumeralAlignment.Tabular);
        Grid.SetColumn(tb, col);
        row.Children.Add(tb);
    }

    private static Brush CreateHatchedSkipBrush() => new LinearGradientBrush
    {
        StartPoint = new Windows.Foundation.Point(0, 0),
        EndPoint = new Windows.Foundation.Point(1, 1),
        GradientStops =
        {
            new GradientStop { Color = Windows.UI.Color.FromArgb(40, 148, 163, 184), Offset = 0.0 },
            new GradientStop { Color = Windows.UI.Color.FromArgb(95, 148, 163, 184), Offset = 0.48 },
            new GradientStop { Color = Windows.UI.Color.FromArgb(40, 148, 163, 184), Offset = 0.52 },
            new GradientStop { Color = Windows.UI.Color.FromArgb(95, 148, 163, 184), Offset = 1.0 }
        }
    };

    private static string DayShort(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => Ui.T("day.mon"),
        DayOfWeek.Tuesday => Ui.T("day.tue"),
        DayOfWeek.Wednesday => Ui.T("day.wed"),
        DayOfWeek.Thursday => Ui.T("day.thu"),
        DayOfWeek.Friday => Ui.T("day.fri"),
        DayOfWeek.Saturday => Ui.T("day.sat"),
        _ => Ui.T("day.sun")
    };
}
