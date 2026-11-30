using System.Globalization;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Services;
using HabitGrid.Presentation.Templates;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Controls;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace HabitGrid.WinUI.Pages.Onboarding;

/// <summary>
/// Khung xem trước trực tiếp (cột phải ~55% trên cửa sổ rộng, thu gọn ở cửa sổ hẹp):
/// gồm phòng Buddy, bảng ma trận 7 ngày kiểu everyday.app (chạm thử ô Hôm nay) và thanh preview Desktop Widget.
/// </summary>
public sealed class OnboardingPreviewPane : UserControl
{
    private sealed record PreviewRow(string Glyph, string Name, string ColorHex, OnboardingSchedulePreset SchedulePreset, bool IsSample);

    private static readonly (string TemplateId, string FallbackGlyph, string FallbackName)[] SampleSeeds =
    [
        ("study.read", "\uE736", "Read a book"),
        ("health.water", "\uE95E", "Drink water"),
        ("mind.meditate", "\uE706", "Meditate")
    ];

    private static readonly bool[][] SampleHistoryPattern =
    [
        [true, true, false, true, true, true],
        [true, false, true, true, false, true],
        [false, true, true, true, true, false]
    ];

    private readonly OnboardingViewModel _vm;
    private readonly Grid _outer = new();
    private readonly StackPanel _stack = new() { Spacing = 14 };
    private readonly TextBlock _paneHeader;
    private readonly Grid _buddyRoomHost = new();
    private readonly Border _gridCard;
    private readonly StackPanel _gridCardContent = new() { Spacing = 12 };
    private readonly Border _widgetCard;
    private readonly Grid _widgetCardContent = new() { ColumnSpacing = 12 };

    private FrameworkElement? _buddyAvatar;
    private FrameworkElement? _speechBubble;
    private bool _compact;
    private bool _wasPreviewCheckedIn;
    private int _lastPreviewIndex = -1;
    private int _refreshSeq;

    public OnboardingPreviewPane(OnboardingViewModel vm)
    {
        _vm = vm ?? throw new ArgumentNullException(nameof(vm));
        IsTabStop = false;

        _paneHeader = new TextBlock
        {
            Style = ResStyle("SectionHeaderStyle"),
            Margin = new Thickness(0, 0, 0, 2)
        };

        _gridCard = new Border
        {
            BorderBrush = ResBrush("BorderSubtleBrush"),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 18, 0, 0),
            Child = _gridCardContent
        };

