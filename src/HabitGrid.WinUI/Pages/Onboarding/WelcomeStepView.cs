using HabitGrid.Presentation.Theming;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Controls;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HabitGrid.WinUI.Pages.Onboarding;

/// <summary>Bước 1 — Chào mừng kiểu Apple Setup Assistant: segmented controls chọn ngôn ngữ &amp; Sáng/Tối/Hệ thống, tiêu đề hero, 3 điểm nhấn và CTA.</summary>
public sealed class WelcomeStepView : UserControl
{
    private static readonly (string Code, string Label, string A11yName)[] Languages =
    [
        ("vi", "VI", "Tiếng Việt"),
        ("en", "EN", "English"),
        ("ja", "JA", "日本語"),
        ("ko", "KO", "한국어")
    ];

    private static readonly (ThemeMode Mode, string Key)[] ThemeModes =
    [
        (ThemeMode.System, "onboarding.theme.system"),
        (ThemeMode.Dark, "onboarding.theme.dark"),
        (ThemeMode.Light, "onboarding.theme.light")
    ];

    private readonly OnboardingViewModel _vm;
    private readonly Dictionary<string, Button> _langButtons = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<ThemeMode, Button> _themeButtons = [];
    private readonly TextBlock _titleBlock;
    private readonly TextBlock _bodyBlock;
    private readonly TextBox _nameInput;
    private readonly WrapPanel _valuePills;
    private readonly Button _startButton;
    private readonly HyperlinkButton _skipButton;
    private bool _syncing;

