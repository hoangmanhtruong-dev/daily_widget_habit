using HabitGrid.Core.Domain;
using HabitGrid.Presentation.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HabitGrid.WinUI.Controls;

/// <summary>
/// Zero-Box Routine Strip: flat hairline-separated routine section designed to fit cleanly inside the 296px right rail
/// (and HabitsPage), using 100% monochrome Fluent FontIcon glyphs and non-clipping stacked action buttons.
/// </summary>
public sealed class RoutineStrip : UserControl
{
    private readonly StackPanel _panel = new() { Spacing = 0 };

    public RoutineStrip()
    {
        IsTabStop = false;
        Content = _panel;
    }

    /// <summary>Có ít nhất một routine đang hiển thị.</summary>
    public bool HasItems => _panel.Children.Count > 0;

    /// <summary>Phát khi người dùng check một bước hoặc xong cả routine (trang Hôm nay nạp lại thẻ).</summary>
    public event EventHandler? Changed;

    public async Task ReloadAsync(DateOnly day)
    {
        var progress = await App.Host.Get<RoutineService>().ProgressAsync(day);
        _panel.Children.Clear();

        foreach (var routine in progress)
        {
            _panel.Children.Add(BuildCard(routine, day));
        }

        Visibility = _panel.Children.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private UIElement BuildCard(RoutineProgress progress, DateOnly day)
    {
        var routine = progress.Routine;
        var accentBrush = (Brush)Application.Current.Resources["AccentBrandBrush"];
        var accentTint = (Brush)Application.Current.Resources["AccentTintBrush"];

        // Header: monochrome Fluent icon badge + routine name & progress (never crowded by buttons)
        var head = new Grid { ColumnSpacing = 10 };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var iconBadge = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(14),
            Background = accentTint,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new FontIcon
            {
                Glyph = HabitCard.ResolveVectorGlyph(routine.Icon.Value, routine.Name),
                FontSize = 13,
                Foreground = accentBrush
            }
        };
        head.Children.Add(iconBadge);

        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
        titles.Children.Add(new TextBlock
        {
            Text = routine.Name,
            Style = (Style)Application.Current.Resources["CardTitleTextStyle"],
            FontSize = 13.5,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        titles.Children.Add(new TextBlock
        {
            Text = progress.IsComplete ? Ui.T("routine.complete") : Ui.Loc.Format("routine.progress", progress.Done, progress.Total),
            Style = (Style)Application.Current.Resources["BodySecondaryTextStyle"],
            FontSize = 11.5
        });
        Grid.SetColumn(titles, 1);
        head.Children.Add(titles);

        // Clean 2-column action row (fits 296px rail cleanly with zero clipping!)
        var run = new Button
        {
            Style = (Style)Application.Current.Resources["MacSecondaryButtonStyle"],
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 6, 8, 6),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            IsEnabled = !progress.IsComplete,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 5,
                Children =
                {
                    new FontIcon { Glyph = "\uE916", FontSize = 11 },
                    new TextBlock { Text = Ui.T("routine.run.title"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center }
                }
            }
        };
        AutomationProperties.SetName(run, $"{Ui.T("routine.run.title")}: {routine.Name}");
        run.Click += async (_, _) =>
        {
            if (await Pages.RoutineRunDialog.ShowAsync(XamlRoot, routine, day))
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }
        };

        var all = new Button
        {
            Content = progress.IsComplete ? "Done" : Ui.T("routine.completeAll"),
            Style = (Style)Application.Current.Resources[progress.IsComplete ? "MacSecondaryButtonStyle" : "MacPrimaryButtonStyle"],
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 6, 8, 6),
            FontSize = 12,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            IsEnabled = !progress.IsComplete
        };
        AutomationProperties.SetName(all, $"{Ui.T("routine.completeAll")}: {routine.Name}");
        all.Click += async (_, _) =>
        {
            await App.Host.Get<RoutineService>().CompleteAllAsync(routine.Id, day);
            Changed?.Invoke(this, EventArgs.Empty);
        };

        var actions = new Grid { ColumnSpacing = 8 };
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        actions.Children.Add(run);
        Grid.SetColumn(all, 1);
        actions.Children.Add(all);

        var track = new Grid { Height = 5, CornerRadius = new CornerRadius(2.5), Background = (Brush)Application.Current.Resources["HeatEmptyBrush"] };
        var fill = new Border { CornerRadius = new CornerRadius(2.5), HorizontalAlignment = HorizontalAlignment.Left, Background = accentBrush };
        track.Children.Add(fill);
        track.SizeChanged += (_, e) => fill.Width = e.NewSize.Width * progress.Fraction;

        var steps = new StackPanel { Spacing = 6 };
        foreach (var step in progress.Steps)
        {
            steps.Children.Add(BuildStep(step, day));
        }

        var stack = new StackPanel { Spacing = 10 };
        stack.Children.Add(head);
        stack.Children.Add(track);
        stack.Children.Add(steps);
        stack.Children.Add(actions);

        return new Border
        {
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderBrush = (Brush)Application.Current.Resources["BorderSubtleBrush"],
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 16, 0, 16),
            Child = stack
        };
    }

    private UIElement BuildStep(RoutineStep step, DateOnly day)
    {
        var habitColor = HabitCard.ResolveHabitColor(step.ColorHue);
        var habitBrush = new SolidColorBrush(habitColor);
        var textPrimary = (Brush)Application.Current.Resources["TextPrimaryBrush"];
        var textMuted = (Brush)Application.Current.Resources["TextMutedBrush"];
        var borderSubtle = (Brush)Application.Current.Resources["BorderSubtleBrush"];

        var check = new FontIcon
        {
            Glyph = step.IsDone ? "\uE73E" : "\uEA3A",
            FontSize = 11,
            Foreground = step.IsDone ? habitBrush : textMuted,
            VerticalAlignment = VerticalAlignment.Center
        };

        var icon = new FontIcon
        {
            Glyph = HabitCard.ResolveVectorGlyph(step.Icon, step.Name),
            FontSize = 11,
            Foreground = habitBrush,
            VerticalAlignment = VerticalAlignment.Center
        };

        var label = new TextBlock
        {
            Text = step.Name,
            FontSize = 12.5,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = step.IsDone ? textMuted : textPrimary
        };

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { check, icon, label }
        };

        var button = new Button
        {
            Content = row,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(10, 7, 10, 7),
            CornerRadius = new CornerRadius(8),
            Background = step.IsDone
                ? new SolidColorBrush(Color.FromArgb(24, habitColor.R, habitColor.G, habitColor.B))
                : new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderBrush = step.IsDone
                ? new SolidColorBrush(Color.FromArgb(90, habitColor.R, habitColor.G, habitColor.B))
                : borderSubtle,
            BorderThickness = new Thickness(1)
        };
        AutomationProperties.SetName(button, $"{step.Name}, {Ui.T(step.IsDone ? "today.state.done" : "routine.pending")}");
        button.Click += async (_, _) =>
        {
            await new CheckInService(App.Host.Get<IDayLogRepository>(), App.Host.Get<ISettingsStore>())
                .ToggleAsync(step.HabitId, day);
            Changed?.Invoke(this, EventArgs.Empty);
        };
        return button;
    }
}
