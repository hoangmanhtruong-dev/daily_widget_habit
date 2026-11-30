using System.Numerics;
using HabitGrid.Core.Domain.Gamification;
using HabitGrid.Presentation.ViewModels;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace HabitGrid.WinUI.Controls;

/// <summary>Dải 7 ngày của tuần: vòng % hoàn thành từng ngày, chọn ngày để xem và sửa (kể cả ngày cũ).</summary>
public sealed class WeekStrip : UserControl
{
    private readonly Grid _grid = new() { ColumnSpacing = 8 };

    public WeekStrip()
    {
        IsTabStop = false;
        Content = _grid;
    }

    /// <summary>Người dùng chọn một ngày (không phát cho ngày tương lai).</summary>
    public event EventHandler<DateOnly>? DaySelected;

    public void Update(IReadOnlyList<DayBubble> days)
    {
        _grid.Children.Clear();
        _grid.ColumnDefinitions.Clear();

        for (var i = 0; i < days.Count; i++)
        {
            _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var bubble = Create(days[i]);
            Grid.SetColumn(bubble, i);
            _grid.Children.Add(bubble);
        }
    }

    private FrameworkElement Create(DayBubble day)
    {
        var label = DayLabel(day.Day.DayOfWeek);
        var selected = day.IsSelected;
        var future = day.IsFuture;
        var isFull = !future && day.Fraction is >= 0.999;

        var pill = new Border
        {
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(0, 10, 0, 10),
            Background = selected
                ? (Brush)Application.Current.Resources["AccentGradientBrush"]
                : future
                    ? new SolidColorBrush(Ui.ParseColor("#0CFFFFFF"))
                    : (Brush)Application.Current.Resources["LiquidGlassBrush"],
            BorderBrush = future
                ? new SolidColorBrush(Ui.ParseColor("#1CFFFFFF"))
                : (Brush)Application.Current.Resources["GlassStrokeBrush"],
            BorderThickness = new Thickness(selected ? 0 : 1)
        };

        var stack = new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center };