    public WelcomeStepView(OnboardingViewModel vm)
    {
        _vm = vm ?? throw new ArgumentNullException(nameof(vm));
        IsTabStop = false;

        var root = new StackPanel
        {
            Spacing = 18,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            MaxWidth = 520
        };

        // Top utility bar: macOS Segmented Controls for Language + ThemeMode
        var utilityBar = new WrapPanel { HorizontalSpacing = 10, VerticalSpacing = 8 };
        utilityBar.Children.Add(BuildLanguageBar());
        utilityBar.Children.Add(BuildThemeBar());
        root.Children.Add(utilityBar);

        // Clean Apple Setup Assistant Emblem (12% tinted circle + monochrome Fluent icon)
        var emblem = new Border
        {
            Width = 48,
            Height = 48,
            CornerRadius = new CornerRadius(24),
            Background = ResBrush("AccentTintBrush"),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 6, 0, 0),
            Child = new FontIcon
            {
                Glyph = "\uF0E2",
                FontSize = 22,
                Foreground = ResBrush("AccentBrandBrush"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        root.Children.Add(emblem);

        _titleBlock = new TextBlock
        {
            Style = ResStyle("PageTitleStyle"),
            FontSize = 32,
            LineHeight = 38,
            TextWrapping = TextWrapping.Wrap
        };
        root.Children.Add(_titleBlock);

        _bodyBlock = new TextBlock
        {
            Style = ResStyle("BodySecondaryTextStyle"),
            FontSize = 14,
            LineHeight = 22,
            TextWrapping = TextWrapping.Wrap
        };
        root.Children.Add(_bodyBlock);

        _nameInput = new TextBox
        {
            PlaceholderText = Ui.T("settings.profile.namePlaceholder"),
            MaxLength = 40,
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(14, 10, 14, 10)
        };
        AutomationProperties.SetName(_nameInput, Ui.T("settings.profile.nameLabel"));
        _nameInput.TextChanged += async (_, _) =>
        {
            if (_syncing) return;
            await App.Host.Get<HabitGrid.Core.Domain.ISettingsStore>().SetAsync(
                HabitGrid.Core.Domain.SettingKeys.UserDisplayName,
                _nameInput.Text.Trim());
        };
        root.Children.Add(_nameInput);

        _valuePills = new WrapPanel { HorizontalSpacing = 8, VerticalSpacing = 8 };
        root.Children.Add(_valuePills);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            Margin = new Thickness(0, 8, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };

        _startButton = new Button
        {
            Style = ResStyle("MacPrimaryButtonStyle"),
            Padding = new Thickness(24, 10, 24, 10),
            MinHeight = 40,
            FontSize = 14
        };
        Motion.Interactive(_startButton);
        _startButton.Click += (_, _) => StartRequested?.Invoke(this, EventArgs.Empty);
        actions.Children.Add(_startButton);

        _skipButton = new HyperlinkButton
        {
            Foreground = ResBrush("TextSecondaryBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(10, 8, 10, 8)
        };
        _skipButton.Click += (_, _) => SkipRequested?.Invoke(this, EventArgs.Empty);
        actions.Children.Add(_skipButton);

        root.Children.Add(actions);
        Content = root;

        Refresh();
    }

    public event EventHandler? StartRequested;

    public event EventHandler? SkipRequested;

    public event EventHandler<string>? LanguageSelected;

    public event EventHandler<ThemeMode>? ThemeModeSelected;

    public void Refresh()
    {
        _syncing = true;
        try
        {
            var currentLang = Ui.Loc.Language;
            foreach (var (code, btn) in _langButtons)
            {
                ApplySegmentVisual(btn, string.Equals(code, currentLang, StringComparison.OrdinalIgnoreCase));
            }

            var currentMode = CurrentThemeMode();
            foreach (var (mode, key) in ThemeModes)
            {
                if (_themeButtons.TryGetValue(mode, out var btn))
                {
                    var label = Ui.T(key);
                    btn.Content = label;
                    ApplySegmentVisual(btn, mode == currentMode);
                    AutomationProperties.SetName(btn, label);
                }
            }

            _titleBlock.Text = Ui.T("onboarding.welcome.title");
            _bodyBlock.Text = Ui.T("onboarding.welcome.body");

            var startText = Ui.T("onboarding.start");
            _startButton.Content = startText;
            AutomationProperties.SetName(_startButton, startText);

            var skipText = Ui.T("onboarding.haveData");
            _skipButton.Content = skipText;
            AutomationProperties.SetName(_skipButton, skipText);

            RebuildValuePills();
        }
        finally
        {
            _syncing = false;
        }
    }

    private Border BuildLanguageBar()
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        foreach (var (code, label, a11yName) in Languages)
        {
            var capturedCode = code;
            var btn = MakeSegmentButton(label);
            AutomationProperties.SetName(btn, $"{a11yName} ({label})");
            btn.Click += (_, _) =>
            {
                if (_syncing)
                {
                    return;
                }

                foreach (var (k, other) in _langButtons)
                {
                    ApplySegmentVisual(other, string.Equals(k, capturedCode, StringComparison.OrdinalIgnoreCase));
                }

                LanguageSelected?.Invoke(this, capturedCode);
            };

            _langButtons[code] = btn;
            panel.Children.Add(btn);
        }

        return new Border
        {
            Style = ResStyle("MacSegmentedTrackStyle"),
            Child = panel
        };
    }

    private Border BuildThemeBar()
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        foreach (var (mode, key) in ThemeModes)
        {
            var capturedMode = mode;
            var btn = MakeSegmentButton(Ui.T(key));
            AutomationProperties.SetName(btn, Ui.T(key));
            btn.Click += (_, _) =>
            {
                if (_syncing)
                {
                    return;
                }

                foreach (var (m, other) in _themeButtons)
                {
                    ApplySegmentVisual(other, m == capturedMode);
                }

                ThemeModeSelected?.Invoke(this, capturedMode);
            };

            _themeButtons[mode] = btn;
            panel.Children.Add(btn);
        }

        return new Border
        {
            Style = ResStyle("MacSegmentedTrackStyle"),
            Child = panel
        };
    }

    private static Button MakeSegmentButton(string content) => new()
    {
        Content = content,
        CornerRadius = new CornerRadius(7),
        Padding = new Thickness(11, 5, 11, 5),
        MinHeight = 28,
        MinWidth = 0,
        FontSize = 12,
        BorderThickness = new Thickness(1),
        UseSystemFocusVisuals = true
    };

    private static void ApplySegmentVisual(Button button, bool isActive)
    {
        button.Background = isActive
            ? ResBrush("MacSegmentedActiveBrush")
            : new SolidColorBrush(Colors.Transparent);
        button.BorderBrush = isActive
            ? ResBrush("BorderSubtleBrush")
            : new SolidColorBrush(Colors.Transparent);
        button.Foreground = ResBrush(isActive ? "TextPrimaryBrush" : "TextSecondaryBrush");
        button.FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal;
    }

    private void RebuildValuePills()
    {
        _valuePills.Children.Clear();
        _valuePills.Children.Add(BuildValuePill("\uE72E", Ui.T("onboarding.welcome.pill.local")));
        _valuePills.Children.Add(BuildValuePill("\uE718", Ui.T("onboarding.welcome.pill.widget")));
        _valuePills.Children.Add(BuildValuePill("\uE73E", Ui.T("onboarding.welcome.pill.guiltfree")));
    }

    private static Border BuildValuePill(string iconGlyph, string text) => new()
    {
        CornerRadius = (CornerRadius)Application.Current.Resources["MacControlRadius"],
        Padding = new Thickness(8, 5, 11, 5),
        Background = ResBrush("CanvasBrush"),
        BorderBrush = ResBrush("BorderSubtleBrush"),
        BorderThickness = new Thickness(1),
        Child = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 7,
            Children =
            {
                new Border
                {
                    Width = 20,
                    Height = 20,
                    CornerRadius = new CornerRadius(10),
                    Background = ResBrush("AccentTintBrush"),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new FontIcon
                    {
                        Glyph = iconGlyph,
                        FontSize = 10,
                        Foreground = ResBrush("AccentBrandBrush"),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                },
                new TextBlock
                {
                    Text = text,
                    FontSize = 12,
                    Foreground = ResBrush("TextSecondaryBrush"),
                    VerticalAlignment = VerticalAlignment.Center
                }
            }
        }
    };

    private static ThemeMode CurrentThemeMode()
    {
        try
        {
            return App.Host.Get<ThemeService>().Mode;
        }
        catch
        {
            return ThemeMode.System;
        }
    }

    private static Style ResStyle(string key) => (Style)Application.Current.Resources[key];

    private static Brush ResBrush(string key) => (Brush)Application.Current.Resources[key];
}
