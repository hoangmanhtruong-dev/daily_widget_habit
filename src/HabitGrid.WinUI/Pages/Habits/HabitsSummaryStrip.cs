using HabitGrid.Presentation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HabitGrid.WinUI.Pages.Habits;

/// <summary>Dải 4 chỉ số tổng quan Graphite Teal Bento với số tabular và đường kẻ hairline 1px.</summary>
public sealed class HabitsSummaryStrip : UserControl
{
    private readonly HabitsViewModel _vm;
    private readonly TextBlock _activeVal;
    private readonly TextBlock _activeLabel;
    private readonly Border _freePill;
    private readonly TextBlock _freePillText;
    private readonly TextBlock _rateVal;
    private readonly TextBlock _rateLabel;
    private readonly TextBlock _streakVal;
    private readonly TextBlock _streakLabel;
    private readonly TextBlock _archivedVal;
    private readonly TextBlock _archivedLabel;

    public HabitsSummaryStrip(HabitsViewModel vm)
    {
        _vm = vm;
        IsTabStop = false;

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        _freePillText = new TextBlock
        {
            FontSize = 10.5,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = (Brush)Application.Current.Resources["AccentBrandBrush"]
        };
        Microsoft.UI.Xaml.Documents.Typography.SetNumeralAlignment(_freePillText, FontNumeralAlignment.Tabular);
        _freePill = new Border
        {
            Background = (Brush)Application.Current.Resources["AccentTintBrush"],
            BorderBrush = (Brush)Application.Current.Resources["BorderActiveBrush"],
            BorderThickness = new Thickness(1),
            Padding = new Thickness(7, 2, 7, 2),
            CornerRadius = new CornerRadius(999),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _freePillText
        };

        var (c0, v0, l0) = MakeCell(_freePill);
        _activeVal = v0;
        _activeLabel = l0;
        Grid.SetColumn(c0, 0);
        grid.Children.Add(c0);

        grid.Children.Add(MakeDivider(1));

        var (c1, v1, l1) = MakeCell(null);
        _rateVal = v1;
        _rateLabel = l1;
        Grid.SetColumn(c1, 2);
        grid.Children.Add(c1);

        grid.Children.Add(MakeDivider(3));

        var (c2, v2, l2) = MakeCell(null);
        _streakVal = v2;
        _streakLabel = l2;
        Grid.SetColumn(c2, 4);
        grid.Children.Add(c2);

        grid.Children.Add(MakeDivider(5));

        var (c3, v3, l3) = MakeCell(null);
        _archivedVal = v3;
        _archivedLabel = l3;
        Grid.SetColumn(c3, 6);
        grid.Children.Add(c3);

        Content = new Border
        {
            Style = (Style)Application.Current.Resources["BentoModuleBorder"],
            Padding = new Thickness(0),
            Child = grid
        };
        Refresh();
    }

    private static Border MakeDivider(int column)
    {
        var divider = new Border
        {
            Width = 1,
            Background = (Brush)Application.Current.Resources["StrokeSubtleBrush"],
            Margin = new Thickness(0, 12, 0, 12)
        };
        Grid.SetColumn(divider, column);
        return divider;
    }

    private static (Border Cell, TextBlock Value, TextBlock Label) MakeCell(FrameworkElement? badge)
    {
        var lbl = new TextBlock
        {
            Style = (Style)Application.Current.Resources["SectionHeaderStyle"],
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };

        var val = new TextBlock
        {
            Style = (Style)Application.Current.Resources["MetricNumberStyle"],
            FontSize = 24,
            LineHeight = 28
        };

        var header = new Grid { ColumnSpacing = 8 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(lbl);

        if (badge is not null)
        {
            Grid.SetColumn(badge, 1);
            header.Children.Add(badge);
        }

        var stack = new StackPanel { Spacing = 3 };
        stack.Children.Add(header);
        stack.Children.Add(val);

        var cell = new Border
        {
            Padding = new Thickness(16, 12, 16, 12),
            Child = stack
        };
        return (cell, val, lbl);
    }

    public void Refresh()
    {
        _activeVal.Text = _vm.ActiveCount.ToString(Ui.CurrentCulture);
        _activeLabel.Text = Ui.T("habits.kpi.active").ToUpperInvariant();
        if (_vm.IsFreeLimited)
        {
            _freePill.Visibility = Visibility.Visible;
            _freePillText.Text = Ui.Loc.Format("habits.kpi.freeCap", _vm.ActiveCount, _vm.MaxActiveHabits);
            _freePillText.Foreground = (Brush)Application.Current.Resources["AccentBrandBrush"];
        }
        else
        {
            _freePill.Visibility = Visibility.Collapsed;
        }

        _rateVal.Text = _vm.AverageRate30 is { } r ? $"{r}%" : "—";
        _rateVal.Foreground = (Brush)Application.Current.Resources["AccentBrandBrush"];
        _rateLabel.Text = Ui.T("habits.kpi.avgRate").ToUpperInvariant();

        _streakVal.Text = _vm.BestStreak.ToString(Ui.CurrentCulture);
        _streakLabel.Text = Ui.T("habits.kpi.bestStreak").ToUpperInvariant();

        _archivedVal.Text = _vm.ArchivedCount.ToString(Ui.CurrentCulture);
        _archivedLabel.Text = Ui.T("habits.kpi.archived").ToUpperInvariant();

        AutomationProperties.SetName(this, $"{_activeLabel.Text}: {_activeVal.Text}, {_rateLabel.Text}: {_rateVal.Text}, {_streakLabel.Text}: {_streakVal.Text}");
    }
}
