using HabitGrid.Core.Domain;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HabitGrid.WinUI.Controls.Studio;

/// <summary>
/// Chế độ xem 1 (Compact Action Rows, cao 56px): Icon, Tên, nhãn Phase/Sub-steps, dải 7 ngày, Momentum score,
/// và Inline Action Pills (✓, +1/−1 hỗ trợ Dual âm từ 0, ▶ Focus). Bấm vào dòng mở Contextual Inspector.
/// </summary>
public sealed class HabitCompactRow : UserControl
{
    private readonly HabitTodayItem _item;
    private readonly Border _shell;
    private readonly TextBlock _nameText;
    private readonly TextBlock _metaText;
    private readonly Border _phaseBadge;
    private readonly TextBlock _phaseText;
    private readonly TextBlock _momentumText;
    private readonly MiniWeek _miniWeek;
    private readonly Button _minusBtn;
    private readonly Button _plusBtn;
    private readonly Button _focusBtn;
    private readonly Button _checkBtn;

    public HabitCompactRow(HabitTodayItem item, Action<HabitTodayItem>? onSelect = null)
    {
        _item = item;

        var grid = new Grid
        {
            MinHeight = 56,
            Padding = new Thickness(12, 8, 12, 8),
            ColumnSpacing = 10
        };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Icon
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Name + Meta
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // MiniWeek + Momentum
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Inline Actions

        // Icon badge
        var iconHost = new Border
        {
            Width = 36,
            Height = 36,
            CornerRadius = new CornerRadius(11),
            Background = Ui.SoftBrush(item.ColorHue),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = Ui.IconText(item.Icon),
                FontSize = 18,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        grid.Children.Add(iconHost);

        // Name + Phase + Substeps/Subtext
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        _nameText = new TextBlock
        {
            FontFamily = (FontFamily)Application.Current.Resources["DisplaySemiBoldFont"],
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            FontSize = 14,
            Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"],
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        _phaseText = new TextBlock
        {
            FontSize = 10,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            Foreground = (Brush)Application.Current.Resources["AccentBrandBrush"]
        };
        _phaseBadge = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(6, 1, 6, 1),
            Background = (Brush)Application.Current.Resources["AccentTintBrush"],
            Visibility = Visibility.Collapsed,
            VerticalAlignment = VerticalAlignment.Center,
            Child = _phaseText
        };
        titleRow.Children.Add(_nameText);
        titleRow.Children.Add(_phaseBadge);

        _metaText = new TextBlock
        {
            FontSize = 12,
            Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"],
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        info.Children.Add(titleRow);
        info.Children.Add(_metaText);
        Grid.SetColumn(info, 1);
        grid.Children.Add(info);

        // MiniWeek + Momentum
        var stats = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        _miniWeek = new MiniWeek { VerticalAlignment = VerticalAlignment.Center };
        _momentumText = new TextBlock
        {
            FontSize = 12,
            FontFamily = (FontFamily)Application.Current.Resources["DisplaySemiBoldFont"],
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"],
            VerticalAlignment = VerticalAlignment.Center
        };
        stats.Children.Add(_miniWeek);
        stats.Children.Add(_momentumText);
        Grid.SetColumn(stats, 2);
        grid.Children.Add(stats);

        // Inline Actions
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        _minusBtn = PillButton("−1");
        _plusBtn = PillButton("+1");
        _focusBtn = PillButton(Ui.T("today.inline.focus"));
        _checkBtn = PillButton("✓");
        _checkBtn.MinWidth = 34;

        actions.Children.Add(_minusBtn);
        actions.Children.Add(_plusBtn);
        actions.Children.Add(_focusBtn);
        actions.Children.Add(_checkBtn);
        Grid.SetColumn(actions, 3);
        grid.Children.Add(actions);

        _shell = new Border
        {
            CornerRadius = new CornerRadius(16),
            Background = (Brush)Application.Current.Resources["LiquidGlassBrush"],
            BorderBrush = (Brush)Application.Current.Resources["GlassStrokeBrush"],
            BorderThickness = new Thickness(1),
            Child = grid
        };

        _shell.Tapped += (_, _) => onSelect?.Invoke(_item);

        void Swallow(UIElement el) => el.Tapped += (_, e) => e.Handled = true;
        Swallow(_minusBtn);
        Swallow(_plusBtn);
        Swallow(_focusBtn);
        Swallow(_checkBtn);

        _minusBtn.Click += async (_, _) =>
        {
            var vm = App.Host.Get<TodayViewModel>();
            if (_item.Kind == HabitKind.Dual)
            {
                await vm.RecordDualNegativeAsync(_item);
            }
            else if (_item.Value > 0)
            {
                await vm.DecrementAsync(_item);
            }
        };
        _plusBtn.Click += async (_, _) =>
        {
            HabitCard.TriggerCheckInSound(isCheckIn: true);
            await App.Host.Get<TodayViewModel>().CheckInAsync(_item);
        };
        _checkBtn.Click += async (_, _) =>
        {
            HabitCard.TriggerCheckInSound(isCheckIn: !_item.IsDone);
            await App.Host.Get<TodayViewModel>().CheckInAsync(_item);
        };
        _focusBtn.Click += (_, _) =>
        {
            var minutes = Math.Clamp(_item.Target > 0 ? _item.Target : 25, 5, 60);
            App.MainWindowInstance?.StartInAppFocus(_item.Id, _item.Name, minutes);
        };

        Content = _shell;
        Refresh();
    }

    public void Refresh()
    {
        var privacy = App.Host.Get<PrivacyLockService>();
        _nameText.Text = privacy.FormatHabitName(_item.Name, _item.IsDiscreet);

        if (!string.IsNullOrWhiteSpace(_item.PhaseLabel))
        {
            _phaseText.Text = _item.PhaseLabel;
            _phaseBadge.Visibility = Visibility.Visible;
        }
        else
        {
            _phaseBadge.Visibility = Visibility.Collapsed;
        }

        var parts = new List<string>();
        if (_item.HasSubsteps && _item.SubstepProgress is { } sp)
        {
            parts.Add($"☑ {sp.CompletedCount}/{sp.TotalCount}");
        }
        if (_item.Kind == HabitKind.Dual)
        {
            parts.Add($"+{_item.Value}/{_item.Target}" + (_item.NegativeValue > 0 ? $" · −{_item.NegativeValue}" : ""));
        }
        else if (_item.Kind is HabitKind.Count or HabitKind.Duration)
        {
            parts.Add($"{_item.Value}/{_item.Target} {_item.Unit ?? (_item.Kind == HabitKind.Duration ? "m" : "")}".Trim());
        }
        if (_item.Streak > 0)
        {
            parts.Add($"🔥 {_item.Streak}");
        }
        if (_item.IsGoalOfDay)
        {
            parts.Add("★ ×2");
        }
        _metaText.Text = string.Join(" · ", parts);

        var todayVm = App.Host.Get<TodayViewModel>();
        _miniWeek.EndDate = todayVm.SelectedDay != default ? todayVm.SelectedDay : DateOnly.FromDateTime(DateTime.Today);
        _miniWeek.ColorHue = _item.ColorHue;
        _miniWeek.Statuses = _item.LastSevenDays;
        _momentumText.Text = $"⚡ {_item.MomentumScore}";

        var isCountLike = _item.Kind is HabitKind.Count or HabitKind.Dual;
        var isDuration = _item.Kind == HabitKind.Duration;
        _minusBtn.Visibility = isCountLike && !_item.IsReadOnly ? Visibility.Visible : Visibility.Collapsed;
        _minusBtn.IsEnabled = _item.Kind == HabitKind.Dual || _item.Value > 0;
        _plusBtn.Visibility = isCountLike && !_item.IsReadOnly ? Visibility.Visible : Visibility.Collapsed;
        _focusBtn.Visibility = isDuration && !_item.IsReadOnly ? Visibility.Visible : Visibility.Collapsed;
        _checkBtn.Visibility = !isCountLike && !_item.IsReadOnly ? Visibility.Visible : Visibility.Collapsed;

        _checkBtn.Background = _item.IsDone
            ? Ui.Brush(_item.ColorHue)
            : (Brush)Application.Current.Resources["CardIdleBrush"];
        _checkBtn.Foreground = _item.IsDone
            ? Ui.Brush("#FFFFFF")
            : (Brush)Application.Current.Resources["TextPrimaryBrush"];

        _shell.BorderBrush = _item.IsDone
            ? Ui.BrushWithAlpha(_item.ColorHue, 160)
            : (Brush)Application.Current.Resources["GlassStrokeBrush"];
    }

    private static Button PillButton(string text) => new()
    {
        Content = text,
        FontSize = 12,
        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        Padding = new Thickness(10, 4, 10, 4),
        MinWidth = 0,
        MinHeight = 0,
        CornerRadius = new CornerRadius(10),
        Background = (Brush)Application.Current.Resources["CardIdleBrush"],
        BorderBrush = (Brush)Application.Current.Resources["StrokeSubtleBrush"],
        BorderThickness = new Thickness(1)
    };
}
