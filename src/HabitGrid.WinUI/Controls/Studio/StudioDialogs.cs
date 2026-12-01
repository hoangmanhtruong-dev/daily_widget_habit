using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HabitGrid.WinUI.Controls.Studio;

/// <summary>
/// Shared Graphite Teal Liquid Glass styling and modal factory for every <see cref="ContentDialog"/> across HabitGrid:
/// consistent rounded glass surfaces, subtle top rim, dark scrim backdrop, semantic badge headers, and Teal CTA buttons.
/// </summary>
public static class StudioDialogs
{
    private static readonly Windows.UI.Color SmokeColor = Windows.UI.Color.FromArgb(0x88, 0x0B, 0x17, 0x22);

    /// <summary>Applies Graphite Teal styling resources and button styles to any <see cref="ContentDialog"/>.</summary>
    public static T ApplyTheme<T>(T dialog, StatusKind kind = StatusKind.Info, double maxWidth = 540) where T : ContentDialog
    {
        ArgumentNullException.ThrowIfNull(dialog);

        dialog.CornerRadius = new CornerRadius(20);
        dialog.BorderThickness = new Thickness(1);
        dialog.Background = ResBrush("Surface1Brush");
        dialog.BorderBrush = kind switch
        {
            StatusKind.Error => new SolidColorBrush(Windows.UI.Color.FromArgb(0x70, 0xEF, 0x44, 0x44)),
            StatusKind.Success => ResBrush("BorderActiveBrush"),
            _ => ResBrush("GlassRimBrush")
        };
        dialog.Foreground = ResBrush("TextPrimaryBrush");

        dialog.Resources["ContentDialogMaxWidth"] = maxWidth;
        dialog.Resources["ContentDialogBackground"] = ResBrush("Surface1Brush");
        dialog.Resources["ContentDialogTopOverlay"] = ResBrush("Surface2Brush");
        dialog.Resources["ContentDialogBorderBrush"] = dialog.BorderBrush;
        dialog.Resources["ContentDialogSeparatorBorderBrush"] = ResBrush("StrokeSubtleBrush");
        dialog.Resources["SmokeFillColor"] = SmokeColor;
        dialog.Resources["ContentDialogSmokeLayerBackground"] = new SolidColorBrush(SmokeColor);

        if (dialog.PrimaryButtonStyle is null && Application.Current.Resources.ContainsKey("PrimaryCtaStyle"))
        {
            dialog.PrimaryButtonStyle = (Style)Application.Current.Resources["PrimaryCtaStyle"];
        }

        if (dialog.SecondaryButtonStyle is null && Application.Current.Resources.ContainsKey("MacSecondaryButtonStyle"))
        {
            dialog.SecondaryButtonStyle = (Style)Application.Current.Resources["MacSecondaryButtonStyle"];
        }

        if (dialog.CloseButtonStyle is null && Application.Current.Resources.ContainsKey("MacSecondaryButtonStyle"))
        {
            dialog.CloseButtonStyle = (Style)Application.Current.Resources["MacSecondaryButtonStyle"];
        }

        return dialog;
    }

    /// <summary>Creates a styled Graphite Teal dialog with semantic header badge.</summary>
    public static ContentDialog Create(
        XamlRoot root,
        string? title,
        object content,
        StatusKind kind = StatusKind.Info,
        string? primaryText = null,
        string? secondaryText = null,
        string? closeText = null,
        ContentDialogButton defaultButton = ContentDialogButton.Close,
        double maxWidth = 500)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Content = content,
            DefaultButton = defaultButton
        };

        if (!string.IsNullOrWhiteSpace(title))
        {
            dialog.Title = BuildHeader(title, kind);
        }

        if (!string.IsNullOrEmpty(primaryText))
        {
            dialog.PrimaryButtonText = primaryText;
        }

        if (!string.IsNullOrEmpty(secondaryText))
        {
            dialog.SecondaryButtonText = secondaryText;
        }

        if (!string.IsNullOrEmpty(closeText))
        {
            dialog.CloseButtonText = closeText;
        }

        return ApplyTheme(dialog, kind, maxWidth);
    }

    /// <summary>Shows a single-action alert / error / info modal matching Graphite Teal style.</summary>
    public static Task<ContentDialogResult> ShowMessageAsync(
        XamlRoot root,
        string? title,
        string message,
        StatusKind kind = StatusKind.Info,
        string? closeText = null)
    {
        var body = new TextBlock
        {
            Text = message,
            FontFamily = ResFont("UiVariableFont"),
            FontSize = 13.5,
            LineHeight = 20,
            Foreground = ResBrush("TextSecondaryBrush"),
            TextWrapping = TextWrapping.Wrap
        };

        var dialog = Create(
            root,
            title,
            body,
            kind,
            closeText: string.IsNullOrEmpty(closeText) ? Ui.T("plus.close") : closeText);

        return dialog.ShowAsync().AsTask();
    }

    /// <summary>Shows a styled confirmation dialog with high-contrast Teal Primary action.</summary>
    public static async Task<bool> ConfirmAsync(
        XamlRoot root,
        string title,
        string message,
        string primaryText,
        string? closeText = null,
        StatusKind kind = StatusKind.Info)
    {
        var body = new TextBlock
        {
            Text = message,
            FontFamily = ResFont("UiVariableFont"),
            FontSize = 13.5,
            LineHeight = 20,
            Foreground = ResBrush("TextSecondaryBrush"),
            TextWrapping = TextWrapping.Wrap
        };

        var dialog = Create(
            root,
            title,
            body,
            kind,
            primaryText: primaryText,
            closeText: string.IsNullOrEmpty(closeText) ? Ui.T("plus.close") : closeText,
            defaultButton: ContentDialogButton.Close);

        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private static StackPanel BuildHeader(string title, StatusKind kind)
    {
        var (glyph, fg, bg, border) = kind switch
        {
            StatusKind.Success => (
                "\uE73E",
                ResBrush("AccentBrandBrush"),
                ResBrush("AccentTintBrush"),
                ResBrush("BorderActiveBrush")),
            StatusKind.Error => (
                "\uE783",
                new SolidColorBrush(Windows.UI.Color.FromArgb(0xFF, 0xF8, 0x71, 0x71)),
                new SolidColorBrush(Windows.UI.Color.FromArgb(0x28, 0xEF, 0x44, 0x44)),
                new SolidColorBrush(Windows.UI.Color.FromArgb(0x66, 0xEF, 0x44, 0x44))),
            _ => (
                "\uE946",
                ResBrush("AccentBrandBrush"),
                ResBrush("AccentTintBrush"),
                ResBrush("BorderActiveBrush"))
        };

        var badge = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(10),
            Background = bg,
            BorderBrush = border,
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new FontIcon
            {
                Glyph = glyph,
                FontSize = 14,
                Foreground = fg
            }
        };

        var text = new TextBlock
        {
            Text = title,
            FontFamily = ResFont("UiVariableFont"),
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = ResBrush("TextPrimaryBrush"),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };

        var header = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10
        };
        header.Children.Add(badge);
        header.Children.Add(text);
        return header;
    }

    private static Brush ResBrush(string key) => (Brush)Application.Current.Resources[key];
    private static FontFamily ResFont(string key) => (FontFamily)Application.Current.Resources[key];
}
