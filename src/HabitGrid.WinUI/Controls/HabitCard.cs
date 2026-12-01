using System.ComponentModel;
using System.Numerics;
using HabitGrid.Core.Domain;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Controls.Studio;
using HabitGrid.WinUI.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Composition;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI;

namespace HabitGrid.WinUI.Controls;

/// <summary>
/// Thẻ thói quen dạng Candy Bento Dark (v4.1.0.0). Cả thẻ là vùng bấm (bấm = check-in), chuột phải mở menu.
/// Chưa xong: nền tối + viền gradient + emoji lớn. Xong: cả thẻ đổ gradient của chính thói quen với hiệu ứng
/// "liquid fill" lan từ điểm chạm. Đếm/thời lượng có thanh tiến độ ngay trong thẻ.
/// </summary>
public sealed class HabitCard : UserControl
{
    public static readonly DependencyProperty ItemProperty =
        DependencyProperty.Register(nameof(Item), typeof(HabitTodayItem), typeof(HabitCard), new PropertyMetadata(null, OnItemChanged));

    public static readonly DependencyProperty IsCompactProperty =
        DependencyProperty.Register(nameof(IsCompact), typeof(bool), typeof(HabitCard), new PropertyMetadata(false, OnIsCompactChanged));

    private const double Radius = 18;

