using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using HabitGrid.Platform.Ipc;

namespace HabitGrid.WidgetHost;

/// <summary>
/// Quản lý chồng thẻ thông báo góc dưới-phải màn hình (tối đa 3 thẻ đồng thời) theo phong cách Graphite Teal Bento &amp; Warm Paper 6.0.
/// Không cướp focus bàn phím (<c>ShowActivated = false</c>), tự xếp lại vị trí khi có thẻ đóng và dọn sạch timer khi dispose.
/// </summary>
internal sealed class CornerToastManager : IDisposable
{
    private const int MaxVisible = 3;
    private const double RightMargin = 18;
    private const double BottomMargin = 16;
    private const double CardGap = 10;

    private readonly List<CornerToastWindow> _active = [];
    private bool _disposed;

    public void Show(
        ReminderToastPayload payload,
        bool dark,
        Func<string, Task>? onAction,
        Action? onOpenApp)
    {
        if (_disposed)
        {
            return;
        }

        while (_active.Count >= MaxVisible)
        {
            var oldest = _active[0];
            _active.RemoveAt(0);
            oldest.CloseImmediate();
        }

        var window = new CornerToastWindow(payload, dark, onAction, onOpenApp);
        window.Closed += (_, _) =>
        {
            if (_active.Remove(window))
            {
                Reflow();
            }
        };

        _active.Add(window);
        window.Show();
        window.UpdateLayout();
        Reflow();
        window.AnimateIn();
    }

    public void ApplyTheme(bool dark)
    {
        // Giữ nguyên các thẻ đang hiện trên màn hình; thẻ mới sinh sẽ lấy đúng theme hiện hành.
        foreach (var w in _active)
        {
            w.ApplyTheme(dark);
        }
    }

    private void Reflow()
    {
        var work = SystemParameters.WorkArea;
        var currentBottom = work.Bottom - BottomMargin;

        // Xếp từ dưới lên trên (thẻ mới nhất gần thanh taskbar nhất).
        for (var i = _active.Count - 1; i >= 0; i--)
        {
            var w = _active[i];
            var width = w.ActualWidth > 0 ? w.ActualWidth : 392;
            var height = w.ActualHeight > 0 ? w.ActualHeight : w.DesiredHeight;
            var left = Math.Round(work.Right - width - RightMargin);
            var top = Math.Round(currentBottom - height);
            w.PlaceAt(left, top);
            currentBottom = top - CardGap;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var w in _active.ToArray())
        {
            w.CloseImmediate();
        }

        _active.Clear();
    }
}

/// <summary>
/// Cửa sổ thông báo nổi góc dưới-phải đồng bộ Graphite Teal Liquid Glass (#141E35 / #263753 / #94F5D3 accent).
/// Rê chuột lên thẻ sẽ tạm dừng bộ đếm tự đóng để người dùng thoải mái đọc hoặc bấm nút nhanh.
/// </summary>
internal sealed class CornerToastWindow : Window
{
    private const double CardWidth = 368;
    private const double ShadowPadding = 12;

    private readonly ReminderToastPayload _payload;
    private readonly Func<string, Task>? _onAction;
    private readonly Action? _onOpenApp;
    private readonly DispatcherTimer _autoClose = new() { Interval = TimeSpan.FromSeconds(9) };
    private readonly Border _card;
    private readonly TranslateTransform _slide = new(0, 18);

    private bool _dark;
    private bool _closing;

    public CornerToastWindow(
        ReminderToastPayload payload,
        bool dark,
        Func<string, Task>? onAction,
        Action? onOpenApp)
    {
        _payload = payload;
        _dark = dark;
        _onAction = onAction;
        _onOpenApp = onOpenApp;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        Title = "HabitGrid Notification";

        _card = new Border
        {
            Width = CardWidth,
            CornerRadius = new CornerRadius(18),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(16, 14, 14, 14),
            Margin = new Thickness(ShadowPadding),
            RenderTransform = _slide,
            Effect = new DropShadowEffect
            {
                Color = Color.FromRgb(0x05, 0x0B, 0x16),
                Direction = 270,
                ShadowDepth = 8,
                BlurRadius = 20,
                Opacity = 0.55
            }
        };

        Content = _card;
        BuildContent();
        ApplyTheme(dark);

        _autoClose.Tick += (_, _) => FadeOutAndClose();
        _autoClose.Start();

        MouseEnter += (_, _) => _autoClose.Stop();
        MouseLeave += (_, _) =>
        {
            if (!_closing)
            {
                _autoClose.Interval = TimeSpan.FromSeconds(4.5);
                _autoClose.Start();
            }
        };

        Closed += (_, _) => _autoClose.Stop();
    }

