using HabitGrid.Core.Domain;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Controls;
using HabitGrid.WinUI.Controls.Studio;
using HabitGrid.WinUI.Plus;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace HabitGrid.WinUI.Pages;

/// <summary>Cài đặt → Màu nhấn riêng &amp; Phông chữ (Graphite Teal Bento, Plus).</summary>
public sealed partial class SettingsPage
{
    private void AppendAccentAndFontRows((StackPanel Outer, StackPanel Rows) group)
    {
        var plus = App.Host.Get<PlusService>();
        var accentStack = new StackPanel { Spacing = 10 };

        var status = new TextBlock { Style = Res("MetricLabelStyle"), TextWrapping = TextWrapping.Wrap };
        var hexBox = new TextBox
        {
            PlaceholderText = "#RRGGBB",
            Width = 130,
            MaxLength = 7,
            CornerRadius = Radius("MacControlRadius"),
            Text = _theme.AccentColor ?? string.Empty
        };
        AutomationProperties.SetName(hexBox, Ui.T("settings.accent.hex"));

        // Circular Accent Color dots (Graphite Teal + classic accents)
        var macAccentDots = new (string Name, string Hex)[]
        {
            ("Graphite Teal", "#2DD4BF"),
            ("Ocean Blue", "#0A84FF"),
            ("Emerald", "#34C759"),
            ("Indigo", "#5856D6"),
            ("Amber", "#FF9500")
        };
        var dotVisuals = new List<(string Hex, Border Ring, FontIcon Check)>();

        void Refresh()
        {
            status.Text = _theme.AccentColor is null
                ? Ui.T("settings.accent.default")
                : Ui.Loc.Format("settings.accent.current", _theme.AccentColor) + (plus.Status.IsPlus ? string.Empty : " " + Ui.T("settings.accent.expired"));
            foreach (var (hex, ring, check) in dotVisuals)
            {
                var isSelected = string.Equals(_theme.AccentColor, hex, StringComparison.OrdinalIgnoreCase);
                ring.BorderBrush = isSelected ? Brush("TextPrimaryBrush") : new SolidColorBrush(Colors.Transparent);
                check.Visibility = isSelected ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        async Task<bool> EnsurePlusAsync()
        {
            if (plus.Status.IsPlus)
            {
                return true;
            }

            if (await PaywallDialog.ShowAsync(XamlRoot, PaywallSource.Settings))
            {
                _theme.AccentAllowed = true;
                return true;
            }

            return false;
        }

        async Task ChooseAsync(string? hex)
        {
            if (hex is not null && !await EnsurePlusAsync())
            {
                return;
            }

            if (!await _theme.SetAccentAsync(hex, XamlRoot.Content as FrameworkElement))
            {
                status.Text = Ui.T("settings.accent.invalid");
                return;
            }

            hexBox.Text = _theme.AccentColor ?? string.Empty;
            Refresh();
        }

        var swatches = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (colorName, hex) in macAccentDots)
        {
            var dotGrid = new Grid { Width = 20, Height = 20 };
            dotGrid.Children.Add(new Ellipse
            {
                Width = 20,
                Height = 20,
                Fill = Ui.Brush(hex),
                Stroke = Brush("BorderSubtleBrush"),
                StrokeThickness = 1
            });
            var check = new FontIcon
            {
                Glyph = "\uE73E",
                FontSize = 10,
                Foreground = new SolidColorBrush(Colors.White),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            dotGrid.Children.Add(check);

            var ring = new Border
            {
                Width = 28,
                Height = 28,
                Padding = new Thickness(2),
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(2),
                BorderBrush = new SolidColorBrush(Colors.Transparent),
                Child = dotGrid
            };
            var button = new Button
            {
                Width = 30,
                Height = 30,
                MinWidth = 30,
                MinHeight = 30,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(15),
                BorderBrush = new SolidColorBrush(Colors.Transparent),
                BorderThickness = new Thickness(0),
                Background = new SolidColorBrush(Colors.Transparent),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                UseSystemFocusVisuals = true,
                Content = ring
            };
            AutomationProperties.SetName(button, $"{colorName} ({hex})");
            ToolTipService.SetToolTip(button, $"{colorName} · {hex}");
            button.Click += async (_, _) => await ChooseAsync(hex);
            dotVisuals.Add((hex, ring, check));
            swatches.Children.Add(button);
        }

        var apply = new Button { Content = Ui.T("settings.accent.apply"), Style = Res("MacPrimaryButtonStyle") };
        AutomationProperties.SetName(apply, Ui.T("settings.accent.apply"));
        apply.Click += async (_, _) => await ChooseAsync(hexBox.Text);
        var reset = new Button { Content = Ui.T("settings.accent.reset"), Style = Res("MacSecondaryButtonStyle") };
        AutomationProperties.SetName(reset, Ui.T("settings.accent.reset"));
        reset.Click += async (_, _) => await ChooseAsync(null);

        var custom = new HabitGrid.WinUI.Controls.WrapPanel { HorizontalSpacing = 8, VerticalSpacing = 8 };
        custom.Children.Add(hexBox);
        custom.Children.Add(apply);
        custom.Children.Add(reset);

        accentStack.Children.Add(swatches);
        accentStack.Children.Add(custom);
        accentStack.Children.Add(status);
        Refresh();

        var accentTitleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        accentTitleRow.Children.Add(new TextBlock
        {
            Text = Ui.T("settings.accent"),
            FontSize = 13.5,
            FontWeight = Microsoft.UI.Text.FontWeights.Medium,
            Foreground = Brush("TextPrimaryBrush"),
            VerticalAlignment = VerticalAlignment.Center
        });
        if (!plus.Status.IsPlus)
        {
            accentTitleRow.Children.Add(SharedStates.ProLockBadge("PRO"));
        }

        var accentRowStack = new StackPanel { Spacing = 8 };
        accentRowStack.Children.Add(accentTitleRow);
        accentRowStack.Children.Add(new TextBlock { Text = Ui.T("settings.accent.hint"), Style = Res("MetricLabelStyle"), TextWrapping = TextWrapping.Wrap });
        accentRowStack.Children.Add(accentStack);
        AddGroupRow(group, accentRowStack);

        // Font selector row
        var fontStack = new StackPanel { Spacing = 8 };
        var fontStatus = new TextBlock { Style = Res("MetricLabelStyle"), TextWrapping = TextWrapping.Wrap };
        var fonts = new ChipGroup { MinChipWidth = 140, MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };

        foreach (var font in AppFonts.All)
        {
            fonts.Add(Ui.T("settings.font." + font.Id));
        }

        var loadingFont = true;
        var selectedFont = 0;
        fonts.SelectedIndex = 0;
        _ = LoadSavedFontAsync();

        async Task LoadSavedFontAsync()
        {
            try
            {
                var savedFont = AppFonts.Resolve(await App.Host.Get<ISettingsStore>().GetAsync(AppFonts.SettingKey)).Id;
                var idx = Math.Max(0, AppFonts.All.ToList().FindIndex(f => f.Id == savedFont));
                selectedFont = idx;
                fonts.SelectedIndex = idx;
            }
            catch
            {
                // Giữ font mặc định nếu chưa đọc được settings.
            }
            finally
            {
                loadingFont = false;
            }
        }

        fonts.SelectionChanged += async (_, _) =>
        {
            if (_building || loadingFont || fonts.SelectedIndex < 0)
            {
                return;
            }

            var choice = AppFonts.All[fonts.SelectedIndex];

            if (choice.Id != AppFonts.DefaultId && !await EnsurePlusAsync())
            {
                loadingFont = true;
                fonts.SelectedIndex = selectedFont;
                loadingFont = false;
                return;
            }

            selectedFont = fonts.SelectedIndex;
            await App.Host.Get<ISettingsStore>().SetAsync(AppFonts.SettingKey, choice.Id);
            FontResources.WriteChoice(choice.Id);
            fontStatus.Text = Ui.T("settings.font.restart");
        };
        fontStack.Children.Add(fonts);
        fontStack.Children.Add(fontStatus);
        AddSettingRow(group, Ui.T("settings.font"), Ui.T("settings.font.hint"), fontStack);
    }
}
