using System.Numerics;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HabitGrid.WinUI.Controls.Studio;

/// <summary>
/// Floating Graphite Teal Liquid Glass notification / status toast replacing default WinUI <see cref="InfoBar"/>.
/// Preserves <see cref="IsOpen"/>, <see cref="Message"/>, <see cref="Severity"/>, <see cref="ActionButton"/>,
/// <see cref="IsClosable"/>, and <see cref="CloseButtonClick"/> for drop-in XAML and code-behind compatibility.
/// </summary>
public sealed class StudioToastControl : UserControl
{
    private readonly Border _card;
    private readonly Border _badge;
    private readonly FontIcon _glyph;
    private readonly TextBlock _messageBlock;
    private readonly ContentPresenter _actionHost;
    private readonly Button _closeButton;

    private bool _isOpen;
    private bool _isClosable = true;
    private string _message = string.Empty;
    private InfoBarSeverity _severity = InfoBarSeverity.Informational;

    public StudioToastControl()
    {
        Visibility = Visibility.Collapsed;

        _glyph = new FontIcon
        {
            Glyph = "\uE946",
            FontSize = 13,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        _badge = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _glyph
        };

        _messageBlock = new TextBlock
        {
            FontFamily = ResFont("UiVariableFont"),
            FontSize = 13,
            LineHeight = 18,
            FontWeight = FontWeights.Medium,
            Foreground = ResBrush("TextPrimaryBrush"),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };

        _actionHost = new ContentPresenter
        {
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed
        };

        _closeButton = new Button
        {
            Width = 28,
            Height = 28,
            MinWidth = 28,
            MinHeight = 28,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            Content = new FontIcon
            {
                Glyph = "\uE711",
                FontSize = 11,
                Foreground = ResBrush("TextMutedBrush")
            }
        };
        AutomationProperties.SetName(_closeButton, Ui.T("plus.close"));
        _closeButton.Click += (_, _) =>
        {
            IsOpen = false;
            CloseButtonClick?.Invoke(this, EventArgs.Empty);
        };

        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        grid.Children.Add(_badge);
        Grid.SetColumn(_messageBlock, 1);
        grid.Children.Add(_messageBlock);
        Grid.SetColumn(_actionHost, 2);
        grid.Children.Add(_actionHost);
        Grid.SetColumn(_closeButton, 3);
        grid.Children.Add(_closeButton);

        _card = new Border
        {
            Background = ResBrush("DockGlassBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(14, 10, 12, 10),
            Translation = new Vector3(0, 0, 18),
            Shadow = new ThemeShadow(),
            Child = grid
        };

        Content = _card;
        ApplySeverityVisuals();
    }

    public event EventHandler? CloseButtonClick;

    public bool IsOpen
    {
        get => _isOpen;
        set
        {
            if (_isOpen == value)
            {
                return;
            }

            _isOpen = value;
            Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            if (value)
            {
                Motion.Enter(_card);
            }
        }
    }

    public string Message
    {
        get => _message;
        set
        {
            _message = value ?? string.Empty;
            _messageBlock.Text = _message;
            AutomationProperties.SetName(this, $"{_severity}: {_message}");
        }
    }

    public InfoBarSeverity Severity
    {
        get => _severity;
        set
        {
            if (_severity == value)
            {
                return;
            }

            _severity = value;
            ApplySeverityVisuals();
        }
    }

    public bool IsClosable
    {
        get => _isClosable;
        set
        {
            _isClosable = value;
            _closeButton.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    public UIElement? ActionButton
    {
        get => _actionHost.Content as UIElement;
        set
        {
            _actionHost.Content = value;
            _actionHost.Visibility = value is null ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    private void ApplySeverityVisuals()
    {
        switch (_severity)
        {
            case InfoBarSeverity.Success:
                _glyph.Glyph = "\uE73E";
                _glyph.Foreground = ResBrush("AccentBrandBrush");
                _badge.Background = ResBrush("AccentTintBrush");
                _badge.BorderBrush = ResBrush("BorderActiveBrush");
                _card.BorderBrush = ResBrush("BorderActiveBrush");
                break;

            case InfoBarSeverity.Warning:
                _glyph.Glyph = "\uE7BA";
                _glyph.Foreground = ResBrush("WarningBrush");
                _badge.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0x28, 0xFB, 0xBF, 0x24));
                _badge.BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0x66, 0xFB, 0xBF, 0x24));
                _card.BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0x66, 0xFB, 0xBF, 0x24));
                break;

            case InfoBarSeverity.Error:
                _glyph.Glyph = "\uE783";
                _glyph.Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(0xFF, 0xF8, 0x71, 0x71));
                _badge.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0x28, 0xEF, 0x44, 0x44));
                _badge.BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0x70, 0xEF, 0x44, 0x44));
                _card.BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0x70, 0xEF, 0x44, 0x44));
                break;

            default:
                _glyph.Glyph = "\uE946";
                _glyph.Foreground = ResBrush("FreezeBrush");
                _badge.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0x26, 0x38, 0xBD, 0xF8));
                _badge.BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0x66, 0x38, 0xBD, 0xF8));
                _card.BorderBrush = ResBrush("GlassRimBrush");
                break;
        }
    }

    private static Brush ResBrush(string key) => (Brush)Application.Current.Resources[key];
    private static FontFamily ResFont(string key) => (FontFamily)Application.Current.Resources[key];
}