        stack.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Center,
            FontFamily = (FontFamily)Application.Current.Resources["DisplayBoldFont"],
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            Foreground = selected
                ? (Brush)Application.Current.Resources["OnGradientBrush"]
                : future
                    ? new SolidColorBrush(Ui.ParseColor("#C4C6D0"))
                    : (Brush)Application.Current.Resources["TextMutedBrush"]
        });

        var ring = new Grid { Width = 38, Height = 38 };
        var trackColor = selected
            ? Windows.UI.Color.FromArgb(70, 255, 255, 255)
            : future
                ? Ui.ParseColor("#22808090")
                : Ui.ParseColor("#33808090");
        ring.Children.Add(new Ellipse { Stroke = new SolidColorBrush(trackColor), StrokeThickness = 3.5 });

        if (!future && day.Fraction is { } fraction && fraction > 0)
        {
            Brush strokeBrush = selected
                ? new SolidColorBrush(Microsoft.UI.Colors.White)
                : (Brush)Application.Current.Resources["AccentGradientBrush"];

            if (isFull)
            {
                ring.Children.Add(new Ellipse
                {
                    Fill = selected
                        ? new SolidColorBrush(Windows.UI.Color.FromArgb(48, 255, 255, 255))
                        : new SolidColorBrush(Ui.ParseColor("#248B5CF6")),
                    Stroke = strokeBrush,
                    StrokeThickness = 3.5
                });
            }
            else
            {
                ring.Children.Add(ArcFor(fraction, strokeBrush));
            }
        }

        ring.Children.Add(new TextBlock
        {
            Text = day.Day.Day.ToString(),
            FontSize = 13,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            FontFamily = (FontFamily)Application.Current.Resources["DisplaySemiBoldFont"],
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = selected
                ? (Brush)Application.Current.Resources["OnGradientBrush"]
                : future
                    ? new SolidColorBrush(Ui.ParseColor("#C4C6D0"))
                    : (Brush)Application.Current.Resources["TextPrimaryBrush"]
        });

        // Crisp ✓ badge on completed past/current days
        if (isFull)
        {
            var checkBadge = new Border
            {
                Width = 15,
                Height = 15,
                CornerRadius = new CornerRadius(7.5),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, -2, -2),
                Background = selected
                    ? new SolidColorBrush(Microsoft.UI.Colors.White)
                    : (Brush)Application.Current.Resources["AccentGradientBrush"],
                Child = new TextBlock
                {
                    Text = "✓",
                    FontSize = 9,
                    FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = selected
                        ? (Brush)Application.Current.Resources["AccentBrandBrush"]
                        : new SolidColorBrush(Microsoft.UI.Colors.White)
                }
            };
            ring.Children.Add(checkBadge);
        }

        stack.Children.Add(ring);
        pill.Child = stack;

        // Keep IsEnabled=true so WinUI's Disabled visual state does not dim future-day text below WCAG AA;
        // block interaction via IsHitTestVisible / IsTabStop instead.
        var button = new Button
        {
            Content = pill,
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            IsHitTestVisible = !future,
            IsTabStop = !future,
            CornerRadius = new CornerRadius(20)
        };

        var name = day.IsToday ? Ui.T("week.today") : day.Day.ToString("dddd d/M", Ui.CurrentCulture);
        var percent = day.Fraction is { } f ? $"{Math.Round(f * 100)}%" : string.Empty;
        var accessibleName = $"{name} {percent}".Trim();
        AutomationProperties.SetName(button, accessibleName);
        AutomationProperties.SetItemStatus(button, selected ? "selected" : string.Empty);
        if (!future)
        {
            ToolTipService.SetToolTip(button, accessibleName);
            button.Click += (_, _) => DaySelected?.Invoke(this, day.Day);
        }

        return button;
    }

    /// <summary>Cung tròn thể hiện phần trăm hoàn thành, bắt đầu từ đỉnh theo chiều kim đồng hồ.</summary>
    private static UIElement ArcFor(double fraction, Brush strokeBrush)
    {
        const double size = 38;
        const double thickness = 3.5;
        var radius = (size - thickness) / 2;
        var center = size / 2;

        if (fraction >= 0.999)
        {
            return new Ellipse { Stroke = strokeBrush, StrokeThickness = thickness };
        }

        var angle = fraction * 2 * Math.PI;
        var end = new Windows.Foundation.Point(center + radius * Math.Sin(angle), center - radius * Math.Cos(angle));

        var figure = new PathFigure { StartPoint = new Windows.Foundation.Point(center, center - radius), IsClosed = false };
        figure.Segments.Add(new ArcSegment
        {
            Point = end,
            Size = new Windows.Foundation.Size(radius, radius),
            IsLargeArc = fraction > 0.5,
            SweepDirection = SweepDirection.Clockwise
        });

        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);

        return new Microsoft.UI.Xaml.Shapes.Path
        {
            Data = geometry,
            Stroke = strokeBrush,
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };
    }

    private static string DayLabel(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => Ui.T("day.mon"),
        DayOfWeek.Tuesday => Ui.T("day.tue"),
        DayOfWeek.Wednesday => Ui.T("day.wed"),
        DayOfWeek.Thursday => Ui.T("day.thu"),
        DayOfWeek.Friday => Ui.T("day.fri"),
        DayOfWeek.Saturday => Ui.T("day.sat"),
        _ => Ui.T("day.sun")
    };
}

/// <summary>Ô tổng quan lớn: Buddy theo tâm trạng + tiến độ hôm nay + XP/level.</summary>
public sealed class HeroTile : UserControl
{
    private readonly Border _buddyBubble;
    private readonly TextBlock _buddy = new() { FontSize = 48, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _headline = new();
    private readonly TextBlock _progressText = new();
    private readonly Grid _bar = new() { Height = 10, CornerRadius = new CornerRadius(5) };
    private readonly Border _barFill = new() { CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(Microsoft.UI.Colors.White) };
    private readonly TextBlock _level = new();
    private readonly TextBlock _xpRemaining = new();
    private readonly Grid _xpBar = new() { Height = 6, CornerRadius = new CornerRadius(3) };
    private readonly Border _xpFill = new() { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Windows.UI.Color.FromArgb(230, 255, 255, 255)) };

    public HeroTile()
    {
        IsTabStop = false;

        _buddyBubble = new Border
        {
            Width = 76,
            Height = 76,
            CornerRadius = new CornerRadius(38),
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(56, 255, 255, 255)),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _buddy
        };

