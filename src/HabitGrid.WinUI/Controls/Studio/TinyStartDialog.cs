using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.AntiProcrastination;
using HabitGrid.Core.Domain.Focus;
using HabitGrid.Presentation.Services;
using HabitGrid.WinUI.Pages;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HabitGrid.WinUI.Controls.Studio;

/// <summary>
/// Obsidian Bento modal for the FREE "⚡ 2m Tiny Start" anti-procrastination rescue workflow:
/// lets stuck users pick their friction blocker, read a calm CBT reframe from <see cref="TinyStartEngine"/>,
/// enter or pick a 2-minute micro-step, and launch a 02:00 Focus session immediately.
/// </summary>
public static class TinyStartDialog
{
    public static async Task<TinyStartPlan?> ShowAsync(
        XamlRoot root,
        Habit? habit = null,
        string? defaultTitle = null)
    {
        if (root is null)
        {
            return null;
        }

        var content = BuildContent(habit, defaultTitle, out var buildPlan);

        var dialog = StudioDialogs.ApplyTheme(new ContentDialog
        {
            XamlRoot = root,
            Content = content,
            PrimaryButtonText = "⚡ " + Ui.T("tinystart.start2m"),
            CloseButtonText = Ui.T("common.cancel"),
            DefaultButton = ContentDialogButton.Primary
        }, StatusKind.Info, 560.0);

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return null;
        }

