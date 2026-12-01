using HabitGrid.Core.Domain;
using HabitGrid.Presentation.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HabitGrid.WinUI.Controls;

/// <summary>
/// Khu "Gợi ý habit" (6 template 1 chạm) hiện bên dưới Heatmap khi người dùng có ít hơn 3 thói quen.
/// </summary>
public sealed class SuggestedHabitsCard : UserControl
{
    private readonly TextBlock _title = new();
    private readonly TextBlock _subtitle = new();
    private readonly Grid _grid = new();
    private HashSet<string> _existingNames = new(StringComparer.OrdinalIgnoreCase);

    public event EventHandler<SuggestedHabitTemplate>? TemplateSelected;

    public SuggestedHabitsCard()
    {
        var root = new Border
        {
            Style = (Style)Application.Current.Resources["CardBorder"],
            Padding = new Thickness(20, 18, 20, 18)
        };

        var stack = new StackPanel { Spacing = 14 };

        var header = new StackPanel { Spacing = 2 };
        _title.FontSize = 15;
        _title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        _title.Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"];
        _subtitle.FontSize = 12;
        _subtitle.Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"];
        header.Children.Add(_title);
        header.Children.Add(_subtitle);
        stack.Children.Add(header);

        _grid.ColumnSpacing = 10;
        _grid.RowSpacing = 10;
        stack.Children.Add(_grid);

        root.Child = stack;
        Content = root;

        SizeChanged += (_, e) => Rebuild(e.NewSize.Width);
        Refresh([]);
    }

    public void Refresh(IEnumerable<string> existingHabitNames)
    {
        _existingNames = new HashSet<string>(existingHabitNames, StringComparer.OrdinalIgnoreCase);
        _title.Text = "✨ " + Ui.T("today.suggest.title");
        _subtitle.Text = Ui.T("today.suggest.subtitle");
        Rebuild(ActualWidth);
    }

    private void Rebuild(double width)
    {
        _grid.Children.Clear();
        _grid.ColumnDefinitions.Clear();
        _grid.RowDefinitions.Clear();

        var cols = width > 0 && width < 520 ? 1 : 2;
        for (var c = 0; c < cols; c++)
        {
            _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        var items = SuggestedHabitCatalog.All;
        var rows = (int)Math.Ceiling(items.Count / (double)cols);
        for (var r = 0; r < rows; r++)
        {
            _grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        for (var i = 0; i < items.Count; i++)
        {
            var tpl = items[i];
            var name = Ui.T(tpl.NameKey);
            var exists = _existingNames.Contains(name);

            var row = new Grid { ColumnSpacing = 10 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            row.Children.Add(new TextBlock
            {
                Text = tpl.Emoji,
                FontSize = 20,
                VerticalAlignment = VerticalAlignment.Center
            });

            var textCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
            textCol.Children.Add(new TextBlock
            {
                Text = name,
                FontSize = 13.5,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"],
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            var meta = tpl.Kind switch
            {
                HabitKind.Duration => $"{tpl.Target} {Ui.T(tpl.UnitKey!)}",
                HabitKind.Count => $"{tpl.Target} {Ui.T(tpl.UnitKey!)}",
                _ => Ui.GroupTitle(tpl.TimeOfDay)
            };
            textCol.Children.Add(new TextBlock
            {
                Text = meta,
                FontSize = 11.5,
                Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"]
            });
            Grid.SetColumn(textCol, 1);
            row.Children.Add(textCol);

            var badge = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(14),
                Background = exists
                    ? new SolidColorBrush(Color.FromArgb(0x28, 0x22, 0xC5, 0x5E))
                    : (Brush)Application.Current.Resources["AccentGradientBrush"],
                Child = new TextBlock
                {
                    Text = exists ? "✓" : "+",
                    FontSize = 14,
                    FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                    Foreground = (Brush)Application.Current.Resources["OnGradientBrush"],
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetColumn(badge, 2);
            row.Children.Add(badge);

            var btn = new Button
            {
                Content = row,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(14, 11, 12, 11),
                CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                IsEnabled = !exists
            };
            AutomationProperties.SetName(btn, name);
            ToolTipService.SetToolTip(btn, exists ? Ui.T("today.suggest.added") : Ui.T("today.suggest.clickToAdd"));
            btn.Click += (_, _) => TemplateSelected?.Invoke(this, tpl);

            Grid.SetRow(btn, i / cols);
            Grid.SetColumn(btn, i % cols);
            _grid.Children.Add(btn);
        }
    }
}
