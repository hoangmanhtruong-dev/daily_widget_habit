using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Dashboard;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace HabitGrid.WinUI.Pages;

/// <summary>
/// Dashboard layout persistence & test helpers for TodayPage (kept backward-compatible with SmokeRunner).
/// </summary>
public sealed partial class TodayPage
{
    private DashboardLayout _layout = DashboardLayout.Default();

    public DashboardLayout CurrentLayout => _layout;

    public Panel CompanionItemsPanel => RightContextStack;

    private async Task LoadLayoutAsync()
    {
        var saved = await App.Host.Get<ISettingsStore>().GetAsync(DashboardLayout.SettingKey);
        _layout = DashboardLayout.Parse(saved);
        ApplyLayout();
    }

    public static double ColumnsOf(string id) => id switch
    {
        DashboardSections.Week => 3,
        DashboardSections.Mood => 1,
        DashboardSections.Recap => 2,
        DashboardSections.Routines => 2,
        _ => 4
    };

    public void ApplyLayout()
    {
        BuddyCapsule.Visibility = _layout.IsVisible(DashboardSections.Mood) ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task SetLayoutAsync(DashboardLayout layout)
    {
        _layout = layout;
        ApplyLayout();
        await App.Host.Get<ISettingsStore>().SetAsync(DashboardLayout.SettingKey, layout.Serialize());
    }

    public StackPanel BuildCustomizeContentForTest()
    {
        var panel = new StackPanel { Spacing = 8, Width = 320 };
        panel.Children.Add(new TextBlock { Text = Ui.T("dashboard.title"), Style = (Style)Application.Current.Resources["CardTitleTextStyle"] });
        var rows = new ListView
        {
            SelectionMode = ListViewSelectionMode.None,
            CanDragItems = true,
            CanReorderItems = true,
            AllowDrop = true
        };
        foreach (var item in _layout.Items)
        {
            var name = Ui.T("dashboard.section." + item.Id);
            var row = new Grid { Tag = item.Id };
            var toggle = new ToggleSwitch { OnContent = name, OffContent = name, IsOn = item.Visible };
            AutomationProperties.SetName(toggle, name);
            row.Children.Add(toggle);
            rows.Items.Add(row);
        }

        panel.Children.Add(rows);
        return panel;
    }
}
