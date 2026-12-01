using HabitGrid.Core.Domain;
using HabitGrid.Presentation.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI.Core;

namespace HabitGrid.WinUI.Controls.Studio;

/// <summary>
/// Shared helper for inline Matrix Cell Notes across <see cref="Pages.Habits.HabitsMatrixView"/>
/// and the 7-day Mini-Matrix on <see cref="Pages.TodayPage"/>:
/// renders the subtle note badge dot, tooltip preview, Right-click / Ctrl+Click flyout, and persists <see cref="DayLog.Note"/>.
/// </summary>
public static class MatrixCellNoteFlyout
{
    public static async Task<Dictionary<(Guid HabitId, DateOnly Day), string>> LoadNotesMapAsync(
        IDayLogRepository logs,
        IReadOnlyCollection<Guid> habitIds,
        CancellationToken ct = default)
    {
        var map = new Dictionary<(Guid HabitId, DateOnly Day), string>();
        if (habitIds.Count == 0)
        {
            return map;
        }

        var allByHabit = await logs.GetAllForHabitsAsync(habitIds, ct);
        foreach (var (habitId, entries) in allByHabit)
        {
            foreach (var entry in entries)
            {
                if (!string.IsNullOrWhiteSpace(entry.Note))
                {
                    map[(habitId, entry.Day)] = entry.Note.Trim();
                }
            }
        }

        return map;
    }

