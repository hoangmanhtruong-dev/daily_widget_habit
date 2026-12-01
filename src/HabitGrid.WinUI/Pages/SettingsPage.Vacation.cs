using HabitGrid.Presentation.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace HabitGrid.WinUI.Pages;

/// <summary>Cài đặt → Tạm nghỉ (Graphite Teal Bento).</summary>
public sealed partial class SettingsPage
{
    private void AppendVacationRow((StackPanel Outer, StackPanel Rows) group)
    {
        var service = App.Host.Get<VacationService>();
        var stack = new StackPanel { Spacing = 10 };
        stack.Children.Add(new TextBlock { Text = Ui.T("settings.vacation.hint"), Style = Res("MetricLabelStyle"), TextWrapping = TextWrapping.Wrap });

        var status = new TextBlock { FontSize = 13, Foreground = Brush("TextPrimaryBrush"), TextWrapping = TextWrapping.Wrap };
        var start = new Button { Content = Ui.T("vacation.start"), Style = Res("MacPrimaryButtonStyle") };
        var end = new Button { Content = Ui.T("vacation.end"), Style = Res("MacSecondaryButtonStyle"), Visibility = Visibility.Collapsed };
        AutomationProperties.SetName(start, Ui.T("vacation.start"));
        AutomationProperties.SetName(end, Ui.T("vacation.end"));

        async Task RefreshAsync()
        {
            var info = await service.CurrentAsync();
            status.Text = info is null ? Ui.T("settings.vacation.none") : Ui.Loc.Format("settings.vacation.active", Ui.LongDate(info.To));
            start.Visibility = info is null ? Visibility.Visible : Visibility.Collapsed;
            end.Visibility = info is null ? Visibility.Collapsed : Visibility.Visible;
        }

        start.Click += async (_, _) =>
        {
            if (await VacationDialog.ShowAsync(XamlRoot))
            {
                await App.Host.Get<HabitGrid.Presentation.ViewModels.TodayViewModel>().LoadAsync();
                await RefreshAsync();
            }
        };
        end.Click += async (_, _) =>
        {
            await service.EndAsync();
            await App.Host.Get<HabitGrid.Presentation.ViewModels.TodayViewModel>().LoadAsync();
            await RefreshAsync();
        };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(start);
        buttons.Children.Add(end);
        stack.Children.Add(status);
        stack.Children.Add(buttons);
        _ = RefreshAsync();
        AddGroupRow(group, stack, first: true);
    }
}
