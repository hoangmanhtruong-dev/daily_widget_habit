using HabitGrid.Core.Domain;
using HabitGrid.Presentation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace HabitGrid.WinUI.Controls;

/// <summary>
/// Smart Navigation Sidebar v5.0: thu gọn (68px) hoặc mở rộng (228px kèm nhãn chữ + cây lọc nhanh Khung giờ, Areas, Routines).
/// </summary>
public sealed class IconRail : UserControl
{
    public const double CompactWidth = 68;
    public const double ExpandedWidth = 228;
    private const double ItemSize = 44;

    private readonly Dictionary<string, Button> _buttons = [];
    private readonly Dictionary<string, Border> _fills = [];
    private readonly Dictionary<string, FontIcon> _icons = [];
    private readonly Dictionary<string, TextBlock> _labels = [];
    private readonly Dictionary<string, Grid> _contents = [];

    private Button? _toggleButton;
    private FontIcon? _toggleIcon;
    private TextBlock? _toggleLabel;
    private Grid? _toggleContent;

    private Button? _addButton;
    private TextBlock? _addLabel;
    private Grid? _addContent;

    private ScrollViewer? _smartFiltersScroll;
    private StackPanel? _smartFiltersPanel;

    private string _selected = string.Empty;
    private bool _isExpanded;

    public IconRail()
    {
        Width = CompactWidth;
        IsTabStop = false;
    }

    /// <summary>Người dùng chọn một trang.</summary>
    public event EventHandler<string>? Navigated;

    /// <summary>Bấm nút ＋.</summary>
    public event EventHandler? AddRequested;

    /// <summary>Người dùng bật/tắt chế độ mở rộng thanh điều hướng.</summary>
    public event EventHandler<bool>? ExpandedChanged;

    /// <summary>Lọc nhanh theo khung giờ trên trang Hôm nay (null = tất cả).</summary>
    public event EventHandler<TimeOfDay?>? TimeFilterRequested;

    /// <summary>Lọc nhanh theo Area (null = tất cả).</summary>
    public event EventHandler<Guid?>? AreaFilterRequested;

    /// <summary>Chạy nhanh một Routine ngay từ Sidebar.</summary>
    public event EventHandler<Guid>? RoutineRunRequested;

    public string Selected => _selected;

    public bool IsExpanded => _isExpanded;

