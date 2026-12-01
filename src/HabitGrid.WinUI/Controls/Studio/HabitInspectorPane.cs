using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Substeps;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HabitGrid.WinUI.Controls.Studio;

/// <summary>
/// Contextual Inspector v5.0 (cột phải 340px hoặc Drawer khi cửa sổ hẹp):
/// Khi chọn một thói quen, hiển thị Sub-steps checklist (tick/thêm trực tiếp), tiến độ Evolving Phase,
/// Momentum vs Streak, mini lịch 14 ngày check-in bù, và ghi chú nhanh trong ngày.
/// </summary>
public sealed class HabitInspectorPane : UserControl
{
    private readonly StackPanel _root = new() { Spacing = 14, Padding = new Thickness(16, 12, 16, 28) };
    private HabitTodayItem? _item;

    public HabitInspectorPane()
    {
        Content = new ScrollViewer
        {
            Content = _root,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
    }

    public event EventHandler? CloseRequested;

    public void Bind(HabitTodayItem? item)
    {
        _item = item;
        Rebuild();
    }

    private void Rebuild()
    {
        _root.Children.Clear();
        if (_item is not { } item)
        {
            return;
        }

        var vm = App.Host.Get<TodayViewModel>();
        var privacy = App.Host.Get<PrivacyLockService>();
        var entitlements = App.Host.Get<IEntitlements>();

        // 1. Header
        var header = new Grid { ColumnSpacing = 8 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        header.Children.Add(new Border
        {
            Width = 38,
            Height = 38,
            CornerRadius = new CornerRadius(12),
            Background = Ui.SoftBrush(item.ColorHue),
            Child = new TextBlock
            {
                Text = Ui.IconText(item.Icon),
                FontSize = 20,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        });

        var nameStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        nameStack.Children.Add(new TextBlock
        {
            Text = privacy.FormatHabitName(item.Name, item.IsDiscreet),
            FontFamily = (FontFamily)Application.Current.Resources["DisplayBoldFont"],
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            FontSize = 16,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        nameStack.Children.Add(new TextBlock
        {
            Text = Ui.T("studio.inspector.title"),
            FontSize = 11.5,
            Foreground = (Brush)Application.Current.Resources["TextMutedBrush"]
        });
        Grid.SetColumn(nameStack, 1);
        header.Children.Add(nameStack);

        var closeBtn = new Button
        {
            Content = "✕",
            Width = 30,
            Height = 30,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(15),
            Background = (Brush)Application.Current.Resources["CardIdleBrush"],
            BorderThickness = new Thickness(0)
        };
        closeBtn.Click += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);
        Grid.SetColumn(closeBtn, 2);
        header.Children.Add(closeBtn);
        _root.Children.Add(header);

        // 2. Momentum vs Streak Summary Card
        var metricsCard = Card();
        var metricsGrid = new Grid { ColumnSpacing = 12 };
        metricsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        metricsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        metricsGrid.Children.Add(MetricBlock("⚡ " + Ui.T("studio.momentum.label"), $"{item.MomentumScore}/100"));
        var streakBlock = MetricBlock("🔥 " + Ui.T("habits.sort.streak"), Ui.StreakText(item.Streak, item.StreakUnit));
        Grid.SetColumn(streakBlock, 1);
        metricsGrid.Children.Add(streakBlock);
        metricsCard.Child = metricsGrid;
        _root.Children.Add(metricsCard);

        // 3. Evolving Phase (if configured)
        if (item.PhaseEvaluation is { CurrentPhase: { } cp } phase)
        {
            var phaseCard = Card();
            var ps = new StackPanel { Spacing = 6 };
            ps.Children.Add(new TextBlock
            {
                Text = $"🚀 {Ui.T("phases.title")}: {cp.Label}",
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                FontSize = 13
            });
            ps.Children.Add(new TextBlock
            {
                Text = $"{phase.EffectiveTarget} {phase.EffectiveUnit ?? ""}".Trim() +
                       $" · {phase.CompletedDaysInPhase}/{phase.RequiredDaysInPhase}d",
                FontSize = 12,
                Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"]
            });
            var bar = new ProgressBar
            {
                Minimum = 0,
                Maximum = Math.Max(1, phase.RequiredDaysInPhase),
                Value = Math.Min(phase.CompletedDaysInPhase, phase.RequiredDaysInPhase)
            };
            ps.Children.Add(bar);
            phaseCard.Child = ps;
            _root.Children.Add(phaseCard);
        }

        // 4. Sub-steps Checklist (toggle & inline add)
        var subCard = Card();
        var subStack = new StackPanel { Spacing = 8 };
        subStack.Children.Add(new TextBlock
        {
            Text = $"☑ {Ui.T("substeps.title")} ({item.SubstepProgress?.CompletedCount ?? 0}/{item.Habit.Substeps.Count})",
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            FontSize = 13
        });

        var doneIds = item.CompletedSubstepIds.ToHashSet();
        foreach (var step in item.Habit.Substeps.OrderBy(s => s.SortOrder))
        {
            var cb = new CheckBox
            {
                Content = step.Title,
                IsChecked = doneIds.Contains(step.Id),
                MinWidth = 0
            };
            var stepId = step.Id;
            cb.Click += async (_, _) =>
            {
                await vm.ToggleSubstepAsync(item, stepId);
                Rebuild();
            };
            subStack.Children.Add(cb);
        }

        if (item.Habit.Substeps.Count < entitlements.MaxSubstepsPerHabit)
        {
            var addRow = new Grid { ColumnSpacing = 6 };
            addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var input = new TextBox { PlaceholderText = Ui.T("substeps.addPlaceholder") };
            var addBtn = new Button { Content = "+", CornerRadius = new CornerRadius(10) };
            addBtn.Click += async (_, _) =>
            {
                var title = input.Text.Trim();
                if (string.IsNullOrEmpty(title)) return;
                var repo = App.Host.Get<IHabitRepository>();
                var fresh = await repo.GetByIdAsync(item.Id);
                if (fresh is null) return;
                fresh.Substeps.Add(new HabitSubstep(Guid.CreateVersion7(), title, fresh.Substeps.Count));
                await repo.UpdateAsync(fresh);
                await vm.LoadAsync();
                _item = vm.Groups.SelectMany(g => g.Items).FirstOrDefault(i => i.Id == item.Id) ?? _item;
                Rebuild();
            };
            addRow.Children.Add(input);
            Grid.SetColumn(addBtn, 1);
            addRow.Children.Add(addBtn);
            subStack.Children.Add(addRow);
        }

        subCard.Child = subStack;
        _root.Children.Add(subCard);

        // 5. Mini 7-day Backfill Grid
        var backfillCard = Card();
        var bfStack = new StackPanel { Spacing = 8 };
        bfStack.Children.Add(new TextBlock
        {
            Text = "📅 " + Ui.T("studio.inspector.backfill"),
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            FontSize = 13
        });

        var dayGrid = new Grid { ColumnSpacing = 4 };
        var today = vm.SelectedDay != default ? vm.SelectedDay : DateOnly.FromDateTime(DateTime.Today);
        var statuses = item.LastSevenDays;
        for (var i = 0; i < 7; i++)
        {
            dayGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var day = today.AddDays(-(6 - i));
            var st = i < statuses.Count ? statuses[i] : DayStatus.None;
            var btn = new Button
            {
                Content = day.Day.ToString(),
                FontSize = 11,
                Padding = new Thickness(0),
                Height = 30,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                CornerRadius = new CornerRadius(8),
                Background = st == DayStatus.Done
                    ? Ui.Brush(item.ColorHue)
                    : (Brush)Application.Current.Resources["HeatEmptyBrush"],
                Foreground = st == DayStatus.Done
                    ? Ui.Brush("#FFFFFF")
                    : (Brush)Application.Current.Resources["TextSecondaryBrush"],
                BorderThickness = new Thickness(0)
            };
            var targetDay = day;
            btn.Click += async (_, _) =>
            {
                await App.Host.Get<CheckInOrchestrator>().ToggleAsync(item.Id, targetDay);
                await vm.LoadAsync();
                _item = vm.Groups.SelectMany(g => g.Items).FirstOrDefault(x => x.Id == item.Id) ?? _item;
                Rebuild();
            };
            Grid.SetColumn(btn, i);
            dayGrid.Children.Add(btn);
        }
        bfStack.Children.Add(dayGrid);
        backfillCard.Child = bfStack;
        _root.Children.Add(backfillCard);

        // 6. Quick Note
        var noteCard = Card();
        var noteStack = new StackPanel { Spacing = 8 };
        noteStack.Children.Add(new TextBlock
        {
            Text = "📝 " + Ui.T("today.menu.note"),
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            FontSize = 13
        });

        var noteBox = new TextBox
        {
            Text = item.TodayNote ?? string.Empty,
            PlaceholderText = Ui.T("today.note.placeholder"),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 64
        };
        var saveNoteBtn = new Button
        {
            Content = Ui.T("common.save"),
            HorizontalAlignment = HorizontalAlignment.Right,
            CornerRadius = new CornerRadius(10)
        };
        saveNoteBtn.Click += async (_, _) =>
        {
            var logsRepo = App.Host.Get<IDayLogRepository>();
            var existing = await logsRepo.GetAsync(item.Id, today);
            var updated = existing is not null
                ? existing with { Note = noteBox.Text.Trim(), UpdatedAt = DateTime.UtcNow }
                : new DayLog { HabitId = item.Id, Day = today, Note = noteBox.Text.Trim(), UpdatedAt = DateTime.UtcNow };
            await logsRepo.UpsertAsync(updated);
            await vm.LoadAsync();
        };
        noteStack.Children.Add(noteBox);
        noteStack.Children.Add(saveNoteBtn);
        noteCard.Child = noteStack;
        _root.Children.Add(noteCard);
    }

    private static Border Card() => new()
    {
        CornerRadius = new CornerRadius(16),
        Padding = new Thickness(14, 12, 14, 12),
        Background = (Brush)Application.Current.Resources["CardSurfaceBrush"],
        BorderBrush = (Brush)Application.Current.Resources["StrokeSubtleBrush"],
        BorderThickness = new Thickness(1)
    };

    private static StackPanel MetricBlock(string label, string value) => new()
    {
        Spacing = 2,
        Children =
        {
            new TextBlock
            {
                Text = label,
                FontSize = 11.5,
                Foreground = (Brush)Application.Current.Resources["TextMutedBrush"]
            },
            new TextBlock
            {
                Text = value,
                FontSize = 18,
                FontFamily = (FontFamily)Application.Current.Resources["DisplayBoldFont"],
                FontWeight = Microsoft.UI.Text.FontWeights.Bold
            }
        }
    };
}