        _headline.FontFamily = (FontFamily)Application.Current.Resources["DisplayFont"];
        _headline.FontWeight = Microsoft.UI.Text.FontWeights.ExtraBold;
        _headline.FontSize = 20;
        _headline.Foreground = (Brush)Application.Current.Resources["OnGradientBrush"];
        _headline.TextWrapping = TextWrapping.Wrap;

        _progressText.FontSize = 13;
        _progressText.Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(235, 255, 255, 255));
        _level.FontSize = 12;
        _level.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        _level.Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(235, 255, 255, 255));
        _xpRemaining.FontSize = 11;
        _xpRemaining.Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(205, 255, 255, 255));
        _xpRemaining.HorizontalAlignment = HorizontalAlignment.Right;
        _xpRemaining.VerticalAlignment = VerticalAlignment.Center;

        _bar.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(70, 0, 0, 0));
        _bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0, GridUnitType.Star) });
        _bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _bar.Children.Add(_barFill);

        _xpBar.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(60, 0, 0, 0));
        _xpBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0, GridUnitType.Star) });
        _xpBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _xpBar.Children.Add(_xpFill);

        var xpHeader = new Grid { ColumnSpacing = 8 };
        xpHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        xpHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        xpHeader.Children.Add(_level);
        Grid.SetColumn(_xpRemaining, 1);
        xpHeader.Children.Add(_xpRemaining);

        var text = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(_headline);
        text.Children.Add(_bar);
        text.Children.Add(_progressText);
        text.Children.Add(new StackPanel { Spacing = 4, Margin = new Thickness(0, 4, 0, 0), Children = { xpHeader, _xpBar } });

        var grid = new Grid { ColumnSpacing = 18, Padding = new Thickness(22, 20, 22, 20) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(_buddyBubble);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        Content = new Border
        {
            CornerRadius = new CornerRadius(24),
            Background = (Brush)Application.Current.Resources["AccentGradientBrush"],
            Child = grid
        };
    }

    public void PulseProgress() => Motion.SpringPop(_buddyBubble, 0.86f);

    public void Update(TodayViewModel vm)
    {
        _buddy.Text = vm.BuddyMood switch
        {
            BuddyMood.Sleepy => "😴",
            BuddyMood.Okay => "🐣",
            BuddyMood.Happy => "🐥",
            _ => "🥳"
        };

        var name = string.IsNullOrWhiteSpace(vm.BuddyName) ? Ui.T("onboarding.buddy.default") : vm.BuddyName;
        _headline.Text = Ui.Loc.Format(vm.BuddyMood switch
        {
            BuddyMood.Sleepy => "today.buddy.sleepy",
            BuddyMood.Okay => "today.buddy.okay",
            BuddyMood.Happy => "today.buddy.happy",
            _ => "today.buddy.ecstatic"
        }, name);

        _progressText.Text = vm.TotalCount == 0 ? Ui.T("today.relax") : Ui.Progress(vm.DoneCount, vm.TotalCount);
        SetBar(_bar, vm.ProgressFraction);

        var floor = LevelCurve.XpToReach(vm.Level);
        var next = LevelCurve.XpToReach(vm.Level + 1);
        var isMax = vm.Level >= LevelCurve.MaxLevel || next <= floor;

        if (isMax)
        {
            _level.Text = Ui.Loc.Format("today.level", vm.Level, vm.Xp);
            _xpRemaining.Text = string.Empty;
            _xpRemaining.Visibility = Visibility.Collapsed;
            SetBar(_xpBar, 1.0);
        }
        else
        {
            var inLevel = Math.Max(0, vm.Xp - floor);
            var needed = next - floor;
            var remaining = Math.Max(0, next - vm.Xp);
            _level.Text = Ui.Loc.Format("today.level.progress", vm.Level, inLevel, needed);
            _xpRemaining.Text = Ui.Loc.Format("today.level.toNext", remaining, vm.Level + 1);
            _xpRemaining.Visibility = Visibility.Visible;
            var xpFraction = Math.Clamp(inLevel / (double)needed, 0, 1);
            SetBar(_xpBar, xpFraction);
        }

        AutomationProperties.SetName(this, $"{_headline.Text}. {_progressText.Text}. {_level.Text}");
    }

    private static void SetBar(Grid bar, double fraction)
    {
        bar.ColumnDefinitions[0].Width = new GridLength(Math.Max(fraction, 0.0001), GridUnitType.Star);
        bar.ColumnDefinitions[1].Width = new GridLength(Math.Max(1 - fraction, 0.0001), GridUnitType.Star);
    }
}

