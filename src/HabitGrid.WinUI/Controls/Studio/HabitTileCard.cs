using HabitGrid.Core.Domain;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HabitGrid.WinUI.Controls.Studio;

/// <summary>
/// Chế độ xem 2 (Tile Grid Cards kiểu HabitKit): thẻ kính mờ sắc nét có lưới ô phát sáng theo cường độ
/// hoàn thành 14 ngày gần nhất và nút check-in 1 chạm ở góc phải.
/// </summary>
public sealed class HabitTileCard : UserControl
{
    private readonly HabitTodayItem _item;
    private readonly Border _shell;
    private readonly Button _checkBtn;

    public HabitTileCard(HabitTodayItem item, Action<HabitTodayItem>? onSelect = null)
    {
        _item = item;
        var privacy = App.Host.Get<PrivacyLockService>();

        var stack = new StackPanel { Spacing = 10 };

        // Top: Icon + Name + 1-tap check-in button
        var header = new Grid { ColumnSpacing = 8 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        header.Children.Add(new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(10),
            Background = Ui.SoftBrush(item.ColorHue),
            Child = new TextBlock
            {
                Text = Ui.IconText(item.Icon),
                FontSize = 17,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        });

        var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titleStack.Children.Add(new TextBlock
        {
            Text = privacy.FormatHabitName(item.Name, item.IsDiscreet),
            FontFamily = (FontFamily)Application.Current.Resources["DisplaySemiBoldFont"],
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            FontSize = 14,
            Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"],
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        titleStack.Children.Add(new TextBlock
        {
            Text = $"🔥 {item.Streak} · ⚡ {item.MomentumScore}" + (item.HasSubsteps && item.SubstepProgress is { } sp ? $" · ☑ {sp.CompletedCount}/{sp.TotalCount}" : ""),
            FontSize = 11.5,
            Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"]
        });
        Grid.SetColumn(titleStack, 1);
        header.Children.Add(titleStack);

        _checkBtn = new Button
        {
            Content = item.IsDone ? "✓" : "+",
            Width = 34,
            Height = 34,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(10),
            FontSize = 14,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            Background = item.IsDone ? Ui.Brush(item.ColorHue) : Ui.SoftBrush(item.ColorHue),
            Foreground = item.IsDone ? Ui.Brush("#FFFFFF") : Ui.Brush(item.ColorHue),
            BorderThickness = new Thickness(0),
            IsEnabled = !item.IsReadOnly
        };
        _checkBtn.Tapped += (_, e) => e.Handled = true;
        _checkBtn.Click += async (_, _) =>
        {
            HabitCard.TriggerCheckInSound(isCheckIn: !item.IsDone);
            await App.Host.Get<TodayViewModel>().CheckInAsync(item);
        };
        Grid.SetColumn(_checkBtn, 2);
        header.Children.Add(_checkBtn);
        stack.Children.Add(header);

        // Glowing 7-day / momentum tile strip (HabitKit look)
        var tiles = new Grid { ColumnSpacing = 4 };
        var statuses = item.LastSevenDays;
        var count = Math.Max(7, statuses.Count);
        for (var i = 0; i < count; i++)
        {
            tiles.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var st = i < statuses.Count ? statuses[i] : DayStatus.None;
            var cellBg = st switch
            {
                DayStatus.Done => Ui.Brush(item.ColorHue),
                DayStatus.Partial => Ui.BrushWithAlpha(item.ColorHue, 130),
                DayStatus.Frozen => Ui.BrushWithAlpha("#38BDF8", 160),
                DayStatus.Skipped => Ui.BrushWithAlpha("#94A3B8", 90),
                _ => (Brush)Application.Current.Resources["HeatEmptyBrush"]
            };

            var cell = new Border
            {
                Height = 20,
                CornerRadius = new CornerRadius(5),
                Background = cellBg
            };
            Grid.SetColumn(cell, i);
            tiles.Children.Add(cell);
        }
        stack.Children.Add(tiles);

        _shell = new Border
        {
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(14, 12, 14, 12),
            Background = (Brush)Application.Current.Resources["CardSurfaceBrush"],
            BorderBrush = item.IsDone
                ? Ui.BrushWithAlpha(item.ColorHue, 160)
                : (Brush)Application.Current.Resources["StrokeSubtleBrush"],
            BorderThickness = new Thickness(1),
            Child = stack
        };
        _shell.Tapped += (_, _) => onSelect?.Invoke(_item);
        Content = _shell;
    }
}
