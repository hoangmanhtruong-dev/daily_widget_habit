using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Integrations;
using HabitGrid.Platform.Integrations;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Plus;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;

namespace HabitGrid.WinUI.Controls.Studio;

/// <summary>
/// PRO Power-User modals for GitHub / Linear Issue Pull and Markdown Daily Standup generation.
/// </summary>
public static class IntegrationsDialogs
{
    public static async Task ShowExternalIssuesAsync(
        XamlRoot root,
        Func<ExternalIssueItem, Task> onScheduleBlock,
        Func<ExternalIssueItem, Task> onAddToTop3)
    {
        if (root is null)
        {
            return;
        }

        if (!App.Host.Get<IEntitlements>().CanUseIssueSyncAndStandup)
        {
            await PaywallDialog.ShowAsync(root, PaywallSource.Settings);
            return;
        }

        var secretStore = App.Host.Get<EncryptedSettingsSecretStore>();
        var client = App.Host.Get<ExternalIssueClient>();

        var existingPat = await secretStore.GetGitHubPatAsync();
        var existingLinear = await secretStore.GetLinearApiKeyAsync();

        var container = new StackPanel { Spacing = 12, Width = 540 };

        // Header row: Title + Configure Tokens toggle + Refresh
        var headerGrid = new Grid { ColumnSpacing = 8 };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var headerTitle = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        headerTitle.Children.Add(new TextBlock { Text = "⚡", FontSize = 16, VerticalAlignment = VerticalAlignment.Center });
        headerTitle.Children.Add(new TextBlock
        {
            Text = Ui.T("integrations.pull"),
            Style = (Style)Application.Current.Resources["TitleDisplayTextStyle"],
            FontSize = 18,
            VerticalAlignment = VerticalAlignment.Center
        });
        headerTitle.Children.Add(CreateProBadge());
        headerGrid.Children.Add(headerTitle);

        var tokenToggleBtn = new Button
        {
            Content = "⚙ Configure Tokens",
            Style = (Style)Application.Current.Resources["MonochromePillButton"],
            Padding = new Thickness(10, 4, 10, 4)
        };
        AutomationProperties.SetName(tokenToggleBtn, "Configure Tokens");
        Grid.SetColumn(tokenToggleBtn, 1);
        headerGrid.Children.Add(tokenToggleBtn);

        var refreshBtn = new Button
        {
            Content = "↻",
            Style = (Style)Application.Current.Resources["MonochromePillButton"],
            Padding = new Thickness(10, 4, 10, 4)
        };
        AutomationProperties.SetName(refreshBtn, Ui.T("integrations.pull"));
        Grid.SetColumn(refreshBtn, 2);
        headerGrid.Children.Add(refreshBtn);
        container.Children.Add(headerGrid);

        // Inline collapsible Configure Tokens panel
        var hasAnyToken = !string.IsNullOrWhiteSpace(existingPat) || !string.IsNullOrWhiteSpace(existingLinear);
        var githubBox = new PasswordBox
        {
            PlaceholderText = !string.IsNullOrWhiteSpace(existingPat) ? "•••••••• (saved in DPAPI)" : "ghp_..."
        };
        AutomationProperties.SetName(githubBox, Ui.T("integrations.github"));

        var linearBox = new PasswordBox
        {
            PlaceholderText = !string.IsNullOrWhiteSpace(existingLinear) ? "•••••••• (saved in DPAPI)" : "lin_api_..."
        };
        AutomationProperties.SetName(linearBox, Ui.T("integrations.linear"));

        var tokenStatus = new TextBlock
        {
            FontSize = 11.5,
            Foreground = Res("AccentBrandBrush"),
            Visibility = Visibility.Collapsed,
            TextWrapping = TextWrapping.Wrap
        };

        var saveTokensBtn = new Button
        {
            Content = Ui.T("common.save"),
            Style = (Style)Application.Current.Resources["LinearPrimaryButtonStyle"],
            Padding = new Thickness(14, 5, 14, 5),
            MinHeight = 30
        };
        AutomationProperties.SetName(saveTokensBtn, Ui.T("common.save"));

        var clearTokensBtn = new Button
        {
            Content = Ui.T("matrix.note.clear"),
            Style = (Style)Application.Current.Resources["MonochromePillButton"],
            Padding = new Thickness(12, 5, 12, 5)
        };
        AutomationProperties.SetName(clearTokensBtn, Ui.T("matrix.note.clear"));

        var tokenActionRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { clearTokensBtn, saveTokensBtn }
        };

