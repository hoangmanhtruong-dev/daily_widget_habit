using HabitGrid.Core.Domain;
using HabitGrid.Presentation.Templates;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Controls;
using HabitGrid.WinUI.Controls.Studio;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI;

namespace HabitGrid.WinUI.Pages.Onboarding;

/// <summary>
/// Bước 3 — Chọn &amp; tinh chỉnh tối đa 3 thói quen:
/// thẻ Đã chọn (sửa tên, mục tiêu số, đổi nhanh lịch Mặc định/Mỗi ngày/T2–T6, xóa),
/// danh sách gợi ý theo từng chủ đề có cuộn, và ô thêm thói quen tự đặt tên.
/// </summary>
public sealed class HabitsStepView : UserControl
{
    private readonly OnboardingViewModel _vm;
    private readonly TextBlock _titleBlock;
    private readonly TextBlock _hintBlock;
    private readonly StudioToastControl _limitBar;
    private readonly TextBlock _pickedTitleBlock;
    private readonly TextBlock _preselectedHintBlock;
    private readonly StackPanel _pickedList = new() { Spacing = 8 };
    private readonly StackPanel _suggestionsPanel = new() { Spacing = 10 };
    private readonly TextBlock _customLabel;
    private readonly TextBox _customBox;
    private readonly Button _customAddButton;
    private bool _syncing;