    public void Build(IEnumerable<NavItem> main, NavItem settings)
    {
        _buttons.Clear();
        _fills.Clear();
        _icons.Clear();
        _labels.Clear();
        _contents.Clear();

        var grid = new Grid
        {
            Padding = new Thickness(10, 8, 10, 16),
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = new GridLength(1, GridUnitType.Star) },
                new RowDefinition { Height = GridLength.Auto }
            }
        };

        var top = new StackPanel { Spacing = 6 };
        top.Children.Add(CreateToggleButton());

        foreach (var item in main)
        {
            top.Children.Add(CreateItem(item));
        }

        _smartFiltersPanel = new StackPanel { Spacing = 6, Margin = new Thickness(4, 14, 4, 8) };
        _smartFiltersScroll = new ScrollViewer
        {
            Content = _smartFiltersPanel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Visibility = Visibility.Collapsed
        };
        Grid.SetRow(_smartFiltersScroll, 1);

        var bottom = new StackPanel { Spacing = 8, Margin = new Thickness(0, 8, 0, 0) };
        bottom.Children.Add(CreateAddButton());
        bottom.Children.Add(CreateItem(settings));
        Grid.SetRow(bottom, 2);

        grid.Children.Add(top);
        grid.Children.Add(_smartFiltersScroll);
        grid.Children.Add(bottom);
        Content = grid;

        ApplyExpandedVisuals();
        if (!string.IsNullOrEmpty(_selected))
        {
            Select(_selected);
        }
    }

    /// <summary>Cập nhật cây lọc nhanh (Khung giờ, Areas, Routines) hiển thị khi Sidebar mở rộng.</summary>
    public void UpdateSmartFilters(IReadOnlyList<HabitArea> areas, IReadOnlyList<Routine> routines)
    {
        if (_smartFiltersPanel is null)
        {
            return;
        }

        _smartFiltersPanel.Children.Clear();

        // 1. Khung giờ
        _smartFiltersPanel.Children.Add(SectionLabel(Ui.T("group.morning").Split(' ')[0] + " / " + Ui.T("nav.today")));
        var slots = new (string Emoji, string Label, TimeOfDay? Slot)[]
        {
            ("🌅", Ui.T("group.morning"), TimeOfDay.Morning),
            ("☀️", Ui.T("group.afternoon"), TimeOfDay.Afternoon),
            ("🌙", Ui.T("group.evening"), TimeOfDay.Evening),
            ("✨", Ui.T("group.anytime"), TimeOfDay.Anytime)
        };

        foreach (var (emoji, label, slot) in slots)
        {
            _smartFiltersPanel.Children.Add(QuickFilterRow(emoji, label, null, () => TimeFilterRequested?.Invoke(this, slot)));
        }

        // 2. Areas
        if (areas.Count > 0)
        {
            _smartFiltersPanel.Children.Add(SectionLabel(Ui.T("areas.title")));
            foreach (var area in areas.Take(6))
            {
                var id = area.Id;
                _smartFiltersPanel.Children.Add(QuickFilterRow("●", area.Name, area.ColorHex, () => AreaFilterRequested?.Invoke(this, id)));
            }
        }

        // 3. Routines
        if (routines.Count > 0)
        {
            _smartFiltersPanel.Children.Add(SectionLabel(Ui.T("routines.title")));
            foreach (var routine in routines.Take(5))
            {
                var id = routine.Id;
                _smartFiltersPanel.Children.Add(QuickRoutineRow(routine.Name, () => RoutineRunRequested?.Invoke(this, id)));
            }
        }
    }

    public void SetExpanded(bool expanded)
    {
        if (_isExpanded == expanded && Math.Abs(Width - (expanded ? ExpandedWidth : CompactWidth)) < 0.5)
        {
            return;
        }

        _isExpanded = expanded;
        ApplyExpandedVisuals();
    }

    public void Select(string key)
    {
        _selected = key;

        foreach (var (k, fill) in _fills)
        {
            var on = k == key;
            fill.Opacity = on ? 1 : 0;
            var fg = (Brush)Application.Current.Resources[on ? "RailSelectedTextBrush" : "TextSecondaryBrush"];
            _icons[k].Foreground = fg;
            _labels[k].Foreground = fg;
            AutomationProperties.SetItemStatus(_buttons[k], on ? "selected" : string.Empty);
        }
    }

    private static TextBlock SectionLabel(string text) => new()
    {
        Text = text.ToUpperInvariant(),
        FontSize = 10,
        FontWeight = Microsoft.UI.Text.FontWeights.Bold,
        CharacterSpacing = 80,
        Foreground = (Brush)Application.Current.Resources["TextMutedBrush"],
        Margin = new Thickness(8, 8, 4, 2)
    };

    private static Button QuickFilterRow(string leading, string title, string? dotColorHex, Action onClick)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(new TextBlock
        {
            Text = leading,
            FontSize = dotColorHex is not null ? 11 : 13,
            Foreground = dotColorHex is not null ? Ui.Brush(dotColorHex) : (Brush)Application.Current.Resources["TextSecondaryBrush"],
            VerticalAlignment = VerticalAlignment.Center
        });
        row.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 12,
            Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"],
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        });

        var btn = new Button
        {
            Content = row,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(8, 5, 8, 5),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(10)
        };
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private static Button QuickRoutineRow(string title, Action onRun)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        grid.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 12,
            Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"],
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        });

        var play = new TextBlock
        {
            Text = "▶",
            FontSize = 10,
            Foreground = (Brush)Application.Current.Resources["AccentBrandBrush"],
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0)
        };
        Grid.SetColumn(play, 1);
        grid.Children.Add(play);

        var btn = new Button
        {
            Content = grid,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(8, 5, 8, 5),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(10)
        };
        btn.Click += (_, _) => onRun();
        return btn;
    }

    private UIElement CreateToggleButton()
    {
        var icon = new FontIcon
        {
            Glyph = "\uE76C",
            FontSize = 15,
            Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"],
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        var label = new TextBlock
        {
            FontSize = 13,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"],
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Visibility = Visibility.Collapsed
        };

        var content = BuildRowContent(null, icon, label);
        var button = new Button
        {
            Content = content,
            Padding = new Thickness(0),
            Width = ItemSize,
            Height = 36,
            CornerRadius = new CornerRadius(18),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };

        button.Click += (_, _) =>
        {
            _isExpanded = !_isExpanded;
            ApplyExpandedVisuals();
            ExpandedChanged?.Invoke(this, _isExpanded);
        };

        _toggleButton = button;
        _toggleIcon = icon;
        _toggleLabel = label;
        _toggleContent = content;
        return button;
    }

    private UIElement CreateItem(NavItem item)
    {
        var fill = new Border
        {
            CornerRadius = new CornerRadius(ItemSize / 2),
            Background = (Brush)Application.Current.Resources["AccentGradientBrush"],
            Opacity = 0
        };

        var icon = new FontIcon
        {
            Glyph = item.Glyph,
            FontSize = 18,
            Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"],
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        var title = Ui.T(item.TitleKey);
        var label = new TextBlock
        {
            Text = title,
            FontSize = 13,
            FontFamily = (FontFamily)Application.Current.Resources["DisplaySemiBoldFont"],
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"],
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Visibility = Visibility.Collapsed
        };

        var content = BuildRowContent(fill, icon, label);
        var button = new Button
        {
            Content = content,
            Padding = new Thickness(0),
            Width = ItemSize,
            Height = ItemSize,
            CornerRadius = new CornerRadius(ItemSize / 2),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Tag = item.Key
        };

        ToolTipService.SetToolTip(button, title);
        ToolTipService.SetPlacement(button, PlacementMode.Right);
        AutomationProperties.SetName(button, title);
        button.Click += (_, _) =>
        {
            Select(item.Key);
            Navigated?.Invoke(this, item.Key);
        };

        _buttons[item.Key] = button;
        _fills[item.Key] = fill;
        _icons[item.Key] = icon;
        _labels[item.Key] = label;
        _contents[item.Key] = content;
        return button;
    }

    private UIElement CreateAddButton()
    {
        var title = Ui.T("habits.add");
        var icon = new FontIcon
        {
            Glyph = "\uE710",
            FontSize = 20,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        var label = new TextBlock
        {
            Text = title,
            FontSize = 13,
            FontFamily = (FontFamily)Application.Current.Resources["DisplayBoldFont"],
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Visibility = Visibility.Collapsed
        };

        var content = BuildRowContent(null, icon, label);
        var button = new Button
        {
            Style = (Style)Application.Current.Resources["GradientButtonStyle"],
            Width = ItemSize,
            Height = ItemSize,
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = content
        };

        ToolTipService.SetToolTip(button, title);
        ToolTipService.SetPlacement(button, PlacementMode.Right);
        AutomationProperties.SetName(button, title);
        button.Click += (_, _) => AddRequested?.Invoke(this, EventArgs.Empty);

        _addButton = button;
        _addLabel = label;
        _addContent = content;
        return button;
    }

    private static Grid BuildRowContent(Border? fill, FontIcon icon, TextBlock label)
    {
        var grid = new Grid { Height = ItemSize };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ItemSize) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        if (fill is not null)
        {
            Grid.SetColumnSpan(fill, 2);
            grid.Children.Add(fill);
        }

        grid.Children.Add(icon);
        Grid.SetColumn(label, 1);
        label.Margin = new Thickness(2, 0, 12, 0);
        grid.Children.Add(label);
        return grid;
    }

    private void ApplyExpandedVisuals()
    {
        Width = _isExpanded ? ExpandedWidth : CompactWidth;
        var labelVisibility = _isExpanded ? Visibility.Visible : Visibility.Collapsed;

        foreach (var (k, button) in _buttons)
        {
            button.Width = _isExpanded ? double.NaN : ItemSize;
            button.HorizontalAlignment = _isExpanded ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
            _labels[k].Visibility = labelVisibility;
            _contents[k].Width = _isExpanded ? double.NaN : ItemSize;
        }

        if (_smartFiltersScroll is not null)
        {
            _smartFiltersScroll.Visibility = labelVisibility;
        }

        if (_addButton is not null && _addLabel is not null && _addContent is not null)
        {
            _addButton.Width = _isExpanded ? double.NaN : ItemSize;
            _addButton.HorizontalAlignment = _isExpanded ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
            _addLabel.Visibility = labelVisibility;
            _addContent.Width = _isExpanded ? double.NaN : ItemSize;
        }

        if (_toggleButton is not null && _toggleIcon is not null && _toggleLabel is not null && _toggleContent is not null)
        {
            var toggleText = Ui.T(_isExpanded ? "sidebar.collapse" : "sidebar.expand");
            _toggleButton.Width = _isExpanded ? double.NaN : ItemSize;
            _toggleButton.HorizontalAlignment = _isExpanded ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
            _toggleContent.Width = _isExpanded ? double.NaN : ItemSize;
            _toggleContent.Height = 36;
            _toggleIcon.Glyph = _isExpanded ? "\uE76B" : "\uE76C";
            _toggleLabel.Text = toggleText;
            _toggleLabel.Visibility = labelVisibility;
            ToolTipService.SetToolTip(_toggleButton, toggleText);
            ToolTipService.SetPlacement(_toggleButton, PlacementMode.Right);
            AutomationProperties.SetName(_toggleButton, toggleText);
        }
    }
}
