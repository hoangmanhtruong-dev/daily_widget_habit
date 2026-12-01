using HabitGrid.Data.V3;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Controls.Studio;
using HabitGrid.WinUI.Plus;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;

namespace HabitGrid.WinUI.Pages;

/// <summary>Cài đặt → Sao lưu (Graphite Teal Bento): sao lưu ngay, khôi phục, xuất CSV/JSON/AES-256-GCM, nhân bản cloud.</summary>
public sealed partial class SettingsPage
{
    private void BuildMirrorSection((StackPanel Outer, StackPanel Rows) group, BackupManager manager)
    {
        var settings = App.Host.Get<HabitGrid.Core.Domain.ISettingsStore>();
        var isPlus = App.Host.Get<HabitGrid.Core.Domain.IEntitlements>().IsPlus;
        var stack = new StackPanel { Spacing = 10 };

        var current = new TextBlock { FontSize = 13, Foreground = Brush("TextPrimaryBrush"), TextWrapping = TextWrapping.Wrap };
        var result = new TextBlock { TextWrapping = TextWrapping.Wrap, Style = Res("MetricLabelStyle") };
        var suggestions = new HabitGrid.WinUI.Controls.WrapPanel { HorizontalSpacing = 8, VerticalSpacing = 8 };
        var choose = new Button { Content = Ui.T("backup.mirror.choose"), Style = Res("MacSecondaryButtonStyle") };
        var off = new Button { Content = Ui.T("backup.mirror.off"), Style = Res("MacSecondaryButtonStyle"), Visibility = Visibility.Collapsed };
        AutomationProperties.SetName(choose, Ui.T("backup.mirror.choose"));
        AutomationProperties.SetName(off, Ui.T("backup.mirror.off"));

        async Task RefreshAsync()
        {
            var path = await settings.GetAsync(AppHost.BackupMirrorKey);
            current.Text = string.IsNullOrEmpty(path) ? Ui.T("backup.mirror.none") : Ui.Loc.Format("backup.mirror.current", path);
            off.Visibility = string.IsNullOrEmpty(path) ? Visibility.Collapsed : Visibility.Visible;

            result.Text = manager.LastMirror switch
            {
                { Succeeded: true, Path: { } p } => Ui.Loc.Format("backup.mirror.ok", p),
                { Succeeded: false } => Ui.T("backup.mirror.failed"),
                _ => string.Empty
            };
        }

        async Task SetAsync(string path)
        {
            if (!App.Host.Get<HabitGrid.Core.Domain.IEntitlements>().IsPlus
                && !await PaywallDialog.ShowAsync(XamlRoot, PaywallSource.Menu))
            {
                return;
            }

            var problem = BackupMirror.Validate(path, manager.Directory);
            if (problem is not null)
            {
                current.Text = Ui.T("backup.mirror.err." + problem);
                return;
            }

            await settings.SetAsync(AppHost.BackupMirrorKey, path);
            await manager.MirrorLatestAsync(path);
            await RefreshAsync();
        }

        foreach (var folder in BackupMirror.DetectCloudFolders())
        {
            var chip = new Button
            {
                Content = IconLabel("\uE753", folder.Name),
                Style = Res("MacSecondaryButtonStyle")
            };
            AutomationProperties.SetName(chip, $"{Ui.T("backup.mirror.use")} {folder.Name}: {folder.Path}");
            chip.Click += async (_, _) => await SetAsync(folder.Path);
            suggestions.Children.Add(chip);
        }

        choose.Click += async (_, _) =>
        {
            var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
            picker.FileTypeFilter.Add("*");

            if (App.MainWindowInstance is { } window)
            {
                WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(window));
            }

            if (await picker.PickSingleFolderAsync() is { } folder)
            {
                await SetAsync(Path.Combine(folder.Path, "HabitGrid"));
            }
        };
        off.Click += async (_, _) =>
        {
            await settings.RemoveAsync(AppHost.BackupMirrorKey);
            await RefreshAsync();
        };

        var buttons = new HabitGrid.WinUI.Controls.WrapPanel { HorizontalSpacing = 8, VerticalSpacing = 8 };
        buttons.Children.Add(choose);
        buttons.Children.Add(off);

        if (suggestions.Children.Count > 0)
        {
            stack.Children.Add(suggestions);
        }

        stack.Children.Add(buttons);
        stack.Children.Add(current);
        stack.Children.Add(result);
        _ = RefreshAsync();

