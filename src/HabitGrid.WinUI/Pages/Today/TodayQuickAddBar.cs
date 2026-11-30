using HabitGrid.Core.Domain;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace HabitGrid.WinUI.Pages.Today;

/// <summary>
/// Candy Bento Dark inline Quick-Add bar: rounded dark translucent pill with borderless input,
/// full-editor button, and purple-pink gradient add button.
/// </summary>
public sealed class TodayQuickAddBar : UserControl
{
    private readonly TextBox _input;
    private readonly Button _addBtn;
    private readonly Button _moreBtn;

    public TodayQuickAddBar()
    {
        IsTabStop = false;

        _input = new TextBox
        {
            MaxLength = HabitValidator.MaxNameLength,
            BorderThickness = new Thickness(0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"],
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 13.5,
            Padding = new Thickness(4, 6, 4, 6)
        };
        _input.KeyDown += OnKeyDown;

        _moreBtn = new Button
        {
            Style = (Style)Application.Current.Resources["GhostButtonStyle"],
            MinHeight = 34,
            Padding = new Thickness(10, 6, 10, 6),
            Content = new FontIcon
            {
                Glyph = "\uE713",
                FontSize = 13,
                Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"]
            }
        };
        _moreBtn.Click += (_, _) => FullEditorRequested?.Invoke(this, EventArgs.Empty);

        _addBtn = new Button
        {
            Style = (Style)Application.Current.Resources["GradientButtonStyle"],
            MinHeight = 34,
            Padding = new Thickness(16, 6, 16, 6),
            FontSize = 13
        };
        _addBtn.Click += (_, _) => Submit();

        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        row.Children.Add(new FontIcon
        {
            Glyph = "\uE710",
            FontSize = 14,
            Foreground = (Brush)Application.Current.Resources["TextMutedBrush"],
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0)
        });
        Grid.SetColumn(_input, 1);
        row.Children.Add(_input);
        Grid.SetColumn(_moreBtn, 2);
        row.Children.Add(_moreBtn);
        Grid.SetColumn(_addBtn, 3);
        row.Children.Add(_addBtn);

        Content = new Border
        {
            Background = (Brush)Application.Current.Resources["CardIdleBrush"],
            BorderBrush = (Brush)Application.Current.Resources["StrokeSubtleBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(10, 5, 6, 5),
            Child = row
        };

        Refresh();
    }

    public event EventHandler<string>? QuickAddRequested;

    public event EventHandler? FullEditorRequested;

    public void Refresh()
    {
        var placeholder = Ui.T("today.quickAdd.placeholder");
        var addLabel = Ui.T("today.quickAdd.button");
        var moreLabel = Ui.T("today.quickAdd.more");

        _input.PlaceholderText = placeholder;
        AutomationProperties.SetName(_input, placeholder);
        _addBtn.Content = addLabel;
        ToolTipService.SetToolTip(_addBtn, addLabel);
        AutomationProperties.SetName(_addBtn, addLabel);
        ToolTipService.SetToolTip(_moreBtn, moreLabel);
        AutomationProperties.SetName(_moreBtn, moreLabel);
    }

    public void SetBusy(bool busy)
    {
        _input.IsEnabled = !busy;
        _addBtn.IsEnabled = !busy;
        _moreBtn.IsEnabled = !busy;
    }

    public void ClearInput() => _input.Text = string.Empty;

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            Submit();
            e.Handled = true;
        }
    }

    private void Submit()
    {
        var text = _input.Text?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            return;
        }

        QuickAddRequested?.Invoke(this, text);
    }
}
