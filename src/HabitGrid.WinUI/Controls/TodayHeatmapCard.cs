using HabitGrid.Core.Domain;
using HabitGrid.Presentation.Services;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HabitGrid.WinUI.Controls;

/// <summary>
/// Heatmap kiểu GitHub contributions (12–16 tuần) ngay dưới lưới thẻ trang Hôm nay:
/// thang màu gradient tím–hồng, hover hiện ngày &amp; số habit xong, dropdown lọc theo từng habit hoặc tất cả.
/// </summary>
public sealed class TodayHeatmapCard : UserControl
{
    private readonly TextBlock _title = new();
    private readonly TextBlock _summary = new();
    private readonly ComboBox _filterBox = new();
    private readonly Grid _gridHost = new();
    private readonly TextBlock _lessText = new();
    private readonly TextBlock _moreText = new();
    private bool _suppressFilter;
    private int _currentWeeks = 16;

    // Obsidian Carbon Emerald/Teal intensity ramp (Dark & Light)
    private static readonly SolidColorBrush FutureBrushDark = new(Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush FutureBrushLight = new(Color.FromArgb(0x0D, 0x18, 0x18, 0x1B));
    private static readonly SolidColorBrush[] DarkLevelBrushes =
    [
        new(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)), // 0%
        new(Color.FromArgb(0xFF, 0x06, 0x4E, 0x3B)), // 1–25% deep pine
        new(Color.FromArgb(0xFF, 0x04, 0x78, 0x57)), // 26–50% emerald mid
        new(Color.FromArgb(0xFF, 0x10, 0xB9, 0x81)), // 51–75% emerald bright
        new(Color.FromArgb(0xFF, 0x34, 0xD3, 0x99))  // 76–100% mint glow
    ];
    private static readonly SolidColorBrush[] LightLevelBrushes =
    [
        new(Color.FromArgb(0x16, 0x18, 0x18, 0x1B)), // 0%
        new(Color.FromArgb(0xFF, 0xA7, 0xF3, 0xD0)), // 1–25%
        new(Color.FromArgb(0xFF, 0x34, 0xD3, 0x99)), // 26–50%
        new(Color.FromArgb(0xFF, 0x10, 0xB9, 0x81)), // 51–75%
        new(Color.FromArgb(0xFF, 0x04, 0x78, 0x57))  // 76–100%
    ];
    private readonly List<Border> _legendCells = [];

    private static bool IsDarkPalette => App.Host.Get<ThemeService>().Palette.IsDark;
    private static SolidColorBrush[] ActiveBrushes => IsDarkPalette ? DarkLevelBrushes : LightLevelBrushes;
    private static SolidColorBrush ActiveFutureBrush => IsDarkPalette ? FutureBrushDark : FutureBrushLight;

    public event EventHandler<Guid?>? FilterChanged;

    public Guid? SelectedHabitId { get; private set; }

    public int PreferredWeeks => _currentWeeks;

