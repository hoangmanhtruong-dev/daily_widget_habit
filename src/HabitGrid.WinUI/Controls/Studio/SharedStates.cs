using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HabitGrid.WinUI.Controls.Studio;

/// <summary>Semantic status kind for <see cref="SharedStates.StatusBanner"/>.</summary>
public enum StatusKind
{
    Info,
    Loading,
    Success,
    Error
}

/// <summary>
/// Shared Graphite Teal reusable state components (Empty, Status/Loading/Success/Error, Pro Lock badge).
/// Every interactive element carries an explicit <see cref="AutomationProperties.NameProperty"/> and high-contrast ink.
/// </summary>
public static class SharedStates
{
    /// <summary>
    /// Reusable empty-state Bento card with icon badge, title, body, and optional high-contrast Teal CTA.
    /// </summary>
    public static Border EmptyCard(
        string icon,
        string title,
        string body,
        string? ctaText = null,
        Action? onClick = null)
    {
        var stack = new StackPanel
        {
            Spacing = 10,
            HorizontalAlignment = HorizontalAlignment.Center,
            MaxWidth = 420
        };

        var iconBadge = new Border
        {
            Width = 44,
            Height = 44,
            CornerRadius = new CornerRadius(14),
            Background = ResBrush("AccentTintBrush"),
            BorderBrush = ResBrush("BorderActiveBrush"),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = CreateIconContent(icon, 18, ResBrush("AccentBrandBrush"))
        };
        stack.Children.Add(iconBadge);

        stack.Children.Add(new TextBlock
        {
            Text = title,
            FontFamily = ResFont("UiVariableFont"),
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = ResBrush("TextPrimaryBrush"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        });

        if (!string.IsNullOrWhiteSpace(body))
        {
            stack.Children.Add(new TextBlock
            {
                Text = body,
                FontFamily = ResFont("UiVariableFont"),
                FontSize = 13,
                LineHeight = 19,
                Foreground = ResBrush("TextSecondaryBrush"),
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            });
        }

        if (!string.IsNullOrWhiteSpace(ctaText) && onClick is not null)
        {
            var cta = new Button
            {
                Content = ctaText,
                Style = ResStyle("PrimaryCtaStyle"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0),
                MinHeight = 36,
                Padding = new Thickness(18, 8, 18, 8)
            };
            AutomationProperties.SetName(cta, ctaText);
            cta.Click += (_, _) => onClick();
            stack.Children.Add(cta);
        }

        var card = new Border
        {
            Background = ResBrush("BentoModuleBrush"),
            BorderBrush = ResBrush("StrokeSubtleBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(24, 20, 24, 20),
            Child = stack
        };
        AutomationProperties.SetName(card, string.IsNullOrWhiteSpace(body) ? title : $"{title}. {body}");
        return card;
    }

    /// <summary>
    /// Reusable inline status banner supporting Info, Loading, Success, and Error states with optional retry action.
    /// Always pairs color with an icon or active progress indicator plus readable primary-ink text.
    /// </summary>
    public static Border StatusBanner(
        StatusKind kind,
        string message,
        string? retryText = null,
        Action? onRetry = null)
    {
        var banner = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 9, 12, 9)
        };
        UpdateStatusBanner(banner, kind, message, retryText, onRetry);
        return banner;
    }