    private readonly Grid _root = new() { MinHeight = 138, CornerRadius = new CornerRadius(Radius) };
    private readonly Border _idle = new() { CornerRadius = new CornerRadius(Radius), BorderThickness = new Thickness(1) };
    private readonly Border _fill = new() { CornerRadius = new CornerRadius(Radius), BorderThickness = new Thickness(1.2), Opacity = 0 };
    private readonly Border _scrim = new() { CornerRadius = new CornerRadius(Radius), Opacity = 0, Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
    private readonly Grid _contentHost = new();
    private readonly Border _iconBox = new() { Width = 36, Height = 36, CornerRadius = new CornerRadius(10), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBlock _emoji = new() { FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _name = new();
    private readonly TextBlock _sub = new() { MinHeight = 18 };
    private readonly Border _badge = new() { CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 3, 8, 3), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBlock _badgeText = new() { FontFamily = (FontFamily)Application.Current.Resources["UiVariableFont"], FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
    private readonly Border _timePill = new() { CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 2, 6, 2), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _timePillText = new() { FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.Medium };
    private readonly Border _goalBadge = new() { CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 2, 7, 2), Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _goalBadgeText = new() { FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
    private readonly Border _streakPill = new() { CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 2, 6, 2), BorderThickness = new Thickness(1), Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _streakPillText = new() { FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
    private readonly WrapPanel _metaWrap = new() { HorizontalSpacing = 6, VerticalSpacing = 4 };
    private readonly StackPanel _titleStack = new() { VerticalAlignment = VerticalAlignment.Center, Spacing = 3 };
    private readonly Grid _bar = new() { Height = 4, CornerRadius = new CornerRadius(2) };
    private readonly Border _barFill = new() { CornerRadius = new CornerRadius(2) };
    private readonly MiniWeek _week = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _inlineActions = new() { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _minusBtn = new() { Content = "−1", Padding = new Thickness(9, 4, 9, 4), MinWidth = 32, MinHeight = 28, CornerRadius = new CornerRadius(10), FontSize = 12, BorderThickness = new Thickness(1), IsTabStop = true, UseSystemFocusVisuals = true };
    private readonly Button _plusBtn = new() { Content = "+1", Padding = new Thickness(9, 4, 9, 4), MinWidth = 32, MinHeight = 28, CornerRadius = new CornerRadius(10), FontSize = 12, BorderThickness = new Thickness(1), IsTabStop = true, UseSystemFocusVisuals = true };
    private readonly Button _focusBtn = new() { Padding = new Thickness(10, 4, 10, 4), MinWidth = 0, MinHeight = 28, CornerRadius = new CornerRadius(10), FontSize = 12, BorderThickness = new Thickness(1), IsTabStop = true, UseSystemFocusVisuals = true };
    private readonly Border _checkPill = new() { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1.5), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _checkGlyph = new() { FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

    private HabitTodayItem? _item;
    private Windows.Foundation.Point _lastPointer;
    private bool _wasDone;
    private WeakRelay? _relay;
    private readonly List<Panel> _layoutPanels = [];

    public HabitCard()
    {
        IsTabStop = true;
        UseSystemFocusVisuals = true;
        Padding = new Thickness(0);
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.Hand);

        _name.Style = (Style)Application.Current.Resources["CardTitleTextStyle"];
        _name.TextWrapping = TextWrapping.WrapWholeWords;
        _name.TextTrimming = TextTrimming.CharacterEllipsis;
        _name.MaxLines = 2;
        _name.LineHeight = 20;

        _sub.Style = (Style)Application.Current.Resources["BodySecondaryTextStyle"];
        _sub.FontSize = 12.5;
        _sub.LineHeight = 18;
        _sub.TextWrapping = TextWrapping.NoWrap;
        _sub.TextTrimming = TextTrimming.CharacterEllipsis;
        Typography.SetNumeralAlignment(_sub, FontNumeralAlignment.Tabular);
        Typography.SetNumeralAlignment(_streakPillText, FontNumeralAlignment.Tabular);

        _badge.Child = _badgeText;
        _timePill.Child = _timePillText;
        _goalBadge.Child = _goalBadgeText;
        _streakPill.Child = _streakPillText;
        _iconBox.Child = _emoji;
        _checkPill.Child = _checkGlyph;

        _bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0, GridUnitType.Star) });
        _bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _bar.Children.Add(_barFill);

        _titleStack.Children.Add(_name);
        _titleStack.Children.Add(_sub);

        _focusBtn.Content = "▶ " + Ui.T("today.inline.focus");
        _inlineActions.Children.Add(_minusBtn);
        _inlineActions.Children.Add(_plusBtn);
        _inlineActions.Children.Add(_focusBtn);
        _inlineActions.Children.Add(_checkPill);

        WireInlineActions();
        Motion.Interactive(this, hoverScale: 1.006f, pressScale: 0.985f);

        RebuildLayout();

        _root.Children.Add(_idle);
        _root.Children.Add(_fill);
        _root.Children.Add(_scrim);
        _root.Children.Add(_contentHost);
        Content = _root;

        SizeChanged += (_, e) => UpdateResponsiveCardParts(e.NewSize.Width);
        PointerPressed += (_, e) => _lastPointer = e.GetCurrentPoint(_root).Position;
        Tapped += async (_, _) => await ActivateAsync();
        KeyDown += async (_, e) =>
        {
            if (e.Key is VirtualKey.Space or VirtualKey.Enter)
            {
                _lastPointer = new Windows.Foundation.Point(ActualWidth / 2, ActualHeight / 2);
                await ActivateAsync();
                e.Handled = true;
            }
            else if ((e.Key is VirtualKey.Add or (VirtualKey)187)
                     && _item is { IsReadOnly: false } plusItem
                     && plusItem.Kind is HabitKind.Count or HabitKind.Dual)
            {
                e.Handled = true;
                await IncrementCountAsync(plusItem);
            }
            else if ((e.Key is VirtualKey.Subtract or (VirtualKey)189)
                     && _item is { IsReadOnly: false } minusItem
                     && minusItem.Kind is HabitKind.Count or HabitKind.Dual)
            {
                e.Handled = true;
                await DecrementCountAsync(minusItem);
            }
        };

        ContextFlyout = new MenuFlyout();
        ((MenuFlyout)ContextFlyout).Opening += (_, _) => BuildMenu((MenuFlyout)ContextFlyout);
        Loaded += (_, _) =>
        {
            _wasDone = _item?.IsDone ?? false;
            UpdateResponsiveCardParts(ActualWidth);
            Refresh(animate: false);
        };
    }

    public HabitTodayItem? Item
    {
        get => (HabitTodayItem?)GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    public bool IsCompact
    {
        get => (bool)GetValue(IsCompactProperty);
        set => SetValue(IsCompactProperty, value);
    }

    private static void OnIsCompactChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var card = (HabitCard)d;
        card.RebuildLayout();
        card.Refresh(animate: false);
    }

    private void RebuildLayout()
    {
        _contentHost.Children.Clear();
        _contentHost.RowDefinitions.Clear();
        _contentHost.ColumnDefinitions.Clear();
        _metaWrap.Children.Clear();
        _titleStack.Children.Remove(_metaWrap);
        foreach (var p in _layoutPanels)
        {
            p.Children.Clear();
        }
        _layoutPanels.Clear();

        if (IsCompact)
        {
            _root.MinHeight = 68;
            _iconBox.VerticalAlignment = VerticalAlignment.Center;
            _badge.HorizontalAlignment = HorizontalAlignment.Left;
            _badge.VerticalAlignment = VerticalAlignment.Center;
            _metaWrap.Children.Add(_badge);
            _metaWrap.Children.Add(_timePill);
            _metaWrap.Children.Add(_goalBadge);
            _metaWrap.Children.Add(_streakPill);
            _metaWrap.Margin = new Thickness(0, 4, 0, 0);
            _titleStack.Children.Add(_metaWrap);

            _contentHost.Padding = new Thickness(14, 10, 14, 10);
            _contentHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _contentHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var mainRow = new Grid { ColumnSpacing = 12 };
            mainRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            mainRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 140 });
            mainRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid.SetColumn(_iconBox, 0);
            Grid.SetColumn(_titleStack, 1);

            var rightCluster = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                VerticalAlignment = VerticalAlignment.Center
            };
            rightCluster.Children.Add(_week);
            rightCluster.Children.Add(_inlineActions);
            Grid.SetColumn(rightCluster, 2);

            mainRow.Children.Add(_iconBox);
            mainRow.Children.Add(_titleStack);
            mainRow.Children.Add(rightCluster);

            _layoutPanels.Add(mainRow);
            _layoutPanels.Add(rightCluster);

            _bar.Margin = new Thickness(48, 6, 0, 0);
            _contentHost.Children.Add(mainRow);
            Grid.SetRow(_bar, 1);
            _contentHost.Children.Add(_bar);
        }
        else
        {
            _root.MinHeight = 142;
            _iconBox.VerticalAlignment = VerticalAlignment.Top;
            _badge.HorizontalAlignment = HorizontalAlignment.Right;
            _badge.VerticalAlignment = VerticalAlignment.Top;

            _metaWrap.Children.Add(_timePill);
            _metaWrap.Children.Add(_goalBadge);
            _metaWrap.Children.Add(_streakPill);
            _metaWrap.Margin = new Thickness(46, 6, 0, 0);

            _contentHost.Padding = new Thickness(14, 12, 14, 12);
            _contentHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _contentHost.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _contentHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var top = new Grid { ColumnSpacing = 10, VerticalAlignment = VerticalAlignment.Top };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(_iconBox, 0);
            Grid.SetColumn(_titleStack, 1);
            Grid.SetColumn(_badge, 2);
            top.Children.Add(_iconBox);
            top.Children.Add(_titleStack);
            top.Children.Add(_badge);

            var bottom = new StackPanel { Spacing = 8, Margin = new Thickness(0, 10, 0, 0) };
            _bar.Margin = new Thickness(0);
            bottom.Children.Add(_bar);

            var footer = new Grid { ColumnSpacing = 8 };
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            footer.Children.Add(_week);
            Grid.SetColumn(_inlineActions, 1);
            footer.Children.Add(_inlineActions);
            bottom.Children.Add(footer);

            _layoutPanels.Add(top);
            _layoutPanels.Add(bottom);
            _layoutPanels.Add(footer);

            _contentHost.Children.Add(top);
            Grid.SetRow(_metaWrap, 1);
            _contentHost.Children.Add(_metaWrap);
            Grid.SetRow(bottom, 2);
            _contentHost.Children.Add(bottom);
        }

        UpdateResponsiveCardParts(ActualWidth);
    }

    private void UpdateResponsiveCardParts(double cardWidth)
    {
        if (cardWidth <= 0)
        {
            _week.Visibility = Visibility.Visible;
            return;
        }

        _week.Visibility = IsCompact
            ? (cardWidth >= 520 ? Visibility.Visible : Visibility.Collapsed)
            : (cardWidth >= 305 ? Visibility.Visible : Visibility.Collapsed);
    }

    /// <summary>Thẻ đang hiển thị trạng thái "xong" (nền gradient đã phủ). Dùng để smoke test đối chiếu giao diện với ViewModel.</summary>
    public bool IsShowingDone => _fill.Opacity > 0.5;

    /// <summary>Thông tin chẩn đoán cho smoke test.</summary>
    public string Diagnostics => $"relay={_relay is not null} loaded={IsLoaded} itemHash={_item?.GetHashCode()} value={_item?.Value} status={_item?.Status} fill={_fill.Opacity} sub='{_sub.Text}'";

    /// <summary>Dòng phụ đang hiển thị trên thẻ.</summary>
    public string DisplayedSubText => _sub.Text;

    /// <summary>Kích hoạt như người dùng bấm (smoke test, trợ năng).</summary>
    public Task PerformClickAsync()
    {
        _lastPointer = new Windows.Foundation.Point(ActualWidth / 2, ActualHeight / 2);
        return ActivateAsync();
    }

    // ------------------------------------------------------------------ gắn dữ liệu

    private static void OnItemChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((HabitCard)d).Bind(e.NewValue as HabitTodayItem);

    private void Bind(HabitTodayItem? item)
    {
        Detach();
        _item = item;

        if (item is null)
        {
            return;
        }

        _wasDone = item.IsDone;
        _relay = new WeakRelay(this, item);
        item.PropertyChanged += _relay.OnChanged;
        Refresh(animate: false);
    }

    private void Detach()
    {
        if (_relay is not null)
        {
            _relay.Item.PropertyChanged -= _relay.OnChanged;
            _relay = null;
        }
    }

    private sealed class WeakRelay
    {
        private readonly WeakReference<HabitCard> _card;

        public WeakRelay(HabitCard card, HabitTodayItem item)
        {
            _card = new WeakReference<HabitCard>(card);
            Item = item;
        }

        public HabitTodayItem Item { get; }

        public void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (_card.TryGetTarget(out var card))
            {
                card.OnItemPropertyChanged(sender, e);
            }
            else
            {
                Item.PropertyChanged -= OnChanged;
            }
        }
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (DispatcherQueue is { } queue && !queue.HasThreadAccess)
        {
            queue.TryEnqueue(() => Refresh(animate: true));
        }
        else
        {
            Refresh(animate: true);
        }
    }

