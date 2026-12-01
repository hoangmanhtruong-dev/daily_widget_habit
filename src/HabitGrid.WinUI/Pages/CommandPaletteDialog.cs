using System.Numerics;
using HabitGrid.Presentation.Services;
using HabitGrid.WinUI.Controls.Studio;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace HabitGrid.WinUI.Pages;

/// <summary>
/// Command palette (Ctrl+K) — Graphite Glass sheet with categorized results (Navigation, Actions, Habits),
/// full keyboard navigation (↑/↓/Enter/Esc), adaptive scroll height for short windows, and focus restoration on close.
/// </summary>
public static class CommandPaletteDialog
{
    internal static Action<VirtualKey>? SmokeKeyDriver { get; private set; }
    internal static Func<int>? SmokeSelectedIndexGetter { get; private set; }

    public static async Task<PaletteCommand?> ShowAsync(XamlRoot root, IReadOnlyList<PaletteCommand> commands)
    {
        var callerFocused = FocusManager.GetFocusedElement(root) as Control;
        PaletteCommand? chosen = null;

        var box = new TextBox
        {
            PlaceholderText = Ui.T("palette.placeholder"),
            FontFamily = ResFont("UiVariableFont"),
            FontSize = 15,
            Foreground = ResBrush("TextPrimaryBrush"),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0, 4, 0, 4),
            MinHeight = 32,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        box.Resources["TextControlBackground"] = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        box.Resources["TextControlBackgroundPointerOver"] = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        box.Resources["TextControlBackgroundFocused"] = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        box.Resources["TextControlBorderBrush"] = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        box.Resources["TextControlBorderBrushPointerOver"] = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        box.Resources["TextControlBorderBrushFocused"] = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        AutomationProperties.SetName(box, Ui.T("palette.placeholder"));

        var closeBtn = new Button
        {
            Width = 28,
            Height = 28,
            MinWidth = 28,
            MinHeight = 28,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            Content = new FontIcon
            {
                Glyph = "\uE711",
                FontSize = 11,
                Foreground = ResBrush("TextMutedBrush")
            }
        };
        AutomationProperties.SetName(closeBtn, Ui.T("detail.day.cancel"));

        var escChip = new Border
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(7, 2, 7, 2),
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
            BorderBrush = ResBrush("StrokeSubtleBrush"),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = "ESC",
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = ResBrush("TextMutedBrush")
            }
        };

        var searchRow = new Grid { ColumnSpacing = 10, Padding = new Thickness(18, 12, 14, 12) };
        searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var searchIcon = new FontIcon
        {
            Glyph = "\uE721",
            FontSize = 15,
            Foreground = ResBrush("AccentBrandBrush"),
            VerticalAlignment = VerticalAlignment.Center
        };
        searchRow.Children.Add(searchIcon);
        Grid.SetColumn(box, 1);
        searchRow.Children.Add(box);
        Grid.SetColumn(escChip, 2);
        searchRow.Children.Add(escChip);
        Grid.SetColumn(closeBtn, 3);
        searchRow.Children.Add(closeBtn);

        var resultsStack = new StackPanel { Spacing = 4, Padding = new Thickness(10, 8, 10, 10) };
        var viewportHeight = root.Size.Height > 0 ? root.Size.Height : 720;
        var resultsScroll = new ScrollViewer
        {
            Content = resultsStack,
            MaxHeight = Math.Clamp(viewportHeight - 230, 180, 390),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        var emptyState = SharedStates.EmptyCard(
            "\uE721",
            Ui.T("palette.empty"),
            Ui.T("palette.placeholder"));
        emptyState.Margin = new Thickness(12, 10, 12, 12);
        emptyState.Visibility = Visibility.Collapsed;

        var rows = new List<(PaletteCommand Command, Border Container)>();
        var selectedIndex = -1;

        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Padding = new Thickness(0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(22)
        };
        dialog.Resources["ContentDialogPadding"] = new Thickness(0);
        dialog.Resources["ContentDialogMaxWidth"] = 600.0;
        dialog.Resources["ContentDialogMinWidth"] = 480.0;
        dialog.Resources["ContentDialogBorderWidth"] = new Thickness(0);
        dialog.Resources["SmokeFillColor"] = Windows.UI.Color.FromArgb(128, 11, 23, 34);
        dialog.Resources["ContentDialogSmokeLayerBackground"] = new SolidColorBrush(Windows.UI.Color.FromArgb(128, 11, 23, 34));

        void UpdateSelectionVisuals()
        {
            var transparent = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            var activeBg = ResBrush("AccentTintBrush");
            var activeBorder = ResBrush("BorderActiveBrush");

            for (var i = 0; i < rows.Count; i++)
            {
                var selected = i == selectedIndex;
                rows[i].Container.Background = selected ? activeBg : transparent;
                rows[i].Container.BorderBrush = selected ? activeBorder : transparent;
            }
        }

        void SelectIndex(int index)
        {
            if (rows.Count == 0)
            {
                selectedIndex = -1;
                return;
            }

            selectedIndex = Math.Clamp(index, 0, rows.Count - 1);
            UpdateSelectionVisuals();
            rows[selectedIndex].Container.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
        }

        void ExecuteSelected()
        {
            if (selectedIndex >= 0 && selectedIndex < rows.Count)
            {
                chosen = rows[selectedIndex].Command;
                dialog.Hide();
            }
        }

        void Render()
        {
            var shown = CommandPalette.Filter(commands, box.Text, max: 18);
            resultsStack.Children.Clear();
            rows.Clear();
            selectedIndex = -1;

            if (shown.Count == 0)
            {
                resultsScroll.Visibility = Visibility.Collapsed;
                emptyState.Visibility = Visibility.Visible;
                return;
            }

            resultsScroll.Visibility = Visibility.Visible;
            emptyState.Visibility = Visibility.Collapsed;

            var categories = new (string Label, Func<PaletteKind, bool> Match)[]
            {
                ("Navigation", k => k == PaletteKind.Page),
                ("Actions", k => k == PaletteKind.Action),
                ("Habits", k => k is PaletteKind.OpenHabit or PaletteKind.CheckHabit)
            };

            var firstCategory = true;
            foreach (var (categoryLabel, match) in categories)
            {
                var groupItems = shown.Where(c => match(c.Kind)).ToList();
                if (groupItems.Count == 0)
                {
                    continue;
                }

                resultsStack.Children.Add(new TextBlock
                {
                    Text = categoryLabel.ToUpperInvariant(),
                    Style = ResStyle("SectionHeaderStyle"),
                    Margin = new Thickness(10, firstCategory ? 2 : 10, 10, 4)
                });
                firstCategory = false;

                foreach (var command in groupItems)
                {
                    var rowIndex = rows.Count;
                    var rowBorder = new Border
                    {
                        CornerRadius = new CornerRadius(12),
                        BorderThickness = new Thickness(1),
                        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                        BorderBrush = new SolidColorBrush(Microsoft.UI.Colors.Transparent)
                    };

                    var rowGrid = new Grid { ColumnSpacing = 10, Padding = new Thickness(10, 7, 10, 7) };
                    rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    var glyphBadge = new Border
                    {
                        Width = 28,
                        Height = 28,
                        CornerRadius = new CornerRadius(8),
                        Background = ResBrush("Surface1Brush"),
                        BorderBrush = ResBrush("StrokeSubtleBrush"),
                        BorderThickness = new Thickness(1),
                        Child = new TextBlock
                        {
                            Text = string.IsNullOrWhiteSpace(command.Glyph) ? "•" : command.Glyph,
                            FontSize = 13,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    };
                    rowGrid.Children.Add(glyphBadge);

                    var titleText = new TextBlock
                    {
                        Text = command.Title,
                        FontFamily = ResFont("UiVariableFont"),
                        FontSize = 13.5,
                        FontWeight = FontWeights.Medium,
                        Foreground = ResBrush("TextPrimaryBrush"),
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        TextWrapping = TextWrapping.NoWrap,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    Grid.SetColumn(titleText, 1);
                    rowGrid.Children.Add(titleText);

                    var kindTag = command.Kind switch
                    {
                        PaletteKind.Page => "Page",
                        PaletteKind.Action => "Action",
                        PaletteKind.CheckHabit => "Check",
                        PaletteKind.OpenHabit => "Open",
                        _ => string.Empty
                    };
                    var kindPill = new Border
                    {
                        CornerRadius = new CornerRadius(6),
                        Padding = new Thickness(7, 2, 7, 2),
                        Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF)),
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock
                        {
                            Text = kindTag,
                            FontSize = 10.5,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = ResBrush("TextMutedBrush")
                        }
                    };
                    Grid.SetColumn(kindPill, 2);
                    rowGrid.Children.Add(kindPill);

                    var rowBtn = new Button
                    {
                        Content = rowGrid,
                        Padding = new Thickness(0),
                        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                        BorderThickness = new Thickness(0),
                        CornerRadius = new CornerRadius(12),
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        HorizontalContentAlignment = HorizontalAlignment.Stretch,
                        MinHeight = 38
                    };
                    ToolTipService.SetToolTip(rowBtn, command.Title);
                    AutomationProperties.SetName(rowBtn, $"{categoryLabel}: {command.Title}");
                    rowBtn.PointerEntered += (_, _) =>
                    {
                        selectedIndex = rowIndex;
                        UpdateSelectionVisuals();
                    };
                    rowBtn.Click += (_, _) =>
                    {
                        chosen = command;
                        dialog.Hide();
                    };

                    rowBorder.Child = rowBtn;
                    rows.Add((command, rowBorder));
                    resultsStack.Children.Add(rowBorder);
                }
            }

            if (rows.Count > 0)
            {
                selectedIndex = 0;
                UpdateSelectionVisuals();
            }
        }

        // Footer keyboard legend
        var footerHint = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            Children =
            {
                HintChip("↑↓", "Select"),
                HintChip("↵", "Run"),
                HintChip("Esc", Ui.T("detail.day.cancel"))
            }
        };

        var footer = new Border
        {
            BorderBrush = ResBrush("StrokeSubtleBrush"),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF)),
            CornerRadius = new CornerRadius(0, 0, 22, 22),
            Padding = new Thickness(16, 9, 16, 9),
            Child = footerHint
        };

        var contentGrid = new Grid();
        contentGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        contentGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        contentGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        contentGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        contentGrid.Children.Add(searchRow);

        var topDivider = new Border
        {
            Height = 1,
            Background = ResBrush("StrokeSubtleBrush")
        };
        Grid.SetRow(topDivider, 1);
        contentGrid.Children.Add(topDivider);

        var bodyHost = new Grid();
        bodyHost.Children.Add(resultsScroll);
        bodyHost.Children.Add(emptyState);
        Grid.SetRow(bodyHost, 2);
        contentGrid.Children.Add(bodyHost);

        Grid.SetRow(footer, 3);
        contentGrid.Children.Add(footer);

        var sheetWidth = root.Size.Width > 0 ? Math.Clamp(root.Size.Width - 64, 420, 568) : 548;
        var sheet = new Border
        {
            Width = sheetWidth,
            CornerRadius = new CornerRadius(22),
            Background = ResBrush("DockGlassBrush"),
            BorderBrush = ResBrush("GlassRimBrush"),
            BorderThickness = new Thickness(1),
            Translation = new Vector3(0, 0, 24),
            Shadow = new ThemeShadow(),
            Child = contentGrid
        };

        dialog.Content = sheet;

        bool HandleNavKey(VirtualKey key)
        {
            switch (key)
            {
                case VirtualKey.Down when rows.Count > 0:
                    SelectIndex(selectedIndex + 1);
                    return true;
                case VirtualKey.Up when rows.Count > 0:
                    SelectIndex(selectedIndex - 1);
                    return true;
                case VirtualKey.Enter when selectedIndex >= 0:
                    ExecuteSelected();
                    return true;
                case VirtualKey.Escape:
                    chosen = null;
                    dialog.Hide();
                    return true;
                default:
                    return false;
            }
        }

        box.TextChanged += (_, _) => Render();
        box.KeyDown += (_, e) =>
        {
            if (HandleNavKey(e.Key))
            {
                e.Handled = true;
            }
        };
        sheet.KeyDown += (_, e) =>
        {
            if (!e.Handled && HandleNavKey(e.Key))
            {
                e.Handled = true;
            }
        };
        closeBtn.Click += (_, _) =>
        {
            chosen = null;
            dialog.Hide();
        };
        dialog.Opened += (_, _) => box.DispatcherQueue?.TryEnqueue(() => box.Focus(FocusState.Programmatic));

        Render();
        SmokeKeyDriver = k => HandleNavKey(k);
        SmokeSelectedIndexGetter = () => selectedIndex;

        try
        {
            await dialog.ShowAsync();
        }
        finally
        {
            SmokeKeyDriver = null;
            SmokeSelectedIndexGetter = null;
            if (callerFocused is { IsLoaded: true } && callerFocused.XamlRoot == root)
            {
                callerFocused.DispatcherQueue?.TryEnqueue(() => callerFocused.Focus(FocusState.Programmatic));
            }
        }

        return chosen;
    }

    private static StackPanel HintChip(string key, string label) => new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 5,
        VerticalAlignment = VerticalAlignment.Center,
        Children =
        {
            new Border
            {
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(5, 1, 5, 1),
                Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
                BorderBrush = ResBrush("StrokeSubtleBrush"),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = key,
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = ResBrush("TextMutedBrush")
                }
            },
            new TextBlock
            {
                Text = label,
                FontSize = 11,
                Foreground = ResBrush("TextMutedBrush"),
                VerticalAlignment = VerticalAlignment.Center
            }
        }
    };

    private static Brush ResBrush(string key) => (Brush)Application.Current.Resources[key];
    private static FontFamily ResFont(string key) => (FontFamily)Application.Current.Resources[key];
    private static Style ResStyle(string key) => (Style)Application.Current.Resources[key];
}
