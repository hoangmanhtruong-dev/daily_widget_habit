using System.Numerics;
using HabitGrid.Core.Domain.Monetization;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Controls.Studio;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace HabitGrid.WinUI.Plus;

/// <summary>
/// Paywall Plus (02-UX-SCREENS §12) — Graphite Teal Liquid Glass Sheet (#354666 glass, #263753 plan tiles,
/// #94F5D3 CTA + #0B1722 dark ink). Preserves all Store, Trial, Legacy Promo, Restore, and Buy invariants.
/// </summary>
public static class PaywallDialog
{
    private static bool _open;

    /// <summary>Trả về true nếu sau khi đóng người dùng đang có Plus.</summary>
    public static async Task<bool> ShowAsync(XamlRoot root, PaywallSource source, int? themeUnlockLevel = null)
    {
        if (_open)
        {
            return App.Host.Get<PlusService>().Status.IsPlus;
        }

        _open = true;
        var callerFocused = FocusManager.GetFocusedElement(root) as Control;

        try
        {
            var vm = new PaywallViewModel(App.Host.Get<PlusService>(), source, Ui.Loc.Language);
            await vm.LoadAsync();

            var statusBanner = SharedStates.StatusBanner(StatusKind.Info, string.Empty);
            statusBanner.Visibility = Visibility.Collapsed;

            var viewportWidth = root.Size.Width > 0 ? root.Size.Width : 1200;
            var viewportHeight = root.Size.Height > 0 ? root.Size.Height : 760;
            var sheetWidth = Math.Clamp(viewportWidth - 48, 480, 768);
            var isCompact = sheetWidth < 640;

            var panel = new StackPanel { Spacing = 14 };

            var dialog = new ContentDialog
            {
                XamlRoot = root,
                Padding = new Thickness(0),
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(22)
            };
            dialog.Resources["ContentDialogPadding"] = new Thickness(0);
            dialog.Resources["ContentDialogMaxWidth"] = 820.0;
            dialog.Resources["ContentDialogMinWidth"] = 460.0;
            dialog.Resources["ContentDialogBorderWidth"] = new Thickness(0);
            dialog.Resources["SmokeFillColor"] = Windows.UI.Color.FromArgb(128, 11, 23, 34);
            dialog.Resources["ContentDialogSmokeLayerBackground"] = new SolidColorBrush(Windows.UI.Color.FromArgb(128, 11, 23, 34));

            // Top bar: Graphite Teal PRO header + close button
            var headerGrid = new Grid { ColumnSpacing = 12, Padding = new Thickness(22, 18, 16, 14) };
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var mark = new Border
            {
                Width = 42,
                Height = 42,
                CornerRadius = new CornerRadius(13),
                Background = ResBrush("AccentTintBrush"),
                BorderBrush = ResBrush("BorderActiveBrush"),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = "✦",
                    FontSize = 20,
                    Foreground = ResBrush("AccentBrandBrush"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            headerGrid.Children.Add(mark);

            var titles = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            titles.Children.Add(new TextBlock
            {
                Text = Ui.T("plus.name"),
                Style = ResStyle("TitleDisplayTextStyle"),
                FontSize = 22,
                LineHeight = 28
            });
            titles.Children.Add(new TextBlock
            {
                Text = Ui.T("plus.tagline"),
                Style = ResStyle("BodySecondaryTextStyle"),
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap
            });
            Grid.SetColumn(titles, 1);
            headerGrid.Children.Add(titles);

            var closeX = new Button
            {
                Width = 30,
                Height = 30,
                MinWidth = 30,
                MinHeight = 30,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Top,
                Content = new FontIcon
                {
                    Glyph = "\uE711",
                    FontSize = 11,
                    Foreground = ResBrush("TextMutedBrush")
                }
            };
            AutomationProperties.SetName(closeX, Ui.T("plus.close"));
            closeX.Click += (_, _) => dialog.Hide();
            Grid.SetColumn(closeX, 2);
            headerGrid.Children.Add(closeX);

            var reason = source switch
            {
                PaywallSource.HabitLimit => Ui.T("plus.reason.limit"),
                PaywallSource.Theme => Ui.Loc.Format("plus.reason.theme", themeUnlockLevel ?? 10),
                _ => null
            };

            var plus = App.Host.Get<PlusService>();

            if (plus.Status.Tier == PlusTier.Promo)
            {
                panel.Children.Add(SharedStates.StatusBanner(
                    StatusKind.Success,
                    Ui.Loc.Format("plus.promo.active", plus.PromoDaysLeft)));
            }

            if (reason is not null)
            {
                panel.Children.Add(SharedStates.StatusBanner(StatusKind.Info, reason));
            }

            // 6 Bento benefit cards
            var groups = new (string Emoji, string Title, string[] Keys)[]
            {
                ("♾️", "plus.group.unlimited", ["plus.benefit.habits", "plus.benefit.routineTimer"]),
                ("📊", "plus.group.insights", ["plus.benefit.insights", "plus.benefit.advanced", "plus.benefit.wrapped"]),
                ("🎩", "plus.group.mochi", ["plus.benefit.accessories", "plus.benefit.themes", "plus.benefit.accent"]),
                ("☁️", "plus.group.backup", ["plus.benefit.backup", "plus.benefit.freeze"]),
                ("🧩", "plus.group.widgets", ["plus.benefit.widgets", "plus.benefit.momentWidget"]),
                ("🎞", "plus.group.share", ["plus.benefit.share", "plus.benefit.moments"])
            };
            var benefits = new Grid { ColumnSpacing = 10, RowSpacing = 10 };
            var benefitCols = isCompact ? 2 : 3;
            for (var c = 0; c < benefitCols; c++)
            {
                benefits.ColumnDefinitions.Add(new ColumnDefinition());
            }

            var benefitRows = (int)Math.Ceiling(groups.Length / (double)benefitCols);
            for (var r = 0; r < benefitRows; r++)
            {
                benefits.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            for (var i = 0; i < groups.Length; i++)
            {
                var (emoji, title, keys) = groups[i];
                var tile = new StackPanel { Spacing = 4 };
                tile.Children.Add(new TextBlock { Text = emoji, FontSize = 20 });
                tile.Children.Add(new TextBlock
                {
                    Text = Ui.T(title),
                    Style = ResStyle("CardTitleTextStyle"),
                    FontSize = 14,
                    TextWrapping = TextWrapping.Wrap,
                    TextTrimming = TextTrimming.None
                });

                foreach (var key in keys)
                {
                    tile.Children.Add(new TextBlock
                    {
                        Text = Ui.T(key),
                        Style = ResStyle("BodySecondaryTextStyle"),
                        FontSize = 12,
                        LineHeight = 17,
                        TextWrapping = TextWrapping.Wrap
                    });
                }

                var border = new Border
                {
                    Background = ResBrush("Surface1Brush"),
                    BorderBrush = ResBrush("StrokeSubtleBrush"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(14),
                    Padding = new Thickness(13, 11, 13, 11),
                    Child = tile
                };
                AutomationProperties.SetName(border, Ui.T(title) + ": " + string.Join(". ", keys.Select(Ui.T)));
                Grid.SetColumn(border, i % benefitCols);
                Grid.SetRow(border, i / benefitCols);
                benefits.Children.Add(border);
            }

            panel.Children.Add(benefits);

            // Free vs Studio PRO comparison table (#263753 card)
            var compareCard = new Border
            {
                Background = ResBrush("Surface1Brush"),
                BorderBrush = ResBrush("StrokeSubtleBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(14, 12, 14, 12)
            };
            var compareStack = new StackPanel { Spacing = 6 };
            compareStack.Children.Add(BuildCompareRow(Ui.T("plus.compare.feature"), Ui.T("plus.compare.free"), Ui.T("plus.compare.pro"), isHeader: true));
            compareStack.Children.Add(BuildCompareRow(Ui.T("plus.compare.habits"), Ui.T("plus.compare.habits.free"), Ui.T("plus.compare.habits.pro")));
            compareStack.Children.Add(BuildCompareRow(Ui.T("planner.title"), Ui.T("plus.compare.planner.free"), Ui.T("plus.compare.planner.pro")));
            compareStack.Children.Add(BuildCompareRow(Ui.T("plus.compare.widgets"), Ui.T("plus.compare.widgets.free"), Ui.T("plus.compare.widgets.pro")));
            compareStack.Children.Add(BuildCompareRow(Ui.T("plus.compare.focus"), Ui.T("plus.compare.focus.free"), Ui.T("plus.compare.focus.pro")));
            compareStack.Children.Add(BuildCompareRow(Ui.T("protocols.title"), Ui.T("plus.compare.protocols.free"), Ui.T("plus.compare.protocols.pro")));
            compareStack.Children.Add(BuildCompareRow(Ui.T("plus.compare.ai"), Ui.T("plus.compare.ai.free"), Ui.T("plus.compare.ai.pro")));
            compareCard.Child = compareStack;
            panel.Children.Add(compareCard);

            panel.Children.Add(new TextBlock
            {
                Text = "✦  " + Ui.T("plus.benefit.support"),
                Style = ResStyle("BodySecondaryTextStyle"),
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap
            });

            // Footer buttons declared before BuildPlanCard so buy can update close button text
            var restoreBtn = new Button
            {
                Content = Ui.T("plus.restore"),
                Style = ResStyle("MacSecondaryButtonStyle"),
                MinHeight = 34,
                Padding = new Thickness(14, 6, 14, 6)
            };
            AutomationProperties.SetName(restoreBtn, Ui.T("plus.restore"));

            var closeBtn = new Button
            {
                Content = Ui.T("plus.close"),
                Style = ResStyle("MacSecondaryButtonStyle"),
                MinHeight = 34,
                Padding = new Thickness(16, 6, 16, 6)
            };
            AutomationProperties.SetName(closeBtn, Ui.T("plus.close"));
            closeBtn.Click += (_, _) => dialog.Hide();

            // 3 Plan cards (#263753 tiles, #94F5D3 Teal CTA + #0B1722 ink)
            var plans = new Grid { ColumnSpacing = 10, RowSpacing = 10 };
            if (isCompact)
            {
                plans.ColumnDefinitions.Add(new ColumnDefinition());
                for (var i = 0; i < vm.Plans.Count; i++)
                {
                    plans.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    var card = BuildPlanCard(vm, vm.Plans[i], closeBtn, statusBanner);
                    Grid.SetRow(card, i);
                    plans.Children.Add(card);
                }
            }
            else
            {
                for (var i = 0; i < vm.Plans.Count; i++)
                {
                    plans.ColumnDefinitions.Add(new ColumnDefinition());
                    var card = BuildPlanCard(vm, vm.Plans[i], closeBtn, statusBanner);
                    Grid.SetColumn(card, i);
                    plans.Children.Add(card);
                }
            }

            panel.Children.Add(plans);

            if (!vm.StoreAvailable)
            {
                panel.Children.Add(SharedStates.StatusBanner(StatusKind.Info, Ui.T("plus.nostore")));
            }
            else if (!vm.HasStoreProducts)
            {
                panel.Children.Add(SharedStates.StatusBanner(StatusKind.Info, Ui.T("plus.soon")));
            }
            else if (vm.PricesAreReference)
            {
                panel.Children.Add(new TextBlock
                {
                    Text = Ui.T("plus.reference"),
                    TextWrapping = TextWrapping.Wrap,
                    Style = ResStyle("BodySecondaryTextStyle"),
                    FontSize = 12
                });
            }

            panel.Children.Add(statusBanner);
            panel.Children.Add(new TextBlock
            {
                Text = Ui.T("plus.terms"),
                TextWrapping = TextWrapping.Wrap,
                FontSize = 11.5,
                LineHeight = 16,
                Foreground = ResBrush("TextMutedBrush")
            });

            restoreBtn.Click += async (_, _) =>
            {
                restoreBtn.IsEnabled = false;
                SharedStates.UpdateStatusBanner(statusBanner, StatusKind.Loading, Ui.T("plus.restore") + "…");
                statusBanner.Visibility = Visibility.Visible;

                try
                {
                    var ok = await vm.RestoreAsync();
                    ShowStatus(statusBanner, vm.MessageKey, ok);
                }
                finally
                {
                    restoreBtn.IsEnabled = true;
                }
            };

            var scrollBody = new ScrollViewer
            {
                Content = panel,
                Padding = new Thickness(22, 4, 22, 16),
                MaxHeight = Math.Clamp(viewportHeight - 210, 260, 560),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollMode = ScrollMode.Disabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };

            var footerActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                HorizontalAlignment = HorizontalAlignment.Right,
                Children = { restoreBtn, closeBtn }
            };

            var footerBar = new Border
            {
                BorderBrush = ResBrush("StrokeSubtleBrush"),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF)),
                CornerRadius = new CornerRadius(0, 0, 22, 22),
                Padding = new Thickness(22, 12, 22, 12),
                Child = footerActions
            };

            var sheetLayout = new Grid();
            sheetLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            sheetLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            sheetLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            sheetLayout.Children.Add(headerGrid);
            Grid.SetRow(scrollBody, 1);
            sheetLayout.Children.Add(scrollBody);
            Grid.SetRow(footerBar, 2);
            sheetLayout.Children.Add(footerBar);

            var sheet = new Border
            {
                Width = sheetWidth,
                CornerRadius = new CornerRadius(22),
                Background = ResBrush("DockGlassBrush"),
                BorderBrush = ResBrush("GlassRimBrush"),
                BorderThickness = new Thickness(1),
                Translation = new Vector3(0, 0, 24),
                Shadow = new ThemeShadow(),
                Child = sheetLayout
            };

            dialog.Content = sheet;
            dialog.Opened += (_, _) => closeBtn.DispatcherQueue?.TryEnqueue(() => closeBtn.Focus(FocusState.Programmatic));

            await dialog.ShowAsync();
            return vm.IsPlus;
        }
        finally
        {
            _open = false;
            if (callerFocused is { IsLoaded: true } && callerFocused.XamlRoot == root)
            {
                callerFocused.DispatcherQueue?.TryEnqueue(() => callerFocused.Focus(FocusState.Programmatic));
            }
        }
    }

    private static Border BuildPlanCard(PaywallViewModel vm, PaywallPlan plan, Button closeBtn, Border statusBanner)
    {
        var (nameKey, periodKey) = plan.Plan switch
        {
            PlusPlan.Monthly => ("plus.plan.monthly", "plus.per.month"),
            PlusPlan.Yearly => ("plus.plan.yearly", "plus.per.year"),
            _ => ("plus.plan.lifetime", "plus.once")
        };

        var stack = new StackPanel { Spacing = 5 };
        var titleRow = new Grid { ColumnSpacing = 6 };
        titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        titleRow.Children.Add(new TextBlock
        {
            Text = Ui.T(nameKey),
            Style = ResStyle("CardTitleTextStyle"),
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.None,
            VerticalAlignment = VerticalAlignment.Center
        });

        if (plan.IsBestValue)
        {
            var bestBadge = new Border
            {
                CornerRadius = new CornerRadius(999),
                Padding = new Thickness(7, 2, 7, 2),
                Background = ResBrush("AccentBrandBrush"),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = "BEST",
                    FontSize = 9.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = ResBrush("OnAccentBrush")
                }
            };
            Grid.SetColumn(bestBadge, 1);
            titleRow.Children.Add(bestBadge);
        }

        stack.Children.Add(titleRow);
        stack.Children.Add(new TextBlock
        {
            Text = plan.Price,
            FontFamily = ResFont("UiVariableFont"),
            FontSize = 22,
            FontWeight = FontWeights.Bold,
            Foreground = ResBrush("TextPrimaryBrush"),
            TextWrapping = TextWrapping.Wrap
        });
        stack.Children.Add(new TextBlock
        {
            Text = Ui.T(periodKey),
            Style = ResStyle("BodySecondaryTextStyle"),
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 18
        });

        if (plan.SavePercent is { } save)
        {
            stack.Children.Add(new TextBlock
            {
                Text = Ui.Loc.Format("plus.save", save),
                Foreground = ResBrush("SuccessBrush"),
                FontWeight = FontWeights.SemiBold,
                FontSize = 12
            });
        }

        if (plan.HasTrial)
        {
            // Ghi đúng số ngày dùng thử của từng gói theo Store (Tháng 7 ngày, Năm 30 ngày); không rõ thì chỉ ghi "có dùng thử".
            var trialText = plan.TrialDays is { } days ? Ui.Loc.Format("plus.trial.days", days) : Ui.T("plus.trial");
            stack.Children.Add(new TextBlock
            {
                Text = trialText,
                Foreground = ResBrush("AccentBrandBrush"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            });
        }

        var buy = new Button
        {
            // Keep TextBlock.Text == Ui.T("plus.buy") for SmokeRunner & high-contrast dark ink (#0B1722) on #94F5D3 Teal CTA.
            Content = new TextBlock
            {
                Text = Ui.T("plus.buy"),
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Foreground = ResBrush("OnAccentBrush")
            },
            Style = ResStyle("PrimaryCtaStyle"),
            Padding = new Thickness(12, 9, 12, 9),
            MinHeight = 38,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 6, 0, 0),
            IsEnabled = vm.CanBuy
        };
        AutomationProperties.SetName(buy, $"{Ui.T("plus.buy")}: {Ui.T(nameKey)}, {plan.Price}");

        // Nút Mua: đường DUY NHẤT trong giao diện gọi mua hàng (có test quét mã nguồn).
        buy.Click += async (_, _) =>
        {
            buy.IsEnabled = false;
            var hwnd = App.MainWindowInstance is { } window ? WinRT.Interop.WindowNative.GetWindowHandle(window) : IntPtr.Zero;
            var outcome = await vm.BuyAsync(plan.Plan, hwnd);
            ShowStatus(statusBanner, vm.MessageKey, outcome is PurchaseOutcome.Succeeded or PurchaseOutcome.AlreadyOwned);

            if (outcome is PurchaseOutcome.Succeeded or PurchaseOutcome.AlreadyOwned)
            {
                closeBtn.Content = Ui.T("celebrate.close");
                AutomationProperties.SetName(closeBtn, Ui.T("celebrate.close"));
            }
            else
            {
                buy.IsEnabled = vm.CanBuy;
            }
        };

        var cardGrid = new Grid { RowSpacing = 12 };
        cardGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        cardGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(stack, 0);
        Grid.SetRow(buy, 1);
        cardGrid.Children.Add(stack);
        cardGrid.Children.Add(buy);

        return new Border
        {
            Background = ResBrush("Surface1Brush"),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(14),
            VerticalAlignment = VerticalAlignment.Stretch,
            Child = cardGrid,
            BorderBrush = plan.IsBestValue ? ResBrush("AccentBrandBrush") : ResBrush("StrokeSubtleBrush"),
            BorderThickness = new Thickness(plan.IsBestValue ? 2 : 1)
        };
    }

    private static void ShowStatus(Border banner, string? key, bool isSuccess)
    {
        if (key is null)
        {
            banner.Visibility = Visibility.Collapsed;
            return;
        }

        var kind = key switch
        {
            "plus.msg.thanks" or "plus.msg.restored" => StatusKind.Success,
            "plus.msg.network" or "plus.msg.nostore" or "plus.msg.failed" => StatusKind.Error,
            _ => isSuccess ? StatusKind.Success : StatusKind.Info
        };
        SharedStates.UpdateStatusBanner(banner, kind, Ui.T(key));
        banner.Visibility = Visibility.Visible;
    }

    private static Grid BuildCompareRow(string feature, string freeVal, string proVal, bool isHeader = false)
    {
        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });

