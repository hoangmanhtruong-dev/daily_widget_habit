using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Controls;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace HabitGrid.WinUI.Pages.Onboarding;

/// <summary>
/// Bước 4 — Đặt tên &amp; màu phòng cho Buddy, kèm thẻ "Aha" chạm thử check-in đầu tiên
/// (hoạt động cả khi cửa sổ hẹp lẫn đồng bộ với Live Preview bên phải).
/// </summary>
public sealed class BuddyStepView : UserControl
{
    private static readonly string[] QuickNames = ["Mochi", "Bông", "Kibo", "Milo"];

    private readonly OnboardingViewModel _vm;
    private readonly MochiSpriteView _mochiView;
    private readonly TextBlock _titleBlock;
    private readonly TextBlock _bodyBlock;
    private readonly TextBox _nameBox;
    private readonly Dictionary<string, ToggleButton> _nameChips = new(StringComparer.OrdinalIgnoreCase);
    private readonly WrapPanel _colorSwatches;
    private readonly Border _ahaCard;
    private readonly FontIcon _ahaIcon;
    private readonly TextBlock _ahaTitle;
    private readonly TextBlock _ahaHint;
    private readonly Button _ahaButton;
    private bool _syncing;

    public BuddyStepView(OnboardingViewModel vm)
    {
        _vm = vm ?? throw new ArgumentNullException(nameof(vm));
        IsTabStop = false;

        var root = new StackPanel
        {
            Spacing = 14,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        // Header with pixel-art MochiSpriteView framed subtly on InspectorBrush
        _mochiView = new MochiSpriteView(MochiMood.Idle, 56d)
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var mochiFrame = new Border
        {
            Width = 68,
            Height = 68,
            CornerRadius = (CornerRadius)Application.Current.Resources["MacGroupRadius"],
            Background = ResBrush("InspectorBrush"),
            BorderBrush = ResBrush("BorderSubtleBrush"),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _mochiView
        };

        var headerGrid = new Grid { ColumnSpacing = 14 };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.Children.Add(mochiFrame);

        var header = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        _titleBlock = new TextBlock
        {
            Style = ResStyle("PageTitleStyle"),
            TextWrapping = TextWrapping.Wrap
        };
        _bodyBlock = new TextBlock
        {
            Style = ResStyle("BodySecondaryTextStyle"),
            TextWrapping = TextWrapping.Wrap
        };
        header.Children.Add(_titleBlock);
        header.Children.Add(_bodyBlock);
        Grid.SetColumn(header, 1);
        headerGrid.Children.Add(header);
        root.Children.Add(headerGrid);

        // Name box + cute quick name chips
        _nameBox = new TextBox
        {
            MaxLength = 20
        };
        _nameBox.TextChanged += (_, _) =>
        {
            if (_syncing)
            {
                return;
            }

            _vm.BuddyName = _nameBox.Text;
            SyncNameChips();
            StateChanged?.Invoke(this, EventArgs.Empty);
        };
        root.Children.Add(_nameBox);

        var quickChipWrap = new WrapPanel { HorizontalSpacing = 8, VerticalSpacing = 8 };
        foreach (var name in QuickNames)
        {
            var capturedName = name;
            var chip = new ToggleButton
            {
                Style = ResStyle("ChipStyle"),
                Content = capturedName,
                Padding = new Thickness(14, 6, 14, 6),
                MinHeight = 34,
                FontSize = 13
            };
            AutomationProperties.SetName(chip, capturedName);
            chip.Click += (_, _) =>
            {
                _vm.BuddyName = capturedName;
                _syncing = true;
                _nameBox.Text = capturedName;
                _syncing = false;
                SyncNameChips();
                Motion.SpringPop(chip, 0.94f);
                StateChanged?.Invoke(this, EventArgs.Empty);
            };
            _nameChips[capturedName] = chip;
            quickChipWrap.Children.Add(chip);
        }
        root.Children.Add(quickChipWrap);

        // Color palette swatches
        _colorSwatches = new WrapPanel
        {
            HorizontalSpacing = 10,
            VerticalSpacing = 10,
            Margin = new Thickness(0, 2, 0, 2)
        };
        root.Children.Add(_colorSwatches);

        // Aha Check-in Zero-Box hairline callout
        _ahaIcon = new FontIcon
        {
            Glyph = "\uE734",
            FontSize = 13,
            Foreground = ResBrush("AccentBrandBrush"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var ahaIconCircle = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(14),
            Background = ResBrush("AccentTintBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _ahaIcon
        };
        _ahaTitle = new TextBlock
        {
            Style = ResStyle("CardTitleTextStyle"),
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center
        };
        var ahaHeader = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Children = { ahaIconCircle, _ahaTitle }
        };

        _ahaHint = new TextBlock
        {
            Style = ResStyle("BodySecondaryTextStyle"),
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 19
        };

        _ahaButton = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(16, 7, 16, 7),
            MinHeight = 34,
            Margin = new Thickness(0, 4, 0, 0)
        };
        Motion.Interactive(_ahaButton);
        _ahaButton.Click += (_, _) =>
        {
            Motion.SpringPop(_ahaButton, 0.92f);
            TryCheckInRequested?.Invoke(this, EventArgs.Empty);
        };

        var ahaStack = new StackPanel { Spacing = 8 };
        ahaStack.Children.Add(ahaHeader);
        ahaStack.Children.Add(_ahaHint);
        ahaStack.Children.Add(_ahaButton);

        _ahaCard = new Border
        {
            Background = ResBrush("InspectorBrush"),
            BorderBrush = ResBrush("BorderSubtleBrush"),
            BorderThickness = new Thickness(0, 1, 0, 1),
            Padding = new Thickness(0, 14, 0, 14),
            Child = ahaStack
        };
        root.Children.Add(_ahaCard);

        Content = root;

        Refresh();
    }

    public event EventHandler? StateChanged;

    public event EventHandler? TryCheckInRequested;

    public void Refresh()
    {
        _syncing = true;
        try
        {
            var title = Ui.T("onboarding.buddy.title");
            _titleBlock.Text = title;
            _bodyBlock.Text = Ui.T("onboarding.buddy.body");

            if (_nameBox.Text != _vm.BuddyName)
            {
                _nameBox.Text = _vm.BuddyName;
            }
            _nameBox.PlaceholderText = Ui.T("onboarding.buddy.default");
            AutomationProperties.SetName(_nameBox, title);

            SyncNameChips();
            RebuildColorSwatches();
            UpdateAhaCard();
        }
        finally
        {
            _syncing = false;
        }
    }

    private void SyncNameChips()
    {
        var current = _vm.BuddyName.Trim();
        foreach (var (name, chip) in _nameChips)
        {
            chip.IsChecked = string.Equals(current, name, StringComparison.OrdinalIgnoreCase);
        }
    }

    private void RebuildColorSwatches()
    {
        _colorSwatches.Children.Clear();
        var title = Ui.T("onboarding.buddy.title");

        foreach (var hex in HabitCreationService.PresetColors)
        {
            var capturedHex = hex;
            var selected = string.Equals(_vm.BuddyColor, capturedHex, StringComparison.OrdinalIgnoreCase);

            var dotHost = new Grid { Width = 26, Height = 26 };
            dotHost.Children.Add(new Ellipse
            {
                Width = 26,
                Height = 26,
                Fill = Ui.Brush(capturedHex)
            });

            if (selected)
            {
                dotHost.Children.Add(new FontIcon
                {
                    Glyph = "\uE73E",
                    FontSize = 11,
                    Foreground = ResBrush("OnGradientBrush"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }

            var ring = new Border
            {
                Width = 36,
                Height = 36,
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(3),
                BorderThickness = new Thickness(selected ? 2.5 : 1),
                BorderBrush = selected ? ResBrush("TextPrimaryBrush") : ResBrush("StrokeSubtleBrush"),
                Child = dotHost
            };

            var swatchBtn = new Button
            {
                Content = ring,
                Width = 38,
                Height = 38,
                MinWidth = 0,
                MinHeight = 0,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(19),
                Background = new SolidColorBrush(Colors.Transparent),
                BorderThickness = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(swatchBtn, $"{title} {capturedHex}");
            swatchBtn.Click += (_, _) =>
            {
                _vm.BuddyColor = capturedHex;
                RebuildColorSwatches();
                StateChanged?.Invoke(this, EventArgs.Empty);
            };

            _colorSwatches.Children.Add(swatchBtn);
        }
    }

    private void UpdateAhaCard()
    {
        var done = _vm.PreviewCheckedIn;
        _mochiView.Mood = done ? MochiMood.Happy : MochiMood.Idle;
        _ahaIcon.Glyph = done ? "\uE73E" : "\uE734";
        _ahaTitle.Text = Ui.T("onboarding.buddy.aha.title");
        _ahaHint.Text = done ? Ui.T("onboarding.buddy.aha.done") : Ui.T("onboarding.buddy.aha.hint");
        _ahaHint.Foreground = done ? ResBrush("TextPrimaryBrush") : ResBrush("TextSecondaryBrush");

        var actionLabel = Ui.T("onboarding.buddy.aha.action");
        _ahaButton.Style = ResStyle(done ? "MacSecondaryButtonStyle" : "MacPrimaryButtonStyle");
        _ahaButton.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                new FontIcon { Glyph = done ? "\uE73E" : "\uE768", FontSize = 12, VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = actionLabel, VerticalAlignment = VerticalAlignment.Center }
            }
        };
        AutomationProperties.SetName(_ahaButton, actionLabel);

        _ahaCard.BorderBrush = done ? ResBrush("BorderActiveBrush") : ResBrush("BorderSubtleBrush");
        _ahaCard.BorderThickness = new Thickness(0, 1, 0, 1);
    }

    private static Style ResStyle(string key) => (Style)Application.Current.Resources[key];

    private static Brush ResBrush(string key) => (Brush)Application.Current.Resources[key];
}
