using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using HabitGrid.Platform.Desktop;
using HabitGrid.Presentation.Services;

namespace HabitGrid.WidgetHost;

/// <summary>
/// Widget "Today List" ghim desktop (Obsidian Carbon Bento 6.0): thanh tiến độ xanh ngọc–xanh dương + danh sách thói quen hôm nay.
/// Bấm dòng = check (đếm: +1) kèm spring bounce, chuột phải = −1. Kéo tiêu đề khi giữ Alt hoặc ở chế độ sắp xếp.
/// </summary>
public sealed class TodayListWindow : Window
{
    private readonly QuickCheckInModel _model;
    private readonly Func<QuickItem, int, Task> _onAction;
    private readonly StackPanel _rows = new() { Margin = new Thickness(0, 10, 0, 0) };
    private readonly TextBlock _progress = new();
    private readonly Border _progressPill = new()
    {
        CornerRadius = new CornerRadius(10),
        Padding = new Thickness(9, 2, 9, 2),
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly Border _barFill = new() { Height = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Border _barTrack = new() { Height = 6, CornerRadius = new CornerRadius(3) };
    private readonly Border _root = new() { CornerRadius = new CornerRadius(22), Padding = new Thickness(18, 16, 18, 16) };
    private readonly TextBlock _title = new();
    private bool _dark = true;
    private int _streak;

    public TodayListWindow(QuickCheckInModel model, Func<QuickItem, int, Task> onAction)
    {
        _model = model;
        _onAction = onAction;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        Width = 300;
        Title = "HabitGrid Today";

        _title.FontSize = 18;
        _title.FontWeight = FontWeights.Bold;
        _title.VerticalAlignment = VerticalAlignment.Center;

        _progress.FontSize = 12;
        _progress.FontWeight = FontWeights.Bold;
        _progress.HorizontalAlignment = HorizontalAlignment.Center;
        _progress.VerticalAlignment = VerticalAlignment.Center;
        _progressPill.Child = _progress;

        var header = new Grid { Cursor = Cursors.Arrow };
        header.Children.Add(_title);
        header.Children.Add(_progressPill);
        header.MouseLeftButtonDown += OnHeaderMouseDown;

        var bar = new Grid { Margin = new Thickness(0, 11, 0, 0) };
        bar.Children.Add(_barTrack);
        bar.Children.Add(_barFill);
        bar.SizeChanged += (_, _) => UpdateBar();

        var stack = new StackPanel();
        stack.Children.Add(header);
        stack.Children.Add(bar);
        stack.Children.Add(_rows);

        _root.Child = stack;
        Content = _root;
    }

    /// <summary>Đang ở chế độ sắp xếp (kéo thả không cần giữ Alt).</summary>
    public bool EditMode { get; set; }

    /// <summary>Chế độ Kín đáo toàn cục: che tên thói quen nhạy cảm trên màn hình nền.</summary>
    public bool GlobalDiscreet { get; set; }

    /// <summary>Chuỗi ngày hiện tại để hiện trên thẻ ăn mừng 100%.</summary>
    public int CurrentStreak
    {
        get => _streak;
        set => _streak = Math.Max(0, value);
    }

    /// <summary>Người dùng vừa kéo cửa sổ xong (để lưu vị trí).</summary>
    public event EventHandler? Moved;

    public void ApplyTheme(bool dark)
    {
        _dark = dark;
        Render();
    }

    public void Render()
    {
        var fore = WidgetStyle.Brush(_dark ? WidgetStyle.TextPrimaryDark : WidgetStyle.TextPrimaryLight);
        var sub = WidgetStyle.Brush(_dark ? WidgetStyle.TextSecondaryDark : WidgetStyle.TextSecondaryLight);
        var doneFore = WidgetStyle.Brush(_dark ? WidgetStyle.TextDoneDark : WidgetStyle.TextDoneLight);

        _root.Background = WidgetStyle.SurfaceGradient(_dark);
        _root.BorderBrush = WidgetStyle.SurfaceRimBrush(_dark);
        _root.BorderThickness = new Thickness(1);

        _title.Text = HostText.Today;
        _title.Foreground = fore;

        var allDone = _model.DueCount > 0 && _model.DoneCount == _model.DueCount;
        _progress.Text = HostText.Progress(_model.DoneCount, _model.DueCount);
        _progress.Foreground = allDone ? WidgetStyle.Brush(WidgetStyle.OnAccent) : fore;
        _progressPill.Background = allDone
            ? WidgetStyle.AccentGradient()
            : WidgetStyle.Brush(_dark ? Color.FromArgb(0x28, 0x2D, 0xD4, 0xBF) : Color.FromArgb(0x1E, 0x0D, 0x94, 0x88));
        _progressPill.BorderBrush = allDone
            ? Brushes.Transparent
            : WidgetStyle.AccentBorderBrush(_dark ? (byte)0x66 : (byte)0x55);
        _progressPill.BorderThickness = new Thickness(allDone ? 0 : 1);

        _barTrack.Background = WidgetStyle.TrackBrush(_dark);
        _barFill.Background = WidgetStyle.AccentGradient();
        UpdateBar();

        _rows.Children.Clear();

        if (_model.Items.Count == 0)
        {
            _rows.Children.Add(new TextBlock
            {
                Text = HostText.NothingDue,
                Foreground = sub,
                FontSize = 13,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 12, 0, 6)
            });
        }
        else
        {
            foreach (var item in _model.Filter(null))
            {
                _rows.Children.Add(BuildRow(item, fore, sub, doneFore));
            }
        }

        if (_model.QuickTodos.Count > 0)
        {
            _rows.Children.Add(new TextBlock
            {
                Text = HostText.QuickTodoHeader.ToUpperInvariant(),
                Foreground = sub,
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(4, 10, 0, 4)
            });

            foreach (var todo in _model.QuickTodos)
            {
                _rows.Children.Add(BuildTodoRow(todo, fore, sub, doneFore));
            }
        }

        if (allDone)
        {
            _rows.Children.Add(BuildCelebrationBanner(fore, sub));
        }
    }

    public DesktopHostResult Pin(DesktopHostService host, DesktopPinningMode mode)
    {
        var handle = new WindowInteropHelper(this).EnsureHandle();
        return host.Attach(handle, mode);
    }

    private UIElement BuildCelebrationBanner(Brush fore, Brush sub)
    {
        var banner = new Border
        {
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12, 10, 12, 10),
            Margin = new Thickness(0, 10, 0, 0),
            Background = WidgetStyle.AccentSoftGradient(_dark ? (byte)0x30 : (byte)0x26),
            BorderBrush = WidgetStyle.AccentBorderBrush(0x55),
            BorderThickness = new Thickness(1)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());

        var buddy = new TextBlock
        {
            Text = "🥳",
            FontSize = 22,
            FontFamily = new FontFamily("Segoe UI Emoji"),
            Foreground = fore,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0)
        };
        grid.Children.Add(buddy);

        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(new TextBlock
        {
            Text = HostText.AllDone,
            Foreground = fore,
            FontSize = 13,
            FontWeight = FontWeights.Bold
        });
        texts.Children.Add(new TextBlock
        {
            Text = HostText.TodayAllDoneSub(_streak),
            Foreground = sub,
            FontSize = 11,
            Margin = new Thickness(0, 1, 0, 0),
            TextWrapping = TextWrapping.Wrap
        });
        Grid.SetColumn(texts, 1);
        grid.Children.Add(texts);