        _widgetCard = new Border
        {
            BorderBrush = ResBrush("BorderSubtleBrush"),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 16, 0, 0),
            Child = _widgetCardContent
        };

        _stack.Spacing = 18;
        _stack.Children.Add(_paneHeader);
        _stack.Children.Add(_buddyRoomHost);
        _stack.Children.Add(_gridCard);
        _stack.Children.Add(_widgetCard);

        _outer.Children.Add(_stack);
        Content = _outer;

        Refresh();
    }

    public event EventHandler<int>? PreviewCheckInToggled;

    public void SetCompact(bool compact)
    {
        if (_compact == compact)
        {
            return;
        }

        _compact = compact;
        _stack.Spacing = compact ? 12 : 18;
        _gridCard.Padding = compact ? new Thickness(0, 12, 0, 0) : new Thickness(0, 18, 0, 0);
        _widgetCard.Padding = compact ? new Thickness(0, 10, 0, 0) : new Thickness(0, 16, 0, 0);
        Refresh();
    }

    public void Refresh()
    {
        _refreshSeq++;
        var shouldPopBuddy = _vm.PreviewCheckedIn && (!_wasPreviewCheckedIn || _lastPreviewIndex != _vm.PreviewCheckedIndex);
        _wasPreviewCheckedIn = _vm.PreviewCheckedIn;
        _lastPreviewIndex = _vm.PreviewCheckedIndex;

        _paneHeader.Text = Ui.T("onboarding.preview.title").ToUpperInvariant();
        _paneHeader.Visibility = _compact ? Visibility.Collapsed : Visibility.Visible;

        var rows = BuildPreviewRows();
        BuildBuddyRoom();
        BuildHabitMatrix(rows);
        BuildWidgetPreview(rows);

        if (shouldPopBuddy)
        {
            if (_buddyAvatar is not null)
            {
                Motion.SpringPop(_buddyAvatar, 0.84f);
            }

            if (_speechBubble is not null)
            {
                Motion.SpringPop(_speechBubble, 0.94f);
            }
        }
    }

    private List<PreviewRow> BuildPreviewRows()
    {
        var colors = HabitCreationService.PresetColors;
        if (_vm.Picked.Count > 0)
        {
            var pickedRows = new List<PreviewRow>(_vm.Picked.Count);
            for (var i = 0; i < _vm.Picked.Count; i++)
            {
                var pick = _vm.Picked[i];
                var displayName = string.IsNullOrWhiteSpace(pick.Name) ? Ui.T("onboarding.custom") : pick.Name.Trim();
                var glyph = pick.Template is { } tmpl ? GoalsStepView.TopicGlyph(tmpl.Topic) : "\uE734";
                pickedRows.Add(new PreviewRow(
                    glyph,
                    displayName,
                    colors[i % colors.Count],
                    pick.SchedulePreset,
                    IsSample: false));
            }

            return pickedRows;
        }

        var lang = Ui.Loc.Language;
        var sampleRows = new List<PreviewRow>(SampleSeeds.Length);
        for (var i = 0; i < SampleSeeds.Length; i++)
        {
            var (id, fallbackGlyph, fallbackName) = SampleSeeds[i];
            var template = HabitTemplates.Find(id);
            sampleRows.Add(new PreviewRow(
                template is not null ? GoalsStepView.TopicGlyph(template.Topic) : fallbackGlyph,
                template?.Name(lang) ?? fallbackName,
                colors[i % colors.Count],
                OnboardingSchedulePreset.Daily,
                IsSample: true));
        }

        return sampleRows;
    }

    private void BuildBuddyRoom()
    {
        _buddyRoomHost.Children.Clear();

        var radius = (CornerRadius)Application.Current.Resources["MacGroupRadius"];

        var content = new Grid
        {
            Padding = new Thickness(0, 2, 0, 2),
            ColumnSpacing = _compact ? 12 : 16,
            VerticalAlignment = VerticalAlignment.Center
        };
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var avatarSize = _compact ? 56.0 : 68.0;
        var avatar = new Grid
        {
            Width = avatarSize,
            Height = avatarSize,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        avatar.Children.Add(new Border
        {
            CornerRadius = radius,
            Background = ResBrush("CanvasBrush"),
            BorderBrush = Ui.Brush(_vm.BuddyColor),
            BorderThickness = new Thickness(1.5)
        });
        avatar.Children.Add(new MochiSpriteView(_vm.PreviewCheckedIn ? MochiMood.Happy : MochiMood.Idle, _compact ? 44d : 56d)
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        });
        _buddyAvatar = avatar;
        content.Children.Add(avatar);

        var buddyDisplayName = string.IsNullOrWhiteSpace(_vm.BuddyName)
            ? Ui.T("onboarding.buddy.default")
            : _vm.BuddyName.Trim();

        var info = new StackPanel
        {
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center
        };

        var nameRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        nameRow.Children.Add(new TextBlock
        {
            Text = buddyDisplayName,
            FontFamily = ResFont("DisplaySemiBoldFont"),
            FontWeight = FontWeights.SemiBold,
            FontSize = _compact ? 15 : 16,
            Foreground = ResBrush("TextPrimaryBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        if (_vm.PreviewCheckedIn)
        {
            nameRow.Children.Add(new Border
            {
                Style = ResStyle("MacBadgeStyle"),
                CornerRadius = new CornerRadius(10),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = Ui.Loc.Format("onboarding.preview.streak", 1),
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = ResBrush("AccentBrandBrush")
                }
            });
        }

        info.Children.Add(nameRow);

        var speechText = new TextBlock
        {
            Text = SpeechForCurrentStep(buddyDisplayName),
            FontSize = _compact ? 12 : 13,
            Foreground = ResBrush("TextSecondaryBrush"),
            TextWrapping = TextWrapping.Wrap,
            LineHeight = _compact ? 17 : 19
        };
        _speechBubble = speechText;
        info.Children.Add(speechText);

        Grid.SetColumn(info, 1);
        content.Children.Add(info);

        _buddyRoomHost.Children.Add(content);
    }

    private void BuildHabitMatrix(IReadOnlyList<PreviewRow> rows)
    {
        _gridCardContent.Children.Clear();

        var header = new Grid { ColumnSpacing = 8 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        header.Children.Add(new TextBlock
        {
            Text = Ui.T("onboarding.preview.gridCaption"),
            Style = ResStyle("CardTitleTextStyle"),
            FontSize = _compact ? 14 : 15,
            VerticalAlignment = VerticalAlignment.Center
        });

        var statusBadge = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(9, 2, 9, 2),
            Background = _vm.PreviewCheckedIn
                ? ResBrush("AccentTintBrush")
                : ResBrush("Surface1Brush"),
            BorderBrush = _vm.PreviewCheckedIn ? ResBrush("BorderActiveBrush") : ResBrush("BorderSubtleBrush"),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = _vm.PreviewCheckedIn
                    ? Ui.Loc.Format("onboarding.preview.streak", 1)
                    : Ui.T("onboarding.preview.today"),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = _vm.PreviewCheckedIn ? ResBrush("AccentBrandBrush") : ResBrush("TextSecondaryBrush")
            }
        };
        Grid.SetColumn(statusBadge, 1);
        header.Children.Add(statusBadge);
        _gridCardContent.Children.Add(header);

        var today = GetToday();
        var days = new DateOnly[7];
        for (var d = 0; d < 7; d++)
        {
            days[d] = today.AddDays(d - 6);
        }

        var culture = SafeCulture(Ui.Loc.Language);
        var cellSize = _compact ? 24.0 : 30.0;
        var colSpacing = _compact ? 4.0 : 6.0;

        var matrix = new Grid { ColumnSpacing = colSpacing, RowSpacing = _compact ? 6 : 10 };
        matrix.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var d = 0; d < 7; d++)
        {
            matrix.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(cellSize) });
        }

        // Row 0: day headers
        matrix.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var d = 0; d < 7; d++)
        {
            var isToday = d == 6;
            var dayLabel = isToday
                ? ShortTodayLabel()
                : ShortDayLabel(days[d], culture);

            var dayHeader = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                Spacing = 2
            };
            dayHeader.Children.Add(new TextBlock
            {
                Text = dayLabel,
                FontSize = 11,
                FontWeight = isToday ? FontWeights.Bold : FontWeights.Normal,
                Foreground = isToday ? ResBrush("AccentBrandBrush") : ResBrush("TextMutedBrush"),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.Clip
            });

            if (isToday)
            {
                dayHeader.Children.Add(new Ellipse
                {
                    Width = 4,
                    Height = 4,
                    Fill = ResBrush("AccentBrandBrush"),
                    HorizontalAlignment = HorizontalAlignment.Center
                });
            }

            Grid.SetRow(dayHeader, 0);
            Grid.SetColumn(dayHeader, d + 1);
            matrix.Children.Add(dayHeader);
        }

        // Habit rows
        for (var r = 0; r < rows.Count; r++)
        {
            var rowIndex = r;
            var row = rows[r];
            var stops = SafeGradient(row.ColorHex);
            var isRowCheckedToday = _vm.PreviewCheckedIn && _vm.PreviewCheckedIndex == rowIndex;

            matrix.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var namePanel = new Grid
            {
                ColumnSpacing = 6,
                VerticalAlignment = VerticalAlignment.Center
            };
            namePanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            namePanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            namePanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            namePanel.Children.Add(new Border
            {
                Width = _compact ? 20 : 22,
                Height = _compact ? 20 : 22,
                CornerRadius = new CornerRadius(_compact ? 10 : 11),
                Background = ResBrush("AccentTintBrush"),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new FontIcon
                {
                    Glyph = row.Glyph,
                    FontSize = _compact ? 10 : 11,
                    Foreground = ResBrush("AccentBrandBrush"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            });

            var titleBlock = new TextBlock
            {
                Text = row.Name,
                FontSize = _compact ? 12 : 13,
                FontWeight = isRowCheckedToday ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = ResBrush("TextPrimaryBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(titleBlock, 1);
            namePanel.Children.Add(titleBlock);

            if (isRowCheckedToday)
            {
                var streakPill = new Border
                {
                    Style = ResStyle("MacBadgeStyle"),
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(6, 1, 6, 1),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = "1d",
                        FontSize = 10,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = ResBrush("AccentBrandBrush")
                    }
                };
                Grid.SetColumn(streakPill, 2);
                namePanel.Children.Add(streakPill);
            }

            Grid.SetRow(namePanel, r + 1);
            Grid.SetColumn(namePanel, 0);
            matrix.Children.Add(namePanel);

            // Past 6 days
            for (var d = 0; d < 6; d++)
            {
                var day = days[d];
                var isWeekendRest = row.SchedulePreset == OnboardingSchedulePreset.Weekdays
                    && day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

                var cell = new Grid
                {
                    Width = cellSize,
                    Height = cellSize,
                    CornerRadius = new CornerRadius(_compact ? 6 : 8)
                };

                if (isWeekendRest)
                {
                    cell.Background = ResBrush("HeatEmptyBrush");
                    cell.Opacity = 0.65;
                    cell.Children.Add(new Ellipse
                    {
                        Width = 4,
                        Height = 4,
                        Fill = ResBrush("TextMutedBrush"),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    });
                }
                else if (row.IsSample && SampleHistoryPattern[r % SampleHistoryPattern.Length][d])
                {
                    cell.Background = Ui.GradientBrush(stops, 0.85);
                }
                else
                {
                    cell.Background = ResBrush("HeatEmptyBrush");
                }

                Grid.SetRow(cell, r + 1);
                Grid.SetColumn(cell, d + 1);
                matrix.Children.Add(cell);
            }

            // Column 6: Interactive Today cell
            var emphasizeToday = _vm.Step == OnboardingStep.Buddy && !isRowCheckedToday && rowIndex == 0;
            var isTodayWeekendRest = row.SchedulePreset == OnboardingSchedulePreset.Weekdays
                && days[6].DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

            var todayVisual = new Grid
            {
                Width = cellSize,
                Height = cellSize,
                CornerRadius = new CornerRadius(_compact ? 6 : 8),
                Background = isRowCheckedToday ? Ui.GradientBrush(stops) : ResBrush("HeatEmptyBrush"),
                BorderBrush = isRowCheckedToday
                    ? new SolidColorBrush(Color.FromArgb(140, 255, 255, 255))
                    : emphasizeToday
                        ? ResBrush("AccentBrandBrush")
                        : ResBrush("StrokeHighlightBrush"),
                BorderThickness = new Thickness(isRowCheckedToday ? 1 : emphasizeToday ? 2 : 1.2)
            };

            if (isRowCheckedToday)
            {
                todayVisual.Children.Add(new FontIcon
                {
                    Glyph = "\uE73E",
                    FontSize = _compact ? 11 : 12,
                    Foreground = ResBrush("OnGradientBrush"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            else if (isTodayWeekendRest)
            {
                todayVisual.Children.Add(new Ellipse
                {
                    Width = 4,
                    Height = 4,
                    Fill = ResBrush("TextMutedBrush"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            else if (emphasizeToday)
            {
                todayVisual.Children.Add(new Ellipse
                {
                    Width = 6,
                    Height = 6,
                    Fill = ResBrush("AccentBrandBrush"),
                    Opacity = 0.75,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }

            var todayButton = new Button
            {
                Content = todayVisual,
                Padding = new Thickness(0),
                MinWidth = 0,
                MinHeight = 0,
                Width = cellSize,
                Height = cellSize,
                CornerRadius = new CornerRadius(_compact ? 6 : 8),
                Background = new SolidColorBrush(Colors.Transparent),
                BorderThickness = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            ToolTipService.SetToolTip(todayButton, $"{Ui.T("onboarding.preview.today")}: {row.Name}");
            AutomationProperties.SetName(todayButton, $"{Ui.T("onboarding.preview.today")}: {row.Name}");

            var capturedColor = row.ColorHex;
            todayButton.Click += (_, _) =>
            {
                var checkedNow = _vm.TogglePreviewCheckIn(rowIndex);
                Motion.SpringPop(todayButton, 0.80f);
                try
                {
                    var origin = todayButton.TransformToVisual(_outer).TransformPoint(new Point(cellSize / 2, cellSize / 2));
                    Motion.Ripple(_outer, origin, Ui.ParseColor(capturedColor, Colors.MediumPurple));
                }
                catch
                {
                    // Element not yet measured or detached: ripple skipped safely.
                }

                _ = AppSound.PlayAsync(checkedNow ? SoundToneKind.CheckInPop : SoundToneKind.Increment);
                var seqBefore = _refreshSeq;
                PreviewCheckInToggled?.Invoke(this, rowIndex);
                if (_refreshSeq == seqBefore)
                {
                    Refresh();
                }
            };

            Grid.SetRow(todayButton, r + 1);
            Grid.SetColumn(todayButton, 7);
            matrix.Children.Add(todayButton);
        }

        _gridCardContent.Children.Add(matrix);

        // Calm legend
        var legend = new WrapPanel { HorizontalSpacing = 14, VerticalSpacing = 4 };
        legend.Children.Add(BuildLegendItem(
            new Border
            {
                Width = 10,
                Height = 10,
                CornerRadius = new CornerRadius(3),
                Background = ResBrush("AccentBrandBrush"),
                VerticalAlignment = VerticalAlignment.Center
            },
            Ui.T("onboarding.preview.legend.done")));

        var restIcon = new Grid
        {
            Width = 10,
            Height = 10,
            CornerRadius = new CornerRadius(3),
            Background = ResBrush("HeatEmptyBrush"),
            VerticalAlignment = VerticalAlignment.Center
        };
        restIcon.Children.Add(new Ellipse
        {
            Width = 3,
            Height = 3,
            Fill = ResBrush("TextMutedBrush"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        });
        legend.Children.Add(BuildLegendItem(restIcon, Ui.T("onboarding.preview.legend.skip")));

        _gridCardContent.Children.Add(legend);
    }

    private void BuildWidgetPreview(IReadOnlyList<PreviewRow> rows)
    {
        _widgetCardContent.Children.Clear();
        _widgetCardContent.ColumnDefinitions.Clear();

        var enabled = _vm.EnableDesktopWidget;
        var isReminderStep = _vm.Step == OnboardingStep.Reminder;

        _widgetCard.Opacity = enabled ? 1.0 : 0.58;
        _widgetCard.BorderBrush = isReminderStep && enabled
            ? ResBrush("BorderActiveBrush")
            : ResBrush("BorderSubtleBrush");
        _widgetCard.BorderThickness = new Thickness(0, 1, 0, 0);

        _widgetCardContent.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _widgetCardContent.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _widgetCardContent.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Mini Dynamic Island / Desktop Pill visual
        var dots = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center
        };
        dots.Children.Add(new Ellipse
        {
            Width = 6,
            Height = 6,
            Fill = enabled ? ResBrush("SuccessBrush") : ResBrush("TextMutedBrush"),
            VerticalAlignment = VerticalAlignment.Center
        });

        var dotCount = Math.Min(rows.Count, 3);
        for (var i = 0; i < dotCount; i++)
        {
            var isDone = _vm.PreviewCheckedIn && _vm.PreviewCheckedIndex == i;
            dots.Children.Add(new Border
            {
                Width = 10,
                Height = 10,
                CornerRadius = new CornerRadius(3),
                Background = enabled
                    ? (isDone ? Ui.GradientBrush(SafeGradient(rows[i].ColorHex)) : Ui.SoftBrush(rows[i].ColorHex))
                    : ResBrush("HeatEmptyBrush")
            });
        }

        var miniPill = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(9, 6, 9, 6),
            Background = ResBrush("Surface2Brush"),
            BorderBrush = enabled ? ResBrush("StrokeHighlightBrush") : ResBrush("StrokeSubtleBrush"),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = dots
        };
        _widgetCardContent.Children.Add(miniPill);

        var statusLabel = new TextBlock
        {
            Text = enabled ? Ui.T("onboarding.preview.widgetBadge") : Ui.T("onboarding.preview.widgetOff"),
            FontSize = _compact ? 12 : 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = enabled ? ResBrush("TextPrimaryBrush") : ResBrush("TextSecondaryBrush"),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(statusLabel, 1);
        _widgetCardContent.Children.Add(statusLabel);

        var doneCount = _vm.PreviewCheckedIn ? 1 : 0;
        var countPill = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 3, 8, 3),
            Background = enabled && doneCount > 0 ? ResBrush("AccentBrandBrush") : ResBrush("Surface1Brush"),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = $"{doneCount}/{Math.Max(1, rows.Count)}",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = enabled && doneCount > 0 ? ResBrush("OnGradientBrush") : ResBrush("TextSecondaryBrush")
            }
        };
        Grid.SetColumn(countPill, 2);
        _widgetCardContent.Children.Add(countPill);
    }

    private string SpeechForCurrentStep(string buddyName) => _vm.Step switch
    {
        OnboardingStep.Welcome => Ui.T("onboarding.preview.speech.welcome"),
        OnboardingStep.Goals => Ui.T("onboarding.preview.speech.goals"),
        OnboardingStep.Habits => Ui.T("onboarding.preview.speech.habits"),
        OnboardingStep.Buddy => _vm.PreviewCheckedIn
            ? Ui.Loc.Format("onboarding.preview.speech.buddyDone", buddyName)
            : Ui.Loc.Format("onboarding.preview.speech.buddy", buddyName),
        _ => Ui.Loc.Format("onboarding.preview.speech.reminder", buddyName)
    };

    private static StackPanel BuildLegendItem(UIElement icon, string text) => new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 6,
        Children =
        {
            icon,
            new TextBlock
            {
                Text = text,
                FontSize = 11,
                Foreground = ResBrush("TextSecondaryBrush"),
                VerticalAlignment = VerticalAlignment.Center
            }
        }
    };

    private static DateOnly GetToday()
    {
        try
        {
            return App.Host.Get<IDayProvider>().GetToday();
        }
        catch
        {
            return DateOnly.FromDateTime(DateTime.Now);
        }
    }

    private static CultureInfo SafeCulture(string language)
    {
        try
        {
            return CultureInfo.GetCultureInfo(string.IsNullOrWhiteSpace(language) ? "vi" : language);
        }
        catch
        {
            return Ui.CurrentCulture;
        }
    }

    private static string ShortDayLabel(DateOnly day, CultureInfo culture)
    {
        var raw = day.ToDateTime(TimeOnly.MinValue).ToString("ddd", culture).TrimEnd('.');
        return raw.Length > 3 ? raw[..3] : raw;
    }

    private static string ShortTodayLabel()
    {
        var label = Ui.T("onboarding.preview.today").Trim();
        return label.Length <= 4 ? label : label[..2].ToUpperInvariant();
    }

    private static GradientStops SafeGradient(string? hex)
    {
        try
        {
            return HabitGradient.From(string.IsNullOrWhiteSpace(hex) ? HabitCreationService.PresetColors[0] : hex);
        }
        catch (FormatException)
        {
            return HabitGradient.From(HabitCreationService.PresetColors[0]);
        }
    }

    private static SolidColorBrush White(byte alpha = 255) => new(Color.FromArgb(alpha, 255, 255, 255));

    private static Style ResStyle(string key) => (Style)Application.Current.Resources[key];

    private static Brush ResBrush(string key) => (Brush)Application.Current.Resources[key];

    private static FontFamily ResFont(string key) => (FontFamily)Application.Current.Resources[key];
}