    // ------------------------------------------------------------------ hiển thị

    private void Refresh(bool animate)
    {
        if (_item is not { } item)
        {
            return;
        }

        var done = item.IsDone;
        var skipped = item.IsSkipped;

        var privacy = App.Host.Get<Services.PrivacyLockService>();
        _emoji.Text = Ui.IconText(item.Icon);
        _name.Text = privacy.FormatHabitName(item.Name, item.IsDiscreet);
        var baseSub = Ui.SubText(item.Kind, item.Value, item.Target, item.Unit, item.Streak, item.StreakUnit, item.AtRisk);
        if (string.IsNullOrWhiteSpace(baseSub) && item.Kind is HabitKind.Boolean or HabitKind.Quit)
        {
            baseSub = $"{(done ? 1 : 0)} / 1";
        }
        _sub.Text = item.Kind == HabitKind.Dual && item.NegativeValue > 0
            ? (string.IsNullOrEmpty(baseSub) ? $"+{item.Value} / −{item.NegativeValue}" : $"+{item.Value} / −{item.NegativeValue} · {baseSub}")
            : baseSub;

        _idle.Background = (Brush)Application.Current.Resources["BentoModuleBrush"];
        _idle.BorderBrush = (Brush)Application.Current.Resources["StrokeSubtleBrush"];
        _fill.Background = Ui.BrushWithAlpha(item.ColorHue, 34);
        _fill.BorderBrush = Ui.BrushWithAlpha(item.ColorHue, 165);
        _scrim.Opacity = 0;
        _iconBox.Background = Ui.BrushWithAlpha(item.ColorHue, done ? (byte)56 : (byte)28);
        Opacity = item.IsReadOnly ? 0.5 : skipped ? 0.65 : 1;

        var textBrush = (Brush)Application.Current.Resources["TextPrimaryBrush"];
        var subBrush = (Brush)Application.Current.Resources["TextSecondaryBrush"];
        var surface2 = (Brush)Application.Current.Resources["Surface2Brush"];
        var strokeSubtle = (Brush)Application.Current.Resources["StrokeSubtleBrush"];
        _name.Foreground = textBrush;
        _sub.Foreground = subBrush;

        _timePill.Background = surface2;
        _timePill.BorderBrush = strokeSubtle;
        _timePillText.Foreground = (Brush)Application.Current.Resources["TextMutedBrush"];
        _timePillText.Text = Ui.GroupTitle(item.Habit.TimeOfDay);

        _goalBadge.Visibility = item.IsGoalOfDay ? Visibility.Visible : Visibility.Collapsed;
        if (item.IsGoalOfDay)
        {
            _goalBadge.Background = (Brush)Application.Current.Resources["AccentTintBrush"];
            _goalBadgeText.Text = "★ " + Ui.T("today.goalOfDay.badge");
            _goalBadgeText.Foreground = (Brush)Application.Current.Resources["AccentBrandBrush"];
        }

        if (item.Streak > 0 && item.Kind != HabitKind.Quit)
        {
            _streakPill.Visibility = Visibility.Visible;
            _streakPill.Background = surface2;
            _streakPill.BorderBrush = strokeSubtle;
            _streakPillText.Text = $"🔥 {item.Streak}";
            _streakPillText.Foreground = (Brush)Application.Current.Resources["WarningBrush"];
        }
        else
        {
            _streakPill.Visibility = Visibility.Collapsed;
        }

        // Explicit status pill: Done / Skipped / ReadOnly / Pending
        if (done)
        {
            Badge("✓ " + Ui.T("today.state.done"), Ui.BrushWithAlpha(item.ColorHue, 48), Ui.Brush(item.ColorHue));
        }
        else if (item.IsReadOnly)
        {
            Badge(Ui.T("today.state.readonly"), surface2, (Brush)Application.Current.Resources["TextMutedBrush"]);
        }
        else if (skipped)
        {
            Badge(Ui.T("today.state.skipped"), surface2, (Brush)Application.Current.Resources["TextMutedBrush"]);
        }
        else
        {
            var pendingText = Ui.Loc.Language switch
            {
                "vi" => "Chờ làm",
                "ja" => "未完了",
                "ko" => "대기 중",
                _ => "Pending"
            };
            Badge(pendingText, surface2, subBrush);
        }

        // Micro progress bar (4px crisp)
        var progress = item.Kind is HabitKind.Count or HabitKind.Duration or HabitKind.Dual
            ? Math.Clamp(item.Progress, 0, 1)
            : done ? 1.0 : 0.0;
        _bar.Height = IsCompact ? 3 : 4;
        _bar.CornerRadius = new CornerRadius(2);
        _bar.Visibility = IsCompact && progress <= 0 ? Visibility.Collapsed : Visibility.Visible;
        _bar.Background = (Brush)Application.Current.Resources["HeatEmptyBrush"];
        _barFill.Background = Ui.Brush(item.ColorHue);
        _barFill.Visibility = progress > 0 ? Visibility.Visible : Visibility.Collapsed;
        _bar.ColumnDefinitions[0].Width = new GridLength(Math.Max(progress, 0.0001), GridUnitType.Star);
        _bar.ColumnDefinitions[1].Width = new GridLength(Math.Max(1 - progress, 0.0001), GridUnitType.Star);

        var todayVm = App.Host.Get<TodayViewModel>();
        _week.EndDate = todayVm.SelectedDay != default ? todayVm.SelectedDay : DateOnly.FromDateTime(DateTime.Today);
        _week.ColorHue = item.ColorHue;
        _week.Statuses = item.LastSevenDays;

        // Kind-specific controls: Count/Dual (−1/+1), Duration (▶ Focus + ✓ Done), Boolean/Quit (✓)
        var isCountLike = item.Kind is HabitKind.Count or HabitKind.Dual;
        var isDuration = item.Kind == HabitKind.Duration;
        var showCheck = !isCountLike;

        _minusBtn.Visibility = isCountLike && !item.IsReadOnly ? Visibility.Visible : Visibility.Collapsed;
        _minusBtn.IsEnabled = item.Kind == HabitKind.Dual || item.Value > 0;
        _minusBtn.Background = surface2;
        _minusBtn.BorderBrush = strokeSubtle;
        _minusBtn.Foreground = textBrush;
        AutomationProperties.SetName(_minusBtn, $"{Ui.T("today.menu.minus")}: {item.Name}");

        _plusBtn.Visibility = isCountLike && !item.IsReadOnly ? Visibility.Visible : Visibility.Collapsed;
        _plusBtn.Background = surface2;
        _plusBtn.BorderBrush = strokeSubtle;
        _plusBtn.Foreground = textBrush;
        AutomationProperties.SetName(_plusBtn, $"+1: {item.Name}");

        _focusBtn.Visibility = isDuration && !item.IsReadOnly ? Visibility.Visible : Visibility.Collapsed;
        var focusLabel = Ui.T("today.inline.focus");
        _focusBtn.Content = focusLabel.StartsWith("▶") ? focusLabel : $"▶ {focusLabel}";
        _focusBtn.Background = surface2;
        _focusBtn.BorderBrush = (Brush)Application.Current.Resources["BorderActiveBrush"];
        _focusBtn.Foreground = textBrush;
        AutomationProperties.SetName(_focusBtn, $"{focusLabel}: {item.Name}");

        _checkPill.Visibility = showCheck ? Visibility.Visible : Visibility.Collapsed;
        _checkPill.Background = done
            ? Ui.Brush(item.ColorHue)
            : surface2;
        _checkPill.BorderBrush = done
            ? Ui.Brush(item.ColorHue)
            : Ui.BrushWithAlpha(item.ColorHue, 140);
        _checkGlyph.Text = done ? "✓" : "";
        _checkGlyph.Foreground = Ui.Brush("#FFFFFF");

        AutomationProperties.SetName(
            this,
            $"{item.Name}, {(done ? Ui.T("today.state.done") : skipped ? Ui.T("today.state.skipped") : Ui.SubText(item.Kind, item.Value, item.Target, item.Unit, item.Streak, item.StreakUnit, false))}");

        var becameDone = done && !_wasDone;
        _wasDone = done;

        if (becameDone && animate && AnimationsEnabled)
        {
            LiquidFill();
            Motion.SpringPop(_checkPill, 0.72f);
        }
        else
        {
            ResetFill(done);
        }
    }