    public double DesiredHeight => 124;

    public void PlaceAt(double left, double top)
    {
        Left = left;
        Top = top;
    }

    public void AnimateIn()
    {
        if (!ExtraWidgetWindow.Animations)
        {
            Opacity = 1;
            _slide.Y = 0;
            return;
        }

        Opacity = 0;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
        _slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(16, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
    }

    public void CloseImmediate()
    {
        _closing = true;
        _autoClose.Stop();
        try
        {
            Close();
        }
        catch
        {
            // Already closed.
        }
    }

    public void ApplyTheme(bool dark)
    {
        _dark = dark;
        _card.Background = WidgetStyle.SurfaceGradient(dark);
        _card.BorderBrush = _payload.IsStreakRescue
            ? WidgetStyle.Brush(Color.FromArgb(0x78, 0xFB, 0xBF, 0x24))
            : WidgetStyle.Brush(dark ? Color.FromArgb(0x55, 0x94, 0xF5, 0xD3) : WidgetStyle.TealLight);
        BuildContent();
    }

    private void BuildContent()
    {
        var accentFg = _dark ? WidgetStyle.AccentMint : WidgetStyle.TealLight;
        var primaryText = WidgetStyle.Brush(_dark ? WidgetStyle.TextPrimaryDark : WidgetStyle.TextPrimaryLight);
        var secondaryText = WidgetStyle.Brush(_dark ? WidgetStyle.TextSecondaryDark : WidgetStyle.TextSecondaryLight);
        var badgeBg = _payload.IsStreakRescue
            ? Color.FromArgb(0x2A, 0xFB, 0xBF, 0x24)
            : Color.FromArgb(0x28, 0x94, 0xF5, 0xD3);
        var badgeBorder = _payload.IsStreakRescue ? WidgetStyle.Amber : accentFg;

        var root = new StackPanel();

        // Header row: semantic icon badge + title + app label + close button
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var iconBadge = new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(11),
            Background = WidgetStyle.Brush(badgeBg),
            BorderBrush = WidgetStyle.Brush(Color.FromArgb(0x66, badgeBorder.R, badgeBorder.G, badgeBorder.B)),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 11, 0),
            VerticalAlignment = VerticalAlignment.Top,
            Child = new TextBlock
            {
                Text = _payload.IsStreakRescue ? "🔥" : "✦",
                FontSize = 15,
                Foreground = WidgetStyle.Brush(badgeBorder),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        header.Children.Add(iconBadge);

        var titleStack = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand
        };
        titleStack.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            _onOpenApp?.Invoke();
            FadeOutAndClose();
        };