        var tokenPanel = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12),
            Background = Res("Surface1Brush"),
            BorderBrush = Res("StrokeSubtleBrush"),
            BorderThickness = new Thickness(1),
            Visibility = hasAnyToken ? Visibility.Collapsed : Visibility.Visible,
            Child = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    new TextBlock { Text = Ui.T("integrations.github"), FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Res("TextPrimaryBrush") },
                    githubBox,
                    new TextBlock { Text = Ui.T("integrations.linear"), FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Res("TextPrimaryBrush") },
                    linearBox,
                    new TextBlock { Text = Ui.T("integrations.tokenHint"), FontSize = 11, Foreground = Res("TextSecondaryBrush"), TextWrapping = TextWrapping.Wrap },
                    tokenStatus,
                    tokenActionRow
                }
            }
        };
        container.Children.Add(tokenPanel);

        tokenToggleBtn.Click += (_, _) =>
        {
            tokenPanel.Visibility = tokenPanel.Visibility == Visibility.Visible
                ? Visibility.Collapsed
                : Visibility.Visible;
        };

        // Issues Feed
        var statusBanner = new TextBlock
        {
            FontSize = 12,
            Foreground = Res("TextSecondaryBrush"),
            TextWrapping = TextWrapping.Wrap
        };
        var issuesList = new StackPanel { Spacing = 8 };
        var issuesScroll = new ScrollViewer
        {
            MaxHeight = 360,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = issuesList
        };
        container.Children.Add(statusBanner);
        container.Children.Add(issuesScroll);

        async Task FetchAndRenderAsync()
        {
            refreshBtn.IsEnabled = false;
            issuesList.Children.Clear();
            statusBanner.Foreground = Res("TextSecondaryBrush");
            statusBanner.Text = "⏳ ...";

            var pat = await secretStore.GetGitHubPatAsync();
            var linKey = await secretStore.GetLinearApiKeyAsync();

            if (string.IsNullOrWhiteSpace(pat) && string.IsNullOrWhiteSpace(linKey))
            {
                statusBanner.Text = Ui.T("integrations.tokenHint");
                refreshBtn.IsEnabled = true;
                return;
            }

            var tasks = new List<(ExternalTaskProvider Provider, Task<ExternalIssueFetchResult> Task)>();
            if (!string.IsNullOrWhiteSpace(pat))
            {
                tasks.Add((ExternalTaskProvider.GitHub, client.TryFetchGitHubIssuesAsync(pat)));
            }

            if (!string.IsNullOrWhiteSpace(linKey))
            {
                tasks.Add((ExternalTaskProvider.Linear, client.TryFetchLinearIssuesAsync(linKey)));
            }

            await Task.WhenAll(tasks.Select(t => t.Task));

            var errors = new List<string>();
            var items = new List<ExternalIssueItem>();
            foreach (var (provider, task) in tasks)
            {
                var res = await task;
                if (res.Success)
                {
                    items.AddRange(res.Items);
                }
                else if (!string.IsNullOrWhiteSpace(res.ErrorMessage))
                {
                    errors.Add($"{provider}: {res.ErrorMessage}");
                }
            }

            if (errors.Count > 0)
            {
                statusBanner.Foreground = Res("WarningBrush");
                statusBanner.Text = string.Join(" · ", errors);
            }
            else
            {
                statusBanner.Foreground = Res("TextSecondaryBrush");
                statusBanner.Text = $"{items.Count} open assigned issues";
            }

            foreach (var issue in items)
            {
                issuesList.Children.Add(BuildIssueCard(issue, onScheduleBlock, onAddToTop3));
            }

            refreshBtn.IsEnabled = true;
        }

        saveTokensBtn.Click += async (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(githubBox.Password))
            {
                await secretStore.SetGitHubPatAsync(githubBox.Password);
                githubBox.Password = string.Empty;
                githubBox.PlaceholderText = "•••••••• (saved in DPAPI)";
            }

            if (!string.IsNullOrWhiteSpace(linearBox.Password))
            {
                await secretStore.SetLinearApiKeyAsync(linearBox.Password);
                linearBox.Password = string.Empty;
                linearBox.PlaceholderText = "•••••••• (saved in DPAPI)";
            }

            tokenStatus.Text = "✓ DPAPI encrypted & saved";
            tokenStatus.Visibility = Visibility.Visible;
            tokenPanel.Visibility = Visibility.Collapsed;
            await FetchAndRenderAsync();
        };

        clearTokensBtn.Click += async (_, _) =>
        {
            await secretStore.SetGitHubPatAsync(null);
            await secretStore.SetLinearApiKeyAsync(null);
            githubBox.Password = string.Empty;
            linearBox.Password = string.Empty;
            githubBox.PlaceholderText = "ghp_...";
            linearBox.PlaceholderText = "lin_api_...";
            tokenStatus.Text = "Cleared saved tokens";
            tokenStatus.Visibility = Visibility.Visible;
            await FetchAndRenderAsync();
        };

        refreshBtn.Click += async (_, _) => await FetchAndRenderAsync();

        var dialog = StudioDialogs.ApplyTheme(new ContentDialog
        {
            XamlRoot = root,
            Content = container,
            CloseButtonText = Ui.T("plus.close")
        }, StatusKind.Info, 620.0);

        _ = FetchAndRenderAsync();
        await dialog.ShowAsync();
    }

    public static async Task ShowStandupAsync(XamlRoot root, DateOnly selectedDay)
    {
        if (root is null)
        {
            return;
        }

        var result = await App.Host.Get<DailyStandupService>().GenerateAsync(selectedDay);
        if (result.PaywallRequired || !result.Succeeded)
        {
            await PaywallDialog.ShowAsync(root, PaywallSource.Settings);
            return;
        }

        var content = BuildStandupContent(result, out var previewBox, out var copiedLabel);

        var dialog = StudioDialogs.ApplyTheme(new ContentDialog
        {
            XamlRoot = root,
            Content = content,
            PrimaryButtonText = "📋 " + Ui.T("integrations.copyStandup"),
            CloseButtonText = Ui.T("plus.close"),
            DefaultButton = ContentDialogButton.Primary
        }, StatusKind.Info, 600.0);

        dialog.PrimaryButtonClick += (_, args) =>
        {
            args.Cancel = true;
            var pkg = new DataPackage();
            pkg.SetText(previewBox.Text);
            Clipboard.SetContent(pkg);
            copiedLabel.Text = "✓ " + Ui.T("integrations.copied");
            copiedLabel.Visibility = Visibility.Visible;
            dialog.PrimaryButtonText = "✓ " + Ui.T("integrations.copied");
        };

        await dialog.ShowAsync();
    }

    internal static FrameworkElement BuildStandupContentForSmoke(DailyStandupResult result) =>
        BuildStandupContent(result, out _, out _);

    private static FrameworkElement BuildStandupContent(
        DailyStandupResult result,
        out TextBox previewBox,
        out TextBlock copiedLabel)
    {
        var panel = new StackPanel { Spacing = 10, Width = 520 };

        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        header.Children.Add(new TextBlock { Text = "📋", FontSize = 18, VerticalAlignment = VerticalAlignment.Center });
        header.Children.Add(new TextBlock
        {
            Text = Ui.T("integrations.standup"),
            Style = (Style)Application.Current.Resources["TitleDisplayTextStyle"],
            FontSize = 18,
            VerticalAlignment = VerticalAlignment.Center
        });
        header.Children.Add(CreateProBadge());
        panel.Children.Add(header);

        // Stats strip
        var stats = new WrapPanel { HorizontalSpacing = 6, VerticalSpacing = 6 };
        stats.Children.Add(StatPill($"Yesterday: {result.YesterdayCompletedCount}"));
        stats.Children.Add(StatPill($"Today: {result.TodayPlannedCount}"));
        stats.Children.Add(StatPill($"Blocks: {result.BlocksCompletedCount}"));
        stats.Children.Add(StatPill($"Focus: {result.FocusMinutes}m"));
        panel.Children.Add(stats);

        previewBox = new TextBox
        {
            Text = result.Markdown,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12,
            MinHeight = 220,
            MaxHeight = 360,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(12, 10, 12, 10)
        };
        AutomationProperties.SetName(previewBox, Ui.T("integrations.standup"));

        panel.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(12),
            Background = Res("Surface2Brush"),
            BorderBrush = Res("StrokeSubtleBrush"),
            BorderThickness = new Thickness(1),
            Child = previewBox
        });

        copiedLabel = new TextBlock
        {
            FontSize = 12,
            Foreground = Res("AccentBrandBrush"),
            Visibility = Visibility.Collapsed
        };
        panel.Children.Add(copiedLabel);

        return panel;
    }

    private static Border BuildIssueCard(
        ExternalIssueItem issue,
        Func<ExternalIssueItem, Task> onScheduleBlock,
        Func<ExternalIssueItem, Task> onAddToTop3)
    {
        var isGitHub = issue.Provider == ExternalTaskProvider.GitHub;
        var providerColor = isGitHub ? "#10B981" : "#6366F1";
        var providerLabel = isGitHub ? "GH" : "LIN";

        var metaRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        metaRow.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(6, 1, 6, 1),
            Background = Ui.BrushWithAlpha(providerColor, 36),
            Child = new TextBlock
            {
                Text = $"{providerLabel} · {issue.Key}",
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = Ui.Brush(providerColor)
            }
        });

        if (!string.IsNullOrWhiteSpace(issue.RepoOrTeam))
        {
            metaRow.Children.Add(new TextBlock
            {
                Text = issue.RepoOrTeam,
                FontSize = 11,
                Foreground = Res("TextSecondaryBrush"),
                VerticalAlignment = VerticalAlignment.Center
            });
        }

        var leftCol = new StackPanel { Spacing = 4 };
        leftCol.Children.Add(metaRow);
        leftCol.Children.Add(new TextBlock
        {
            Text = issue.Title,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = Res("TextPrimaryBrush"),
            TextWrapping = TextWrapping.Wrap
        });

        if (issue.Labels.Count > 0)
        {
            var labelsRow = new WrapPanel { HorizontalSpacing = 4, VerticalSpacing = 4 };
            foreach (var lbl in issue.Labels.Take(3))
            {
                labelsRow.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(5, 1, 5, 1),
                    Background = Res("Surface2Brush"),
                    Child = new TextBlock { Text = lbl, FontSize = 10, Foreground = Res("TextSecondaryBrush") }
                });
            }
            leftCol.Children.Add(labelsRow);
        }

        var scheduleBtn = new Button
        {
            Content = "+ " + Ui.T("integrations.scheduleBtn"),
            Style = (Style)Application.Current.Resources["MonochromePillButton"],
            Padding = new Thickness(8, 3, 8, 3),
            MinHeight = 26,
            FontSize = 11
        };
        AutomationProperties.SetName(scheduleBtn, $"{Ui.T("integrations.scheduleBtn")}: {issue.Title}");
        scheduleBtn.Click += async (_, _) =>
        {
            scheduleBtn.IsEnabled = false;
            await onScheduleBlock(issue);
            scheduleBtn.Content = "✓ " + Ui.T("integrations.scheduleBtn");
        };

        var top3Btn = new Button
        {
            Content = "+ " + Ui.T("integrations.top3Btn"),
            Style = (Style)Application.Current.Resources["MonochromePillButton"],
            Padding = new Thickness(8, 3, 8, 3),
            MinHeight = 26,
            FontSize = 11
        };
        AutomationProperties.SetName(top3Btn, $"{Ui.T("integrations.top3Btn")}: {issue.Title}");
        top3Btn.Click += async (_, _) =>
        {
            top3Btn.IsEnabled = false;
            await onAddToTop3(issue);
            top3Btn.Content = "✓ " + Ui.T("integrations.top3Btn");
        };

        var actions = new StackPanel
        {
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center
        };
        actions.Children.Add(scheduleBtn);
        actions.Children.Add(top3Btn);

        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(leftCol);
        Grid.SetColumn(actions, 1);
        grid.Children.Add(actions);

        return new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 10, 12, 10),
            Background = Res("Surface1Brush"),
            BorderBrush = Res("StrokeSubtleBrush"),
            BorderThickness = new Thickness(1),
            Child = grid
        };
    }

    private static Border CreateProBadge() => new()
    {
        CornerRadius = new CornerRadius(999),
        Padding = new Thickness(7, 2, 7, 2),
        VerticalAlignment = VerticalAlignment.Center,
        Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0x22, 0xF5, 0x9E, 0x0B)),
        BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0x66, 0xF5, 0x9E, 0x0B)),
        BorderThickness = new Thickness(1),
        Child = new TextBlock
        {
            Text = "PRO",
            FontSize = 9.5,
            FontWeight = FontWeights.Bold,
            Foreground = Res("WarningBrush")
        }
    };

    private static Border StatPill(string text) => new()
    {
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(8, 3, 8, 3),
        Background = Res("Surface1Brush"),
        BorderBrush = Res("StrokeSubtleBrush"),
        BorderThickness = new Thickness(1),
        Child = new TextBlock
        {
            Text = text,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = Res("TextSecondaryBrush")
        }
    };

    private static Brush Res(string key) => (Brush)Application.Current.Resources[key];
}