    public TodayHeatmapCard()
    {
        var root = new Border
        {
            Style = (Style)Application.Current.Resources["BentoModuleBorder"],
            Padding = new Thickness(14, 12, 14, 12)
        };

        var stack = new StackPanel { Spacing = 10 };

        // Header: compact title + constrained dropdown so right 304px column never clips
        var header = new Grid { ColumnSpacing = 8 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleCol = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        _title.FontSize = 13;
        _title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        _title.TextTrimming = TextTrimming.CharacterEllipsis;
        _title.Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"];
        _summary.FontSize = 11;
        _summary.TextTrimming = TextTrimming.CharacterEllipsis;
        _summary.Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"];
        titleCol.Children.Add(_title);
        titleCol.Children.Add(_summary);
        header.Children.Add(titleCol);

        _filterBox.MinWidth = 92;
        _filterBox.MaxWidth = 108;
        _filterBox.FontSize = 11.5;
        _filterBox.Padding = new Thickness(8, 4, 8, 4);
        _filterBox.CornerRadius = new CornerRadius(10);
        _filterBox.VerticalAlignment = VerticalAlignment.Center;
        _filterBox.SelectionChanged += OnFilterSelectionChanged;
        Grid.SetColumn(_filterBox, 1);
        header.Children.Add(_filterBox);
        stack.Children.Add(header);

        // Vùng lưới ô heatmap
        _gridHost.HorizontalAlignment = HorizontalAlignment.Stretch;
        stack.Children.Add(_gridHost);

        // Footer: chú thích Ít ... Nhiều
        var legend = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        _lessText.FontSize = 10.5;
        _lessText.Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"];
        legend.Children.Add(_lessText);

        var brushes = ActiveBrushes;
        for (var i = 0; i < brushes.Length; i++)
        {
            var cell = new Border
            {
                Width = 10,
                Height = 10,
                CornerRadius = new CornerRadius(3),
                Background = brushes[i]
            };
            _legendCells.Add(cell);
            legend.Children.Add(cell);
        }

        _moreText.FontSize = 10.5;
        _moreText.Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"];
        legend.Children.Add(_moreText);
        stack.Children.Add(legend);

        root.Child = stack;
        Content = root;

        SizeChanged += (_, e) =>
        {
            var nextWeeks = e.NewSize.Width > 0 && e.NewSize.Width < 540 ? 12 : 16;
            if (nextWeeks != _currentWeeks)
            {
                _currentWeeks = nextWeeks;
                FilterChanged?.Invoke(this, SelectedHabitId);
            }
        };

        RefreshLabels();
    }

    public void RefreshLabels()
    {
        _title.Text = "🔥 " + Ui.T("today.heatmap.title");
        _lessText.Text = Ui.T("calendar.legend.less");
        _moreText.Text = Ui.T("calendar.legend.more");
        AutomationProperties.SetName(_filterBox, Ui.T("today.heatmap.filter"));
    }

    public void SetHabits(IReadOnlyList<Habit> habits)
    {
        _suppressFilter = true;
        try
        {
            _filterBox.Items.Clear();
            _filterBox.Items.Add(new ComboBoxItem
            {
                Content = Ui.T("today.heatmap.all"),
                Tag = null
            });

            var selectedIndex = 0;
            var idx = 1;
            foreach (var h in habits.Where(h => h.IsActive))
            {
                _filterBox.Items.Add(new ComboBoxItem
                {
                    Content = $"{h.Icon.Value} {h.Name}",
                    Tag = h.Id
                });
                if (SelectedHabitId == h.Id)
                {
                    selectedIndex = idx;
                }

                idx++;
            }

            if (selectedIndex == 0)
            {
                SelectedHabitId = null;
            }

            _filterBox.SelectedIndex = selectedIndex;
        }
        finally
        {
            _suppressFilter = false;
        }
    }

    public void Render(TodayHeatmapGrid data)
    {
        RefreshLabels();
        _summary.Text = Ui.Loc.Format("today.heatmap.summary", data.Weeks, data.TotalDone);

        _gridHost.Children.Clear();
        _gridHost.ColumnDefinitions.Clear();
        _gridHost.RowDefinitions.Clear();

        // Cột 0: nhãn thứ (T2/T4/T6), cột 1..Weeks: các tuần
        _gridHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
        for (var w = 0; w < data.Weeks; w++)
        {
            _gridHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        // Hàng 0: nhãn tháng; hàng 1..7: Thứ 2..Chủ nhật
        _gridHost.RowDefinitions.Add(new RowDefinition { Height = new GridLength(18) });
        for (var r = 0; r < 7; r++)
        {
            _gridHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        // Nhãn thứ gọn (Mon, Wed, Fri)
        string[] dayLabels = [Ui.T("day.mon"), "", Ui.T("day.wed"), "", Ui.T("day.fri"), "", ""];
        for (var r = 0; r < 7; r++)
        {
            if (string.IsNullOrEmpty(dayLabels[r])) continue;
            var lbl = new TextBlock
            {
                Text = dayLabels[r],
                FontSize = 10,
                Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"],
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0)
            };
            Grid.SetRow(lbl, r + 1);
            Grid.SetColumn(lbl, 0);
            _gridHost.Children.Add(lbl);
        }

        var lastMonth = -1;
        for (var w = 0; w < data.Weeks; w++)
        {
            var weekStart = data.StartDate.AddDays(w * 7);
            if (weekStart.Month != lastMonth)
            {
                lastMonth = weekStart.Month;
                var mLbl = new TextBlock
                {
                    Text = weekStart.ToString("MMM", System.Globalization.CultureInfo.CurrentUICulture),
                    FontSize = 10,
                    Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"],
                    Margin = new Thickness(1, 0, 0, 2)
                };
                Grid.SetRow(mLbl, 0);
                Grid.SetColumn(mLbl, w + 1);
                Grid.SetColumnSpan(mLbl, Math.Min(3, data.Weeks - w));
                _gridHost.Children.Add(mLbl);
            }

            for (var d = 0; d < 7; d++)
            {
                var idx = w * 7 + d;
                if (idx >= data.Cells.Count) continue;
                var cell = data.Cells[idx];

                var brushes = ActiveBrushes;
                for (var li = 0; li < _legendCells.Count && li < brushes.Length; li++)
                {
                    _legendCells[li].Background = brushes[li];
                }

                var rect = new Border
                {
                    Height = 13,
                    Margin = new Thickness(1.5),
                    CornerRadius = new CornerRadius(3),
                    Background = cell.IsFuture ? ActiveFutureBrush : brushes[Math.Clamp(cell.Level, 0, 4)]
                };

                var dateStr = cell.Day.ToString("ddd, d MMM", System.Globalization.CultureInfo.CurrentUICulture);
                var tip = cell.IsFuture
                    ? dateStr
                    : data.FilterHabitId is not null
                        ? $"{dateStr} · {(cell.Done > 0 ? Ui.T("history.status.done") : Ui.T("history.status.missed"))}"
                        : Ui.Loc.Format("today.heatmap.tooltip", dateStr, cell.Done, cell.Total);
                ToolTipService.SetToolTip(rect, tip);

                Grid.SetRow(rect, d + 1);
                Grid.SetColumn(rect, w + 1);
                _gridHost.Children.Add(rect);
            }
        }
    }

    private void OnFilterSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressFilter) return;
        if (_filterBox.SelectedItem is ComboBoxItem item)
        {
            SelectedHabitId = item.Tag as Guid?;
            FilterChanged?.Invoke(this, SelectedHabitId);
        }
    }
}