        var metaRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 2) };
        metaRow.Children.Add(new Ellipse
        {
            Width = 6,
            Height = 6,
            Fill = WidgetStyle.Brush(badgeBorder),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0)
        });
        metaRow.Children.Add(new TextBlock
        {
            Text = "HABITGRID",
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            Foreground = WidgetStyle.Brush(badgeBorder)
        });
        titleStack.Children.Add(metaRow);

        titleStack.Children.Add(new TextBlock
        {
            Text = _payload.Title,
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = primaryText,
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 40
        });

        if (!string.IsNullOrWhiteSpace(_payload.Body))
        {
            titleStack.Children.Add(new TextBlock
            {
                Text = _payload.Body,
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 12,
                Foreground = secondaryText,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0),
                MaxHeight = 52
            });
        }

        Grid.SetColumn(titleStack, 1);
        header.Children.Add(titleStack);

        var closeBtn = MakePillButton("✕", primary: false, compact: true);
        closeBtn.ToolTip = HostText.CornerDismiss;
        closeBtn.Margin = new Thickness(8, -2, -2, 0);
        closeBtn.VerticalAlignment = VerticalAlignment.Top;
        closeBtn.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            FadeOutAndClose();
        };
        Grid.SetColumn(closeBtn, 2);
        header.Children.Add(closeBtn);

        root.Children.Add(header);

        // Action row (Done / +1 / 30m / Skip OR Open app)
        var hasHabitActions = !string.IsNullOrWhiteSpace(_payload.ActionIdsCsv) && _onAction is not null;
        var actions = new StackPanel { Orientation = Orientation.Horizontal };

        if (hasHabitActions)
        {
            var isMulti = _payload.ActionIdsCsv!.Contains(',');
            var doneBtn = MakePillButton(isMulti ? HostText.DoneAll : HostText.Done, primary: true, compact: false);
            doneBtn.MouseLeftButtonUp += async (_, e) =>
            {
                e.Handled = true;
                await InvokeAndCloseAsync("done");
            };
            actions.Children.Add(doneBtn);

            if (_payload.CanPlusOne)
            {
                var plusBtn = MakePillButton("+1", primary: false, compact: false, accentTint: true);
                plusBtn.Margin = new Thickness(6, 0, 0, 0);
                plusBtn.MouseLeftButtonUp += async (_, e) =>
                {
                    e.Handled = true;
                    await InvokeAndCloseAsync("plus");
                };
                actions.Children.Add(plusBtn);
            }

            var snoozeBtn = MakePillButton(HostText.CornerSnoozeShort, primary: false, compact: false);
            snoozeBtn.Margin = new Thickness(6, 0, 0, 0);
            snoozeBtn.MouseLeftButtonUp += async (_, e) =>
            {
                e.Handled = true;
                await InvokeAndCloseAsync("snooze");
            };
            actions.Children.Add(snoozeBtn);

            if (_payload.CanSkip)
            {
                var skipBtn = MakePillButton(HostText.CornerSkip, primary: false, compact: false);
                skipBtn.Margin = new Thickness(6, 0, 0, 0);
                skipBtn.MouseLeftButtonUp += async (_, e) =>
                {
                    e.Handled = true;
                    await InvokeAndCloseAsync("skip");
                };
                actions.Children.Add(skipBtn);
            }
        }
        else if (_onOpenApp is not null)
        {
            var openBtn = MakePillButton(HostText.Open, primary: true, compact: false);
            openBtn.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                _onOpenApp.Invoke();
                FadeOutAndClose();
            };
            actions.Children.Add(openBtn);
        }

        if (actions.Children.Count > 0)
        {
            actions.Margin = new Thickness(0, 10, 0, 0);
            root.Children.Add(actions);
        }

        _card.Child = root;
    }

    private async Task InvokeAndCloseAsync(string action)
    {
        if (_closing)
        {
            return;
        }

        _closing = true;
        _autoClose.Stop();

        try
        {
            if (_onAction is not null)
            {
                await _onAction(action);
            }
        }
        finally
        {
            FadeOutAndClose();
        }
    }

    private void FadeOutAndClose()
    {
        _autoClose.Stop();
        _closing = true;

        if (!ExtraWidgetWindow.Animations)
        {
            CloseImmediate();
            return;
        }

        var anim = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
        };
        anim.Completed += (_, _) => CloseImmediate();
        BeginAnimation(OpacityProperty, anim);
    }

    private Border MakePillButton(string label, bool primary, bool compact, bool accentTint = false)
    {
        Brush bg;
        Brush fg;
        Brush border;

        if (primary)
        {
            bg = WidgetStyle.Brush(_dark ? WidgetStyle.AccentMint : WidgetStyle.TealLight);
            fg = WidgetStyle.Brush(_dark ? WidgetStyle.OnAccent : Colors.White);
            border = bg;
        }
        else if (accentTint)
        {
            bg = WidgetStyle.Brush(Color.FromArgb(0x28, 0x94, 0xF5, 0xD3));
            fg = WidgetStyle.Brush(_dark ? WidgetStyle.AccentMint : WidgetStyle.TealLight);
            border = WidgetStyle.Brush(Color.FromArgb(0x66, 0x94, 0xF5, 0xD3));
        }
        else
        {
            bg = WidgetStyle.CardFillBrush(_dark);
            fg = WidgetStyle.Brush(_dark ? WidgetStyle.TextSecondaryDark : WidgetStyle.TextSecondaryLight);
            border = WidgetStyle.CardBorderBrush(_dark);
        }

        var pill = new Border
        {
            Background = bg,
            BorderBrush = border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(compact ? 8 : 999),
            Padding = compact ? new Thickness(7, 3, 7, 3) : new Thickness(12, 5, 12, 5),
            Cursor = Cursors.Hand,
            Child = new TextBlock
            {
                Text = label,
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = compact ? 10.5 : 11.5,
                FontWeight = primary ? FontWeights.Bold : FontWeights.SemiBold,
                Foreground = fg,
                VerticalAlignment = VerticalAlignment.Center
            }
        };

        pill.MouseEnter += (_, _) =>
        {
            if (!primary)
            {
                pill.Background = WidgetStyle.CardHoverBrush(_dark);
            }
        };
        pill.MouseLeave += (_, _) => pill.Background = bg;

        return pill;
    }
}
