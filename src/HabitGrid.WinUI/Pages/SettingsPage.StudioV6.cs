using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.ImportExport;
using HabitGrid.Platform.Mcp;
using HabitGrid.Platform.Webhook;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Controls.Studio;
using HabitGrid.WinUI.Plus;
using HabitGrid.WinUI.Services;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Pickers;
using WinRT.Interop;
using IDayProvider = HabitGrid.Core.Services.IDayProvider;

namespace HabitGrid.WinUI.Pages;

/// <summary>
/// HabitGrid 6.0 Studio Ecosystem Settings (Graphite Teal Bento 2×2, collapsing to 1 column &lt; 760 DIP):
/// - Import Data (Loop Habit Tracker / Todoist / CSV — FREE) + Sample CSV test trigger
/// - Export to Obsidian Vault Markdown (PRO)
/// - Local MCP AI Bridge for Claude Desktop / Cursor (PRO — 1-click Copy JSON)
/// - Local Webhook &amp; Stream Deck (FREE 1 / PRO ∞ — Loopback HTTP + curl / Stream Deck snippets)
/// </summary>
public sealed partial class SettingsPage
{
    private const double StudioBentoCollapseBelow = 760;
    private Grid? _studioBentoGrid;
    private readonly List<Border> _studioBentoCards = [];
    private bool? _studioBentoSingleColumn;

    internal int StudioBentoCardCountForSmoke => _studioBentoGrid?.Children.Count ?? 0;

