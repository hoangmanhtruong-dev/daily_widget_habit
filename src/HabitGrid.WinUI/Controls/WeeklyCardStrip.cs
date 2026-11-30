using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Insights;
using HabitGrid.Presentation.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HabitGrid.WinUI.Controls;

/// <summary>
/// Zero-Box Weekly Recap &amp; Weekly Intent strip: flat hairline-separated sections directly on InspectorBrush,
/// 100% monochrome Fluent FontIcon glyphs (zero 3D emojis, zero warped oval pills).
/// </summary>
public sealed class WeeklyCardStrip : UserControl
{
    private readonly StackPanel _panel = new() { Spacing = 0 };

    public WeeklyCardStrip()
    {
        IsTabStop = false;
        Content = _panel;
    }

    public bool HasItems => _panel.Children.Count > 0;

    public async Task ReloadAsync()
    {
        Render(await App.Host.Get<WeeklyRecapService>().GetAsync());

        if (await App.Host.Get<WrappedService>().BannerAsync() is { } wrapped)
        {
            _panel.Children.Insert(0, BuildWrappedBanner(wrapped));
            Visibility = Visibility.Visible;
        }
    }

    private UIElement BuildWrappedBanner(MonthlyWrapped wrapped)
    {
        var month = new DateTime(wrapped.Year, wrapped.Month, 1).ToString("MMMM", Ui.CurrentCulture);
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        titleRow.Children.Add(new FontIcon
        {
            Glyph = "\uE734",
            FontSize = 13,
            Foreground = (Brush)Application.Current.Resources["AccentBrandBrush"]
        });
        titleRow.Children.Add(new TextBlock
        {
            Text = Ui.Loc.Format("wrapped.banner.title", month),
            Style = (Style)Application.Current.Resources["CardTitleTextStyle"],
            FontSize = 13.5,
            TextWrapping = TextWrapping.Wrap
        });

        var view = new Button
        {
            Content = Ui.T("wrapped.banner.view"),
            Style = (Style)Application.Current.Resources["MacPrimaryButtonStyle"],
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 6, 12, 6),
            FontSize = 12
        };
        AutomationProperties.SetName(view, Ui.T("wrapped.title"));
        view.Click += async (_, _) =>
        {
            await App.Host.Get<WrappedService>().DismissBannerAsync();
            await ReloadAsync();
            await HabitGrid.WinUI.Moments.WrappedDialog.ShowAsync(XamlRoot);
        };