    public HabitsStepView(OnboardingViewModel vm)
    {
        _vm = vm ?? throw new ArgumentNullException(nameof(vm));
        IsTabStop = false;

        var root = new StackPanel
        {
            Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        var header = new StackPanel { Spacing = 4 };
        _titleBlock = new TextBlock
        {
            Style = ResStyle("PageTitleStyle"),
            TextWrapping = TextWrapping.Wrap
        };
        _hintBlock = new TextBlock
        {
            Style = ResStyle("BodySecondaryTextStyle"),
            TextWrapping = TextWrapping.Wrap
        };
        header.Children.Add(_titleBlock);
        header.Children.Add(_hintBlock);
        root.Children.Add(header);

        _limitBar = new StudioToastControl
        {
            Severity = InfoBarSeverity.Informational,
            IsOpen = false,
            IsClosable = true
        };
        root.Children.Add(_limitBar);

        // Picked habits flat obsidian panel
        _pickedTitleBlock = new TextBlock
        {
            Style = ResStyle("SectionHeaderStyle")
        };
        _preselectedHintBlock = new TextBlock
        {
            Style = ResStyle("BodySecondaryTextStyle"),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap
        };

        var pickedStack = new StackPanel { Spacing = 8 };
        pickedStack.Children.Add(_pickedTitleBlock);
        pickedStack.Children.Add(_preselectedHintBlock);
        pickedStack.Children.Add(_pickedList);

        var pickedSection = new Border
        {
            Background = ResBrush("InspectorBrush"),
            BorderBrush = ResBrush("BorderSubtleBrush"),
            BorderThickness = new Thickness(0, 1, 0, 1),
            Padding = new Thickness(0, 12, 0, 12),
            Child = pickedStack
        };
        root.Children.Add(pickedSection);

        // Scrollable categorized suggestions
        var suggestionsScroller = new ScrollViewer
        {
            MaxHeight = 250,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(0, 0, 8, 0),
            Content = _suggestionsPanel
        };
        root.Children.Add(suggestionsScroller);

        // Custom habit input bar
        _customLabel = new TextBlock
        {
            Style = ResStyle("MetricLabelStyle"),
            FontWeight = FontWeights.SemiBold
        };

        var customRow = new Grid { ColumnSpacing = 8 };
        customRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        customRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _customBox = new TextBox
        {
            MaxLength = HabitValidator.MaxNameLength
        };
        _customBox.KeyDown += OnCustomKeyDown;
        customRow.Children.Add(_customBox);

        _customAddButton = new Button
        {
            Style = ResStyle("MacSecondaryButtonStyle"),
            MinHeight = 34,
            Padding = new Thickness(14, 6, 14, 6)
        };
        _customAddButton.Click += (_, _) => AddCustom();
        Grid.SetColumn(_customAddButton, 1);
        customRow.Children.Add(_customAddButton);

        var customContainer = new StackPanel { Spacing = 6 };
        customContainer.Children.Add(_customLabel);
        customContainer.Children.Add(customRow);
        root.Children.Add(customContainer);

        Content = root;

        Refresh();
    }

    public event EventHandler? StateChanged;

    public void Refresh()
    {
        _syncing = true;
        try
        {
            _titleBlock.Text = Ui.T("onboarding.habits.title");
            _hintBlock.Text = Ui.T("onboarding.habits.hint");
            _pickedTitleBlock.Text = Ui.Loc.Format("onboarding.habits.pickedTitle", _vm.Picked.Count, OnboardingViewModel.MaxPicks);
            _preselectedHintBlock.Text = Ui.T("onboarding.habits.preselectedHint");
            _preselectedHintBlock.Visibility = _vm.Picked.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            _customLabel.Text = Ui.T("onboarding.custom");
            _customBox.PlaceholderText = Ui.T("onboarding.custom.placeholder");
            AutomationProperties.SetName(_customBox, Ui.T("onboarding.custom"));

            var addLabel = Ui.T("onboarding.custom.add");
            _customAddButton.Content = addLabel;
            AutomationProperties.SetName(_customAddButton, addLabel);

            RebuildPickedList();
            RebuildSuggestions();
        }
        finally
        {
            _syncing = false;
        }
    }

    private void RebuildPickedList()
    {
        _pickedList.Children.Clear();
        _pickedTitleBlock.Text = Ui.Loc.Format("onboarding.habits.pickedTitle", _vm.Picked.Count, OnboardingViewModel.MaxPicks);
        _preselectedHintBlock.Visibility = _vm.Picked.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        for (var idx = 0; idx < _vm.Picked.Count; idx++)
        {
            var capturedPick = _vm.Picked[idx];
            var itemStack = new StackPanel { Spacing = 6 };
            var glyph = capturedPick.Template is { } tmpl ? GoalsStepView.TopicGlyph(tmpl.Topic) : "\uE734";

            // Row 1: Monochrome Fluent icon badge + Inline Name TextBox + Remove button
            var topRow = new Grid { ColumnSpacing = 8 };
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            topRow.Children.Add(new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(14),
                Background = ResBrush("AccentTintBrush"),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new FontIcon
                {
                    Glyph = glyph,
                    FontSize = 13,
                    Foreground = ResBrush("AccentBrandBrush"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            });

            var nameBox = new TextBox
            {
                Text = capturedPick.Name,
                MaxLength = HabitValidator.MaxNameLength,
                PlaceholderText = Ui.T("onboarding.custom.placeholder")
            };
            AutomationProperties.SetName(nameBox, string.IsNullOrWhiteSpace(capturedPick.Name)
                ? Ui.T("onboarding.custom.placeholder")
                : capturedPick.Name);
            nameBox.TextChanged += (_, _) =>
            {
                if (_syncing)
                {
                    return;
                }

                capturedPick.IsNameCustomized = true;
                capturedPick.Name = nameBox.Text;
                StateChanged?.Invoke(this, EventArgs.Empty);
            };
            Grid.SetColumn(nameBox, 1);
            topRow.Children.Add(nameBox);

            var removeBtn = new Button
            {
                Content = new FontIcon { Glyph = "\uE711", FontSize = 11 },
                Padding = new Thickness(7, 5, 7, 5),
                MinWidth = 30,
                MinHeight = 30,
                CornerRadius = (CornerRadius)Application.Current.Resources["ControlRadius"],
                Background = ResBrush("Surface2Brush"),
                BorderBrush = ResBrush("BorderSubtleBrush"),
                BorderThickness = new Thickness(1)
            };
            AutomationProperties.SetName(removeBtn, $"{Ui.T("editor.reminder.remove")}: {capturedPick.Name}");
            removeBtn.Click += (_, _) =>
            {
                _vm.RemovePicked(capturedPick);
                _limitBar.IsOpen = false;
                Refresh();
                StateChanged?.Invoke(this, EventArgs.Empty);
            };
            Grid.SetColumn(removeBtn, 2);
            topRow.Children.Add(removeBtn);

            itemStack.Children.Add(topRow);

            // Row 2: Optional numeric target + schedule preset cycle pill
            var metaRow = new WrapPanel
            {
                HorizontalSpacing = 8,
                VerticalSpacing = 6,
                Margin = new Thickness(28, 0, 0, 0)
            };

            if (capturedPick.HasNumericTarget)
            {
                var targetGroup = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    VerticalAlignment = VerticalAlignment.Center
                };
                var targetBox = new NumberBox
                {
                    Value = capturedPick.Target,
                    Minimum = 1,
                    Maximum = 100000,
                    Width = 96,
                    SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact
                };
                AutomationProperties.SetName(targetBox, $"{capturedPick.Name} {capturedPick.Unit}".Trim());
                targetBox.ValueChanged += (_, e) =>
                {
                    if (_syncing || double.IsNaN(e.NewValue))
                    {
                        return;
                    }

                    capturedPick.Target = Math.Max(1, (int)e.NewValue);
                    StateChanged?.Invoke(this, EventArgs.Empty);
                };
                targetGroup.Children.Add(targetBox);

                if (!string.IsNullOrWhiteSpace(capturedPick.Unit))
                {
                    targetGroup.Children.Add(new TextBlock
                    {
                        Text = capturedPick.Unit,
                        Style = ResStyle("BodySecondaryTextStyle"),
                        VerticalAlignment = VerticalAlignment.Center
                    });
                }

                metaRow.Children.Add(targetGroup);
            }

            var scheduleBtn = new Button
            {
                Padding = new Thickness(10, 4, 10, 4),
                MinHeight = 28,
                CornerRadius = (CornerRadius)Application.Current.Resources["ControlRadius"],
                FontSize = 12,
                BorderThickness = new Thickness(1)
            };
            ApplyScheduleButtonVisuals(scheduleBtn, capturedPick);
            scheduleBtn.Click += (_, _) =>
            {
                capturedPick.SchedulePreset = NextPreset(capturedPick.SchedulePreset);
                ApplyScheduleButtonVisuals(scheduleBtn, capturedPick);
                Motion.SpringPop(scheduleBtn, 0.94f);
                StateChanged?.Invoke(this, EventArgs.Empty);
            };
            metaRow.Children.Add(scheduleBtn);

            itemStack.Children.Add(metaRow);

            _pickedList.Children.Add(new Border
            {
                Padding = new Thickness(4, 10, 4, 10),
                BorderBrush = ResBrush("BorderSubtleBrush"),
                BorderThickness = new Thickness(0, idx == 0 ? 0 : 1, 0, 0),
                Child = itemStack
            });
        }
    }

    private void RebuildSuggestions()
    {
        _suggestionsPanel.Children.Clear();
        var language = Ui.Loc.Language;

        foreach (var group in _vm.Suggestions.GroupBy(t => t.Topic))
        {
            var groupPanel = new StackPanel { Spacing = 6 };
            groupPanel.Children.Add(new TextBlock
            {
                Text = Ui.TopicTitle(group.Key).ToUpperInvariant(),
                Style = ResStyle("SectionHeaderStyle"),
                Margin = new Thickness(2, 6, 0, 2)
            });

            var topicGlyph = GoalsStepView.TopicGlyph(group.Key);
            var wrap = new WrapPanel { HorizontalSpacing = 8, VerticalSpacing = 8 };
            foreach (var template in group)
            {
                var capturedTemplate = template;
                var templateName = capturedTemplate.Name(language);
                var card = new ToggleButton
                {
                    Style = ResStyle("ChipStyle"),
                    IsChecked = _vm.IsPicked(capturedTemplate),
                    Padding = new Thickness(10, 6, 12, 6),
                    MinHeight = 36,
                    Content = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 7,
                        Children =
                        {
                            new Border
                            {
                                Width = 22,
                                Height = 22,
                                CornerRadius = new CornerRadius(11),
                                Background = ResBrush("AccentTintBrush"),
                                VerticalAlignment = VerticalAlignment.Center,
                                Child = new FontIcon
                                {
                                    Glyph = topicGlyph,
                                    FontSize = 11,
                                    Foreground = ResBrush("AccentBrandBrush"),
                                    HorizontalAlignment = HorizontalAlignment.Center,
                                    VerticalAlignment = VerticalAlignment.Center
                                }
                            },
                            new TextBlock
                            {
                                Text = templateName,
                                FontSize = 13,
                                TextTrimming = TextTrimming.CharacterEllipsis,
                                MaxWidth = 180,
                                VerticalAlignment = VerticalAlignment.Center
                            }
                        }
                    }
                };
                AutomationProperties.SetName(card, templateName);
                card.Click += (_, _) =>
                {
                    if (!_vm.TogglePick(capturedTemplate))
                    {
                        card.IsChecked = false;
                        _limitBar.Message = Ui.T("onboarding.limit.picks");
                        _limitBar.IsOpen = true;
                        return;
                    }

                    _limitBar.IsOpen = false;
                    Refresh();
                    StateChanged?.Invoke(this, EventArgs.Empty);
                };

                wrap.Children.Add(card);
            }

            groupPanel.Children.Add(wrap);
            _suggestionsPanel.Children.Add(groupPanel);
        }
    }