        banner.Child = grid;
        return banner;
    }

    private UIElement BuildRow(QuickItem item, Brush fore, Brush sub, Brush doneFore)
    {
        var normalBg = WidgetStyle.CardFillBrush(_dark);
        var hoverBg = WidgetStyle.CardHoverBrush(_dark);
        var borderBrush = WidgetStyle.CardBorderBrush(_dark);

        var card = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 7, 10, 7),
            Margin = new Thickness(0, 0, 0, 5),
            Background = normalBg,
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand
        };

        var checkBorder = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(11),
            BorderThickness = new Thickness(item.IsDone ? 0 : 1.75),
            BorderBrush = item.IsDone ? Brushes.Transparent : WidgetStyle.Brush(_dark ? Color.FromArgb(0x88, 0xB8, 0xC7, 0xE0) : Color.FromArgb(0x55, 0x0F, 0x17, 0x2A)),
            Background = item.IsDone ? WidgetStyle.AccentGradient() : Brushes.Transparent,
            VerticalAlignment = VerticalAlignment.Center
        };

        if (item.IsDone)
        {
            checkBorder.Child = new TextBlock
            {
                Text = "✓",
                Foreground = WidgetStyle.Brush(WidgetStyle.OnAccent),
                FontSize = 12.5,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        var emoji = new TextBlock
        {
            Text = WidgetStyle.ExtractEmoji(item.Habit.Icon.Value),
            FontSize = 14,
            FontFamily = new FontFamily("Segoe UI Emoji"),
            Foreground = fore,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 6, 0)
        };

        var isGoal = _model.IsGoalOfDay(item.Id);
        var displayName = WidgetStyle.MaskName(item.Name, item.Habit.IsDiscreet, GlobalDiscreet);
        var name = new TextBlock
        {
            Text = isGoal ? $"🎯 {displayName}" : displayName,
            Foreground = item.IsDone || item.IsSkipped ? doneFore : fore,
            TextDecorations = item.IsDone ? TextDecorations.Strikethrough : null,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 13.5,
            FontWeight = item.IsDone ? FontWeights.Normal : FontWeights.Medium
        };

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(checkBorder);
        Grid.SetColumn(emoji, 1);
        row.Children.Add(emoji);
        Grid.SetColumn(name, 2);
        row.Children.Add(name);

        if (item.IsNumeric)
        {
            var badge = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Background = item.IsDone
                    ? WidgetStyle.AccentSoftGradient(_dark ? (byte)0x3C : (byte)0x2C)
                    : WidgetStyle.GlassControlFillBrush(_dark),
                Child = new TextBlock
                {
                    Text = $"{item.Value}/{item.Target}",
                    Foreground = item.IsDone ? fore : sub,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold
                }
            };
            Grid.SetColumn(badge, 3);
            row.Children.Add(badge);
        }

        card.Child = row;
        card.MouseEnter += (_, _) => card.Background = hoverBg;
        card.MouseLeave += (_, _) => card.Background = normalBg;

        card.MouseLeftButtonUp += async (_, e) =>
        {
            e.Handled = true;
            WidgetStyle.PlayBounce(card);
            await _onAction(item, 0);
        };
        card.MouseRightButtonUp += async (_, e) =>
        {
            e.Handled = true;
            WidgetStyle.PlayBounce(card, 0.97);
            await _onAction(item, -1);
        };
        return card;
    }

    private UIElement BuildTodoRow(HabitGrid.Core.Domain.QuickTodo todo, Brush fore, Brush sub, Brush doneFore)
    {
        var normalBg = WidgetStyle.CardElevatedBrush(_dark);
        var hoverBg = WidgetStyle.CardHoverBrush(_dark);

        var card = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(9, 5, 9, 5),
            Margin = new Thickness(0, 0, 0, 4),
            Background = normalBg,
            BorderBrush = WidgetStyle.CardBorderBrush(_dark),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand
        };

        var box = new Border
        {
            Width = 17,
            Height = 17,
            CornerRadius = new CornerRadius(5),
            BorderThickness = new Thickness(todo.IsDone ? 0 : 1.5),
            BorderBrush = sub,
            Background = todo.IsDone ? WidgetStyle.AccentGradient() : Brushes.Transparent,
            VerticalAlignment = VerticalAlignment.Center,
            Child = todo.IsDone
                ? new TextBlock
                {
                    Text = "✓",
                    Foreground = WidgetStyle.Brush(WidgetStyle.OnAccent),
                    FontSize = 10.5,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
                : null
        };

        var title = new TextBlock
        {
            Text = todo.Title,
            Foreground = todo.IsDone ? doneFore : fore,
            TextDecorations = todo.IsDone ? TextDecorations.Strikethrough : null,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
            FontSize = 12.5
        };

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(title, 1);
        row.Children.Add(box);
        row.Children.Add(title);
        card.Child = row;

        card.MouseEnter += (_, _) => card.Background = hoverBg;
        card.MouseLeave += (_, _) => card.Background = normalBg;

        card.MouseLeftButtonUp += async (_, e) =>
        {
            e.Handled = true;
            WidgetStyle.PlayBounce(card);
            await _model.ToggleQuickTodoAsync(todo);
            await _model.LoadAsync(_model.Today);
            Render();
        };

        return card;
    }

    private void UpdateBar()
    {
        var width = _barTrack.ActualWidth;
        _barFill.Width = Math.Max(0, width * _model.Fraction);
    }

    private void OnHeaderMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!EditMode && !Keyboard.IsKeyDown(Key.LeftAlt) && !Keyboard.IsKeyDown(Key.RightAlt))
        {
            return;
        }

        try
        {
            DragMove();
            Moved?.Invoke(this, EventArgs.Empty);
        }
        catch (InvalidOperationException)
        {
            // Nút chuột đã nhả trước khi bắt đầu kéo.
        }
    }
}
