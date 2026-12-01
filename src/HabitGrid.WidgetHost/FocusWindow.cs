using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Focus;

namespace HabitGrid.WidgetHost;

/// <summary>
/// Mini-player Focus nổi luôn trên cùng (Obsidian Carbon Bento 6.0): vòng tiến độ xanh ngọc–xanh dương, đồng hồ tabular sắc nét,
/// chọn nhanh chế độ & phút, thói quen gắn kèm, thu gọn thành viên thuốc nhỏ. Kéo bất kỳ đâu để di chuyển; đóng không dừng phiên.
/// </summary>
public sealed class FocusWindow : Window
{
    private static readonly int[] QuickMinutes = [15, 25, 50];

    private readonly FocusController _controller;
    private readonly Func<Task<IReadOnlyList<Habit>>> _candidates;

    private readonly Border _root = new() { CornerRadius = new CornerRadius(22), Padding = new Thickness(18, 14, 18, 16) };
    private readonly StackPanel _expanded = new() { MinWidth = 248 };
    private readonly Grid _header = new() { Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBlock _title = new() { FontSize = 13.5, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };

    private readonly Grid _ringHost = new() { Width = 148, Height = 148, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 6) };
    private readonly Ellipse _ringTrack = new() { Width = 148, Height = 148, StrokeThickness = 6 };
    private readonly Path _ringArc = new() { StrokeThickness = 6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
    private readonly TextBlock _clock = new() { FontSize = 34, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _status = new() { FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 120, Margin = new Thickness(0, 2, 0, 0) };

    private readonly StackPanel _compactRow = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
    private readonly Grid _miniRingHost = new() { Width = 26, Height = 26, VerticalAlignment = VerticalAlignment.Center };
    private readonly Ellipse _miniRingTrack = new() { Width = 26, Height = 26, StrokeThickness = 3 };
    private readonly Path _miniRingArc = new() { StrokeThickness = 3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
    private readonly TextBlock _compactClock = new() { FontSize = 17, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 2, 0) };

    private readonly StackPanel _setup = new() { Margin = new Thickness(0, 6, 0, 0) };
    private readonly Grid _modeChips = new() { Margin = new Thickness(0, 0, 0, 8) };
    private readonly StackPanel _durationRow = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBox _minutesBox = new()
    {
        Width = 42,
        Height = 28,
        Background = Brushes.Transparent,
        BorderThickness = new Thickness(0),
        FontSize = 12.5,
        FontWeight = FontWeights.SemiBold,
        TextAlignment = TextAlignment.Center,
        VerticalContentAlignment = VerticalAlignment.Center,
        MaxLength = 3
    };
    private readonly Border _minutesShell = new() { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), Margin = new Thickness(4, 0, 4, 0) };
    private readonly Border _habitPicker = new() { CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1), Padding = new Thickness(11, 7, 11, 7), Cursor = Cursors.Hand };
    private readonly TextBlock _habitLabel = new() { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _habitChevron = new() { Text = "▾", FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };

    private readonly Border _primaryBtn = new() { MinWidth = 116, Height = 36, CornerRadius = new CornerRadius(14), Padding = new Thickness(18, 0, 18, 0), Cursor = Cursors.Hand };
    private readonly TextBlock _primaryText = new() { FontSize = 13, FontWeight = FontWeights.Bold, Foreground = WidgetStyle.Brush(WidgetStyle.OnAccent), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _stopBtn = new() { MinWidth = 76, Height = 36, CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(8, 0, 0, 0), BorderThickness = new Thickness(1), Cursor = Cursors.Hand };
    private readonly TextBlock _stopText = new() { FontSize = 13, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

    private readonly Border _collapseBtn;
    private readonly Border _closeBtn;

    private IReadOnlyList<Habit> _habits = [];
    private FocusMode _selectedMode = FocusMode.Pomodoro;
    private int _selectedHabitIndex; // 0 = no habit, >=1 = _habits[i-1]
    private bool _compact;
    private bool _dark = true;
    private bool _stopEnabled;

    public FocusWindow(FocusController controller, Func<Task<IReadOnlyList<Habit>>> candidates)
    {
        _controller = controller;
        _candidates = candidates;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        Title = "HabitGrid Focus";

        Typography.SetNumeralAlignment(_clock, FontNumeralAlignment.Tabular);
        Typography.SetNumeralAlignment(_compactClock, FontNumeralAlignment.Tabular);

        // Header
        _header.ColumnDefinitions.Add(new ColumnDefinition());
        _header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _title.Text = "⏱ " + HostText.FocusTitle;
        _header.Children.Add(_title);

        _collapseBtn = HeaderIconButton("—", HostText.IsVietnamese ? "Thu gọn" : "Collapse", () => SetCompact(true));
        Grid.SetColumn(_collapseBtn, 1);
        _header.Children.Add(_collapseBtn);

        _closeBtn = HeaderIconButton("✕", HostText.IsVietnamese ? "Ẩn (phiên vẫn chạy)" : "Hide (session keeps running)", Hide);
        _closeBtn.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(_closeBtn, 2);
        _header.Children.Add(_closeBtn);

        // Progress Ring + Clock
        var ringCenter = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        ringCenter.Children.Add(_clock);
        ringCenter.Children.Add(_status);
        _ringHost.Children.Add(_ringTrack);
        _ringHost.Children.Add(_ringArc);
        _ringHost.Children.Add(ringCenter);

        // Compact pill row
        _miniRingHost.Children.Add(_miniRingTrack);
        _miniRingHost.Children.Add(_miniRingArc);
        _compactRow.Children.Add(_miniRingHost);
        _compactRow.Children.Add(_compactClock);

        // Setup panel (mode chips + duration presets/input + habit selector)
        _minutesShell.Child = _minutesBox;
        var habitGrid = new Grid();
        habitGrid.ColumnDefinitions.Add(new ColumnDefinition());
        habitGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        habitGrid.Children.Add(_habitLabel);
        Grid.SetColumn(_habitChevron, 1);
        habitGrid.Children.Add(_habitChevron);
        _habitPicker.Child = habitGrid;
        _habitPicker.MouseLeftButtonDown += (_, e) => e.Handled = true;
        _habitPicker.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            WidgetStyle.PlayBounce(_habitPicker, 0.97);
            CycleHabit();
        };

        _setup.Children.Add(_modeChips);
        _setup.Children.Add(_durationRow);
        _setup.Children.Add(_habitPicker);

        // Primary & Stop pill buttons
        _primaryBtn.Child = _primaryText;
        _primaryBtn.MouseLeftButtonDown += (_, e) => e.Handled = true;
        _primaryBtn.MouseLeftButtonUp += async (_, e) =>
        {
            e.Handled = true;
            WidgetStyle.PlayBounce(_primaryBtn);
            await OnPrimaryAsync();
        };

        _stopBtn.Child = _stopText;
        _stopBtn.MouseLeftButtonDown += (_, e) => e.Handled = true;
        _stopBtn.MouseLeftButtonUp += async (_, e) =>
        {
            e.Handled = true;
            if (!_stopEnabled)
            {
                return;
            }

            WidgetStyle.PlayBounce(_stopBtn);
            await _controller.StopAsync();
        };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(_primaryBtn);
        buttons.Children.Add(_stopBtn);

        _expanded.Children.Add(_header);
        _expanded.Children.Add(_ringHost);
        _expanded.Children.Add(_setup);
        _expanded.Children.Add(buttons);

        var shell = new Grid();
        shell.Children.Add(_expanded);
        shell.Children.Add(_compactRow);

        _root.Child = shell;
        Content = _root;
        ApplyTheme(true);

        MouseLeftButtonDown += (_, e) =>
        {
            if (_compact && e.ClickCount == 2)
            {
                SetCompact(false);
                return;
            }

            try
            {
                DragMove();
            }
            catch (InvalidOperationException)
            {
                // Nhả chuột trước khi kéo.
            }
        };

        _controller.Changed += (_, _) => Dispatcher.Invoke(Render);
    }

    public void ApplyTheme(bool dark)
    {
        _dark = dark;
        var fore = WidgetStyle.Brush(dark ? WidgetStyle.TextPrimaryDark : WidgetStyle.TextPrimaryLight);
        var sub = WidgetStyle.Brush(dark ? WidgetStyle.TextSecondaryDark : WidgetStyle.TextSecondaryLight);

        _root.Background = WidgetStyle.SurfaceGradient(dark);
        _root.BorderBrush = WidgetStyle.SurfaceRimBrush(dark);
        _root.BorderThickness = new Thickness(1);

        TextElement.SetForeground(_root, fore);
        _title.Foreground = fore;
        _clock.Foreground = fore;
        _compactClock.Foreground = fore;
        _status.Foreground = sub;

        var trackBrush = WidgetStyle.TrackBrush(dark);
        _ringTrack.Stroke = trackBrush;
        _miniRingTrack.Stroke = trackBrush;

        _minutesBox.Foreground = fore;
        _minutesBox.CaretBrush = WidgetStyle.Brush(dark ? WidgetStyle.AccentMint : WidgetStyle.TealLight);
        _minutesShell.Background = WidgetStyle.CardFillBrush(dark);
        _minutesShell.BorderBrush = WidgetStyle.CardBorderBrush(dark);

        _habitPicker.Background = WidgetStyle.CardFillBrush(dark);
        _habitPicker.BorderBrush = WidgetStyle.CardBorderBrush(dark);
        _habitLabel.Foreground = fore;
        _habitChevron.Foreground = sub;

        _primaryBtn.Background = WidgetStyle.AccentGradient();
        _primaryText.Foreground = WidgetStyle.Brush(WidgetStyle.OnAccent);
        _stopBtn.Background = WidgetStyle.CardFillBrush(dark);
        _stopBtn.BorderBrush = WidgetStyle.CardBorderBrush(dark);
        _stopText.Foreground = fore;

        StyleHeaderButton(_collapseBtn, dark);
        StyleHeaderButton(_closeBtn, dark);

        RebuildSetupControls();
        Render();
    }

    /// <summary>Hiện mini-player ở góc dưới phải vùng làm việc (lần đầu) và nạp danh sách thói quen.</summary>
    public async Task PresentAsync()
    {
        _habits = await _candidates();

        var prefs = _controller.Prefs;
        _selectedMode = prefs.Mode;
        _minutesBox.Text = prefs.WorkMinutes.ToString(CultureInfo.InvariantCulture);
        var index = prefs.HabitId is { } id ? _habits.ToList().FindIndex(h => h.Id == id) : -1;
        _selectedHabitIndex = index + 1;

        RebuildSetupControls();

        if (!IsVisible)
        {
            Show();
            var area = SystemParameters.WorkArea;
            Left = area.Right - ActualWidth - 24;
            Top = area.Bottom - ActualHeight - 24;
        }

        Render();
    }

    private void CycleHabit()
    {
        var total = _habits.Count + 1;
        _selectedHabitIndex = (_selectedHabitIndex + 1) % total;
        UpdateHabitLabel();
    }

    private void UpdateHabitLabel()
    {
        if (_selectedHabitIndex <= 0 || _selectedHabitIndex > _habits.Count)
        {
            _habitLabel.Text = HostText.FocusNoHabit;
            return;
        }

        var habit = _habits[_selectedHabitIndex - 1];
        var icon = WidgetStyle.ExtractEmoji(habit.Icon.Value);
        _habitLabel.Text = $"{icon} {habit.Name}";
    }

    private void RebuildSetupControls()
    {
        var fore = WidgetStyle.Brush(_dark ? WidgetStyle.TextPrimaryDark : WidgetStyle.TextPrimaryLight);
        var sub = WidgetStyle.Brush(_dark ? WidgetStyle.TextSecondaryDark : WidgetStyle.TextSecondaryLight);
        var chipBg = WidgetStyle.CardFillBrush(_dark);
        var chipBorder = WidgetStyle.CardBorderBrush(_dark);

        // Mode chips
        _modeChips.Children.Clear();
        _modeChips.ColumnDefinitions.Clear();
        var modes = new (FocusMode Mode, string Label)[]
        {
            (FocusMode.Pomodoro, "Pomodoro"),
            (FocusMode.Countdown, HostText.IsVietnamese ? "Đếm ngược" : "Countdown"),
            (FocusMode.Stopwatch, HostText.IsVietnamese ? "Bấm giờ" : "Stopwatch")
        };

        for (var i = 0; i < modes.Length; i++)
        {
            _modeChips.ColumnDefinitions.Add(new ColumnDefinition());
            var (mode, label) = modes[i];
            var selected = _selectedMode == mode;
            var chip = new Border
            {
                Height = 28,
                CornerRadius = new CornerRadius(9),
                Margin = new Thickness(0, 0, i < modes.Length - 1 ? 5 : 0, 0),
                Background = selected ? WidgetStyle.AccentSoftGradient(_dark ? (byte)0x48 : (byte)0x32) : chipBg,
                BorderBrush = selected ? WidgetStyle.AccentBorderBrush(_dark ? (byte)0x88 : (byte)0x70) : chipBorder,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = label,
                    FontSize = 11,
                    FontWeight = selected ? FontWeights.Bold : FontWeights.Medium,
                    Foreground = selected ? fore : sub,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            chip.MouseLeftButtonDown += (_, e) => e.Handled = true;
            chip.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                _selectedMode = mode;
                RebuildSetupControls();
                Render();
            };
            Grid.SetColumn(chip, i);
            _modeChips.Children.Add(chip);
        }

        // Duration row (hidden for Stopwatch)
        _durationRow.Children.Clear();
        _durationRow.Visibility = _selectedMode == FocusMode.Stopwatch ? Visibility.Collapsed : Visibility.Visible;

        var currentMins = ParseMinutes();
        foreach (var preset in QuickMinutes)
        {
            var picked = preset;
            var isCurrent = currentMins == preset;
            var pill = new Border
            {
                Height = 28,
                MinWidth = 36,
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(8, 0, 8, 0),
                Margin = new Thickness(0, 0, 4, 0),
                Background = isCurrent ? WidgetStyle.AccentSoftGradient(_dark ? (byte)0x48 : (byte)0x32) : chipBg,
                BorderBrush = isCurrent ? WidgetStyle.AccentBorderBrush(_dark ? (byte)0x88 : (byte)0x70) : chipBorder,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = $"{preset}'",
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = isCurrent ? fore : sub,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            pill.MouseLeftButtonDown += (_, e) => e.Handled = true;
            pill.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                _minutesBox.Text = picked.ToString(CultureInfo.InvariantCulture);
                RebuildSetupControls();
                Render();
            };
            _durationRow.Children.Add(pill);
        }

        _durationRow.Children.Add(_minutesShell);
        _durationRow.Children.Add(new TextBlock
        {
            Text = HostText.IsVietnamese ? "phút" : "min",
            FontSize = 11.5,
            Foreground = sub,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(2, 0, 0, 0)
        });

        UpdateHabitLabel();
    }

    private int ParseMinutes() =>
        int.TryParse(_minutesBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var m)
            ? Math.Clamp(m, 1, 600)
            : _controller.Prefs.WorkMinutes;

    private async Task OnPrimaryAsync()
    {
        var timer = _controller.Timer;

        if (timer is null || timer.Phase is FocusPhase.Idle or FocusPhase.Finished or FocusPhase.Break)
        {
            var minutes = ParseMinutes();
            Guid? habit = _selectedHabitIndex > 0 && _selectedHabitIndex <= _habits.Count
                ? _habits[_selectedHabitIndex - 1].Id
                : null;
            await _controller.StartAsync(_selectedMode, minutes, habit, keepHabit: false);
        }
        else
        {
            await _controller.ToggleAsync();
        }
    }

    private void SetCompact(bool compact)
    {
        _compact = compact;
        _expanded.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        _compactRow.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        _root.CornerRadius = new CornerRadius(compact ? 18 : 22);
        _root.Padding = compact ? new Thickness(12, 7, 14, 7) : new Thickness(18, 14, 18, 16);
        ToolTip = compact ? (HostText.IsVietnamese ? "Nhấp đúp để mở rộng" : "Double-click to expand") : null;
        Render();
    }

    private void Render()
    {
        var now = DateTime.UtcNow;
        var timer = _controller.Timer;
        var running = timer is { Phase: FocusPhase.Work };
        var isBreak = timer is { Phase: FocusPhase.Break };
        var shown = timer?.Remaining(now) ?? timer?.Elapsed(now) ?? TimeSpan.FromMinutes(ParseMinutes());

        if (timer is null || timer.Phase is FocusPhase.Idle or FocusPhase.Finished)
        {
            shown = TimeSpan.FromMinutes(_selectedMode == FocusMode.Stopwatch ? 0 : ParseMinutes());
        }

        var clockText = shown.TotalHours >= 1
            ? shown.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
            : shown.ToString(@"mm\:ss", CultureInfo.InvariantCulture);

        _clock.Text = clockText;
        _compactClock.Text = clockText;

        _status.Text = timer switch
        {
            { Phase: FocusPhase.Break } => HostText.FocusBreak,
            { IsPaused: true } when _controller.PausedBySleep => HostText.FocusPausedBySleep,
            { IsPaused: true } => HostText.FocusPause + "…",
            { Phase: FocusPhase.Work, HabitId: { } id } => _habits.FirstOrDefault(h => h.Id == id)?.Name ?? HostText.IslandFocusing,
            { Phase: FocusPhase.Work } => HostText.IslandFocusing,
            _ => _selectedMode == FocusMode.Stopwatch ? (HostText.IsVietnamese ? "Bấm giờ" : "Stopwatch") : "Pomodoro"
        };

        var fraction = ComputeFraction(timer, now);
        var arcBrush = isBreak
            ? (Brush)WidgetStyle.FocusBreakGradient()
            : timer is { Phase: FocusPhase.Finished }
                ? WidgetStyle.Brush(WidgetStyle.Emerald)
                : WidgetStyle.AccentGradient();

        UpdateArc(_ringArc, 148, 6, fraction, arcBrush);
        UpdateArc(_miniRingArc, 26, 3, fraction, arcBrush);

        _primaryText.Text = timer switch
        {
            { Phase: FocusPhase.Work, IsRunning: true } => HostText.FocusPause,
            { Phase: FocusPhase.Work } => HostText.FocusResume,
            _ => HostText.FocusStart
        };

        _stopText.Text = HostText.FocusStop;
        _stopEnabled = running || isBreak;
        _stopBtn.Opacity = _stopEnabled ? 1.0 : 0.4;
        _stopBtn.Cursor = _stopEnabled ? Cursors.Hand : Cursors.Arrow;

        if (!_compact)
        {
            _setup.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    private static double ComputeFraction(FocusTimer? timer, DateTime now)
    {
        if (timer is null || timer.Phase is FocusPhase.Idle)
        {
            return 0.0;
        }

        if (timer.Phase == FocusPhase.Finished)
        {
            return 1.0;
        }

        if (timer.Mode == FocusMode.Stopwatch)
        {
            var secs = timer.Elapsed(now).TotalSeconds;
            return (secs % 60.0) / 60.0;
        }

        var isBreak = timer.Phase == FocusPhase.Break;
        var totalSeconds = isBreak ? timer.State.BreakSeconds : timer.State.WorkSeconds;
        if (totalSeconds <= 0 || timer.Remaining(now) is not { } rem)
        {
            return 0.0;
        }

        return Math.Clamp(1.0 - (rem.TotalSeconds / totalSeconds), 0.0, 1.0);
    }

    private static void UpdateArc(Path arc, double size, double thickness, double fraction, Brush stroke)
    {
        arc.Stroke = stroke;
        var f = Math.Clamp(fraction, 0.0, 0.9995);
        if (f <= 0.001)
        {
            arc.Data = null;
            return;
        }

        var radius = (size - thickness) / 2.0;
        var center = size / 2.0;
        var angle = f * 2.0 * Math.PI;
        var end = new Point(center + (radius * Math.Sin(angle)), center - (radius * Math.Cos(angle)));
        var figure = new PathFigure { StartPoint = new Point(center, center - radius) };
        figure.Segments.Add(new ArcSegment(end, new Size(radius, radius), 0, f > 0.5, SweepDirection.Clockwise, true));
        arc.Data = new PathGeometry([figure]);
    }

    private static Border HeaderIconButton(string glyph, string tooltip, Action onClick)
    {
        var btn = new Border
        {
            Width = 26,
            Height = 26,
            CornerRadius = new CornerRadius(13),
            Cursor = Cursors.Hand,
            ToolTip = tooltip,
            Child = new TextBlock
            {
                Text = glyph,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        btn.MouseLeftButtonDown += (_, e) => e.Handled = true;
        btn.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            onClick();
        };
        return btn;
    }

    private static void StyleHeaderButton(Border btn, bool dark)
    {
        var normal = WidgetStyle.GlassControlFillBrush(dark);
        var hover = WidgetStyle.CardHoverBrush(dark);
        btn.Background = normal;
        btn.BorderBrush = WidgetStyle.SurfaceRimBrush(dark);
        btn.BorderThickness = new Thickness(1);
        if (btn.Child is TextBlock tb)
        {
            tb.Foreground = WidgetStyle.Brush(dark ? WidgetStyle.TextSecondaryDark : WidgetStyle.TextSecondaryLight);
        }

        btn.MouseEnter += (_, _) => btn.Background = hover;
        btn.MouseLeave += (_, _) => btn.Background = normal;
    }
}