    public static bool NotesEqual(
        IReadOnlyDictionary<(Guid HabitId, DateOnly Day), string> a,
        IReadOnlyDictionary<(Guid HabitId, DateOnly Day), string> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        foreach (var (k, v) in a)
        {
            if (!b.TryGetValue(k, out var bv) || !string.Equals(v, bv, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    public static UIElement? BuildCellContent(bool isSkipped, string? note, double cellSize)
    {
        var hasNote = !string.IsNullOrWhiteSpace(note);
        if (!isSkipped && !hasNote)
        {
            return null;
        }

        var host = new Grid
        {
            Width = cellSize,
            Height = cellSize
        };

        if (isSkipped)
        {
            host.Children.Add(new TextBlock
            {
                Text = "╱",
                FontSize = 11,
                Opacity = 0.65,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
        }

        if (hasNote)
        {
            var dotSize = cellSize >= 30 ? 7.0 : 5.5;
            host.Children.Add(new Border
            {
                Width = dotSize,
                Height = dotSize,
                CornerRadius = new CornerRadius(dotSize / 2),
                Background = Ui.Brush("#FBBF24"),
                BorderBrush = Ui.Brush("#0F172A"),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 2, 2, 0)
            });
        }

        return host;
    }

    public static void AttachCellInteractions(
        Button btn,
        Guid habitId,
        string habitDisplayName,
        DateOnly day,
        string? existingNote,
        Func<Task> onToggle,
        Func<Task> onNoteSaved)
    {
        var hasNote = !string.IsNullOrWhiteSpace(existingNote);
        var tip = hasNote
            ? $"{habitDisplayName} · {day:dd/MM}\n📝 {existingNote!.Trim()}"
            : $"{habitDisplayName} · {day:dd/MM}";
        ToolTipService.SetToolTip(btn, tip);
        AutomationProperties.SetName(btn, tip);

        var openNoteOnClick = false;
        btn.PointerPressed += (_, _) =>
        {
            openNoteOnClick = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
                .HasFlag(CoreVirtualKeyStates.Down);
        };

        btn.Click += async (_, _) =>
        {
            if (openNoteOnClick)
            {
                openNoteOnClick = false;
                ShowFlyout(btn, habitId, habitDisplayName, day, existingNote, onNoteSaved);
                return;
            }

            await onToggle();
        };

        btn.RightTapped += (_, e) =>
        {
            e.Handled = true;
            ShowFlyout(btn, habitId, habitDisplayName, day, existingNote, onNoteSaved);
        };
    }

    public static void ShowFlyout(
        FrameworkElement anchor,
        Guid habitId,
        string habitDisplayName,
        DateOnly day,
        string? existingNote,
        Func<Task> onNoteSaved)
    {
        var hasNote = !string.IsNullOrWhiteSpace(existingNote);
        var flyout = new Flyout { Placement = FlyoutPlacementMode.Bottom };

        var header = new StackPanel { Spacing = 2 };
        header.Children.Add(new TextBlock
        {
            Text = Ui.T(hasNote ? "matrix.note.edit" : "matrix.note.add"),
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"]
        });
        header.Children.Add(new TextBlock
        {
            Text = $"{habitDisplayName} · {day:dd/MM/yyyy}",
            FontSize = 11.5,
            Foreground = (Brush)Application.Current.Resources["TextSecondaryBrush"]
        });

        var noteBox = new TextBox
        {
            Text = existingNote ?? string.Empty,
            PlaceholderText = Ui.T("matrix.note.placeholder"),
            MaxLength = DayLog.MaxNoteLength,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 76,
            MaxHeight = 140,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(10, 8, 10, 8)
        };
        AutomationProperties.SetName(noteBox, Ui.T("matrix.note.placeholder"));

        var inputShell = new Border
        {
            CornerRadius = new CornerRadius(10),
            Background = (Brush)Application.Current.Resources["Surface2Brush"],
            BorderBrush = (Brush)Application.Current.Resources["StrokeSubtleBrush"],
            BorderThickness = new Thickness(1),
            Child = noteBox
        };

        var clearBtn = new Button
        {
            Content = Ui.T("matrix.note.clear"),
            Style = (Style)Application.Current.Resources["MonochromePillButton"],
            IsEnabled = hasNote
        };
        AutomationProperties.SetName(clearBtn, Ui.T("matrix.note.clear"));

        var saveBtn = new Button
        {
            Content = Ui.T("matrix.note.save"),
            Style = (Style)Application.Current.Resources["LinearPrimaryButtonStyle"],
            Padding = new Thickness(14, 5, 14, 5),
            MinHeight = 30
        };
        AutomationProperties.SetName(saveBtn, Ui.T("matrix.note.save"));

        clearBtn.Click += async (_, _) =>
        {
            clearBtn.IsEnabled = false;
            saveBtn.IsEnabled = false;
            await SaveNoteAsync(App.Host.Get<IDayLogRepository>(), habitId, day, null);
            flyout.Hide();
            await onNoteSaved();
        };

        saveBtn.Click += async (_, _) =>
        {
            clearBtn.IsEnabled = false;
            saveBtn.IsEnabled = false;
            await SaveNoteAsync(App.Host.Get<IDayLogRepository>(), habitId, day, noteBox.Text);
            flyout.Hide();
            await onNoteSaved();
        };

        var buttons = new Grid { ColumnSpacing = 8 };
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        buttons.Children.Add(clearBtn);
        Grid.SetColumn(saveBtn, 2);
        buttons.Children.Add(saveBtn);

        var root = new StackPanel
        {
            Spacing = 10,
            Width = 280,
            Padding = new Thickness(2),
            Children = { header, inputShell, buttons }
        };

        flyout.Content = root;
        flyout.ShowAt(anchor);
    }

    public static async Task SaveNoteAsync(
        IDayLogRepository logs,
        Guid habitId,
        DateOnly day,
        string? noteText,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(logs);

        var trimmed = string.IsNullOrWhiteSpace(noteText) ? null : noteText.Trim();
        if (trimmed is { Length: > DayLog.MaxNoteLength })
        {
            trimmed = trimmed[..DayLog.MaxNoteLength];
        }

        var existing = await logs.GetAsync(habitId, day, ct);

        if (trimmed is null)
        {
            if (existing is null)
            {
                return;
            }

            var isOtherwiseBlank = existing.Value == 0
                                   && existing.NegativeValue == 0
                                   && existing.Mood is null
                                   && existing.Status is DayStatus.None or DayStatus.Done
                                   && (existing.CompletedSubstepIds is null or { Count: 0 });
            if (isOtherwiseBlank)
            {
                await logs.DeleteAsync(habitId, day, ct);
            }
            else
            {
                await logs.UpsertAsync(existing with { Note = null, UpdatedAt = DateTime.UtcNow }, ct);
            }
        }
        else if (existing is not null)
        {
            await logs.UpsertAsync(existing with { Note = trimmed, UpdatedAt = DateTime.UtcNow }, ct);
        }
        else
        {
            await logs.UpsertAsync(new DayLog
            {
                HabitId = habitId,
                Day = day,
                Value = 0,
                Status = DayStatus.None,
                Note = trimmed,
                UpdatedAt = DateTime.UtcNow
            }, ct);
        }

        App.Host.Services.GetService<RollingLogCache>()?.Invalidate();
    }
}
