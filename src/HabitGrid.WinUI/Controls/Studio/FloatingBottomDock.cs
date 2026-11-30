using System.Numerics;
using HabitGrid.Presentation.ViewModels;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HabitGrid.WinUI.Controls.Studio;

/// <summary>
/// HabitGrid 6.0 Floating Bottom Glass Dock:
/// 5 consolidated Studio Hubs (Today, Planner, Goals, Focus, Insights) + hairline divider + [+] + [⌘K] + [⚙].
/// Centered inside the dedicated Row 2 Footer scrim band.
/// </summary>
public sealed class FloatingBottomDock : UserControl
{
    private readonly StackPanel _row = new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 4,
        VerticalAlignment = VerticalAlignment.Center
    };

    private readonly Border _shell;
    private readonly Dictionary<string, (Button Button, Border Pill, FontIcon Icon, TextBlock? Label, Border Indicator)> _navButtons = [];
    private string _selectedKey = PageKeys.Today;

    public FloatingBottomDock()
    {
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        _shell = new Border
        {
            CornerRadius = new CornerRadius(24),
            Padding = new Thickness(8, 6, 8, 6),
            BorderThickness = new Thickness(1),
            Background = (Brush)Application.Current.Resources["DockGlassBrush"],
            BorderBrush = (Brush)Application.Current.Resources["GlassRimBrush"],
            Shadow = new ThemeShadow(),
            Translation = new Vector3(0, 0, 16),
            Child = _row
        };
        Content = _shell;
    }

    public event EventHandler<string>? Navigated;
    public event EventHandler? AddRequested;
    public event EventHandler? CommandPaletteRequested;

    public void UpdateCompositorMode(bool useOpaqueFallback)
    {
        _shell.Background = (Brush)Application.Current.Resources[useOpaqueFallback ? "Surface2Brush" : "DockGlassBrush"];
        _shell.BorderBrush = (Brush)Application.Current.Resources[useOpaqueFallback ? "StrokeHighlightBrush" : "GlassRimBrush"];
    }

    public void Build(IReadOnlyList<NavItem> dockItems, NavItem settingsItem)
    {
        _row.Children.Clear();
        _navButtons.Clear();

        for (var i = 0; i < dockItems.Count; i++)
        {
            var item = dockItems[i];
            var title = Ui.T(item.TitleKey);
            var shortcutHint = $"Ctrl+{i + 1}";
            var btn = CreateHubButton(item.Key, item.Glyph, title, $"{title} ({shortcutHint})");
            _row.Children.Add(btn);
        }

        // Hairline vertical divider
        _row.Children.Add(new Border
        {
            Width = 1,
            Height = 22,
            Margin = new Thickness(4, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Background = (Brush)Application.Current.Resources["StrokeSubtleBrush"]
        });

        // [+] Quick Composer button (Ctrl+N) — subtle monochrome glass pill so Today's primary CTA stays singular
        var addBtn = CreateActionButton("\uE710", Ui.T("cmd.new") + " (Ctrl+N)", isAccent: false);
        addBtn.Click += (_, _) => AddRequested?.Invoke(this, EventArgs.Empty);
        _row.Children.Add(addBtn);

        // [⌘K] Command Palette button
        var paletteBtn = CreateCompactTextButton("⌘K", "Command Palette (Ctrl+K)");
        paletteBtn.Click += (_, _) => CommandPaletteRequested?.Invoke(this, EventArgs.Empty);
        _row.Children.Add(paletteBtn);

        // [⚙] Settings button
        var settingsTitle = Ui.T(settingsItem.TitleKey);
        var settingsBtn = CreateIconOnlyNavButton(settingsItem.Key, settingsItem.Glyph, $"{settingsTitle} (Ctrl+,)");
        _row.Children.Add(settingsBtn);

        Select(_selectedKey);
    }

    public void Select(string key)
    {
        _selectedKey = key;
        var activeHub = NormalizeHubKey(key);

        var accentTint = (Brush)Application.Current.Resources["AccentTintBrush"];
        var accentBrand = (Brush)Application.Current.Resources["AccentBrandBrush"];
        var textPrimary = (Brush)Application.Current.Resources["TextPrimaryBrush"];
        var textSecondary = (Brush)Application.Current.Resources["TextSecondaryBrush"];
        var transparent = new SolidColorBrush(Microsoft.UI.Colors.Transparent);

        foreach (var (navKey, parts) in _navButtons)
        {
            var isSelected = string.Equals(navKey, activeHub, StringComparison.OrdinalIgnoreCase);
            parts.Pill.Background = isSelected ? accentTint : transparent;
            parts.Icon.Foreground = isSelected ? accentBrand : textSecondary;
            if (parts.Label is not null)
            {
                parts.Label.Foreground = isSelected ? textPrimary : textSecondary;
                parts.Label.FontWeight = isSelected ? FontWeights.SemiBold : FontWeights.Normal;
            }

            parts.Indicator.Opacity = isSelected ? 1.0 : 0.0;
        }
    }

    private static string NormalizeHubKey(string key) => key switch
    {
        PageKeys.Calendar or PageKeys.Journal => PageKeys.Planner,
        PageKeys.Habits => PageKeys.Goals,
        PageKeys.Buddy => PageKeys.Insights,
        _ => key
    };

    private Button CreateHubButton(string key, string glyph, string label, string tooltip)
    {
        var icon = new FontIcon
        {
            Glyph = glyph,
            FontSize = 14,
            Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"],
            VerticalAlignment = VerticalAlignment.Center
        };

        var text = new TextBlock
        {
            Text = label,
            FontSize = 12,
            Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"],
            VerticalAlignment = VerticalAlignment.Center
        };

        var contentRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { icon, text }
        };

        var indicator = new Border
        {
            Width = 16,
            Height = 2,
            CornerRadius = new CornerRadius(1),
            Background = (Brush)Application.Current.Resources["AccentBrandBrush"],
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, -4),
            Opacity = 0
        };

        var inner = new Grid();
        inner.Children.Add(contentRow);
        inner.Children.Add(indicator);

        var pill = new Border
        {
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12, 7, 12, 7),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            Child = inner
        };

        var btn = new Button
        {
            Content = pill,
            Padding = new Thickness(0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(14),
            MinWidth = 0,
            MinHeight = 34
        };

        ToolTipService.SetToolTip(btn, tooltip);
        AutomationProperties.SetName(btn, label);
        btn.Click += (_, _) => Navigated?.Invoke(this, key);

        _navButtons[key] = (btn, pill, icon, text, indicator);
        return btn;
    }

    private Button CreateIconOnlyNavButton(string key, string glyph, string tooltip)
    {
        var icon = new FontIcon
        {
            Glyph = glyph,
            FontSize = 14,
            Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"],
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        var indicator = new Border
        {
            Width = 10,
            Height = 2,
            CornerRadius = new CornerRadius(1),
            Background = (Brush)Application.Current.Resources["AccentBrandBrush"],
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, -4),
            Opacity = 0
        };

        var inner = new Grid();
        inner.Children.Add(icon);
        inner.Children.Add(indicator);

        var pill = new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            Child = inner
        };

        var btn = new Button
        {
            Content = pill,
            Padding = new Thickness(0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(12),
            MinWidth = 34,
            MinHeight = 34
        };

        ToolTipService.SetToolTip(btn, tooltip);
        AutomationProperties.SetName(btn, tooltip);
        btn.Click += (_, _) => Navigated?.Invoke(this, key);

        _navButtons[key] = (btn, pill, icon, null, indicator);
        return btn;
    }

    private static Button CreateActionButton(string glyph, string tooltip, bool isAccent)
    {
        var btn = new Button
        {
            Width = 34,
            Height = 34,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(12),
            Background = isAccent
                ? (Brush)Application.Current.Resources["AccentBrandBrush"]
                : (Brush)Application.Current.Resources["Surface2Brush"],
            BorderBrush = (Brush)Application.Current.Resources["StrokeSubtleBrush"],
            BorderThickness = new Thickness(isAccent ? 0 : 1),
            Content = new FontIcon
            {
                Glyph = glyph,
                FontSize = 13,
                Foreground = isAccent
                    ? (Brush)Application.Current.Resources["OnGradientBrush"]
                    : (Brush)Application.Current.Resources["TextPrimaryBrush"]
            }
        };

        ToolTipService.SetToolTip(btn, tooltip);
        AutomationProperties.SetName(btn, tooltip);
        return btn;
    }

    private static Button CreateCompactTextButton(string text, string tooltip)
    {
        var btn = new Button
        {
            Height = 34,
            Padding = new Thickness(10, 0, 10, 0),
            CornerRadius = new CornerRadius(12),
            Background = (Brush)Application.Current.Resources["Surface2Brush"],
            BorderBrush = (Brush)Application.Current.Resources["StrokeSubtleBrush"],
            BorderThickness = new Thickness(1),
            Content = new TextBlock
            {
                Text = text,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"]
            }
        };

        ToolTipService.SetToolTip(btn, tooltip);
        AutomationProperties.SetName(btn, tooltip);
        return btn;
    }
}