/// <summary>Ô streak tổng: số ngày liền cỡ lớn, lửa đổi theo mốc, số freeze.</summary>
public sealed class StreakTile : UserControl
{
    private readonly TextBlock _flame = new() { FontSize = 34, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _number = new();
    private readonly TextBlock _label = new();
    private readonly TextBlock _freeze = new();

    public StreakTile()
    {
        IsTabStop = false;
        _number.Style = (Style)Application.Current.Resources["NumberXLTextStyle"];
        _label.Style = (Style)Application.Current.Resources["BodySecondaryTextStyle"];
        _freeze.FontSize = 12;
        _freeze.Foreground = (Brush)Application.Current.Resources["FreezeBrush"];

        var numbers = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        numbers.Children.Add(_flame);
        numbers.Children.Add(_number);

        var stack = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(numbers);
        stack.Children.Add(_label);
        stack.Children.Add(new Border { Height = 6 });
        stack.Children.Add(_freeze);

        Content = new Border
        {
            CornerRadius = new CornerRadius(24),
            Padding = new Thickness(20, 18, 20, 18),
            Background = (Brush)Application.Current.Resources["LiquidGlassBrush"],
            BorderBrush = (Brush)Application.Current.Resources["GlassStrokeBrush"],
            BorderThickness = new Thickness(1),
            Child = stack
        };
    }

    public void Update(TodayViewModel vm)
    {
        var streak = vm.OverallStreak;

        _flame.Text = streak switch
        {
            >= 365 => "💎",
            >= 100 => "🌟",
            >= 30 => "🔥",
            >= 7 => "🔥",
            > 0 => "🕯️",
            _ => "🌱"
        };

        _number.Text = streak.ToString();
        _label.Text = Ui.T("today.streakLabel");
        _freeze.Text = Ui.Loc.FormatFreezes(vm.FreezeTokens);
        ToolTipService.SetToolTip(_freeze, Ui.T("today.freeze.tooltip"));
        AutomationProperties.SetName(this, $"{streak} {_label.Text}. {_freeze.Text}");
    }
}

/// <summary>Ô "Focus nhanh": bắt đầu ngay một phiên Pomodoro 25 phút với nút pill gradient tím-hồng.</summary>
public sealed class QuickFocusTile : UserControl
{
    private readonly TextBlock _title = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _status = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _startText = new() { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
    private readonly Button _startBtn;

    public QuickFocusTile()
    {
        IsTabStop = false;
        _title.Style = (Style)Application.Current.Resources["CardTitleTextStyle"];
        _status.Style = (Style)Application.Current.Resources["BodySecondaryTextStyle"];

        _startBtn = new Button
        {
            Style = (Style)Application.Current.Resources["GradientButtonStyle"],
            Content = _startText,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Padding = new Thickness(12, 8, 12, 8),
            MinHeight = 36
        };
        _startBtn.Click += async (_, _) =>
        {
            _startBtn.IsEnabled = false;

            try
            {
                var model = App.Host.Get<HabitGrid.Presentation.Services.FocusPageModel>();
                await model.LoadAsync();
                await model.StartAsync(new HabitGrid.Presentation.Services.FocusChoice(HabitGrid.Core.Domain.Focus.FocusMode.Pomodoro, 25, 5, null), DateTime.UtcNow);
                _status.Text = Ui.T("today.quickFocus.started");
            }
            catch (Exception ex)
            {
                App.Host.Get<HabitGrid.Presentation.Services.IAppLogger>().Error("Bắt đầu Focus nhanh lỗi", ex);
                _status.Text = Ui.T("today.quickFocus.failed");
            }
            finally
            {
                _startBtn.IsEnabled = true;
            }
        };

        RefreshLanguage();

        var stack = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(new TextBlock { Text = "⏱", FontSize = 28 });
        stack.Children.Add(_title);
        stack.Children.Add(_status);
        stack.Children.Add(_startBtn);

        Content = new Border
        {
            CornerRadius = new CornerRadius(24),
            Padding = new Thickness(20, 18, 20, 18),
            Background = (Brush)Application.Current.Resources["LiquidGlassBrush"],
            BorderBrush = (Brush)Application.Current.Resources["GlassStrokeBrush"],
            BorderThickness = new Thickness(1),
            Child = stack
        };
    }

    public void RefreshLanguage()
    {
        _title.Text = Ui.T("today.quickFocus.title");
        _status.Text = Ui.T("today.quickFocus.hint");
        var startLabel = Ui.T("today.quickFocus.start");
        _startText.Text = startLabel;
        AutomationProperties.SetName(_startBtn, startLabel);
    }
}

/// <summary>Confetti nhẹ (XAML + Composition, ≤ 80 hạt) cho khoảnh khắc hoàn thành cả ngày.</summary>
public sealed class ConfettiOverlay : UserControl
{
    private static readonly string[] Palette = ["#8B5CF6", "#EC4899", "#06B6D4", "#FACC15", "#10B981", "#FB923C", "#F43F5E"];
    private readonly Canvas _canvas = new();
    private readonly Random _random = new();