        var weight = isHeader ? FontWeights.Bold : FontWeights.Normal;
        var fontSize = isHeader ? 11.5 : 12.5;
        var muted = ResBrush("TextSecondaryBrush");
        var primary = ResBrush("TextPrimaryBrush");
        var accent = ResBrush("AccentBrandBrush");

        row.Children.Add(new TextBlock { Text = feature, FontSize = fontSize, FontWeight = weight, Foreground = isHeader ? muted : primary, TextWrapping = TextWrapping.Wrap });
        var f = new TextBlock { Text = freeVal, FontSize = fontSize, FontWeight = weight, Foreground = muted, HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        var p = new TextBlock { Text = proVal, FontSize = fontSize, FontWeight = FontWeights.SemiBold, Foreground = accent, HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        Grid.SetColumn(f, 1);
        Grid.SetColumn(p, 2);
        row.Children.Add(f);
        row.Children.Add(p);
        return row;
    }

    private static Brush ResBrush(string key) => (Brush)Application.Current.Resources[key];
    private static Style ResStyle(string key) => (Style)Application.Current.Resources[key];
    private static FontFamily ResFont(string key) => (FontFamily)Application.Current.Resources[key];
}

/// <summary>Hộp chọn thói quen tiếp tục chạy sau khi hạ cấp (SPEC-V2-10 §5). Không xóa dữ liệu nào.</summary>
public static class ChooseRunningDialog
{
    public static async Task ShowAsync(XamlRoot root)
    {
        var callerFocused = FocusManager.GetFocusedElement(root) as Control;
        var plus = App.Host.Get<PlusService>();
        var limit = App.Host.Get<HabitGrid.Core.Domain.IEntitlements>().MaxActiveHabits;
        var allowance = await plus.GetAllowanceAsync();
        var habits = (await App.Host.Get<HabitGrid.Core.Domain.IHabitRepository>().GetAllActiveAsync())
            .OrderBy(h => h.SortKey, StringComparer.Ordinal)
            .ToList();

        var count = new TextBlock();
        var boxes = new List<(CheckBox Box, Guid Id)>();
        var list = new StackPanel { Spacing = 2 };

        void Update()
        {
            var selected = boxes.Count(b => b.Box.IsChecked == true);
            count.Text = Ui.Loc.Format("plan.choose.count", selected, limit);

            foreach (var (box, _) in boxes)
            {
                box.IsEnabled = box.IsChecked == true || selected < limit;
            }
        }

        foreach (var habit in habits)
        {
            var box = new CheckBox
            {
                Content = $"{Ui.IconText(habit.Icon.Value)}  {habit.Name}",
                IsChecked = allowance.Running.Contains(habit.Id)
            };
            AutomationProperties.SetName(box, habit.Name);
            box.Click += (_, _) => Update();
            boxes.Add((box, habit.Id));
            list.Children.Add(box);
        }

        var panel = new StackPanel { Spacing = 10, MaxWidth = 480 };
        panel.Children.Add(new TextBlock { Text = Ui.Loc.Format("plan.choose.body", limit), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(count);
        panel.Children.Add(new ScrollViewer { Content = list, MaxHeight = 360 });
        Update();

        var dialog = StudioDialogs.ApplyTheme(new ContentDialog
        {
            XamlRoot = root,
            Title = Ui.Loc.Format("plan.choose.title", limit),
            Content = panel,
            PrimaryButtonText = Ui.T("plan.choose.save"),
            CloseButtonText = Ui.T("plus.close"),
            DefaultButton = ContentDialogButton.Primary
        });

        try
        {
            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                await plus.ChooseRunningAsync(boxes.Where(b => b.Box.IsChecked == true).Select(b => b.Id));
            }
        }
        finally
        {
            if (callerFocused is { IsLoaded: true } && callerFocused.XamlRoot == root)
            {
                callerFocused.DispatcherQueue?.TryEnqueue(() => callerFocused.Focus(FocusState.Programmatic));
            }
        }
    }
}