        var later = new Button
        {
            Content = Ui.T("wrapped.banner.later"),
            Style = (Style)Application.Current.Resources["MacSecondaryButtonStyle"],
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 6, 12, 6),
            FontSize = 12
        };
        AutomationProperties.SetName(later, Ui.T("wrapped.banner.later"));
        later.Click += async (_, _) =>
        {
            await App.Host.Get<WrappedService>().DismissBannerAsync();
            await ReloadAsync();
        };

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(view);
        actions.Children.Add(later);

        var stack = new StackPanel { Spacing = 10 };
        stack.Children.Add(titleRow);
        stack.Children.Add(actions);

        return WrapSection(stack);
    }

    /// <summary>Dựng thẻ từ dữ liệu cho sẵn (smoke chụp ảnh thẻ tổng kết dù hôm nay không phải đầu tuần).</summary>
    public void Render(WeeklyCard card)
    {
        _panel.Children.Clear();

        if (card.Recap is { } recap)
        {
            _panel.Children.Add(BuildRecap(recap, card.Choices));
        }

        if (card.Intent is { } intent)
        {
            _panel.Children.Add(BuildIntent(intent));
        }

        Visibility = _panel.Children.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private UIElement BuildRecap(WeeklyRecap recap, IReadOnlyList<Habit> choices)
    {
        var culture = Ui.CurrentCulture;
        var textPrimary = (Brush)Application.Current.Resources["TextPrimaryBrush"];
        var textSecondary = (Brush)Application.Current.Resources["TextSecondaryBrush"];
        var textMuted = (Brush)Application.Current.Resources["TextMutedBrush"];
        var accentBrush = (Brush)Application.Current.Resources["AccentBrandBrush"];

        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(new TextBlock
        {
            Text = $"{Ui.T("weekly.title")} · {recap.WeekStart.ToString("dd/MM", culture)}–{recap.WeekEnd.ToString("dd/MM", culture)}".ToUpperInvariant(),
            Style = (Style)Application.Current.Resources["SectionHeaderStyle"],
            FontSize = 11,
            Foreground = textMuted,
            TextWrapping = TextWrapping.Wrap
        });

        var rate = recap.Rate is { } r ? $"{Math.Round(r * 100)}%" : "—";
        var delta = recap.Points is { } p and not 0 ? $"  {(p > 0 ? "▲" : "▼")} {Math.Abs(p)}" : string.Empty;
        var rateText = new TextBlock
        {
            Text = Ui.Loc.Format("weekly.rate", rate) + delta,
            FontSize = 18,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = textPrimary,
            TextWrapping = TextWrapping.Wrap
        };
        Microsoft.UI.Xaml.Documents.Typography.SetNumeralAlignment(rateText, FontNumeralAlignment.Tabular);
        stack.Children.Add(rateText);

        var facts = new List<string> { Ui.Loc.Format("weekly.checkins", recap.CheckIns), Ui.Loc.Format("weekly.perfect", recap.PerfectDays) };

        if (recap.BestDay is { } day)
        {
            facts.Add(Ui.Loc.Format("weekly.bestday", day.ToString("dddd", culture)));
        }

        if (recap.BestHabit is { } best)
        {
            facts.Add(Ui.Loc.Format("weekly.besthabit", best.Name));
        }

        stack.Children.Add(new TextBlock
        {
            Text = string.Join(" · ", facts),
            Style = (Style)Application.Current.Resources["BodySecondaryTextStyle"],
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap
        });

        var tip = recap.Tip == RecapTipKind.FocusWeakest && recap.WeakestHabit is { } weak
            ? Ui.Loc.Format("weekly.tip.FocusWeakest", weak.Name, Math.Round(weak.Rate * 100))
            : Ui.T("weekly.tip." + recap.Tip);

        var tipRow = new Grid { ColumnSpacing = 8 };
        tipRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tipRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tipRow.Children.Add(new FontIcon
        {
            Glyph = "\uE82F",
            FontSize = 12,
            Foreground = accentBrush,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 3, 0, 0)
        });
        var tipText = new TextBlock
        {
            Text = tip,
            FontSize = 12,
            Foreground = textPrimary,
            TextWrapping = TextWrapping.Wrap
        };
        Grid.SetColumn(tipText, 1);
        tipRow.Children.Add(tipText);
        stack.Children.Add(tipRow);

        if (choices.Count > 0)
        {
            stack.Children.Add(new TextBlock
            {
                Text = Ui.T("weekly.intent.pick"),
                FontSize = 11.5,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = textSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });

            var choiceList = new StackPanel { Spacing = 6 };
            foreach (var habit in choices)
            {
                var captured = habit;
                var habitColor = HabitCard.ResolveHabitColor(habit.ColorHue);
                var habitBrush = new SolidColorBrush(habitColor);
                var iconBadge = new Border
                {
                    Width = 22,
                    Height = 22,
                    CornerRadius = new CornerRadius(11),
                    Background = new SolidColorBrush(Color.FromArgb(31, habitColor.R, habitColor.G, habitColor.B)),
                    Child = new FontIcon
                    {
                        Glyph = HabitCard.ResolveVectorGlyph(habit.Icon.Value, habit.Name),
                        FontSize = 11,
                        Foreground = habitBrush
                    }
                };
                var btnContent = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        iconBadge,
                        new TextBlock
                        {
                            Text = habit.Name,
                            FontSize = 12.5,
                            VerticalAlignment = VerticalAlignment.Center,
                            TextTrimming = TextTrimming.CharacterEllipsis
                        }
                    }
                };

                var btn = new Button
                {
                    Content = btnContent,
                    Style = (Style)Application.Current.Resources["MacSecondaryButtonStyle"],
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(10, 6, 10, 6)
                };
                AutomationProperties.SetName(btn, habit.Name);
                btn.Click += async (_, _) =>
                {
                    await App.Host.Get<WeeklyRecapService>().SetIntentAsync(captured.Id);
                    await ReloadAsync();
                };
                choiceList.Children.Add(btn);
            }

            stack.Children.Add(choiceList);
        }

        var seen = new Button
        {
            Content = Ui.T("weekly.seen"),
            Style = (Style)Application.Current.Resources["MacSecondaryButtonStyle"],
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 6, 12, 6),
            FontSize = 12,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 4, 0, 0)
        };
        AutomationProperties.SetName(seen, Ui.T("weekly.seen"));
        seen.Click += async (_, _) =>
        {
            await App.Host.Get<WeeklyRecapService>().DismissAsync();
            await ReloadAsync();
        };
        stack.Children.Add(seen);

        return WrapSection(stack);
    }

    private UIElement BuildIntent(IntentProgress intent)
    {
        var textMuted = (Brush)Application.Current.Resources["TextMutedBrush"];
        var accentBrush = (Brush)Application.Current.Resources["AccentBrandBrush"];

        var head = new Grid { ColumnSpacing = 8 };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        titleRow.Children.Add(new FontIcon { Glyph = "\uE735", FontSize = 11, Foreground = accentBrush });
        titleRow.Children.Add(new TextBlock
        {
            Text = Ui.T("weekly.intent.title").ToUpperInvariant(),
            Style = (Style)Application.Current.Resources["SectionHeaderStyle"],
            FontSize = 11,
            Foreground = textMuted
        });

        var titles = new StackPanel { Spacing = 4 };
        titles.Children.Add(titleRow);
        titles.Children.Add(new TextBlock
        {
            Text = Ui.Loc.Format("weekly.intent.progress", intent.Name, intent.Done, intent.Due),
            Style = (Style)Application.Current.Resources["BodySecondaryTextStyle"],
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap
        });
        head.Children.Add(titles);

        var clear = new Button
        {
            Content = Ui.T("weekly.intent.clear"),
            Style = (Style)Application.Current.Resources["MacSecondaryButtonStyle"],
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 5, 10, 5),
            FontSize = 11.5
        };
        AutomationProperties.SetName(clear, Ui.T("weekly.intent.clear"));
        clear.Click += async (_, _) =>
        {
            await App.Host.Get<WeeklyRecapService>().SetIntentAsync(null);
            await ReloadAsync();
        };
        Grid.SetColumn(clear, 1);
        head.Children.Add(clear);

        var track = new Grid { Height = 5, CornerRadius = new CornerRadius(2.5), Background = (Brush)Application.Current.Resources["HeatEmptyBrush"] };
        var fill = new Border { CornerRadius = new CornerRadius(2.5), HorizontalAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(HabitCard.ResolveHabitColor(intent.ColorHue)) };
        track.Children.Add(fill);
        track.SizeChanged += (_, e) => fill.Width = e.NewSize.Width * intent.Fraction;
        AutomationProperties.SetName(track, $"{intent.Name}: {intent.Done}/{intent.Due}");

        var stack = new StackPanel { Spacing = 10 };
        stack.Children.Add(head);
        stack.Children.Add(track);
        return WrapSection(stack);
    }

    private static Border WrapSection(UIElement child) => new()
    {
        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
        BorderBrush = (Brush)Application.Current.Resources["BorderSubtleBrush"],
        BorderThickness = new Thickness(0, 0, 0, 1),
        Padding = new Thickness(0, 16, 0, 16),
        Child = child
    };
}
