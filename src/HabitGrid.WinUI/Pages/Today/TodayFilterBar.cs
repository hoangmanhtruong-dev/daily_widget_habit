using HabitGrid.Presentation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace HabitGrid.WinUI.Pages.Today;

/// <summary>
/// Responsive Graphite Teal pill filter bar (All / Pending / Done) + unchecked-first sort toggle.
/// Uses WrapPanel so pills and sort button wrap cleanly instead of colliding at narrow widths.
/// </summary>
public sealed class TodayFilterBar : UserControl
{
    private readonly TodayViewModel _vm;
    private readonly Button _allBtn;
    private readonly Button _pendingBtn;
    private readonly Button _doneBtn;
    private readonly ToggleButton _sortBtn;
    private readonly Control[] _focusOrder;
    private bool _syncing;

    public TodayFilterBar(TodayViewModel vm)
    {
        _vm = vm;
        IsTabStop = false;

        _allBtn = MakePill(TodayFilter.All);
        _pendingBtn = MakePill(TodayFilter.Pending);
        _doneBtn = MakePill(TodayFilter.Done);

        _sortBtn = new ToggleButton
        {
            Style = (Style)Application.Current.Resources["ChipStyle"],
            Padding = new Thickness(14, 6, 14, 6),
            MinHeight = 34,
            FontSize = 12,
            IsTabStop = true,
            UseSystemFocusVisuals = true
        };
        _sortBtn.Click += (_, _) =>
        {
            if (_syncing)
            {
                return;
            }

            _vm.SortUncheckedFirst = _sortBtn.IsChecked == true;
            Refresh();
        };

        _focusOrder = [_allBtn, _pendingBtn, _doneBtn, _sortBtn];
        for (var i = 0; i < _focusOrder.Length; i++)
        {
            var idx = i;
            _focusOrder[i].KeyDown += (_, e) => HandleHorizontalNav(idx, e);
        }

        var wrap = new HabitGrid.WinUI.Controls.WrapPanel
        {
            HorizontalSpacing = 8,
            VerticalSpacing = 8
        };
        wrap.Children.Add(_allBtn);
        wrap.Children.Add(_pendingBtn);
        wrap.Children.Add(_doneBtn);
        wrap.Children.Add(_sortBtn);

        Content = wrap;
        Refresh();
    }

    private void HandleHorizontalNav(int index, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Right && index + 1 < _focusOrder.Length)
        {
            _focusOrder[index + 1].Focus(FocusState.Keyboard);
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Left && index - 1 >= 0)
        {
            _focusOrder[index - 1].Focus(FocusState.Keyboard);
            e.Handled = true;
        }
    }

    private Button MakePill(TodayFilter filter)
    {
        var btn = new Button
        {
            Padding = new Thickness(14, 6, 14, 6),
            CornerRadius = new CornerRadius(18),
            FontSize = 12.5,
            MinHeight = 34,
            BorderThickness = new Thickness(1),
            IsTabStop = true,
            UseSystemFocusVisuals = true
        };
        btn.Click += (_, _) =>
        {
            if (_vm.Filter != filter)
            {
                _vm.Filter = filter;
                Refresh();
            }
        };
        return btn;
    }

    public void Refresh()
    {
        _syncing = true;
        try
        {
            var allLabel = Ui.Loc.Format("today.filter.all", _vm.ScheduledCount);
            var pendingLabel = Ui.Loc.Format("today.filter.pending", _vm.PendingCount);
            var doneLabel = Ui.Loc.Format("today.filter.done", _vm.DoneFilterCount);

            ApplyPill(_allBtn, allLabel, _vm.Filter == TodayFilter.All);
            ApplyPill(_pendingBtn, pendingLabel, _vm.Filter == TodayFilter.Pending);
            ApplyPill(_doneBtn, doneLabel, _vm.Filter == TodayFilter.Done);

            var sortLabel = Ui.T("today.filter.uncheckedFirst");
            _sortBtn.Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children =
                {
                    new FontIcon { Glyph = "\uE8CB", FontSize = 12 },
                    new TextBlock { Text = sortLabel, FontSize = 12, VerticalAlignment = VerticalAlignment.Center }
                }
            };
            _sortBtn.IsChecked = _vm.SortUncheckedFirst;
            AutomationProperties.SetName(_sortBtn, sortLabel);
            ToolTipService.SetToolTip(_sortBtn, sortLabel);
        }
        finally
        {
            _syncing = false;
        }
    }

    private static void ApplyPill(Button button, string label, bool selected)
    {
        button.Content = label;
        AutomationProperties.SetName(button, label);
        button.FontWeight = selected
            ? Microsoft.UI.Text.FontWeights.SemiBold
            : Microsoft.UI.Text.FontWeights.Normal;
        button.Background = selected
            ? (Brush)Application.Current.Resources["AccentTintBrush"]
            : (Brush)Application.Current.Resources["CardIdleBrush"];
        button.Foreground = selected
            ? (Brush)Application.Current.Resources["TextPrimaryBrush"]
            : (Brush)Application.Current.Resources["TextSecondaryBrush"];
        button.BorderBrush = selected
            ? (Brush)Application.Current.Resources["BorderActiveBrush"]
            : (Brush)Application.Current.Resources["StrokeSubtleBrush"];
    }
}
