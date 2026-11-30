using HabitGrid.Data;
using HabitGrid.Data.V3;
using HabitGrid.Presentation.Services;
using HabitGrid.WinUI.Controls.Studio;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HabitGrid.WinUI.Pages;

/// <summary>Cài đặt → Quyền riêng tư &amp; dữ liệu (Graphite Teal Bento).</summary>
public sealed partial class SettingsPage
{
    private void AppendPrivacyRow((StackPanel Outer, StackPanel Rows) group)
    {
        var stack = new StackPanel { Spacing = 10 };
        stack.Children.Add(new TextBlock { Text = Ui.Loc.Format("privacy.where", AppPaths.DataDir), Style = Res("MetricLabelStyle"), TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
        stack.Children.Add(new TextBlock { Text = Ui.T("privacy.nosend"), Style = Res("MetricLabelStyle"), TextWrapping = TextWrapping.Wrap });

        var privacy = App.Host.Get<Services.PrivacyLockService>();

        // Privacy Lock (Free PIN + Pro Windows Hello) & Discreet Mode
        var discreetSwitch = new ToggleSwitch
        {
            Header = Ui.T("privacy.discreet.toggle"),
            IsOn = privacy.IsDiscreetMode
        };
        AutomationProperties.SetName(discreetSwitch, Ui.T("privacy.discreet.toggle"));
        discreetSwitch.Toggled += async (_, _) =>
        {
            if (_building) return;
            await privacy.SetDiscreetModeAsync(discreetSwitch.IsOn);
        };
        stack.Children.Add(discreetSwitch);

        var lockRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var pinLabel = privacy.IsLockEnabled ? "🔓 " + Ui.T("privacy.lock.disable") : "🔒 " + Ui.T("privacy.lock.enablePin");
        var pinBtn = new Button
        {
            Content = pinLabel,
            Style = Res("MacSecondaryButtonStyle")
        };
        AutomationProperties.SetName(pinBtn, pinLabel);
        pinBtn.Click += async (_, _) =>
        {
            if (privacy.IsLockEnabled)
            {
                await privacy.DisableLockAsync();
                Build();
                return;
            }

            var pinBox = new PasswordBox { PlaceholderText = Ui.T("privacy.lock.pinPlaceholder"), MaxLength = 6 };
            AutomationProperties.SetName(pinBox, Ui.T("privacy.lock.pinPlaceholder"));
            var helloCheck = new CheckBox
            {
                Content = Ui.T("privacy.lock.windowsHello") + " (PRO)",
                IsEnabled = privacy.CanUseWindowsHello
            };
            AutomationProperties.SetName(helloCheck, Ui.T("privacy.lock.windowsHello"));
            var content = new StackPanel { Spacing = 10, Children = { pinBox, helloCheck } };
            var dlg = StudioDialogs.Create(
                XamlRoot,
                Ui.T("privacy.lock.title"),
                content,
                StatusKind.Info,
                primaryText: Ui.T("common.save"),
                closeText: Ui.T("plus.close"),
                defaultButton: ContentDialogButton.Primary);
            if (await dlg.ShowAsync() == ContentDialogResult.Primary)
            {
                await privacy.SetPinAsync(pinBox.Password, helloCheck.IsChecked == true);
                Build();
            }
        };
        lockRow.Children.Add(pinBtn);
        stack.Children.Add(lockRow);

        var logsBtn = new Button { Content = Ui.T("privacy.logs.open"), Style = Res("MacSecondaryButtonStyle") };
        AutomationProperties.SetName(logsBtn, Ui.T("privacy.logs.open"));
        logsBtn.Click += (_, _) =>
        {
            try
            {
                if (Directory.Exists(AppPaths.LogDir))
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(AppPaths.LogDir) { UseShellExecute = true });
                }
            }
            catch (Exception ex)
            {
                App.Host.Get<IAppLogger>().Error("Mở thư mục log lỗi", ex);
            }
        };

        var erase = new Button
        {
            Content = Ui.T("privacy.erase"),
            Style = Res("MacSecondaryButtonStyle"),
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0x20, 0xEF, 0x44, 0x44)),
            BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0x55, 0xEF, 0x44, 0x44))
        };
        AutomationProperties.SetName(erase, Ui.T("privacy.erase"));
        var statusBanner = SharedStates.StatusBanner(StatusKind.Error, string.Empty);
        statusBanner.Visibility = Visibility.Collapsed;

        erase.Click += async (_, _) =>
        {
            try
            {
                if (!await ConfirmEraseAsync())
                {
                    return;
                }

                await EraseEverythingAsync();
            }
            catch (Exception ex)
            {
                App.Host.Get<IAppLogger>().Error("Xóa dữ liệu lỗi", ex);
                SharedStates.UpdateStatusBanner(statusBanner, StatusKind.Error, Ui.T("privacy.erase.failed"));
                statusBanner.Visibility = Visibility.Visible;
            }
        };

        var actions = new HabitGrid.WinUI.Controls.WrapPanel { HorizontalSpacing = 8, VerticalSpacing = 8 };
        actions.Children.Add(logsBtn);
        actions.Children.Add(erase);
        stack.Children.Add(actions);
        stack.Children.Add(statusBanner);
        AddGroupRow(group, stack, first: true);
    }

    private async Task<bool> ConfirmEraseAsync()
    {
        var word = Ui.T("privacy.erase.word");
        var body = new StackPanel { Spacing = 10 };
        body.Children.Add(new TextBlock { Text = Ui.T("privacy.erase.body"), TextWrapping = TextWrapping.Wrap });
        body.Children.Add(new TextBlock { Text = Ui.Loc.Format("privacy.erase.type", word), Style = Res("BodySecondaryTextStyle"), TextWrapping = TextWrapping.Wrap });
        var input = new TextBox { PlaceholderText = word, MaxLength = 20 };
        AutomationProperties.SetName(input, Ui.Loc.Format("privacy.erase.type", word));
        body.Children.Add(input);

        var dialog = StudioDialogs.Create(
            XamlRoot,
            Ui.T("privacy.erase.title"),
            body,
            StatusKind.Error,
            primaryText: Ui.T("privacy.erase.confirm"),
            closeText: Ui.T("plus.close"),
            defaultButton: ContentDialogButton.Close);
        dialog.IsPrimaryButtonEnabled = false;
        input.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = string.Equals(input.Text.Trim(), word, StringComparison.CurrentCultureIgnoreCase);

        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private async Task EraseEverythingAsync()
    {
        await AppDataEraser.EraseAsync(App.Host.Get<HabitGridDatabase>(), AppPaths.DataDir, App.Host.Get<BackupManager>().Directory, AppPaths.LogDir);

        await StudioDialogs.ShowMessageAsync(
            XamlRoot,
            Ui.T("privacy.erase.done.title"),
            Ui.T("privacy.erase.done"),
            StatusKind.Success,
            Ui.T("plus.close"));

        Application.Current.Exit();
    }
}