    /// <summary>Updates an existing <see cref="StatusBanner"/> in-place across Loading / Success / Error transitions.</summary>
    public static void UpdateStatusBanner(
        Border banner,
        StatusKind kind,
        string message,
        string? retryText = null,
        Action? onRetry = null)
    {
        var (bg, border, indicator) = ResolveStatusVisuals(kind);
        banner.Background = bg;
        banner.BorderBrush = border;

        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        indicator.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(indicator);

        var text = new TextBlock
        {
            Text = message,
            FontFamily = ResFont("UiVariableFont"),
            FontSize = 12.5,
            LineHeight = 18,
            Foreground = ResBrush("TextPrimaryBrush"),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        if (!string.IsNullOrWhiteSpace(retryText) && onRetry is not null)
        {
            var retryBtn = new Button
            {
                Content = retryText,
                Style = ResStyle("MonochromePillButton"),
                Padding = new Thickness(10, 4, 10, 4),
                MinHeight = 28,
                VerticalAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(retryBtn, retryText);
            retryBtn.Click += (_, _) => onRetry();
            Grid.SetColumn(retryBtn, 2);
            grid.Children.Add(retryBtn);
        }

        banner.Child = grid;
        AutomationProperties.SetName(banner, $"{kind}: {message}");
    }

    /// <summary>Compact Graphite Teal / Amber Pro-lock pill badge with lock icon and explicit accessible name.</summary>
    public static Border ProLockBadge(string? text = null)
    {
        var label = string.IsNullOrWhiteSpace(text) ? "PRO" : text.Trim();

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center
        };
        row.Children.Add(new FontIcon
        {
            Glyph = "\uE72E",
            FontSize = 10,
            Foreground = ResBrush("WarningBrush"),
            VerticalAlignment = VerticalAlignment.Center
        });
        row.Children.Add(new TextBlock
        {
            Text = label,
            FontFamily = ResFont("UiVariableFont"),
            FontSize = 10,
            FontWeight = FontWeights.Bold,
            CharacterSpacing = 50,
            Foreground = ResBrush("WarningBrush"),
            VerticalAlignment = VerticalAlignment.Center
        });

        var badge = new Border
        {
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(8, 3, 8, 3),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0x24, 0xF5, 0x9E, 0x0B)),
            BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0x66, 0xF5, 0x9E, 0x0B)),
            Child = row
        };
        AutomationProperties.SetName(badge, label);
        return badge;
    }

    private static (Brush Background, Brush Border, FrameworkElement Indicator) ResolveStatusVisuals(StatusKind kind)
    {
        switch (kind)
        {
            case StatusKind.Loading:
                return (
                    ResBrush("AccentTintBrush"),
                    ResBrush("BorderActiveBrush"),
                    new ProgressRing
                    {
                        Width = 14,
                        Height = 14,
                        IsActive = true,
                        Foreground = ResBrush("AccentBrandBrush")
                    });

            case StatusKind.Success:
                return (
                    ResBrush("AccentTintBrush"),
                    ResBrush("BorderActiveBrush"),
                    new FontIcon
                    {
                        Glyph = "\uE73E",
                        FontSize = 13,
                        Foreground = ResBrush("SuccessBrush")
                    });

            case StatusKind.Error:
                return (
                    new SolidColorBrush(Windows.UI.Color.FromArgb(0x22, 0xEF, 0x44, 0x44)),
                    new SolidColorBrush(Windows.UI.Color.FromArgb(0x66, 0xEF, 0x44, 0x44)),
                    new FontIcon
                    {
                        Glyph = "\uE783",
                        FontSize = 13,
                        Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(0xFF, 0xF8, 0x71, 0x71))
                    });

            default:
                return (
                    new SolidColorBrush(Windows.UI.Color.FromArgb(0x1E, 0x38, 0xBD, 0xF8)),
                    new SolidColorBrush(Windows.UI.Color.FromArgb(0x52, 0x38, 0xBD, 0xF8)),
                    new FontIcon
                    {
                        Glyph = "\uE946",
                        FontSize = 13,
                        Foreground = ResBrush("FreezeBrush")
                    });
        }
    }

    private static UIElement CreateIconContent(string icon, double fontSize, Brush foreground)
    {
        // Segoe Fluent glyphs live in the Private Use Area (U+E000..U+F8FF).
        if (!string.IsNullOrEmpty(icon) && icon[0] is >= '\uE000' and <= '\uF8FF')
        {
            return new FontIcon
            {
                Glyph = icon,
                FontSize = fontSize,
                Foreground = foreground,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        return new TextBlock
        {
            Text = icon,
            FontSize = fontSize,
            Foreground = foreground,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private static Brush ResBrush(string key) => (Brush)Application.Current.Resources[key];
    private static Style ResStyle(string key) => (Style)Application.Current.Resources[key];
    private static FontFamily ResFont(string key) => (FontFamily)Application.Current.Resources[key];
}
