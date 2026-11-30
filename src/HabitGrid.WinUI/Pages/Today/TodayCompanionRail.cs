using HabitGrid.Core.Domain.Dashboard;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HabitGrid.WinUI.Pages.Today;

/// <summary>
/// Candy Bento Dark right column Bento stack holding Mood card, Buddy Hero + Streak/QuickFocus row,
/// and customizable recap/routine/challenge strips ordered by <see cref="DashboardLayout"/>.
/// </summary>
public sealed class TodayCompanionRail : UserControl
{
    private readonly StackPanel _stack = new() { Spacing = 14 };
    private readonly Border _frame;

    public TodayCompanionRail()
    {
        IsTabStop = false;
        _frame = new Border
        {
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            Padding = new Thickness(10, 10, 28, 36),
            Child = _stack
        };
        Content = _frame;
    }

    /// <summary>Direct panel holding the 5 customizable dashboard sections (checked by SmokeRunner).</summary>
    public Panel ItemsPanel => _stack;

    public void SetPaddingMode(bool stacked, bool narrow) =>
        _frame.Padding = stacked
            ? new Thickness(0, 8, 0, 0)
            : narrow
                ? new Thickness(8, 10, 18, 32)
                : new Thickness(10, 10, 28, 36);

    public void ApplyLayout(DashboardLayout layout, IReadOnlyDictionary<string, FrameworkElement> sections)
    {
        _stack.Children.Clear();

        foreach (var (id, visible) in layout.Items)
        {
            if (id == DashboardSections.Week || !sections.TryGetValue(id, out var element))
            {
                continue;
            }

            if (element.Parent is Panel logicalParent)
            {
                logicalParent.Children.Remove(element);
            }
            else if (VisualTreeHelper.GetParent(element) is Panel visualParent)
            {
                visualParent.Children.Remove(element);
            }

            element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            _stack.Children.Add(element);
        }
    }
}