    private void OnCustomKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            AddCustom();
            e.Handled = true;
        }
    }

    private void AddCustom()
    {
        if (_vm.AddCustom(_customBox.Text))
        {
            _customBox.Text = string.Empty;
            _limitBar.IsOpen = false;
            Refresh();
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
        else if (_vm.Picked.Count >= OnboardingViewModel.MaxPicks)
        {
            _limitBar.Message = Ui.T("onboarding.limit.picks");
            _limitBar.IsOpen = true;
        }
    }

    private static OnboardingSchedulePreset NextPreset(OnboardingSchedulePreset preset) => preset switch
    {
        OnboardingSchedulePreset.TemplateDefault => OnboardingSchedulePreset.Daily,
        OnboardingSchedulePreset.Daily => OnboardingSchedulePreset.Weekdays,
        _ => OnboardingSchedulePreset.TemplateDefault
    };

    private static string ScheduleLabel(OnboardingSchedulePreset preset) => preset switch
    {
        OnboardingSchedulePreset.Daily => Ui.T("onboarding.schedule.daily"),
        OnboardingSchedulePreset.Weekdays => Ui.T("onboarding.schedule.weekdays"),
        _ => Ui.T("onboarding.schedule.default")
    };

    private static void ApplyScheduleButtonVisuals(Button button, PickedHabit pick)
    {
        var label = ScheduleLabel(pick.SchedulePreset);
        var isCustomSchedule = pick.SchedulePreset != OnboardingSchedulePreset.TemplateDefault;

        button.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                new FontIcon { Glyph = "\uE787", FontSize = 11, Foreground = ResBrush(isCustomSchedule ? "AccentBrandBrush" : "TextSecondaryBrush"), VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = label, FontSize = 12, VerticalAlignment = VerticalAlignment.Center }
            }
        };
        button.BorderBrush = isCustomSchedule ? ResBrush("BorderActiveBrush") : ResBrush("BorderSubtleBrush");
        button.Background = isCustomSchedule ? ResBrush("AccentTintBrush") : ResBrush("Surface1Brush");
        button.Foreground = ResBrush("TextPrimaryBrush");
        AutomationProperties.SetName(button, $"{pick.Name}: {label}");
    }

    private static Style ResStyle(string key) => (Style)Application.Current.Resources[key];

    private static Brush ResBrush(string key) => (Brush)Application.Current.Resources[key];
}