    private void WireInlineActions()
    {
        void SwallowTap(UIElement el)
        {
            el.PointerPressed += (_, e) => e.Handled = true;
            el.Tapped += (_, e) => e.Handled = true;
        }

        SwallowTap(_minusBtn);
        SwallowTap(_plusBtn);
        SwallowTap(_focusBtn);

        _minusBtn.Click += async (_, _) => await Guard(async () =>
        {
            if (_item is { } item)
            {
                await DecrementCountAsync(item);
            }
        });

        _plusBtn.Click += async (_, _) => await Guard(async () =>
        {
            if (_item is { } item)
            {
                await IncrementCountAsync(item);
            }
        });

        _focusBtn.Click += async (_, _) => await Guard(async () =>
        {
            if (_item is { } item)
            {
                Motion.SpringPop(_focusBtn, 0.88f);
                var minutes = Math.Clamp(item.Target > 0 ? item.Target : 25, 5, 60);
                if (App.MainWindowInstance is { } win)
                {
                    win.StartInAppFocus(item.Id, item.Name, minutes);
                }
                else
                {
                    var model = App.Host.Get<FocusPageModel>();
                    await model.LoadAsync();
                    await model.StartAsync(new FocusChoice(HabitGrid.Core.Domain.Focus.FocusMode.Pomodoro, minutes, 5, item.Id), DateTime.UtcNow);
                }
                _ = AppSound.PlayAsync(SoundToneKind.Increment);
            }
        });
    }