    public ConfettiOverlay()
    {
        IsHitTestVisible = false;
        IsTabStop = false;
        Content = _canvas;
    }

    /// <summary>Bắn confetti từ điểm <paramref name="origin"/> (toạ độ trong overlay).</summary>
    public void Burst(Windows.Foundation.Point origin, int count = 70)
    {
        if (!App.Host.Get<ThemeService>().AnimationsEnabled)
        {
            return;
        }

        var compositor = ElementCompositionPreview.GetElementVisual(_canvas).Compositor;

        for (var i = 0; i < Math.Min(count, 80); i++)
        {
            var size = 6 + _random.NextDouble() * 8;
            var piece = new Rectangle
            {
                Width = size,
                Height = size * (0.5 + _random.NextDouble() * 0.8),
                RadiusX = 2,
                RadiusY = 2,
                Fill = new SolidColorBrush(Ui.ParseColor(Palette[_random.Next(Palette.Length)]))
            };

            Canvas.SetLeft(piece, origin.X);
            Canvas.SetTop(piece, origin.Y);
            _canvas.Children.Add(piece);

            var visual = ElementCompositionPreview.GetElementVisual(piece);
            ElementCompositionPreview.SetIsTranslationEnabled(piece, true);

            var angle = -Math.PI / 2 + (_random.NextDouble() - 0.5) * Math.PI * 1.1;
            var speed = 220 + _random.NextDouble() * 420;
            var dx = (float)(Math.Cos(angle) * speed);
            var dyUp = (float)(Math.Sin(angle) * speed);
            var fall = 380f + (float)_random.NextDouble() * 260f;
            var duration = TimeSpan.FromMilliseconds(1100 + _random.Next(700));

            var move = compositor.CreateVector3KeyFrameAnimation();
            move.InsertKeyFrame(0f, Vector3.Zero);
            move.InsertKeyFrame(0.35f, new Vector3(dx * 0.7f, dyUp * 0.6f, 0), compositor.CreateCubicBezierEasingFunction(new Vector2(0.1f, 0.6f), new Vector2(0.3f, 1f)));
            move.InsertKeyFrame(1f, new Vector3(dx, dyUp * 0.3f + fall, 0), compositor.CreateCubicBezierEasingFunction(new Vector2(0.5f, 0f), new Vector2(0.9f, 0.6f)));
            move.Duration = duration;

            var spin = compositor.CreateScalarKeyFrameAnimation();
            spin.InsertKeyFrame(1f, (float)((_random.NextDouble() - 0.5) * 900));
            spin.Duration = duration;

            var fade = compositor.CreateScalarKeyFrameAnimation();
            fade.InsertKeyFrame(0.7f, 1f);
            fade.InsertKeyFrame(1f, 0f);
            fade.Duration = duration;

            visual.CenterPoint = new Vector3((float)piece.Width / 2, (float)piece.Height / 2, 0);

            var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
            visual.StartAnimation("Translation", move);
            visual.StartAnimation("RotationAngleInDegrees", spin);
            visual.StartAnimation("Opacity", fade);
            batch.End();

            var captured = piece;
            batch.Completed += (_, _) => DispatcherQueue.TryEnqueue(() => _canvas.Children.Remove(captured));
        }
    }
}
