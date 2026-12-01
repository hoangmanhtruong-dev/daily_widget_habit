using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Focus;
using HabitGrid.Core.Domain.Monetization;
using HabitGrid.Presentation.Services;
using HabitGrid.WinUI.Focus;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace HabitGrid.WinUI.Controls.Studio;

/// <summary>
/// Liquid Glass Dynamic Focus Capsule v5.0 trên Global Studio Header:
/// - Một viên thuốc kính mờ liền mạch duy nhất (status dot phát sáng + đồng hồ tabular + nhãn mode/thói quen + thanh tiến độ viền dưới
///   + nút Play/Pause gradient, Stop, và nút Ambient Sound tích hợp bên trong).
/// - Chạy Pomodoro & Stopwatch độc lập ngay trong WinUI (không cần WidgetHost), đồng bộ IPC sang WidgetHost nếu đang mở.
/// - Flyout kính mờ chọn chế độ, mốc thời gian (15/25/45/60p) và bàn trộn âm thanh nền đa kênh.
/// </summary>
public sealed class InAppFocusBar : UserControl
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Border _capsule;
    private readonly Border _statusDot;
    private readonly TextBlock _clockText;
    private readonly TextBlock _labelText;
    private readonly Grid _progressTrack;
    private readonly Border _progressFill;
    private readonly Button _infoTrigger;
    private readonly Button _playPauseBtn;
    private readonly FontIcon _playPauseIcon;
    private readonly Button _stopBtn;
    private readonly Button _ambientBtn;
    private readonly FontIcon _ambientIcon;
    private readonly Button _openFocusBtn;
    private bool _useOpaqueFallback;

    private FocusMode _mode = FocusMode.Pomodoro;
    private int _pomodoroMinutes = 25;
    private bool _isRunning;
    private bool _isPaused;
    private int _remainingSeconds = 25 * 60;
    private int _elapsedSeconds;
    private DateTime _startedAtUtc;
    private Guid? _activeHabitId;
    private string? _activeHabitName;

    public InAppFocusBar()
    {
        _timer.Tick += OnTick;

        _statusDot = new Border
        {
            Width = 7,
            Height = 7,
            CornerRadius = new CornerRadius(3.5),
            Background = (Brush)Application.Current.Resources["AccentBrandBrush"],
            VerticalAlignment = VerticalAlignment.Center
        };

        _clockText = new TextBlock
        {
            Text = "25:00",
            FontSize = 13,
            FontFamily = (FontFamily)Application.Current.Resources["DisplayBoldFont"],
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"],
            VerticalAlignment = VerticalAlignment.Center
        };
        Typography.SetNumeralAlignment(_clockText, FontNumeralAlignment.Tabular);

        _labelText = new TextBlock
        {
            Text = Ui.T("focus.mode.pomodoro"),
            FontSize = 11.5,
            FontFamily = (FontFamily)Application.Current.Resources["DisplaySemiBoldFont"],
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"],
            VerticalAlignment = VerticalAlignment.Center,
            MaxWidth = 110,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        var infoStack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 7,
            VerticalAlignment = VerticalAlignment.Center
        };
        infoStack.Children.Add(_statusDot);
        infoStack.Children.Add(_clockText);
        infoStack.Children.Add(_labelText);

        _infoTrigger = new Button
        {
            Content = infoStack,
            Padding = new Thickness(10, 0, 8, 0),
            Height = 30,
            MinWidth = 0,
            CornerRadius = new CornerRadius(15),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_infoTrigger, Ui.T("studio.focusBar.title"));
        _infoTrigger.Click += (_, _) => ShowPopover();

        var divider = new Border
        {
            Width = 1,
            Height = 16,
            Background = (Brush)Application.Current.Resources["StrokeSubtleBrush"],
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 2, 0)
        };

        _playPauseIcon = new FontIcon
        {
            Glyph = "\uE768", // Play
            FontSize = 10,
            Foreground = (Brush)Application.Current.Resources["OnAccentBrush"]
        };
        _playPauseBtn = new Button
        {
            Content = _playPauseIcon,
            Width = 26,
            Height = 26,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(13),
            Background = (Brush)Application.Current.Resources["AccentBrandBrush"],
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_playPauseBtn, Ui.T("focus.start"));
        _playPauseBtn.Click += (_, _) => TogglePlayPause();

        _stopBtn = new Button
        {
            Content = new FontIcon
            {
                Glyph = "\uE71A", // Stop
                FontSize = 9,
                Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"]
            },
            Width = 24,
            Height = 24,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(12),
            Background = (Brush)Application.Current.Resources["CardIdleBrush"],
            BorderBrush = (Brush)Application.Current.Resources["StrokeSubtleBrush"],
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_stopBtn, Ui.T("focus.stop"));
        _stopBtn.Click += async (_, _) => await StopAsync(saveIfElapsed: true);

        _ambientIcon = new FontIcon
        {
            Glyph = "\uE8D6", // Music / Ambient
            FontSize = 11,
            Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"]
        };
        _ambientBtn = new Button
        {
            Content = _ambientIcon,
            Width = 26,
            Height = 26,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(13),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center
        };
        ToolTipService.SetToolTip(_ambientBtn, Ui.T("studio.ambient.title"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_ambientBtn, Ui.T("studio.ambient.title"));
        _ambientBtn.Click += (_, _) => ShowPopover();

        _openFocusBtn = new Button
        {
            Content = new FontIcon
            {
                Glyph = "\uE8A7", // OpenInNewWindow / link to Focus Hub
                FontSize = 10.5,
                Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"]
            },
            Width = 24,
            Height = 24,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center
        };
        ToolTipService.SetToolTip(_openFocusBtn, Ui.T("nav.focus") + " (Ctrl+4)");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_openFocusBtn, Ui.T("nav.focus"));
        _openFocusBtn.Click += (_, _) => App.MainWindowInstance?.NavigateTo(Presentation.ViewModels.PageKeys.Focus);

        // Bottom hairline progress bar inside capsule
        _progressFill = new Border
        {
            Height = 2,
            CornerRadius = new CornerRadius(1),
            Background = (Brush)Application.Current.Resources["AccentGradientBrush"],
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        _progressTrack = new Grid
        {
            Height = 2,
            Margin = new Thickness(14, 0, 14, 0),
            VerticalAlignment = VerticalAlignment.Bottom,
            Visibility = Visibility.Collapsed
        };
        _progressTrack.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0, GridUnitType.Star) });
        _progressTrack.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _progressTrack.Children.Add(_progressFill);

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 3,
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(2, 0, 4, 0)
        };
        row.Children.Add(_infoTrigger);
        row.Children.Add(divider);
        row.Children.Add(_playPauseBtn);
        row.Children.Add(_stopBtn);
        row.Children.Add(_ambientBtn);
        row.Children.Add(_openFocusBtn);

        var capsuleHost = new Grid();
        capsuleHost.Children.Add(row);
        capsuleHost.Children.Add(_progressTrack);

        _capsule = new Border
        {
            Height = 34,
            CornerRadius = new CornerRadius(17),
            Background = (Brush)Application.Current.Resources["DockGlassBrush"],
            BorderBrush = (Brush)Application.Current.Resources["GlassRimBrush"],
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = capsuleHost
        };

        Content = _capsule;
        UpdateDisplay();
    }

    public bool IsRunning => _isRunning;

    public void UpdateCompositorMode(bool useOpaqueFallback)
    {
        _useOpaqueFallback = useOpaqueFallback;
        UpdateDisplay();
    }

    public void RefreshLanguage()
    {
        ToolTipService.SetToolTip(_ambientBtn, Ui.T("studio.ambient.title"));
        ToolTipService.SetToolTip(_openFocusBtn, Ui.T("nav.focus") + " (Ctrl+4)");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_openFocusBtn, Ui.T("nav.focus"));
        UpdateDisplay();
    }

    /// <summary>Bắt đầu Focus trực tiếp cho một thói quen (từ nút ▶ Focus trên thẻ/hàng).</summary>
    public void StartForHabit(Guid habitId, string habitName, int? minutes = null) =>
        StartTinyStart(habitId, habitName, minutes ?? 25);

    /// <summary>Starts Focus immediately in the header capsule (supports 2m Tiny Start with or without a linked habit).</summary>
    public void StartTinyStart(Guid? habitId, string label, int minutes = 2)
    {
        _activeHabitId = habitId;
        _activeHabitName = string.IsNullOrWhiteSpace(label) ? null : label.Trim();
        _mode = FocusMode.Pomodoro;
        _pomodoroMinutes = Math.Clamp(minutes, 1, 180);
        _remainingSeconds = _pomodoroMinutes * 60;
        _elapsedSeconds = 0;
        _isPaused = false;
        StartTimer();
    }

    public void TogglePlayPause()
    {
        if (_isRunning)
        {
            _isRunning = false;
            _isPaused = true;
            _timer.Stop();
            AmbientMixer.Instance.Pause();
            _playPauseIcon.Glyph = "\uE768";
            _ = HostLink.NotifyFocusSyncAsync("pause");
            UpdateDisplay();
        }
        else
        {
            StartTimer();
        }
    }

    private void StartTimer()
    {
        if (!_isPaused)
        {
            _startedAtUtc = DateTime.UtcNow;
            _elapsedSeconds = 0;
            if (_mode == FocusMode.Pomodoro)
            {
                _remainingSeconds = _pomodoroMinutes * 60;
            }
        }

        _isRunning = true;
        _isPaused = false;
        _timer.Start();
        _playPauseIcon.Glyph = "\uE769"; // Pause
        _stopBtn.Visibility = Visibility.Visible;

        if (AmbientMixer.Instance.AutoPlayWithFocus && AmbientMixer.Instance.HasActiveChannel)
        {
            _ = AmbientMixer.Instance.PlayAsync();
        }

        _ = HostLink.NotifyFocusSyncAsync($"start|{_mode}|{_pomodoroMinutes}|{_activeHabitId}");
        UpdateDisplay();
    }

    public async Task StopAsync(bool saveIfElapsed)
    {
        _timer.Stop();
        var elapsedMinutes = _elapsedSeconds / 60;
        var habitId = _activeHabitId;
        var mode = _mode;
        var started = _startedAtUtc;

        _isRunning = false;
        _isPaused = false;
        _elapsedSeconds = 0;
        _remainingSeconds = _pomodoroMinutes * 60;
        _playPauseIcon.Glyph = "\uE768";
        _stopBtn.Visibility = Visibility.Collapsed;
        AmbientMixer.Instance.Pause();
        _ = HostLink.NotifyFocusSyncAsync("stop");
        UpdateDisplay();

        if (saveIfElapsed && elapsedMinutes >= 1)
        {
            try
            {
                var focus = App.Host.Get<FocusService>();
                await focus.CompleteAsync(new FocusResult(habitId, started, DateTime.UtcNow, elapsedMinutes, mode, Completed: true));
                _ = HostLink.NotifyDataChangedAsync();
            }
            catch (Exception ex)
            {
                App.Host.Get<IAppLogger>().Error("Lưu phiên Focus nội bộ lỗi", ex);
            }
        }
    }

    private void OnTick(object? sender, object e)
    {
        _elapsedSeconds++;

        if (_mode == FocusMode.Pomodoro)
        {
            _remainingSeconds--;
            if (_remainingSeconds <= 0)
            {
                _ = StopAsync(saveIfElapsed: true);
                return;
            }
        }

        UpdateDisplay();
    }

    private void UpdateDisplay()
    {
        var seconds = _mode == FocusMode.Pomodoro
            ? (_isRunning || _isPaused ? Math.Max(0, _remainingSeconds) : _pomodoroMinutes * 60)
            : _elapsedSeconds;
        var ts = TimeSpan.FromSeconds(seconds);
        _clockText.Text = ts.TotalHours >= 1
            ? $"{(int)ts.TotalHours}:{ts.Minutes:00}:{ts.Seconds:00}"
            : $"{ts.Minutes:00}:{ts.Seconds:00}";

        if (!string.IsNullOrWhiteSpace(_activeHabitName) && (_isRunning || _isPaused))
        {
            _labelText.Text = _activeHabitName;
        }
        else
        {
            _labelText.Text = _mode == FocusMode.Pomodoro
                ? Ui.T("focus.mode.pomodoro")
                : Ui.T("focus.mode.stopwatch");
        }

        _capsule.Background = (Brush)Application.Current.Resources[_useOpaqueFallback ? "Surface2Brush" : "DockGlassBrush"];
        var idleBorder = (Brush)Application.Current.Resources[_useOpaqueFallback ? "StrokeHighlightBrush" : "GlassRimBrush"];

        if (_isRunning)
        {
            _statusDot.Background = (Brush)Application.Current.Resources["SuccessBrush"];
            _capsule.BorderBrush = (Brush)Application.Current.Resources["BorderActiveBrush"];
        }
        else if (_isPaused)
        {
            _statusDot.Background = (Brush)Application.Current.Resources["WarningBrush"];
            _capsule.BorderBrush = idleBorder;
        }
        else
        {
            _statusDot.Background = (Brush)Application.Current.Resources["AccentBrandBrush"];
            _capsule.BorderBrush = idleBorder;
        }

        // Update bottom progress bar for active Pomodoro
        if ((_isRunning || _isPaused) && _mode == FocusMode.Pomodoro && _pomodoroMinutes > 0)
        {
            var total = _pomodoroMinutes * 60.0;
            var ratio = Math.Clamp(1.0 - (_remainingSeconds / total), 0.02, 1.0);
            _progressTrack.ColumnDefinitions[0].Width = new GridLength(ratio, GridUnitType.Star);
            _progressTrack.ColumnDefinitions[1].Width = new GridLength(Math.Max(0.0001, 1.0 - ratio), GridUnitType.Star);
            _progressTrack.Visibility = Visibility.Visible;
        }
        else
        {
            _progressTrack.Visibility = Visibility.Collapsed;
        }

        // Ambient indicator tint
        var ambientOn = AmbientMixer.Instance.IsPlaying;
        _ambientBtn.Background = ambientOn
            ? (Brush)Application.Current.Resources["AccentTintBrush"]
            : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        _ambientIcon.Foreground = ambientOn
            ? (Brush)Application.Current.Resources["AccentBrandBrush"]
            : (Brush)Application.Current.Resources["TextSecondaryBrush"];
    }

    private void ShowPopover()
    {
        var settings = App.Host.Get<ISettingsStore>();
        var entitlements = App.Host.Get<IEntitlements>();
        var isPro = entitlements is LiveEntitlements live ? live.IsPlus : entitlements.MaxActiveHabits == int.MaxValue;
        _ = AmbientMixer.Instance.LoadAsync(settings);

        var panel = new StackPanel { Spacing = 14, Width = 320, Padding = new Thickness(4) };

        // Header with big clock preview
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleStack = new StackPanel { Spacing = 2 };
        titleStack.Children.Add(new TextBlock
        {
            Text = Ui.T("studio.focusBar.title"),
            FontSize = 15,
            FontFamily = (FontFamily)Application.Current.Resources["DisplayBoldFont"],
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"]
        });
        titleStack.Children.Add(new TextBlock
        {
            Text = _isRunning ? Ui.T("focus.state.running") : Ui.T("studio.focusPill.idle"),
            FontSize = 11.5,
            Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"]
        });
        header.Children.Add(titleStack);

        var clockPreview = new TextBlock
        {
            Text = _clockText.Text,
            FontSize = 22,
            FontFamily = (FontFamily)Application.Current.Resources["DisplayBoldFont"],
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            Foreground = (Brush)Application.Current.Resources["AccentBrandBrush"],
            VerticalAlignment = VerticalAlignment.Center
        };
        Typography.SetNumeralAlignment(clockPreview, FontNumeralAlignment.Tabular);
        Grid.SetColumn(clockPreview, 1);
        header.Children.Add(clockPreview);
        panel.Children.Add(header);

        // Segmented Mode Selector (Pomodoro | Stopwatch)
        var modeSegment = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(3),
            Background = (Brush)Application.Current.Resources["CardIdleBrush"],
            BorderBrush = (Brush)Application.Current.Resources["StrokeSubtleBrush"],
            BorderThickness = new Thickness(1)
        };
        var modeGrid = new Grid { ColumnSpacing = 4 };
        modeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        modeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var pomoBtn = new Button
        {
            Content = Ui.T("focus.mode.pomodoro"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(8, 6, 8, 6),
            FontSize = 12,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        };
        var swBtn = new Button
        {
            Content = Ui.T("focus.mode.stopwatch"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(8, 6, 8, 6),
            FontSize = 12,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        };

        void StyleModes()
        {
            var isPomo = _mode == FocusMode.Pomodoro;
            pomoBtn.Background = isPomo ? (Brush)Application.Current.Resources["AccentBrandBrush"] : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            pomoBtn.Foreground = isPomo ? (Brush)Application.Current.Resources["OnAccentBrush"] : (Brush)Application.Current.Resources["TextSecondaryBrush"];
            swBtn.Background = !isPomo ? (Brush)Application.Current.Resources["AccentBrandBrush"] : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            swBtn.Foreground = !isPomo ? (Brush)Application.Current.Resources["OnAccentBrush"] : (Brush)Application.Current.Resources["TextSecondaryBrush"];
            clockPreview.Text = _clockText.Text;
        }

        pomoBtn.Click += (_, _) =>
        {
            _mode = FocusMode.Pomodoro;
            if (!_isRunning) _remainingSeconds = _pomodoroMinutes * 60;
            UpdateDisplay();
            StyleModes();
        };
        swBtn.Click += (_, _) =>
        {
            _mode = FocusMode.Stopwatch;
            UpdateDisplay();
            StyleModes();
        };

        modeGrid.Children.Add(pomoBtn);
        Grid.SetColumn(swBtn, 1);
        modeGrid.Children.Add(swBtn);
        modeSegment.Child = modeGrid;
        panel.Children.Add(modeSegment);

        // Duration quick chips (15 / 25 / 45 / 60m)
        var durGrid = new Grid { ColumnSpacing = 6 };
        var presets = new[] { 15, 25, 45, 60 };
        var chipButtons = new List<(int Mins, Button Btn)>();

        void StyleChips()
        {
            foreach (var (m, btn) in chipButtons)
            {
                var active = _mode == FocusMode.Pomodoro && _pomodoroMinutes == m;
                btn.Background = active ? (Brush)Application.Current.Resources["AccentTintBrush"] : (Brush)Application.Current.Resources["CardIdleBrush"];
                btn.BorderBrush = active ? (Brush)Application.Current.Resources["BorderActiveBrush"] : (Brush)Application.Current.Resources["StrokeSubtleBrush"];
                btn.Foreground = active ? (Brush)Application.Current.Resources["AccentBrandBrush"] : (Brush)Application.Current.Resources["TextPrimaryBrush"];
            }
            clockPreview.Text = _clockText.Text;
        }

        for (var i = 0; i < presets.Length; i++)
        {
            durGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var m = presets[i];
            var chip = new Button
            {
                Content = $"{m}m",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(0, 6, 0, 6),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                FontSize = 12,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
            };
            chip.Click += (_, _) =>
            {
                _mode = FocusMode.Pomodoro;
                _pomodoroMinutes = m;
                if (!_isRunning) _remainingSeconds = m * 60;
                UpdateDisplay();
                StyleModes();
                StyleChips();
            };
            Grid.SetColumn(chip, i);
            durGrid.Children.Add(chip);
            chipButtons.Add((m, chip));
        }

        StyleModes();
        StyleChips();
        panel.Children.Add(durGrid);

        // Ambient Mixer section
        panel.Children.Add(new Border
        {
            Height = 1,
            Background = (Brush)Application.Current.Resources["StrokeSubtleBrush"],
            Margin = new Thickness(0, 2, 0, 2)
        });

        var ambHeader = new Grid();
        ambHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ambHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        ambHeader.Children.Add(new TextBlock
        {
            Text = Ui.T("studio.ambient.title") + (isPro ? " · PRO" : ""),
            FontSize = 13,
            FontFamily = (FontFamily)Application.Current.Resources["DisplaySemiBoldFont"],
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        });

        var playAmbBtn = new Button
        {
            Content = AmbientMixer.Instance.IsPlaying ? "⏸" : "▶",
            Padding = new Thickness(12, 4, 12, 4),
            CornerRadius = new CornerRadius(12),
            Background = (Brush)Application.Current.Resources["AccentTintBrush"],
            Foreground = (Brush)Application.Current.Resources["AccentBrandBrush"],
            BorderThickness = new Thickness(0)
        };
        playAmbBtn.Click += async (_, _) =>
        {
            if (AmbientMixer.Instance.IsPlaying)
            {
                AmbientMixer.Instance.Pause();
                playAmbBtn.Content = "▶";
            }
            else
            {
                await AmbientMixer.Instance.PlayAsync();
                playAmbBtn.Content = "⏸";
            }
            UpdateDisplay();
        };
        Grid.SetColumn(playAmbBtn, 1);
        ambHeader.Children.Add(playAmbBtn);
        panel.Children.Add(ambHeader);

        var layers = new (StudioAmbientLayer Layer, string Emoji, string Key)[]
        {
            (StudioAmbientLayer.Rain, "🌧️", "studio.ambient.rain"),
            (StudioAmbientLayer.Campfire, "🔥", "studio.ambient.campfire"),
            (StudioAmbientLayer.Stream, "💧", "studio.ambient.stream"),
            (StudioAmbientLayer.NightWind, "🌙", "studio.ambient.nightWind"),
            (StudioAmbientLayer.BrownNoise, "🎧", "studio.ambient.brownNoise")
        };

        var mixerStack = new StackPanel { Spacing = 6 };
        foreach (var (layer, emoji, key) in layers)
        {
            var card = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 4, 10, 4),
                Background = (Brush)Application.Current.Resources["CardIdleBrush"],
                BorderBrush = (Brush)Application.Current.Resources["StrokeSubtleBrush"],
                BorderThickness = new Thickness(1)
            };
            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(116) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            row.Children.Add(new TextBlock
            {
                Text = $"{emoji} {Ui.T(key)}",
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            var slider = new Slider
            {
                Minimum = 0,
                Maximum = 100,
                Value = Math.Round(AmbientMixer.Instance.StudioVolumeOf(layer) * 100),
                VerticalAlignment = VerticalAlignment.Center
            };
            var l = layer;
            slider.ValueChanged += async (_, args) =>
            {
                await AmbientMixer.Instance.SetStudioVolumeAsync(l, args.NewValue / 100.0, settings, allowMultiLayer: isPro);
                UpdateDisplay();
            };
            Grid.SetColumn(slider, 1);
            row.Children.Add(slider);
            card.Child = row;
            mixerStack.Children.Add(card);
        }
        panel.Children.Add(mixerStack);

        var flyout = new Flyout
        {
            Content = panel,
            Placement = FlyoutPlacementMode.Bottom
        };

        var openFocusLink = new Button
        {
            Content = $"{Ui.T("nav.focus")} ↗",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 6, 12, 6),
            FontSize = 12,
            Background = (Brush)Application.Current.Resources["Surface2Brush"],
            BorderBrush = (Brush)Application.Current.Resources["StrokeSubtleBrush"],
            BorderThickness = new Thickness(1),
            Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"]
        };
        openFocusLink.Click += (_, _) =>
        {
            flyout.Hide();
            App.MainWindowInstance?.NavigateTo(Presentation.ViewModels.PageKeys.Focus);
        };
        panel.Children.Add(openFocusLink);

        flyout.ShowAt(_capsule);
    }
}