    private async Task IncrementCountAsync(HabitTodayItem item)
    {
        Motion.SpringPop(_plusBtn, 0.85f);
        Motion.SpringPop(_bar, 0.96f);
        TriggerCheckInSound(isCheckIn: true);
        await App.Host.Get<TodayViewModel>().CheckInAsync(item);
    }

    private async Task DecrementCountAsync(HabitTodayItem item)
    {
        if (item.Kind == HabitKind.Dual)
        {
            Motion.SpringPop(_minusBtn, 0.85f);
            await App.Host.Get<TodayViewModel>().RecordDualNegativeAsync(item);
        }
        else if (item.Value > 0)
        {
            Motion.SpringPop(_minusBtn, 0.85f);
            await App.Host.Get<TodayViewModel>().DecrementAsync(item);
        }
    }

    private void Badge(string text, Brush background, Brush foreground)
    {
        _badge.Visibility = Visibility.Visible;
        _badge.Background = background;
        _badgeText.Text = text;
        _badgeText.Foreground = foreground;
    }

    private static bool AnimationsEnabled => App.Host.Get<ThemeService>().AnimationsEnabled;

    // ------------------------------------------------------------------ shared helpers

    /// <summary>Maps any habit color hue token or hex string to a crisp Color.</summary>
    public static Color ResolveHabitColor(string colorHue)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(colorHue) && colorHue.StartsWith('#'))
            {
                return Ui.ParseColor(colorHue);
            }

            var stops = HabitGradient.From(colorHue);
            return Ui.ParseColor(stops.Start);
        }
        catch
        {
            return Ui.ParseColor("#8B5CF6");
        }
    }

    /// <summary>Maps any habit icon key (fluent:*, emoji:*, or habit name) to a Segoe Fluent FontIcon glyph.</summary>
    public static string ResolveVectorGlyph(string? icon, string? habitName = null)
    {
        var raw = (icon ?? string.Empty).Trim();
        var name = (habitName ?? string.Empty).ToLowerInvariant();
        var key = raw.StartsWith("fluent:", StringComparison.OrdinalIgnoreCase)
            ? raw["fluent:".Length..]
            : raw.StartsWith("emoji:", StringComparison.OrdinalIgnoreCase)
                ? raw["emoji:".Length..]
                : raw;
        var lower = key.ToLowerInvariant();

        if (lower.Contains("drop") || lower.Contains("water") || lower.Contains("💧") || lower.Contains("🥤") || name.Contains("water") || name.Contains("uống nước"))
        {
            return "\uE790";
        }

        if (lower.Contains("book") || lower.Contains("read") || lower.Contains("📚") || lower.Contains("📖") || name.Contains("read") || name.Contains("đọc") || name.Contains("study") || name.Contains("học"))
        {
            return "\uE736";
        }

        if (lower.Contains("dumbbell") || lower.Contains("run") || lower.Contains("gym") || lower.Contains("walk") || lower.Contains("🏋") || lower.Contains("🏃") || lower.Contains("💪") || name.Contains("run") || name.Contains("workout") || name.Contains("gym") || name.Contains("tập") || name.Contains("chạy"))
        {
            return "\uE805";
        }

        if (lower.Contains("meditat") || lower.Contains("zen") || lower.Contains("🧘") || lower.Contains("sun") || lower.Contains("☀") || name.Contains("meditat") || name.Contains("thiền") || name.Contains("mindful"))
        {
            return "\uE706";
        }

        if (lower.Contains("code") || lower.Contains("work") || lower.Contains("💻") || lower.Contains("⚡") || name.Contains("code") || name.Contains("deep work") || name.Contains("focus"))
        {
            return "\uE943";
        }

        if (lower.Contains("heart") || lower.Contains("health") || lower.Contains("❤") || lower.Contains("💚") || lower.Contains("🍎") || name.Contains("health") || name.Contains("stretch") || name.Contains("yoga"))
        {
            return "\uEB51";
        }

        if (lower.Contains("sleep") || lower.Contains("night") || lower.Contains("😴") || lower.Contains("🌙") || name.Contains("sleep") || name.Contains("ngủ"))
        {
            return "\uE708";
        }

        if (lower.Contains("write") || lower.Contains("journal") || lower.Contains("✍") || lower.Contains("📝") || name.Contains("journal") || name.Contains("write") || name.Contains("viết"))
        {
            return "\uE70F";
        }

        if (lower.Contains("music") || lower.Contains("🎵") || name.Contains("music") || name.Contains("guitar") || name.Contains("piano"))
        {
            return "\uE8D6";
        }

        if (lower.Contains("clock") || lower.Contains("timer") || lower.Contains("⏱"))
        {
            return "\uE916";
        }

        return "\uE734";
    }

    /// <summary>Triggers tactile check-in sound via IAudioFeedbackService (or AppSound fallback).</summary>
    public static void TriggerCheckInSound(bool isCheckIn = true, bool isCelebrate = false)
    {
        try
        {
            var audio = App.Host.Services.GetService<Services.IAudioFeedbackService>()
                     ?? App.Host.Services.GetService<Services.AudioFeedbackService>();
            if (audio is not null)
            {
                if (isCelebrate)
                {
                    audio.PlayCelebrate();
                }
                else
                {
                    audio.PlayCheckIn();
                }

                return;
            }
        }
        catch
        {
            // Fallback
        }

        _ = AppSound.PlayAsync(isCelebrate ? SoundToneKind.PerfectDayChime : SoundToneKind.CheckInPop);
    }

    // ------------------------------------------------------------------ hiệu ứng

    private void ResetFill(bool done)
    {
        var visual = ElementCompositionPreview.GetElementVisual(_fill);
        visual.Clip = null;
        _fill.Opacity = done ? 1 : 0;
    }

    /// <summary>Hình tròn gradient lan từ điểm chạm ra phủ kín thẻ (≈ 420 ms).</summary>
    private void LiquidFill()
    {
        var visual = ElementCompositionPreview.GetElementVisual(_fill);
        var compositor = visual.Compositor;

        var width = Math.Max(ActualWidth, 1);
        var height = Math.Max(ActualHeight, 1);
        var origin = new Vector2((float)_lastPointer.X, (float)_lastPointer.Y);

        var far = Math.Max(
            Math.Max(Distance(origin, 0, 0), Distance(origin, (float)width, 0)),
            Math.Max(Distance(origin, 0, (float)height), Distance(origin, (float)width, (float)height)));

        var ellipse = compositor.CreateEllipseGeometry();
        ellipse.Center = origin;
        ellipse.Radius = Vector2.Zero;
        visual.Clip = compositor.CreateGeometricClip(ellipse);
        _fill.Opacity = 1;

        var animation = compositor.CreateVector2KeyFrameAnimation();
        animation.InsertKeyFrame(1f, new Vector2(far, far), compositor.CreateCubicBezierEasingFunction(new Vector2(0.2f, 0.8f), new Vector2(0.2f, 1f)));
        animation.Duration = TimeSpan.FromMilliseconds(420);

        var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        ellipse.StartAnimation("Radius", animation);
        batch.End();
        batch.Completed += (_, _) => DispatcherQueue.TryEnqueue(() => visual.Clip = null);

        Bounce();
    }

    private static float Distance(Vector2 origin, float x, float y) => Vector2.Distance(origin, new Vector2(x, y));

    /// <summary>Thẻ co nhẹ rồi bật lại bằng spring.</summary>
    private void Bounce()
    {
        var visual = ElementCompositionPreview.GetElementVisual(this);
        visual.CenterPoint = new Vector3((float)(ActualWidth / 2), (float)(ActualHeight / 2), 0);

        var spring = visual.Compositor.CreateSpringVector3Animation();
        spring.InitialValue = new Vector3(0.95f, 0.95f, 1f);
        spring.FinalValue = Vector3.One;
        spring.DampingRatio = 0.5f;
        spring.Period = TimeSpan.FromMilliseconds(50);
        visual.StartAnimation("Scale", spring);
    }

    // ------------------------------------------------------------------ hành động

    private async Task ActivateAsync()
    {
        if (_item is not { } item)
        {
            return;
        }

        try
        {
            if (!item.IsDone && !item.IsReadOnly && AnimationsEnabled)
            {
                Bounce();
                Motion.Ripple(_root, _lastPointer, Microsoft.UI.Colors.White);
            }

            if (!item.IsDone && !item.IsReadOnly)
            {
                TriggerCheckInSound(isCheckIn: true);
            }

            await App.Host.Get<TodayViewModel>().CheckInAsync(item);
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Check-in từ thẻ lỗi", ex);
        }
    }

    private void BuildMenu(MenuFlyout flyout)
    {
        flyout.Items.Clear();

        if (_item is not { } item)
        {
            return;
        }

        var vm = App.Host.Get<TodayViewModel>();

        if (!vm.IsViewingPast && !item.IsReadOnly)
        {
            var tinyStart = new MenuFlyoutItem
            {
                Text = "⚡ " + Ui.T("tinystart.cta"),
                Icon = new FontIcon { Glyph = "\uE945" }
            };
            tinyStart.Click += async (_, _) => await Guard(() => TinyStartDialog.ShowAsync(XamlRoot, item.Habit));
            flyout.Items.Add(tinyStart);

            var goal = new MenuFlyoutItem
            {
                Text = Ui.T(item.IsGoalOfDay ? "today.menu.clearGoal" : "today.menu.setGoal"),
                Icon = new FontIcon { Glyph = "\uE734" }
            };
            goal.Click += async (_, _) => await Guard(() => vm.ToggleGoalOfDayAsync(item));
            flyout.Items.Add(goal);
        }

        var share = new MenuFlyoutItem { Text = Ui.T("share.streak.button"), Icon = new FontIcon { Glyph = "\uE72D" } };
        share.Click += async (_, _) => await Guard(() => HabitGrid.WinUI.Moments.ShareCardDialog.ShowAsync(XamlRoot, item.Id));
        flyout.Items.Add(share);

        var edit = new MenuFlyoutItem { Text = Ui.T("habits.edit"), Icon = new FontIcon { Glyph = "\uE70F" } };
        edit.Click += async (_, _) => await Guard(async () =>
        {
            if (await HabitEditorDialog.ShowAsync(XamlRoot, item.Habit) is not null)
            {
                await vm.LoadAsync();
            }
        });
        flyout.Items.Add(edit);

        if (item.Kind is HabitKind.Count or HabitKind.Duration or HabitKind.Quit && item.Value > 0)
        {
            var minus = new MenuFlyoutItem { Text = Ui.T("today.menu.minus"), Icon = new FontIcon { Glyph = "\uE738" } };
            minus.Click += async (_, _) => await Guard(() => vm.DecrementAsync(item));
            flyout.Items.Add(minus);
        }

        var skip = new MenuFlyoutItem
        {
            Text = Ui.T(item.Status == DayStatus.Skipped ? "today.menu.unskip" : "today.menu.skip"),
            Icon = new FontIcon { Glyph = "\uE893" }
        };
        skip.Click += async (_, _) => await Guard(() => vm.SkipAsync(item));
        flyout.Items.Add(skip);

        flyout.Items.Add(new MenuFlyoutSeparator());

        var archive = new MenuFlyoutItem { Text = Ui.T("habits.archive"), Icon = new FontIcon { Glyph = "\uE7B8" } };
        archive.Click += async (_, _) => await Guard(async () =>
        {
            await App.Host.Get<IHabitRepository>().ArchiveAsync(item.Id);
            await vm.LoadAsync();
        });
        flyout.Items.Add(archive);
    }

    private static async Task Guard(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Hành động trên thẻ lỗi", ex);
        }
    }
}