        var plan = buildPlan();
        await LaunchTwoMinuteFocusAsync(plan);
        return plan;
    }

    internal static FrameworkElement BuildContentForSmoke(Habit? habit = null, string? defaultTitle = null) =>
        BuildContent(habit, defaultTitle, out _);

    private static FrameworkElement BuildContent(
        Habit? habit,
        string? defaultTitle,
        out Func<TinyStartPlan> buildPlan)
    {
        var prompts = TinyStartEngine.GetAllPrompts();
        var selectedBlocker = ProcrastinationBlocker.Overwhelmed;

        var panel = new StackPanel
        {
            Spacing = 12,
            Width = 480,
            Padding = new Thickness(2)
        };

        // Header
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        header.Children.Add(new Border
        {
            Width = 38,
            Height = 38,
            CornerRadius = new CornerRadius(10),
            Background = Res("AccentTintBrush"),
            BorderBrush = Res("BorderActiveBrush"),
            BorderThickness = new Thickness(1),
            Child = new TextBlock
            {
                Text = "⚡",
                FontSize = 18,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        });

        var titleCol = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        titleCol.Children.Add(new TextBlock
        {
            Text = Ui.T("tinystart.title"),
            Style = (Style)Application.Current.Resources["TitleDisplayTextStyle"],
            FontSize = 18
        });
        titleCol.Children.Add(new TextBlock
        {
            Text = Ui.T("tinystart.subtitle"),
            Style = (Style)Application.Current.Resources["BodySecondaryTextStyle"],
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap
        });
        header.Children.Add(titleCol);
        panel.Children.Add(header);

        // Optional linked habit / task pill
        var resolvedTitle = habit?.Name ?? defaultTitle;
        if (!string.IsNullOrWhiteSpace(resolvedTitle))
        {
            var badgeText = habit is not null
                ? $"{Ui.IconText(habit.Icon.Value)}  {habit.Name}"
                : $"🎯  {resolvedTitle.Trim()}";
            panel.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(999),
                Padding = new Thickness(10, 4, 10, 4),
                HorizontalAlignment = HorizontalAlignment.Left,
                Background = Res("Surface2Brush"),
                BorderBrush = Res("StrokeSubtleBrush"),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = badgeText,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Res("TextPrimaryBrush")
                }
            });
        }

        // CBT Blocker Chips
        var blockerWrap = new WrapPanel { HorizontalSpacing = 6, VerticalSpacing = 6 };
        var chipButtons = new List<(ProcrastinationBlocker Blocker, Button Btn)>();

        var reframeText = new TextBlock
        {
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
            Foreground = Res("TextPrimaryBrush")
        };
        var suggestionsWrap = new WrapPanel { HorizontalSpacing = 6, VerticalSpacing = 6 };

        var stepBox = new TextBox
        {
            PlaceholderText = Ui.T("tinystart.stepPlaceholder"),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(10, 8, 10, 8),
            FontSize = 13,
            MaxLength = 140
        };
        AutomationProperties.SetName(stepBox, Ui.T("tinystart.stepPlaceholder"));

        void ApplyPrompt(ProcrastinationBlocker blocker)
        {
            selectedBlocker = blocker;
            var prompt = TinyStartEngine.GetPromptFor(blocker);
            reframeText.Text = prompt.ReframeMessage;

            foreach (var (b, btn) in chipButtons)
            {
                var active = b == blocker;
                btn.Background = active ? Res("AccentTintBrush") : Res("Surface2Brush");
                btn.BorderBrush = active ? Res("BorderActiveBrush") : Res("StrokeSubtleBrush");
                btn.Foreground = active ? Res("AccentBrandBrush") : Res("TextSecondaryBrush");
                btn.FontWeight = active ? FontWeights.Bold : FontWeights.SemiBold;
            }

            suggestionsWrap.Children.Clear();
            foreach (var suggestion in prompt.SuggestedMicroSteps)
            {
                var captured = suggestion;
                var pill = new Button
                {
                    Content = new TextBlock
                    {
                        Text = "+ " + captured,
                        FontSize = 11.5,
                        TextWrapping = TextWrapping.Wrap
                    },
                    Style = (Style)Application.Current.Resources["MonochromePillButton"],
                    Padding = new Thickness(10, 4, 10, 4),
                    MinHeight = 26,
                    CornerRadius = new CornerRadius(999)
                };
                AutomationProperties.SetName(pill, captured);
                pill.Click += (_, _) => stepBox.Text = captured;
                suggestionsWrap.Children.Add(pill);
            }
        }

        foreach (var prompt in prompts)
        {
            var captured = prompt.Blocker;
            var label = Ui.T(prompt.BlockerKey);
            var chip = new Button
            {
                Content = label,
                Padding = new Thickness(12, 5, 12, 5),
                MinHeight = 30,
                CornerRadius = new CornerRadius(999),
                BorderThickness = new Thickness(1),
                FontSize = 12
            };
            AutomationProperties.SetName(chip, label);
            chip.Click += (_, _) => ApplyPrompt(captured);
            chipButtons.Add((captured, chip));
            blockerWrap.Children.Add(chip);
        }

        panel.Children.Add(blockerWrap);

        // Live CBT Reframe Card + Quick-Fill Micro-Steps
        var cbtCard = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 10, 12, 10),
            Background = Res("Surface1Brush"),
            BorderBrush = Res("BorderActiveBrush"),
            BorderThickness = new Thickness(1),
            Child = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    reframeText,
                    suggestionsWrap
                }
            }
        };
        panel.Children.Add(cbtCard);

        // Borderless Micro-Step Input
        var inputShell = new Border
        {
            CornerRadius = new CornerRadius(10),
            Background = Res("Surface2Brush"),
            BorderBrush = Res("StrokeSubtleBrush"),
            BorderThickness = new Thickness(1),
            Child = stepBox
        };
        panel.Children.Add(inputShell);

        ApplyPrompt(selectedBlocker);

        buildPlan = () =>
        {
            var title = !string.IsNullOrWhiteSpace(resolvedTitle)
                ? resolvedTitle.Trim()
                : !string.IsNullOrWhiteSpace(stepBox.Text)
                    ? stepBox.Text.Trim()
                    : Ui.T("tinystart.title");

            return TinyStartEngine.CreatePlan(
                title: title,
                blocker: selectedBlocker,
                microStep: stepBox.Text,
                habitId: habit?.Id,
                durationSeconds: TinyStartEngine.DefaultDurationSeconds);
        };

        return panel;
    }

    private static async Task LaunchTwoMinuteFocusAsync(TinyStartPlan plan)
    {
        var minutes = Math.Max(1, (int)Math.Ceiling(plan.DurationSeconds / 60.0));

        if (App.MainWindowInstance is { } win)
        {
            if (win.CurrentPage is FocusPage focusPage)
            {
                await focusPage.StartTinyStartAsync(plan);
            }
            else
            {
                var model = App.Host.Get<FocusPageModel>();
                await model.LoadAsync();
                await model.StartAsync(new FocusChoice(FocusMode.Pomodoro, minutes, 0, plan.HabitId), DateTime.UtcNow);
            }

            win.StartTinyFocus(plan.HabitId, plan.MicroStep, minutes);
        }
        else
        {
            var model = App.Host.Get<FocusPageModel>();
            await model.LoadAsync();
            await model.StartAsync(new FocusChoice(FocusMode.Pomodoro, minutes, 0, plan.HabitId), DateTime.UtcNow);
        }

        _ = AppSound.PlayAsync(SoundToneKind.Increment);
    }

    private static Brush Res(string key) => (Brush)Application.Current.Resources[key];
}
