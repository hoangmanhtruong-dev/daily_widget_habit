using HabitGrid.Core.Domain;
using HabitGrid.Presentation.ViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.System;

namespace HabitGrid.WinUI.Controls;

public enum CardAction
{
    Open,
    Edit,
    Duplicate,
    AssignArea,
    MoveUp,
    MoveDown,
    Archive,
    Unarchive,
    Delete
}

public sealed class CardActionEventArgs(HabitListItem item, CardAction action, Guid? areaId = null) : EventArgs
{
    public HabitListItem Item { get; } = item;

    public CardAction Action { get; } = action;

    public Guid? AreaId { get; } = areaId;
}

/// <summary>
/// Thẻ thói quen kiểu macOS Native Craft: khung MacCardStyle 12px bo góc, chấm màu tinh tế + biểu tượng,
/// huy hiệu khung giờ/lĩnh vực không bị cắt chữ, chuỗi ngày và heatmap 12 tuần.
/// </summary>
public sealed class HabitCollectionCard : UserControl
{
    public static readonly DependencyProperty ItemProperty =
        DependencyProperty.Register(nameof(Item), typeof(HabitListItem), typeof(HabitCollectionCard), new PropertyMetadata(null, OnItemChanged));

    private const double Radius = 10;

    private readonly Grid _root = new() { MinHeight = 192, CornerRadius = new CornerRadius(Radius) };
    private readonly Border _frame = new() { CornerRadius = new CornerRadius(Radius), BorderThickness = new Thickness(1) };
    private readonly Border _iconBox = new() { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), VerticalAlignment = VerticalAlignment.Center };
    private readonly FontIcon _iconGlyph = new() { FontFamily = new FontFamily("Segoe Fluent Icons"), FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Ellipse _colorDot = new() { Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _name = new();
    private readonly TextBlock _sub = new();
    private readonly Border _badge = new() { CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 2, 8, 2), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _badgeText = new() { FontFamily = (FontFamily)Application.Current.Resources["DisplayBoldFont"], FontSize = 11.5, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
    private readonly StackPanel _metaRow = new() { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 10, 0, 10), VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _timePill = MakeMetaPill();
    private readonly TextBlock _timePillText = new() { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _areaPill = MakeMetaPill();
    private readonly TextBlock _areaPillText = new() { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _readOnlyPill = MakeMetaPill();
    private readonly TextBlock _readOnlyPillText = new() { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
    private readonly HeatmapGrid _heatmap = new() { CellSize = 11 };
    private readonly Button _more = new();

    private HabitListItem? _item;

    public HabitCollectionCard()
    {
        IsTabStop = true;
        UseSystemFocusVisuals = true;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.Hand);

        _iconBox.Child = _iconGlyph;
        _name.Style = (Style)Application.Current.Resources["CardTitleTextStyle"];
        _name.TextTrimming = TextTrimming.CharacterEllipsis;
        _sub.Style = (Style)Application.Current.Resources["BodySecondaryTextStyle"];
        _sub.FontSize = 12;
        _sub.TextTrimming = TextTrimming.CharacterEllipsis;
        Microsoft.UI.Xaml.Documents.Typography.SetNumeralAlignment(_badgeText, FontNumeralAlignment.Tabular);
        _badge.Child = _badgeText;

        _timePill.Child = _timePillText;
        _areaPill.Child = _areaPillText;
        _readOnlyPill.Child = _readOnlyPillText;
        _metaRow.Children.Add(_timePill);
        _metaRow.Children.Add(_areaPill);
        _metaRow.Children.Add(_readOnlyPill);

        _more.Content = new FontIcon { Glyph = "\uE712", FontSize = 14, Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"] };
        _more.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        _more.BorderThickness = new Thickness(0);
        _more.Padding = new Thickness(6, 4, 6, 4);
        _more.HorizontalAlignment = HorizontalAlignment.Right;
        _more.VerticalAlignment = VerticalAlignment.Center;
        _more.Flyout = new MenuFlyout();
        ((MenuFlyout)_more.Flyout).Opening += (_, _) => BuildMenu((MenuFlyout)_more.Flyout);
        ContextFlyout = new MenuFlyout();
        ((MenuFlyout)ContextFlyout).Opening += (_, _) => BuildMenu((MenuFlyout)ContextFlyout);

        var top = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto }
            },
            ColumnSpacing = 10
        };
        top.Children.Add(_iconBox);

        var nameRow = new Grid { ColumnSpacing = 6 };
        nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        nameRow.Children.Add(_colorDot);
        Grid.SetColumn(_name, 1);
        nameRow.Children.Add(_name);

        var titleBlock = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        titleBlock.Children.Add(nameRow);
        titleBlock.Children.Add(_sub);
        Grid.SetColumn(titleBlock, 1);
        top.Children.Add(titleBlock);
        Grid.SetColumn(_badge, 2);
        top.Children.Add(_badge);
        Grid.SetColumn(_more, 3);
        top.Children.Add(_more);

        var content = new Grid
        {
            Padding = new Thickness(16, 15, 16, 15),
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = new GridLength(1, GridUnitType.Star) },
                new RowDefinition { Height = GridLength.Auto }
            }
        };
        content.Children.Add(top);
        Grid.SetRow(_metaRow, 1);
        content.Children.Add(_metaRow);
        Grid.SetRow(_heatmap, 2);
        content.Children.Add(_heatmap);

        _root.Children.Add(_frame);
        _root.Children.Add(content);
        Content = _root;

        Motion.AttachGlassHover(this);

        Tapped += (_, e) =>
        {
            if (!IsFromMenuButton(e.OriginalSource))
            {
                Raise(CardAction.Open);
            }
        };
        KeyDown += (_, e) =>
        {
            if (e.Key is VirtualKey.Enter or VirtualKey.Space)
            {
                Raise(CardAction.Open);
                e.Handled = true;
            }
        };
    }

    private static Border MakeMetaPill() => new()
    {
        CornerRadius = new CornerRadius(6),
        Padding = new Thickness(8, 3, 8, 3),
        BorderThickness = new Thickness(1),
        VerticalAlignment = VerticalAlignment.Center,
        Visibility = Visibility.Collapsed
    };

    public event EventHandler<CardActionEventArgs>? ActionRequested;

    /// <summary>Mở chi tiết như khi người dùng bấm vào thẻ (smoke test).</summary>
    public void Open() => Raise(CardAction.Open);

    public HabitListItem? Item
    {
        get => (HabitListItem?)GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    private static void OnItemChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((HabitCollectionCard)d).Bind(e.NewValue as HabitListItem);

    private bool IsFromMenuButton(object source) =>
        source is DependencyObject node && IsDescendant(node, _more);

    private static bool IsDescendant(DependencyObject node, DependencyObject ancestor)
    {
        for (var current = node; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }
        }

        return false;
    }

    private void Bind(HabitListItem? item)
    {
        _item = item;

        if (item is null)
        {
            return;
        }

        var inspector = (Brush)Application.Current.Resources["InspectorBrush"];
        var surface2 = (Brush)Application.Current.Resources["Surface2Brush"];
        var borderSubtle = (Brush)Application.Current.Resources["BorderSubtleBrush"];
        var borderActive = (Brush)Application.Current.Resources["BorderActiveBrush"];
        var accentTint = (Brush)Application.Current.Resources["AccentTintBrush"];
        var secondary = (Brush)Application.Current.Resources["TextSecondaryBrush"];
        var accent = (Brush)Application.Current.Resources["AccentBrandBrush"];

        var habitColor = Ui.ParseColor(item.ColorHue, Microsoft.UI.Colors.SteelBlue);
        _iconGlyph.Glyph = ResolveGlyph(item.Icon, item.Name);
        _iconGlyph.Foreground = new SolidColorBrush(habitColor);
        _iconBox.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(31, habitColor.R, habitColor.G, habitColor.B));
        _colorDot.Fill = new SolidColorBrush(habitColor);
        _name.Text = item.Name;
        _sub.Text = Ui.HabitSubText(0, item.StreakUnit, item.Rate30);
        _frame.Background = inspector;
        _frame.BorderBrush = borderSubtle;
        _heatmap.ColorHue = item.ColorHue;
        _heatmap.Data = item.Heatmap;
        _root.Opacity = item.IsArchived ? 0.65 : item.IsReadOnly ? 0.58 : 1;

        _timePill.Visibility = Visibility.Visible;
        _timePill.Background = surface2;
        _timePill.BorderBrush = borderSubtle;
        _timePillText.Text = Ui.GroupTitle(item.TimeOfDay);
        _timePillText.Foreground = secondary;

        if (item.Area is { } area)
        {
            _areaPill.Visibility = Visibility.Visible;
            _areaPill.Background = surface2;
            _areaPill.BorderBrush = borderSubtle;
            _areaPillText.Text = area.Name;
            _areaPillText.Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"];
        }
        else
        {
            _areaPill.Visibility = Visibility.Collapsed;
        }

        if (item.IsReadOnly)
        {
            _readOnlyPill.Visibility = Visibility.Visible;
            _readOnlyPill.Background = surface2;
            _readOnlyPill.BorderBrush = borderSubtle;
            _readOnlyPillText.Text = Ui.T("today.state.readonly");
            _readOnlyPillText.Foreground = secondary;
        }
        else
        {
            _readOnlyPill.Visibility = Visibility.Collapsed;
        }

        if (item.Streak > 0 && item.Habit.Kind != HabitKind.Quit)
        {
            _badgeText.Text = $"{item.Streak}d";
            _badgeText.Foreground = accent;
            _badge.Background = accentTint;
            _badge.BorderBrush = borderActive;
            _badge.Visibility = Visibility.Visible;
        }
        else
        {
            _badge.Visibility = Visibility.Collapsed;
        }

        var label = $"{item.Name}. {_sub.Text}";
        AutomationProperties.SetName(this, label);
        AutomationProperties.SetName(_more, Ui.T("habits.open"));
        ToolTipService.SetToolTip(_more, null);
    }

    private void BuildMenu(MenuFlyout menu)
    {
        menu.Items.Clear();

        if (_item is not { } item)
        {
            return;
        }

        var vm = App.Host.Get<HabitsViewModel>();

        Add(menu, "habits.open", "\uE8A7", CardAction.Open);
        Add(menu, "habits.edit", "\uE70F", CardAction.Edit);

        if (!item.IsArchived)
        {
            Add(menu, "habits.duplicate", "\uE8C8", CardAction.Duplicate);

            var areaSub = new MenuFlyoutSubItem
            {
                Text = Ui.T("habits.assignArea"),
                Icon = new FontIcon { Glyph = "\uE8EC" }
            };
            var noneItem = new MenuFlyoutItem { Text = Ui.T("habits.area.none") };
            noneItem.Click += (_, _) => Raise(CardAction.AssignArea, null);
            areaSub.Items.Add(noneItem);

            foreach (var area in vm.Areas)
            {
                var aid = area.Id;
                var entry = new MenuFlyoutItem { Text = area.Name };
                entry.Click += (_, _) => Raise(CardAction.AssignArea, aid);
                areaSub.Items.Add(entry);
            }

            menu.Items.Add(areaSub);

            if (vm.CanReorder)
            {
                Add(menu, "habits.moveup", "\uE74A", CardAction.MoveUp);
                Add(menu, "habits.movedown", "\uE74B", CardAction.MoveDown);
            }

            Add(menu, "habits.archive", "\uE7B8", CardAction.Archive);
        }
        else
        {
            Add(menu, "habits.unarchive", "\uE7B7", CardAction.Unarchive);
        }

        menu.Items.Add(new MenuFlyoutSeparator());
        Add(menu, "habits.delete", "\uE74D", CardAction.Delete);
    }

    private void Add(MenuFlyout menu, string key, string glyph, CardAction action)
    {
        var entry = new MenuFlyoutItem { Text = Ui.T(key), Icon = new FontIcon { Glyph = glyph } };
        entry.Click += (_, _) => Raise(action);
        menu.Items.Add(entry);
    }

    /// <summary>Ánh xạ icon thói quen sang glyph Fluent monochrome (dùng chung mapper đã kiểm chứng với TodayPage).</summary>
    public static string ResolveGlyph(string? icon, string? habitName = null) =>
        HabitCard.ResolveVectorGlyph(icon, habitName);

    /// <summary>Tạo vòng tròn tinted 12% chứa Fluent FontIcon đơn sắc cho thói quen.</summary>
    public static Border CreateIconBadge(string? icon, string? colorHue, double size = 32, double fontSize = 14, string? habitName = null)
    {
        var color = Ui.ParseColor(colorHue, Microsoft.UI.Colors.SteelBlue);
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(31, color.R, color.G, color.B)),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new FontIcon
            {
                Glyph = ResolveGlyph(icon, habitName),
                FontFamily = new FontFamily("Segoe Fluent Icons"),
                FontSize = fontSize,
                Foreground = new SolidColorBrush(color),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
    }

    private void Raise(CardAction action, Guid? areaId = null)
    {
        if (_item is { } item)
        {
            ActionRequested?.Invoke(this, new CardActionEventArgs(item, action, areaId));
        }
    }
}
