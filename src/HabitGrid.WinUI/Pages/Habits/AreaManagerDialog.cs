using HabitGrid.Core.Domain;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HabitGrid.WinUI.Pages.Habits;

/// <summary>Hộp thoại tạo/xóa lĩnh vực (HabitArea) nối trực tiếp <see cref="AreaService"/>.</summary>
public static class AreaManagerDialog
{
    private static readonly string[] EmojiChoices = ["🏷️", "💪", "🧠", "📚", "💼", "🌿", "🎨", "🏠"];

    public static async Task ShowAsync(XamlRoot xamlRoot)
    {
        var service = App.Host.Get<AreaService>();
        var listPanel = new StackPanel { Spacing = 8 };
        var emptyText = new TextBlock
        {
            Text = Ui.T("area.empty"),
            Style = (Style)Application.Current.Resources["BodySecondaryTextStyle"],
            TextWrapping = TextWrapping.Wrap
        };
        var errorText = new TextBlock
        {
            Foreground = (Brush)Application.Current.Resources["WarningBrush"],
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed
        };

        var selectedEmoji = EmojiChoices[0];
        var selectedColor = HabitCreationService.PresetColors[0];

        var emojiBox = new ComboBox { Width = 72 };
        AutomationProperties.SetName(emojiBox, "Area icon");
        foreach (var em in EmojiChoices)
        {
            emojiBox.Items.Add(em);
        }
        emojiBox.SelectedIndex = 0;
        emojiBox.SelectionChanged += (_, _) =>
        {
            if (emojiBox.SelectedItem is string s)
            {
                selectedEmoji = s;
            }
        };

        var nameBox = new TextBox
        {
            PlaceholderText = Ui.T("area.name.placeholder"),
            MaxLength = 30
        };
        AutomationProperties.SetName(nameBox, Ui.T("area.name.placeholder"));

        var addBtn = new Button
        {
            Content = Ui.T("area.add"),
            Style = (Style)Application.Current.Resources["PrimaryCtaStyle"],
            MinHeight = 32,
            Padding = new Thickness(14, 5, 14, 5),
            FontSize = 12.5
        };
        AutomationProperties.SetName(addBtn, Ui.T("area.add"));

        async Task ReloadAsync()
        {
            listPanel.Children.Clear();
            var areas = await service.GetAllAsync();
            emptyText.Visibility = areas.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            for (var i = 0; i < areas.Count; i++)
            {
                var area = areas[i];
                var row = new Grid { ColumnSpacing = 10 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var badge = new Border
                {
                    Width = 28,
                    Height = 28,
                    CornerRadius = (CornerRadius)Application.Current.Resources["ControlRadius"],
                    Background = Ui.SoftBrush(area.ColorHex),
                    Child = new TextBlock { Text = area.Emoji, FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                };
                row.Children.Add(badge);

                var label = new TextBlock { Text = area.Name, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(label, 1);
                row.Children.Add(label);

                var del = new Button
                {
                    Style = (Style)Application.Current.Resources["MacSecondaryButtonStyle"],
                    Padding = new Thickness(8, 5, 8, 5),
                    Content = new FontIcon { Glyph = "\uE74D", FontSize = 12 }
                };
                AutomationProperties.SetName(del, $"{Ui.T("habits.delete")}: {area.Name}");
                del.Click += async (_, _) =>
                {
                    errorText.Visibility = Visibility.Collapsed;
                    await service.DeleteAsync(area.Id);
                    await ReloadAsync();
                };
                Grid.SetColumn(del, 2);
                row.Children.Add(del);

                listPanel.Children.Add(new Border
                {
                    CornerRadius = (CornerRadius)Application.Current.Resources["MacGroupRadius"],
                    Padding = new Thickness(10, 7, 10, 7),
                    Background = (Brush)Application.Current.Resources["Surface1Brush"],
                    BorderBrush = (Brush)Application.Current.Resources["BorderSubtleBrush"],
                    BorderThickness = new Thickness(1),
                    Child = row
                });
            }

            selectedColor = HabitCreationService.PresetColors[areas.Count % HabitCreationService.PresetColors.Count];
        }

        addBtn.Click += async (_, _) =>
        {
            errorText.Visibility = Visibility.Collapsed;
            var (ok, errKey, _) = await service.SaveAsync(null, nameBox.Text ?? string.Empty, selectedEmoji, selectedColor);
            if (!ok)
            {
                var translated = errKey is not null ? Ui.T(errKey) : Ui.T("error.generic");
                errorText.Text = translated.StartsWith('[') ? Ui.T("error.generic") : translated;
                errorText.Visibility = Visibility.Visible;
                return;
            }

            nameBox.Text = string.Empty;
            await ReloadAsync();
        };

        var addRow = new Grid { ColumnSpacing = 8 };
        addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        addRow.Children.Add(emojiBox);
        Grid.SetColumn(nameBox, 1);
        addRow.Children.Add(nameBox);
        Grid.SetColumn(addBtn, 2);
        addRow.Children.Add(addBtn);

        var body = new StackPanel { Spacing = 12, MinWidth = 380 };
        body.Children.Add(addRow);
        body.Children.Add(errorText);
        body.Children.Add(emptyText);
        body.Children.Add(listPanel);

        await ReloadAsync();

        var dialog = HabitGrid.WinUI.Controls.Studio.StudioDialogs.ApplyTheme(new ContentDialog
        {
            XamlRoot = xamlRoot,
            Title = Ui.T("area.manage"),
            Content = body,
            CloseButtonText = Ui.T("common.close"),
            DefaultButton = ContentDialogButton.Close
        });
        await dialog.ShowAsync();
    }
}