        var mirrorTitle = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        mirrorTitle.Children.Add(new TextBlock
        {
            Text = Ui.T("backup.mirror.title"),
            FontSize = 13.5,
            FontWeight = Microsoft.UI.Text.FontWeights.Medium,
            Foreground = Brush("TextPrimaryBrush"),
            VerticalAlignment = VerticalAlignment.Center
        });
        if (!isPlus)
        {
            mirrorTitle.Children.Add(SharedStates.ProLockBadge("PRO"));
        }

        var rowStack = new StackPanel { Spacing = 8 };
        rowStack.Children.Add(mirrorTitle);
        rowStack.Children.Add(new TextBlock { Text = Ui.T("backup.mirror.hint"), Style = Res("MetricLabelStyle"), TextWrapping = TextWrapping.Wrap });
        rowStack.Children.Add(stack);
        AddGroupRow(group, rowStack);
    }

    private UIElement BuildBackupCard()
    {
        var manager = App.Host.Get<BackupManager>();
        var isPlus = App.Host.Get<HabitGrid.Core.Domain.IEntitlements>().IsPlus;
        var group = CreateGroup(Ui.T("backup.title"));
        var body = new StackPanel { Spacing = 10 };
        body.Children.Add(new TextBlock { Text = Ui.T("backup.hint"), Style = Res("MetricLabelStyle"), TextWrapping = TextWrapping.Wrap });

        var statusBanner = SharedStates.StatusBanner(StatusKind.Info, string.Empty);
        statusBanner.Visibility = Visibility.Collapsed;
        var list = new StackPanel { Spacing = 0 };

        var now = new Button { Content = Ui.T("backup.now"), Style = Res("PrimaryCtaStyle"), MinHeight = 34, Padding = new Thickness(16, 6, 16, 6) };
        var pick = new Button { Content = Ui.T("backup.restore.file"), Style = Res("MacSecondaryButtonStyle") };
        var open = new Button { Content = Ui.T("backup.open"), Style = Res("MacSecondaryButtonStyle") };
        var exportCsv = new Button { Content = "📄 " + Ui.T("export.csv"), Style = Res("MacSecondaryButtonStyle") };
        var exportJson = new Button { Content = "{ } " + Ui.T("export.json"), Style = Res("MacSecondaryButtonStyle") };
        var encryptedBackup = new Button { Content = (isPlus ? "🔐 " : "🔒 ") + Ui.T("backup.encrypted.export"), Style = Res("MacSecondaryButtonStyle") };
        var encryptedRestore = new Button { Content = (isPlus ? "🔓 " : "🔒 ") + Ui.T("backup.encrypted.restore"), Style = Res("MacSecondaryButtonStyle") };

        AutomationProperties.SetName(now, Ui.T("backup.now"));
        AutomationProperties.SetName(pick, Ui.T("backup.restore.file"));
        AutomationProperties.SetName(open, Ui.T("backup.open"));
        AutomationProperties.SetName(exportCsv, Ui.T("export.csv"));
        AutomationProperties.SetName(exportJson, Ui.T("export.json"));
        AutomationProperties.SetName(encryptedBackup, Ui.T("backup.encrypted.export"));
        AutomationProperties.SetName(encryptedRestore, Ui.T("backup.encrypted.restore"));

        var buttons = new HabitGrid.WinUI.Controls.WrapPanel { HorizontalSpacing = 8, VerticalSpacing = 8 };
        buttons.Children.Add(now);
        buttons.Children.Add(pick);
        buttons.Children.Add(open);
        buttons.Children.Add(exportCsv);
        buttons.Children.Add(exportJson);
        buttons.Children.Add(encryptedBackup);
        buttons.Children.Add(encryptedRestore);

        void Show(string text, StatusKind kind = StatusKind.Success)
        {
            SharedStates.UpdateStatusBanner(statusBanner, kind, text);
            statusBanner.Visibility = Visibility.Visible;
        }

        exportCsv.Click += async (_, _) =>
        {
            try
            {
                var picker = new FileSavePicker { SuggestedFileName = $"habitgrid-{DateTime.Now:yyyyMMdd}" };
                picker.FileTypeChoices.Add("CSV", [".csv"]);
                if (App.MainWindowInstance is { } win)
                    WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(win));
                if (await picker.PickSaveFileAsync() is { } file)
                {
                    var habits = await App.Host.Get<HabitGrid.Core.Domain.IHabitRepository>().GetAllAsync();
                    var logsByHabit = await App.Host.Get<HabitGrid.Core.Domain.IDayLogRepository>()
                        .GetAllForHabitsAsync(habits.Select(h => h.Id).ToList());
                    var logs = logsByHabit.Values.SelectMany(x => x).ToList();
                    await DataExportService.ExportCsvAsync(file.Path, habits, logs);
                    Show(Ui.Loc.Format("export.done", file.Path), StatusKind.Success);
                }
            }
            catch (Exception ex)
            {
                App.Host.Get<IAppLogger>().Error("Xuất CSV lỗi", ex);
                Show(Ui.T("backup.failed"), StatusKind.Error);
            }
        };

        exportJson.Click += async (_, _) =>
        {
            try
            {
                var picker = new FileSavePicker { SuggestedFileName = $"habitgrid-{DateTime.Now:yyyyMMdd}" };
                picker.FileTypeChoices.Add("JSON", [".json"]);
                if (App.MainWindowInstance is { } win)
                    WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(win));
                if (await picker.PickSaveFileAsync() is { } file)
                {
                    var habits = await App.Host.Get<HabitGrid.Core.Domain.IHabitRepository>().GetAllAsync();
                    var logsByHabit = await App.Host.Get<HabitGrid.Core.Domain.IDayLogRepository>()
                        .GetAllForHabitsAsync(habits.Select(h => h.Id).ToList());
                    var logs = logsByHabit.Values.SelectMany(x => x).ToList();
                    await DataExportService.ExportJsonAsync(file.Path, habits, logs);
                    Show(Ui.Loc.Format("export.done", file.Path), StatusKind.Success);
                }
            }
            catch (Exception ex)
            {
                App.Host.Get<IAppLogger>().Error("Xuất JSON lỗi", ex);
                Show(Ui.T("backup.failed"), StatusKind.Error);
            }
        };

        encryptedBackup.Click += async (_, _) =>
        {
            if (!App.Host.Get<HabitGrid.Core.Domain.IEntitlements>().IsPlus
                && !await PaywallDialog.ShowAsync(XamlRoot, PaywallSource.Menu))
            {
                return;
            }

            var pwdBox = new PasswordBox { PlaceholderText = Ui.T("backup.encrypted.password") };
            AutomationProperties.SetName(pwdBox, Ui.T("backup.encrypted.password"));
            var pwdDialog = StudioDialogs.Create(
                XamlRoot,
                Ui.T("backup.encrypted.export"),
                pwdBox,
                StatusKind.Info,
                primaryText: Ui.T("common.save"),
                closeText: Ui.T("plus.close"),
                defaultButton: ContentDialogButton.Primary);
            if (await pwdDialog.ShowAsync() != ContentDialogResult.Primary || string.IsNullOrWhiteSpace(pwdBox.Password))
                return;

            try
            {
                var picker = new FileSavePicker { SuggestedFileName = $"habitgrid-enc-{DateTime.Now:yyyyMMdd}" };
                picker.FileTypeChoices.Add("HabitGrid Encrypted Backup", [".hgbackup"]);
                if (App.MainWindowInstance is { } win)
                    WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(win));
                if (await picker.PickSaveFileAsync() is { } file)
                {
                    await App.Host.Get<SnapshotBackupService>().ExportEncryptedAsync(file.Path, pwdBox.Password);
                    Show(Ui.Loc.Format("export.done", file.Path), StatusKind.Success);
                }
            }
            catch (Exception ex)
            {
                App.Host.Get<IAppLogger>().Error("Sao lưu mã hóa AES-256-GCM lỗi", ex);
                Show(Ui.T("backup.failed"), StatusKind.Error);
            }
        };

        encryptedRestore.Click += async (_, _) =>
        {
            if (!App.Host.Get<HabitGrid.Core.Domain.IEntitlements>().IsPlus
                && !await PaywallDialog.ShowAsync(XamlRoot, PaywallSource.Menu))
            {
                return;
            }

            try
            {
                var picker = new FileOpenPicker();
                picker.FileTypeFilter.Add(".hgbackup");
                if (App.MainWindowInstance is { } win)
                    WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(win));
                if (await picker.PickSingleFileAsync() is not { } file)
                    return;

                var pwdBox = new PasswordBox { PlaceholderText = Ui.T("backup.encrypted.password") };
                AutomationProperties.SetName(pwdBox, Ui.T("backup.encrypted.password"));
                var pwdDialog = StudioDialogs.Create(
                    XamlRoot,
                    Ui.T("backup.encrypted.restore"),
                    pwdBox,
                    StatusKind.Info,
                    primaryText: Ui.T("backup.restore"),
                    closeText: Ui.T("plus.close"),
                    defaultButton: ContentDialogButton.Primary);
                if (await pwdDialog.ShowAsync() != ContentDialogResult.Primary || string.IsNullOrWhiteSpace(pwdBox.Password))
                    return;

                await App.Host.Get<SnapshotBackupService>().RestoreEncryptedAsync(file.Path, pwdBox.Password);
                App.Host.Get<RollingLogCache>().Invalidate();
                await App.Host.Get<TodayViewModel>().LoadAsync();
                Show(Ui.T("backup.restored"), StatusKind.Success);
            }
            catch (Exception ex)
            {
                App.Host.Get<IAppLogger>().Error("Khôi phục sao lưu mã hóa lỗi", ex);
                Show(Ui.T("backup.encrypted.wrongPassword"), StatusKind.Error);
            }
        };

        void Render()
        {
            list.Children.Clear();

            var files = manager.List().Take(5).ToList();
            for (var idx = 0; idx < files.Count; idx++)
            {
                var file = files[idx];
                var row = new Grid { ColumnSpacing = 10, Padding = new Thickness(0, 7, 0, 7) };
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var label = $"{file.CreatedAtUtc.ToLocalTime():dd/MM/yyyy HH:mm} · {(file.IsAutomatic ? Ui.T("backup.auto") : Ui.T("backup.manual"))} · {file.SizeBytes / 1024} KB";
                row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Style = Res("MetricLabelStyle"), TextWrapping = TextWrapping.Wrap });
                var restore = new Button { Content = Ui.T("backup.restore"), Style = Res("MacSecondaryButtonStyle"), MinHeight = 28, Padding = new Thickness(10, 3, 10, 3) };
                AutomationProperties.SetName(restore, $"{Ui.T("backup.restore")} {label}");
                restore.Click += async (_, _) => await RestoreAsync(file.Path);
                Grid.SetColumn(restore, 1);
                row.Children.Add(restore);
                list.Children.Add(new Border
                {
                    BorderBrush = Brush("MacGroupedDividerBrush"),
                    BorderThickness = new Thickness(0, idx == 0 ? 0 : 1, 0, 0),
                    Child = row
                });
            }

            if (list.Children.Count == 0)
            {
                list.Children.Add(new TextBlock { Text = Ui.T("backup.none"), Style = Res("MetricLabelStyle") });
            }
        }

        async Task RestoreAsync(string path)
        {
            try
            {
                var confirm = await StudioDialogs.Create(
                    XamlRoot,
                    Ui.T("backup.confirm.title"),
                    new TextBlock { Text = Ui.T("backup.confirm.body"), TextWrapping = TextWrapping.Wrap },
                    StatusKind.Info,
                    primaryText: Ui.T("backup.restore"),
                    closeText: Ui.T("plus.close"),
                    defaultButton: ContentDialogButton.Close).ShowAsync();

                if (confirm != ContentDialogResult.Primary) return;

                var manifest = await manager.RestoreAsync(path);
                Show(Ui.Loc.Format("backup.restored", manifest.Habits, manifest.DayLogs), StatusKind.Success);
                try
                {
                    await App.Host.Get<TodayViewModel>().LoadAsync();
                    await App.Host.Get<HabitsViewModel>().LoadAsync();
                    Render();
                }
                catch (Exception ex)
                {
                    App.Host.Get<IAppLogger>().Error("Nạp lại ứng dụng sau khôi phục lỗi", ex);
                }
            }
            catch (UnsupportedBackupException ex)
            {
                Show(Ui.Loc.Format("backup.invalid", ex.Message), StatusKind.Error);
            }
            catch (Exception ex)
            {
                App.Host.Get<IAppLogger>().Error("Khôi phục sao lưu lỗi", ex);
                Show(Ui.T("backup.failed"), StatusKind.Error);
            }
        }

        now.Click += async (_, _) =>
        {
            try
            {
                var file = await manager.BackupNowAsync();
                Show(Ui.Loc.Format("backup.done", file.Path), StatusKind.Success);
                Render();
            }
            catch (Exception ex)
            {
                App.Host.Get<IAppLogger>().Error("Sao lưu lỗi", ex);
                Show(Ui.T("backup.failed"), StatusKind.Error);
            }
        };

        pick.Click += async (_, _) =>
        {
            var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
            picker.FileTypeFilter.Add(SnapshotBackupService.Extension);

            if (App.MainWindowInstance is { } window)
            {
                WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(window));
            }

            if (await picker.PickSingleFileAsync() is { } file)
            {
                await RestoreAsync(file.Path);
            }
        };

        open.Click += (_, _) =>
        {
            Directory.CreateDirectory(manager.Directory);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{manager.Directory}\"") { UseShellExecute = true });
        };

        body.Children.Add(buttons);
        body.Children.Add(statusBanner);
        body.Children.Add(list);
        Render();
        AddGroupRow(group, body, first: true);
        BuildMirrorSection(group, manager);
        return group.Outer;
    }
}