    private UIElement BuildStudioEcosystemGroup()
    {
        var entitlements = App.Host.Get<IEntitlements>();
        var canUsePro = entitlements.CanUseObsidianAndMcp;

        var section = new StackPanel { Spacing = 10 };

        var header = new Grid { ColumnSpacing = 12 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(new TextBlock
        {
            Text = "HABITGRID STUDIO 6.0 · DATA & AI",
            Style = Res("SectionHeaderStyle"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(2, 0, 0, 0)
        });
        var subtitle = new TextBlock
        {
            Text = "Power-User Ecosystem",
            Style = Res("MetricLabelStyle"),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(subtitle, 1);
        header.Children.Add(subtitle);
        section.Children.Add(header);

        var bentoGrid = new Grid
        {
            Name = "StudioV6BentoGrid",
            ColumnSpacing = 12,
            RowSpacing = 12,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        _studioBentoCards.Clear();

        // 1. Import Data (Loop / Todoist / CSV — FREE) + Sample Data Test Trigger
        var importStatus = CreateStudioStatusBanner();
        var importBtn = new Button
        {
            Content = IconLabel("\uE8B5", Ui.T("settings.import.action")),
            Style = Res("MonochromePillButton"),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(importBtn, Ui.T("settings.import.action"));
        importBtn.Click += async (_, _) =>
        {
            try
            {
                var picker = new FileOpenPicker();
                picker.FileTypeFilter.Add(".csv");
                if (App.MainWindowInstance is { } win)
                {
                    InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(win));
                }

                var file = await picker.PickSingleFileAsync();
                if (file is null) return;

                SharedStates.UpdateStatusBanner(importStatus, StatusKind.Loading, Ui.T("settings.import.action") + "…");
                importStatus.Visibility = Visibility.Visible;

                var csv = await File.ReadAllTextAsync(file.Path);
                var result = await App.Host.Get<ImportService>().ImportCsvAsync(csv);
                await App.Host.Get<TodayViewModel>().LoadAsync();

                SharedStates.UpdateStatusBanner(
                    importStatus,
                    result.Succeeded ? StatusKind.Success : StatusKind.Error,
                    result.Succeeded
                        ? Ui.Loc.Format("settings.import.success", result.HabitsImported, result.LogsImported)
                        : string.Join("; ", result.Warnings));
                importStatus.Visibility = Visibility.Visible;
            }
            catch (Exception ex)
            {
                SharedStates.UpdateStatusBanner(importStatus, StatusKind.Error, ex.Message);
                importStatus.Visibility = Visibility.Visible;
            }
        };

        var sampleBtn = new Button
        {
            Content = IconLabel("\uE946", "Sample CSV"),
            Style = Res("MonochromePillButton"),
            Padding = new Thickness(10, 5, 10, 5)
        };
        AutomationProperties.SetName(sampleBtn, "Test CSV import with sample data");
        sampleBtn.Click += (_, _) =>
        {
            var today = App.Host.Get<IDayProvider>().GetToday();
            var sampleCsv =
                $"name,date,value,status\n" +
                $"Morning Walk,{today.AddDays(-1):yyyy-MM-dd},1,Done\n" +
                $"Morning Walk,{today:yyyy-MM-dd},1,Done\n" +
                $"Read 20m,{today:yyyy-MM-dd},20,Done";
            var parsed = ExternalHabitImporter.ImportFromCsv(sampleCsv, today);
            var ok = parsed.Habits.Count > 0;
            SharedStates.UpdateStatusBanner(
                importStatus,
                ok ? StatusKind.Success : StatusKind.Error,
                ok
                    ? $"Sample check OK · {parsed.Habits.Count} habits, {parsed.Logs.Count} check-ins ({parsed.Format})"
                    : "Sample parse failed");
            importStatus.Visibility = Visibility.Visible;
        };

        var importActions = new Grid { ColumnSpacing = 8 };
        importActions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        importActions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        importActions.Children.Add(importBtn);
        Grid.SetColumn(sampleBtn, 1);
        importActions.Children.Add(sampleBtn);

        var importCard = CreateStudioBentoCard(
            glyph: "\uE8B5",
            isPro: false,
            isLocked: false,
            badgeText: "FREE",
            title: Ui.T("settings.import.title"),
            description: Ui.T("settings.import.desc"),
            footerContent: importActions,
            statusBanner: importStatus,
            accentBorder: false);
        _studioBentoCards.Add(importCard);
        bentoGrid.Children.Add(importCard);

        // 2. Obsidian Vault Export (PRO)
        var obsidianStatus = CreateStudioStatusBanner();
        var obsidianBtn = new Button
        {
            Content = IconLabel(canUsePro ? "\uE8F1" : "\uE72E", Ui.T("settings.obsidian.action")),
            Style = Res("MonochromePillButton"),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(obsidianBtn, Ui.T("settings.obsidian.title"));
        obsidianBtn.Click += async (_, _) =>
        {
            var svc = App.Host.Get<ObsidianExportService>();
            if (!svc.CanExport)
            {
                if (XamlRoot is not null)
                {
                    await PaywallDialog.ShowAsync(XamlRoot, PaywallSource.Settings);
                }
                return;
            }

            try
            {
                var picker = new FolderPicker();
                picker.FileTypeFilter.Add("*");
                if (App.MainWindowInstance is { } win)
                {
                    InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(win));
                }

                var folder = await picker.PickSingleFolderAsync();
                if (folder is null) return;

                SharedStates.UpdateStatusBanner(obsidianStatus, StatusKind.Loading, Ui.T("settings.obsidian.action") + "…");
                obsidianStatus.Visibility = Visibility.Visible;

                var result = await svc.ExportDayAsync(folder.Path);
                SharedStates.UpdateStatusBanner(
                    obsidianStatus,
                    result.Succeeded ? StatusKind.Success : StatusKind.Error,
                    result.Succeeded
                        ? $"{Path.GetFileName(result.DailyNotePath)} + {Path.GetFileName(result.IndexPath)}"
                        : Ui.T(result.Error ?? "error.generic"));
                obsidianStatus.Visibility = Visibility.Visible;
            }
            catch (Exception ex)
            {
                SharedStates.UpdateStatusBanner(obsidianStatus, StatusKind.Error, ex.Message);
                obsidianStatus.Visibility = Visibility.Visible;
            }
        };

        var obsidianCard = CreateStudioBentoCard(
            glyph: "\uE8F1",
            isPro: true,
            isLocked: !canUsePro,
            badgeText: "PRO",
            title: Ui.T("settings.obsidian.title"),
            description: Ui.T("settings.obsidian.desc"),
            footerContent: obsidianBtn,
            statusBanner: obsidianStatus,
            accentBorder: false);
        _studioBentoCards.Add(obsidianCard);
        bentoGrid.Children.Add(obsidianCard);

        // 3. Local MCP AI Bridge (PRO — 1-click Copy Claude Desktop / Cursor JSON)
        var mcpStatus = CreateStudioStatusBanner();
        var mcpBtn = new Button
        {
            Content = IconLabel(canUsePro ? "\uE8C8" : "\uE72E", Ui.T("settings.mcp.copyConfig")),
            Style = Res("MonochromePillButton"),
            Background = Brush("AccentTintBrush"),
            BorderBrush = Brush("BorderActiveBrush"),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(mcpBtn, Ui.T("settings.mcp.title"));
        mcpBtn.Click += async (_, _) =>
        {
            if (!App.Host.Get<IEntitlements>().CanUseObsidianAndMcp)
            {
                if (XamlRoot is not null)
                {
                    await PaywallDialog.ShowAsync(XamlRoot, PaywallSource.Settings);
                }
                return;
            }

            var exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "HabitGrid.WinUI.exe");
            var json = McpClientConfigGenerator.BuildClaudeDesktopJson(exePath);
            var pkg = new DataPackage();
            pkg.SetText(json);
            Clipboard.SetContent(pkg);

            SharedStates.UpdateStatusBanner(mcpStatus, StatusKind.Success, Ui.T("integrations.copied") + " · Claude Desktop / Cursor JSON");
            mcpStatus.Visibility = Visibility.Visible;
        };

        var mcpCard = CreateStudioBentoCard(
            glyph: "\uE99A",
            isPro: true,
            isLocked: !canUsePro,
            badgeText: "PRO",
            title: Ui.T("settings.mcp.title"),
            description: Ui.T("settings.mcp.desc"),
            footerContent: mcpBtn,
            statusBanner: mcpStatus,
            accentBorder: true);
        _studioBentoCards.Add(mcpCard);
        bentoGrid.Children.Add(mcpCard);

        // 4. Local Webhook & Stream Deck (FREE 1 / PRO ∞)
        var webhookService = App.Host.Get<LocalWebhookService>();
        var settingsStore = App.Host.Get<ISettingsStore>();
        var webhookStatus = CreateStudioStatusBanner();

        var endpointText = new TextBlock
        {
            Text = $"http://127.0.0.1:{webhookService.Port}",
            FontFamily = new FontFamily("Consolas"),
            FontSize = 11.5,
            Foreground = webhookService.IsRunning ? Brush("AccentBrandBrush") : Brush("TextSecondaryBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        var webhookToggle = new ToggleSwitch
        {
            IsOn = webhookService.IsRunning,
            OnContent = Ui.T("webhook.running"),
            OffContent = Ui.T("webhook.stopped"),
            MinWidth = 0,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        AutomationProperties.SetName(webhookToggle, Ui.T("webhook.enable"));

        var toggleRow = new Grid { ColumnSpacing = 8 };
        toggleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        toggleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toggleRow.Children.Add(endpointText);
        Grid.SetColumn(webhookToggle, 1);
        toggleRow.Children.Add(webhookToggle);

        var copyWebhookBtn = new Button
        {
            Content = IconLabel("\uE8C8", $"{Ui.T("webhook.copyCurl")} / Stream Deck"),
            Style = Res("MonochromePillButton"),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(copyWebhookBtn, Ui.T("webhook.copyCurl"));

        var webhookFooter = new StackPanel { Spacing = 8 };
        webhookFooter.Children.Add(toggleRow);
        webhookFooter.Children.Add(copyWebhookBtn);

        var syncWebhookState = true;
        _ = SyncWebhookToggleAsync();
        async Task SyncWebhookToggleAsync()
        {
            var enabled = await settingsStore.GetAsync(SettingKeys.LocalWebhookEnabled) == "1" || webhookService.IsRunning;
            var port = await webhookService.GetConfiguredPortAsync();
            syncWebhookState = true;
            webhookToggle.IsOn = enabled;
            endpointText.Text = $"http://127.0.0.1:{(webhookService.IsRunning ? webhookService.Port : port)}";
            endpointText.Foreground = webhookService.IsRunning ? Brush("AccentBrandBrush") : Brush("TextSecondaryBrush");
            syncWebhookState = false;
        }

        webhookToggle.Toggled += async (_, _) =>
        {
            if (syncWebhookState || _building)
            {
                return;
            }

            var ok = await webhookService.SetEnabledAsync(webhookToggle.IsOn);
            if (!ok && webhookToggle.IsOn)
            {
                syncWebhookState = true;
                webhookToggle.IsOn = false;
                syncWebhookState = false;
                SharedStates.UpdateStatusBanner(webhookStatus, StatusKind.Error, $"Port {webhookService.Port} unavailable");
                webhookStatus.Visibility = Visibility.Visible;
            }
            else
            {
                SharedStates.UpdateStatusBanner(
                    webhookStatus,
                    webhookService.IsRunning ? StatusKind.Success : StatusKind.Info,
                    webhookService.IsRunning
                        ? $"{Ui.T("webhook.running")} · http://127.0.0.1:{webhookService.Port}"
                        : Ui.T("webhook.stopped"));
                webhookStatus.Visibility = Visibility.Visible;
            }

            endpointText.Text = $"http://127.0.0.1:{webhookService.Port}";
            endpointText.Foreground = webhookService.IsRunning ? Brush("AccentBrandBrush") : Brush("TextSecondaryBrush");
        };

        copyWebhookBtn.Click += async (_, _) =>
        {
            var token = await webhookService.EnsureTokenAsync();
            var port = webhookService.Port;
            var pinnedRaw = await settingsStore.GetAsync(SettingKeys.LocalWebhookPinnedHabitId);
            Guid? pinnedHabitId = Guid.TryParse(pinnedRaw, out var parsed) ? parsed : null;

            if (pinnedHabitId is null)
            {
                var firstActive = (await App.Host.Get<IHabitRepository>().GetAllActiveAsync()).FirstOrDefault();
                pinnedHabitId = firstActive?.Id;
            }

            var curl = WebhookSnippetGenerator.BuildCurlSnippet(port, token, pinnedHabitId);
            var streamDeckUrl = WebhookSnippetGenerator.BuildStreamDeckUrl(port, token, pinnedHabitId);
            var combined = $"# curl\n{curl}\n\n# Stream Deck / Raycast URL\n{streamDeckUrl}";

            var pkg = new DataPackage();
            pkg.SetText(combined);
            Clipboard.SetContent(pkg);

            SharedStates.UpdateStatusBanner(webhookStatus, StatusKind.Success, $"{Ui.T("integrations.copied")} · {Ui.T("webhook.port")} {port}");
            webhookStatus.Visibility = Visibility.Visible;
        };

        var webhookDesc = entitlements.MaxLocalWebhookHabits <= 1
            ? $"{Ui.T("webhook.desc")} ({Ui.T("webhook.freeBadge")})"
            : Ui.T("webhook.desc");

        var webhookCard = CreateStudioBentoCard(
            glyph: "\uE968",
            isPro: false,
            isLocked: false,
            badgeText: "FREE 1 / PRO ∞",
            title: Ui.T("webhook.title"),
            description: webhookDesc,
            footerContent: webhookFooter,
            statusBanner: webhookStatus,
            accentBorder: false);
        _studioBentoCards.Add(webhookCard);
        bentoGrid.Children.Add(webhookCard);

        _studioBentoGrid = bentoGrid;
        _studioBentoSingleColumn = null;
        UpdateStudioBentoLayout(ActualWidth > 0 ? ActualWidth : 1040);

        section.Children.Add(bentoGrid);
        return section;
    }

    private void UpdateStudioBentoLayout(double availableWidth)
    {
        if (_studioBentoGrid is null || _studioBentoCards.Count == 0)
        {
            return;
        }

        var singleColumn = availableWidth > 0 && availableWidth < StudioBentoCollapseBelow;
        if (_studioBentoSingleColumn == singleColumn)
        {
            return;
        }

        _studioBentoSingleColumn = singleColumn;
        _studioBentoGrid.ColumnDefinitions.Clear();
        _studioBentoGrid.RowDefinitions.Clear();

        if (singleColumn)
        {
            _studioBentoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (var i = 0; i < _studioBentoCards.Count; i++)
            {
                _studioBentoGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(_studioBentoCards[i], i);
                Grid.SetColumn(_studioBentoCards[i], 0);
            }
        }
        else
        {
            _studioBentoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _studioBentoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var rows = (int)Math.Ceiling(_studioBentoCards.Count / 2.0);
            for (var r = 0; r < rows; r++)
            {
                _studioBentoGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            for (var i = 0; i < _studioBentoCards.Count; i++)
            {
                Grid.SetRow(_studioBentoCards[i], i / 2);
                Grid.SetColumn(_studioBentoCards[i], i % 2);
            }
        }
    }

    private static Border CreateStudioStatusBanner()
    {
        var banner = SharedStates.StatusBanner(StatusKind.Info, string.Empty);
        banner.Visibility = Visibility.Collapsed;
        return banner;
    }

    private static Border CreateStudioBentoCard(
        string glyph,
        bool isPro,
        bool isLocked,
        string badgeText,
        string title,
        string description,
        UIElement footerContent,
        Border statusBanner,
        bool accentBorder)
    {
        var layout = new Grid { RowSpacing = 10 };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Top row: Icon badge + FREE / PRO pill badge
        var topRow = new Grid { ColumnSpacing = 8 };
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var iconBadge = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(9),
            Background = isPro
                ? new SolidColorBrush(Windows.UI.Color.FromArgb(0x20, 0xF5, 0x9E, 0x0B))
                : Brush("AccentTintBrush"),
            BorderBrush = isPro
                ? new SolidColorBrush(Windows.UI.Color.FromArgb(0x4D, 0xF5, 0x9E, 0x0B))
                : Brush("BorderActiveBrush"),
            BorderThickness = new Thickness(1),
            Child = new FontIcon
            {
                Glyph = glyph,
                FontSize = 13,
                Foreground = isPro ? Brush("WarningBrush") : Brush("AccentBrandBrush"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        topRow.Children.Add(iconBadge);

        FrameworkElement pill = isPro && isLocked
            ? SharedStates.ProLockBadge(badgeText)
            : new Border
            {
                CornerRadius = new CornerRadius(999),
                Padding = new Thickness(8, 3, 8, 3),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Background = isPro
                    ? new SolidColorBrush(Windows.UI.Color.FromArgb(0x22, 0xF5, 0x9E, 0x0B))
                    : Brush("AccentTintBrush"),
                BorderBrush = isPro
                    ? new SolidColorBrush(Windows.UI.Color.FromArgb(0x66, 0xF5, 0x9E, 0x0B))
                    : Brush("BorderActiveBrush"),
                Child = new TextBlock
                {
                    Text = badgeText,
                    FontSize = 10,
                    FontWeight = FontWeights.Bold,
                    CharacterSpacing = 40,
                    Foreground = isPro ? Brush("WarningBrush") : Brush("AccentBrandBrush")
                }
            };
        Grid.SetColumn(pill, 2);
        topRow.Children.Add(pill);
        layout.Children.Add(topRow);

        // Middle row: Title + Description
        var copy = new StackPanel { Spacing = 4 };
        copy.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("TextPrimaryBrush"),
            TextWrapping = TextWrapping.Wrap
        });
        copy.Children.Add(new TextBlock
        {
            Text = description,
            FontSize = 12,
            LineHeight = 17,
            Foreground = Brush("TextSecondaryBrush"),
            TextWrapping = TextWrapping.Wrap
        });
        Grid.SetRow(copy, 1);
        layout.Children.Add(copy);

        // Bottom row: footer controls + status banner
        var footer = new StackPanel { Spacing = 8 };
        footer.Children.Add(footerContent);
        footer.Children.Add(statusBanner);
        Grid.SetRow(footer, 2);
        layout.Children.Add(footer);

        return new Border
        {
            Background = Brush("BentoModuleBrush"),
            BorderBrush = accentBorder ? Brush("BorderActiveBrush") : Brush("StrokeSubtleBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(16, 14, 16, 14),
            VerticalAlignment = VerticalAlignment.Stretch,
            Child = layout
        };
    }
}
