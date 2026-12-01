using System.ComponentModel;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Icons;
using HabitGrid.Core.Domain.Phases;
using HabitGrid.Core.Domain.Substeps;
using HabitGrid.Presentation.ViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.System;
using Windows.UI.Core;

namespace HabitGrid.WinUI.Pages;

/// <summary>
/// Linear / Raycast Command-Style Liquid Glass Composer cho tạo & sửa thói quen.
/// Nhập tên cỡ lớn không viền + 1 hàng Monochrome Token Pills bung popover tại chỗ + quầng sáng ambient theo màu thói quen.
/// </summary>
public sealed partial class HabitEditorView : UserControl
{
    private static readonly string[] KindKeys = ["add.kind.boolean", "add.kind.count", "add.kind.duration", "add.kind.quit", "editor.kind.dual"];
    private static readonly string[] FreqKeys = ["editor.freq.daily", "editor.freq.weekdays", "editor.freq.timesPerWeek", "editor.freq.timesPerMonth", "editor.freq.everyNDays"];
    private static readonly string[] TimeKeys = ["group.anytime", "group.morning", "group.afternoon", "group.evening"];

    private IconCategory? _category;

    public HabitEditorView(HabitEditorViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        BuildQuickPresets();
        ApplyTexts();
        SyncTokens();
        ViewModel.PropertyChanged += OnViewModelChanged;
        KeyDown += OnComposerKeyDown;
        Loaded += (_, _) => FocusNameInput();
    }

    public HabitEditorViewModel ViewModel { get; }

    /// <summary>Toàn bộ thẻ Composer, dùng để chụp ảnh trong smoke test.</summary>
    public UIElement FullContent => RootCard;

    /// <summary>Đưa focus bàn phím về ô nhập tên sau khi ContentDialog hoàn tất lượt focus mặc định.</summary>
    public void FocusNameInput() => DispatcherQueue.TryEnqueue(() => NameBox.Focus(FocusState.Programmatic));

    /// <summary>Thói quen vừa lưu thành công.</summary>
    public Habit? Saved { get; private set; }

    /// <summary>Lần lưu gần nhất bị chặn vì chạm giới hạn gói Free.</summary>
    public bool HitLimit { get; private set; }

    public event EventHandler? SaveRequested;
    public event EventHandler? CancelRequested;

    /// <summary>Lưu qua ViewModel; hiện lỗi ngay trong thẻ nếu không hợp lệ.</summary>
    public async Task<bool> TrySaveAsync()
    {
        var result = await ViewModel.SaveAsync();

        if (result.Succeeded)
        {
            Saved = result.Habit;
            ErrorBanner.Visibility = Visibility.Collapsed;
            return true;
        }

        HitLimit = result.Errors.Any(e => e.Code == "limit.habits");
        ErrorText.Text = string.Join(" ", result.Errors.Select(e => ValidationText.For(Ui.Loc, e)).Distinct());
        ErrorBanner.Visibility = Visibility.Visible;
        return false;
    }

    // ------------------------------------------------------------------ setup & sync

    private void ApplyTexts()
    {
        var isVi = Ui.Loc.Language == "vi";
        ModalKicker.Text = Ui.T(ViewModel.IsEditing ? "editor.title.edit" : "editor.title.new").ToUpperInvariant();
        NameBox.PlaceholderText = isVi ? "Tên thói quen mới..." : "Habit name...";
        DescriptionBox.PlaceholderText = isVi ? "Thêm ghi chú ngắn hoặc lý do bắt đầu..." : "Add a short note or motivation...";
        CancelActionBtn.Content = Ui.T("editor.cancel");
        SaveActionBtn.Content = ViewModel.IsEditing ? Ui.T("editor.save") : (isVi ? "Tạo thói quen" : "Create habit");
        FooterHintText.Text = isVi ? "để lưu nhanh" : "to save";
    }

    private void BuildQuickPresets()
    {
        QuickPresetsRow.Children.Clear();
        QuickPresetsRow.Visibility = ViewModel.IsEditing ? Visibility.Collapsed : Visibility.Visible;
        if (ViewModel.IsEditing)
        {
            return;
        }

        var isVi = Ui.Loc.Language == "vi";
        var presets = new (string Emoji, string Label, string Color, HabitKind Kind, int Target, string? Unit, TimeOfDay Time)[]
        {
            ("💧", isVi ? "Uống nước" : "Water", "#0EA5E9", HabitKind.Count, 8, isVi ? "ly" : "cups", TimeOfDay.Anytime),
            ("📖", isVi ? "Đọc sách" : "Read", "#8B5CF6", HabitKind.Duration, 20, isVi ? "phút" : "min", TimeOfDay.Evening),
            ("🏃", isVi ? "Tập luyện" : "Workout", "#F97316", HabitKind.Duration, 30, isVi ? "phút" : "min", TimeOfDay.Morning),
            ("🧘", isVi ? "Thiền" : "Meditate", "#10B981", HabitKind.Duration, 10, isVi ? "phút" : "min", TimeOfDay.Morning)
        };

        foreach (var p in presets)
        {
            var preset = p;
            var btn = new Button
            {
                Content = $"{preset.Emoji} {preset.Label}",
                FontSize = 11,
                Padding = new Thickness(7, 2, 7, 2),
                MinHeight = 0,
                MinWidth = 0,
                CornerRadius = new CornerRadius(7),
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
                Foreground = (Brush)Application.Current.Resources["TextMutedBrush"]
            };
            btn.Click += (_, _) =>
            {
                ViewModel.Name = preset.Label;
                ViewModel.Icon = HabitIcon.Emoji(preset.Emoji).Value;
                ViewModel.ColorHue = preset.Color;
                ViewModel.Kind = preset.Kind;
                ViewModel.Target = preset.Target;
                ViewModel.Unit = preset.Unit ?? string.Empty;
                ViewModel.TimeOfDay = preset.Time;
                SyncTokens();
            };
            QuickPresetsRow.Children.Add(btn);
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HabitEditorViewModel.Name))
        {
            UpdateSuggestions();
            return;
        }

        if (e.PropertyName == nameof(HabitEditorViewModel.Description))
        {
            return;
        }

        DispatcherQueue.TryEnqueue(SyncTokens);
    }

    private void SyncTokens()
    {
        var isVi = Ui.Loc.Language == "vi";
        var color = Ui.ParseColor(ViewModel.ColorHue, Ui.ParseColor("#8B5CF6"));

        // 1. Ambient Radial Aura & Icon Squircle & Save button tint
        var aura = new RadialGradientBrush
        {
            Center = new Windows.Foundation.Point(0.14, 0.25),
            GradientOrigin = new Windows.Foundation.Point(0.14, 0.25),
            RadiusX = 0.62,
            RadiusY = 0.95
        };
        aura.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(62, color.R, color.G, color.B), Offset = 0 });
        aura.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(18, color.R, color.G, color.B), Offset = 0.5 });
        aura.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(0, color.R, color.G, color.B), Offset = 1 });
        AmbientAura.Background = aura;

        IconButtonEmoji.Text = Ui.IconText(ViewModel.Icon);
        IconSquircleButton.Background = Ui.BrushWithAlpha(ViewModel.ColorHue, 44);
        IconSquircleButton.BorderBrush = Ui.BrushWithAlpha(ViewModel.ColorHue, 130);

        // 2. Color token
        ColorTokenDot.Background = Ui.Brush(ViewModel.ColorHue);
        ColorTokenText.Text = isVi ? "Màu" : "Color";

        // 3. Kind + Target token
        var kindLabel = Ui.T(KindKeys[Math.Clamp((int)ViewModel.Kind, 0, KindKeys.Length - 1)]);
        KindTokenText.Text = ViewModel.HasNumericTarget
            ? $"{kindLabel} · {ViewModel.Target} {ViewModel.Unit}".Trim()
            : kindLabel;
        KindTokenIcon.Glyph = ViewModel.Kind switch
        {
            HabitKind.Duration => "\uE916",
            HabitKind.Count => "\uE710",
            HabitKind.Dual => "\uE8CB",
            HabitKind.Quit => "\uE711",
            _ => "\uE73E"
        };

        // 4. Frequency token
        var freqLabel = ViewModel.FrequencyType switch
        {
            FrequencyType.TimesPerWeek => $"{ViewModel.TimesPerWeek}× / " + (isVi ? "tuần" : "wk"),
            FrequencyType.TimesPerMonth => $"{ViewModel.TimesPerMonth}× / " + (isVi ? "tháng" : "mo"),
            FrequencyType.EveryNDays => (isVi ? $"Mỗi {ViewModel.IntervalDays} ngày" : $"Every {ViewModel.IntervalDays}d"),
            _ => Ui.T(FreqKeys[Math.Clamp((int)ViewModel.FrequencyType, 0, FreqKeys.Length - 1)])
        };
        FreqTokenText.Text = freqLabel;

        // 5. Time of Day token
        TimeTokenText.Text = Ui.T(TimeKeys[Math.Clamp((int)ViewModel.TimeOfDay, 0, TimeKeys.Length - 1)]);

        // 6. Reminders token
        var hasReminders = ViewModel.Reminders.Count > 0;
        ReminderTokenText.Text = hasReminders
            ? (ViewModel.Reminders.Count == 1 ? ViewModel.Reminders[0].Time.ToString("HH:mm") : $"{ViewModel.Reminders.Count} " + (isVi ? "nhắc nhở" : "reminders"))
            : (isVi ? "Nhắc nhở" : "Reminder");
        ReminderTokenText.Foreground = (Brush)Application.Current.Resources[hasReminders ? "TextPrimaryBrush" : "TextSecondaryBrush"];

        // 7. Sub-steps token
        var hasSteps = ViewModel.Substeps.Count > 0;
        SubstepsTokenText.Text = hasSteps
            ? $"{ViewModel.Substeps.Count} " + (isVi ? "bước con" : "sub-steps")
            : (isVi ? "Bước con" : "Sub-steps");
        SubstepsTokenText.Foreground = (Brush)Application.Current.Resources[hasSteps ? "TextPrimaryBrush" : "TextSecondaryBrush"];

        // 8. More / Advanced token
        var activeFlags = (ViewModel.IsDiscreet ? 1 : 0) + (ViewModel.SkipWeekends ? 1 : 0) + (ViewModel.Phases.Count > 0 ? 1 : 0);
        MoreTokenText.Text = activeFlags > 0
            ? (isVi ? $"Nâng cao ({activeFlags})" : $"More ({activeFlags})")
            : (isVi ? "Nâng cao" : "More");
        MoreTokenText.Foreground = (Brush)Application.Current.Resources[activeFlags > 0 ? "TextPrimaryBrush" : "TextSecondaryBrush"];
    }

    private void UpdateSuggestions()
    {
        SuggestRow.Children.Clear();
        var suggestions = IconLibrary.Suggest(ViewModel.Name, 5);
        SuggestRow.Visibility = suggestions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (suggestions.Count == 0) return;

        foreach (var entry in suggestions)
        {
            var em = entry.Emoji;
            var btn = new Button
            {
                Content = new TextBlock { Text = em, FontSize = 15 },
                Padding = new Thickness(6, 2, 6, 2),
                MinWidth = 0,
                MinHeight = 0,
                CornerRadius = new CornerRadius(7),
                Background = new SolidColorBrush(Windows.UI.Color.FromArgb(16, 255, 255, 255)),
                BorderThickness = new Thickness(0)
            };
            btn.Click += (_, _) => ViewModel.Icon = HabitIcon.Emoji(em).Value;
            SuggestRow.Children.Add(btn);
        }
    }

    // ------------------------------------------------------------------ Keyboard & Footer Actions

    private void OnComposerKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down))
        {
            e.Handled = true;
            SaveRequested?.Invoke(this, EventArgs.Empty);
        }
        else if (e.Key == VirtualKey.Escape)
        {
            e.Handled = true;
            CancelRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnSaveClick(object sender, RoutedEventArgs e) => SaveRequested?.Invoke(this, EventArgs.Empty);

    private void OnCancelClick(object sender, RoutedEventArgs e) => CancelRequested?.Invoke(this, EventArgs.Empty);

    // ------------------------------------------------------------------ Popovers (One per Token Pill)

    private void OnIconPickerClick(object sender, RoutedEventArgs e)
    {
        var panel = new StackPanel { Spacing = 10, Width = 336 };
        var searchBox = new TextBox { PlaceholderText = Ui.T("icon.search"), MaxLength = 40, CornerRadius = new CornerRadius(10) };
        var catWrap = new Controls.WrapPanel { HorizontalSpacing = 5, VerticalSpacing = 5 };
        var emojiGrid = new GridView
        {
            SelectionMode = ListViewSelectionMode.Single,
            Height = 176,
            IsItemClickEnabled = false,
            ItemContainerTransitions = new Microsoft.UI.Xaml.Media.Animation.TransitionCollection()
        };

        var shown = new List<string>();
        var flyout = new Flyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft };

        void RefreshGrid()
        {
            IEnumerable<IconEntry> source = string.IsNullOrWhiteSpace(searchBox.Text)
                ? (_category is { } c ? IconLibrary.InCategory(c) : IconLibrary.All)
                : IconLibrary.Search(searchBox.Text);
            shown = source.Select(i => i.Emoji).ToList();
            emojiGrid.Items.Clear();
            foreach (var em in shown)
            {
                emojiGrid.Items.Add(new TextBlock { Text = em, FontSize = 21, Margin = new Thickness(5) });
            }
        }

        ToggleButton MakeCat(IconCategory? cat)
        {
            var chip = new ToggleButton
            {
                Style = (Style)Application.Current.Resources["ChipStyle"],
                Content = Ui.T("icon.cat." + (cat?.ToString().ToLowerInvariant() ?? "all")),
                Tag = cat,
                IsChecked = _category == cat,
                Padding = new Thickness(9, 3, 9, 3),
                FontSize = 11
            };
            chip.Click += (_, _) =>
            {
                _category = cat;
                searchBox.Text = string.Empty;
                foreach (var other in catWrap.Children.OfType<ToggleButton>()) other.IsChecked = Equals(other.Tag, cat);
                RefreshGrid();
            };
            return chip;
        }

        catWrap.Children.Add(MakeCat(null));
        foreach (var cat in Enum.GetValues<IconCategory>()) catWrap.Children.Add(MakeCat(cat));

        searchBox.TextChanged += (_, _) => RefreshGrid();
        emojiGrid.SelectionChanged += (_, _) =>
        {
            if (emojiGrid.SelectedIndex >= 0 && emojiGrid.SelectedIndex < shown.Count)
            {
                ViewModel.Icon = HabitIcon.Emoji(shown[emojiGrid.SelectedIndex]).Value;
                flyout.Hide();
            }
        };

        var customBox = new TextBox { PlaceholderText = Ui.T("editor.icon.custom"), MaxLength = 8, CornerRadius = new CornerRadius(10) };
        customBox.TextChanged += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(customBox.Text))
            {
                ViewModel.Icon = HabitIcon.Emoji(customBox.Text.Trim()).Value;
            }
        };

        RefreshGrid();
        panel.Children.Add(searchBox);
        panel.Children.Add(catWrap);
        panel.Children.Add(emojiGrid);
        panel.Children.Add(customBox);

        flyout.Content = panel;
        flyout.ShowAt(IconSquircleButton);
    }

    private void OnColorTokenClick(object sender, RoutedEventArgs e)
    {
        var wrap = new Controls.WrapPanel { Width = 248, HorizontalSpacing = 8, VerticalSpacing = 8 };
        var flyout = new Flyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft };

        foreach (var hex in HabitCreationService.PresetColors)
        {
            var c = hex;
            var selected = c.Equals(ViewModel.ColorHue, StringComparison.OrdinalIgnoreCase);
            var ring = new Border
            {
                Width = 32,
                Height = 32,
                CornerRadius = new CornerRadius(16),
                BorderThickness = new Thickness(2),
                BorderBrush = selected ? new SolidColorBrush(Microsoft.UI.Colors.White) : new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                Padding = new Thickness(3),
                Child = new Ellipse { Fill = Ui.Brush(c) }
            };
            var btn = new Button
            {
                Content = ring,
                Padding = new Thickness(0),
                MinWidth = 0,
                MinHeight = 0,
                CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0)
            };
            btn.Click += (_, _) =>
            {
                ViewModel.ColorHue = c;
                flyout.Hide();
            };
            wrap.Children.Add(btn);
        }

        flyout.Content = wrap;
        flyout.ShowAt(ColorTokenBtn);
    }

    private void OnKindTokenClick(object sender, RoutedEventArgs e)
    {
        var panel = new StackPanel { Spacing = 8, Width = 276 };
        var flyout = new Flyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft };

        var targetPanel = new Grid { ColumnSpacing = 8, Visibility = ViewModel.HasNumericTarget ? Visibility.Visible : Visibility.Collapsed };
        targetPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        targetPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var targetBox = new NumberBox { Header = Ui.T("editor.target"), Minimum = 1, Maximum = 100000, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact, Value = ViewModel.Target };
        targetBox.ValueChanged += (_, args) => { if (!double.IsNaN(args.NewValue)) ViewModel.Target = (int)args.NewValue; };
        var unitBox = new TextBox { Header = Ui.T("editor.unit"), MaxLength = 12, Text = ViewModel.Unit ?? string.Empty, CornerRadius = new CornerRadius(8) };
        unitBox.TextChanged += (_, _) => ViewModel.Unit = unitBox.Text;

        targetPanel.Children.Add(targetBox);
        Grid.SetColumn(unitBox, 1);
        targetPanel.Children.Add(unitBox);

        for (var i = 0; i < KindKeys.Length; i++)
        {
            var kind = (HabitKind)i;
            var active = ViewModel.Kind == kind;
            var rowBtn = MakeMenuRow(Ui.T(KindKeys[i]), active, () =>
            {
                ViewModel.Kind = kind;
                targetPanel.Visibility = ViewModel.HasNumericTarget ? Visibility.Visible : Visibility.Collapsed;
                if (!ViewModel.HasNumericTarget) flyout.Hide();
            });
            panel.Children.Add(rowBtn);
        }

        panel.Children.Add(targetPanel);
        flyout.Content = panel;
        flyout.ShowAt(KindTokenBtn);
    }

    private void OnFreqTokenClick(object sender, RoutedEventArgs e)
    {
        var panel = new StackPanel { Spacing = 8, Width = 286 };
        var flyout = new Flyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft };

        var extraHost = new StackPanel { Spacing = 8 };

        void RebuildExtra()
        {
            extraHost.Children.Clear();
            if (ViewModel.FrequencyType == FrequencyType.WeekDays)
            {
                var daysRow = new Controls.WrapPanel { HorizontalSpacing = 4, VerticalSpacing = 4 };
                var days = new[]
                {
                    (DayOfWeek.Monday, "day.mon"), (DayOfWeek.Tuesday, "day.tue"), (DayOfWeek.Wednesday, "day.wed"),
                    (DayOfWeek.Thursday, "day.thu"), (DayOfWeek.Friday, "day.fri"), (DayOfWeek.Saturday, "day.sat"), (DayOfWeek.Sunday, "day.sun")
                };
                foreach (var (d, k) in days)
                {
                    var day = d;
                    var flag = Core.Models.DayOfWeekMaskExtensions.ToMask(day);
                    var t = new ToggleButton
                    {
                        Content = Ui.T(k),
                        IsChecked = ViewModel.WeekDays.HasFlag(flag),
                        Padding = new Thickness(8, 4, 8, 4),
                        MinWidth = 36,
                        FontSize = 11.5,
                        Style = (Style)Application.Current.Resources["ChipStyle"]
                    };
                    t.Click += (_, _) => ViewModel.ToggleWeekDay(day);
                    daysRow.Children.Add(t);
                }
                extraHost.Children.Add(daysRow);
            }
            else if (ViewModel.FrequencyType == FrequencyType.TimesPerWeek)
            {
                var nb = new NumberBox { Header = Ui.T("editor.freq.times"), Minimum = 1, Maximum = 6, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact, Value = ViewModel.TimesPerWeek };
                nb.ValueChanged += (_, a) => { if (!double.IsNaN(a.NewValue)) ViewModel.TimesPerWeek = (int)a.NewValue; };
                extraHost.Children.Add(nb);
            }
            else if (ViewModel.FrequencyType == FrequencyType.TimesPerMonth)
            {
                var nb = new NumberBox { Header = Ui.T("editor.freq.times"), Minimum = 1, Maximum = 27, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact, Value = ViewModel.TimesPerMonth };
                nb.ValueChanged += (_, a) => { if (!double.IsNaN(a.NewValue)) ViewModel.TimesPerMonth = (int)a.NewValue; };
                extraHost.Children.Add(nb);
            }
            else if (ViewModel.FrequencyType == FrequencyType.EveryNDays)
            {
                var nb = new NumberBox { Header = Ui.T("editor.freq.interval"), Minimum = 2, Maximum = 30, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact, Value = ViewModel.IntervalDays };
                nb.ValueChanged += (_, a) => { if (!double.IsNaN(a.NewValue)) ViewModel.IntervalDays = (int)a.NewValue; };
                extraHost.Children.Add(nb);
            }
        }

        for (var i = 0; i < FreqKeys.Length; i++)
        {
            var ft = (FrequencyType)i;
            panel.Children.Add(MakeMenuRow(Ui.T(FreqKeys[i]), ViewModel.FrequencyType == ft, () =>
            {
                ViewModel.FrequencyType = ft;
                RebuildExtra();
                if (ft == FrequencyType.Daily) flyout.Hide();
            }));
        }

        RebuildExtra();
        panel.Children.Add(extraHost);
        flyout.Content = panel;
        flyout.ShowAt(FreqTokenBtn);
    }

    private void OnTimeTokenClick(object sender, RoutedEventArgs e)
    {
        var panel = new StackPanel { Spacing = 4, Width = 200 };
        var flyout = new Flyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft };

        for (var i = 0; i < TimeKeys.Length; i++)
        {
            var tod = (TimeOfDay)i;
            panel.Children.Add(MakeMenuRow(Ui.T(TimeKeys[i]), ViewModel.TimeOfDay == tod, () =>
            {
                ViewModel.TimeOfDay = tod;
                flyout.Hide();
            }));
        }

        flyout.Content = panel;
        flyout.ShowAt(TimeTokenBtn);
    }

    private void OnReminderTokenClick(object sender, RoutedEventArgs e)
    {
        var panel = new StackPanel { Spacing = 10, Width = 310 };
        var list = new StackPanel { Spacing = 8 };
        var addBtn = new Button
        {
            Content = "＋ " + Ui.T("editor.reminder.add"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Style = (Style)Application.Current.Resources["GhostButtonStyle"]
        };

        void Rebuild()
        {
            list.Children.Clear();
            foreach (var r in ViewModel.Reminders.ToList())
            {
                var rem = r;
                var row = new Grid { ColumnSpacing = 8 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var picker = new TimePicker { Time = rem.Time.ToTimeSpan(), MinuteIncrement = 5, ClockIdentifier = "24HourClock" };
                picker.TimeChanged += (_, args) => rem.Time = TimeOnly.FromTimeSpan(args.NewTime);
                var del = new Button { Content = "✕", Padding = new Thickness(8, 4, 8, 4), Style = (Style)Application.Current.Resources["GhostButtonStyle"] };
                del.Click += (_, _) => { ViewModel.RemoveReminder(rem); Rebuild(); SyncTokens(); };

                row.Children.Add(picker);
                Grid.SetColumn(del, 1);
                row.Children.Add(del);
                list.Children.Add(row);
            }
            addBtn.IsEnabled = ViewModel.CanAddReminder;
            SyncTokens();
        }

        addBtn.Click += (_, _) => { ViewModel.AddReminder(); Rebuild(); };
        Rebuild();
        panel.Children.Add(list);
        panel.Children.Add(addBtn);

        new Flyout { Content = panel, Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft }.ShowAt(ReminderTokenBtn);
    }

    private void OnSubstepsTokenClick(object sender, RoutedEventArgs e)
    {
        var panel = new StackPanel { Spacing = 10, Width = 300 };
        var list = new StackPanel { Spacing = 6 };
        var input = new TextBox { PlaceholderText = Ui.T("substeps.addPlaceholder"), MaxLength = 80, CornerRadius = new CornerRadius(9) };
        var addBtn = new Button { Content = "＋", Padding = new Thickness(12, 6, 12, 6), Style = (Style)Application.Current.Resources["GhostButtonStyle"] };

        void Rebuild()
        {
            list.Children.Clear();
            foreach (var step in ViewModel.Substeps.ToList())
            {
                var s = step;
                var row = new Grid { ColumnSpacing = 8 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(new TextBlock { Text = "• " + s.Title, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                var del = new Button { Content = "✕", Padding = new Thickness(7, 2, 7, 2), Style = (Style)Application.Current.Resources["GhostButtonStyle"] };
                del.Click += (_, _) => { ViewModel.Substeps.Remove(s); Rebuild(); SyncTokens(); };
                Grid.SetColumn(del, 1);
                row.Children.Add(del);
                list.Children.Add(row);
            }
            addBtn.IsEnabled = ViewModel.CanAddSubstep;
            input.IsEnabled = ViewModel.CanAddSubstep;
            SyncTokens();
        }

        void Add()
        {
            var title = input.Text.Trim();
            if (string.IsNullOrEmpty(title) || !ViewModel.CanAddSubstep) return;
            ViewModel.Substeps.Add(new HabitSubstep(Guid.CreateVersion7(), title, ViewModel.Substeps.Count));
            input.Text = string.Empty;
            Rebuild();
        }

        addBtn.Click += (_, _) => Add();
        input.KeyDown += (_, args) => { if (args.Key == VirtualKey.Enter) Add(); };

        var addRow = new Grid { ColumnSpacing = 6 };
        addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        addRow.Children.Add(input);
        Grid.SetColumn(addBtn, 1);
        addRow.Children.Add(addBtn);

        Rebuild();
        panel.Children.Add(new TextBlock { Text = Ui.T("substeps.title"), FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        panel.Children.Add(list);
        panel.Children.Add(addRow);

        new Flyout { Content = panel, Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft }.ShowAt(SubstepsTokenBtn);
    }

    private void OnMoreTokenClick(object sender, RoutedEventArgs e)
    {
        var panel = new StackPanel { Spacing = 10, Width = 320 };

        ToggleSwitch MakeToggle(string label, bool initial, Action<bool> set)
        {
            var ts = new ToggleSwitch { Header = label, IsOn = initial };
            ts.Toggled += (_, _) => { set(ts.IsOn); SyncTokens(); };
            return ts;
        }

        panel.Children.Add(MakeToggle(Ui.T("editor.skipWeekends"), ViewModel.SkipWeekends, v => ViewModel.SkipWeekends = v));
        panel.Children.Add(MakeToggle(Ui.T("editor.isDiscreet"), ViewModel.IsDiscreet, v => ViewModel.IsDiscreet = v));
        panel.Children.Add(MakeToggle(Ui.T("editor.allowFreeze"), ViewModel.AllowFreeze, v => ViewModel.AllowFreeze = v));
        panel.Children.Add(MakeToggle(Ui.T("editor.askMood"), ViewModel.AskMood, v => ViewModel.AskMood = v));
        panel.Children.Add(MakeToggle(Ui.T("editor.allowNotes"), ViewModel.AllowNotes, v => ViewModel.AllowNotes = v));

        // Evolving Phases (PRO)
        var phasesList = new StackPanel { Spacing = 4 };
        var addPhase = new Button
        {
            Content = "＋ " + Ui.T("phases.add") + " (PRO)",
            IsEnabled = ViewModel.CanUsePhases,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Style = (Style)Application.Current.Resources["GhostButtonStyle"]
        };

        void RebuildPhases()
        {
            phasesList.Children.Clear();
            foreach (var p in ViewModel.Phases.ToList())
            {
                var phase = p;
                var row = new Grid { ColumnSpacing = 8 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(new TextBlock { Text = $"{phase.Label} · {phase.TargetValue} {phase.Unit ?? ViewModel.Unit} · {phase.DurationDays}d", FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
                var del = new Button { Content = "✕", Padding = new Thickness(6, 2, 6, 2), Style = (Style)Application.Current.Resources["GhostButtonStyle"] };
                del.Click += (_, _) => { ViewModel.Phases.Remove(phase); RebuildPhases(); SyncTokens(); };
                Grid.SetColumn(del, 1);
                row.Children.Add(del);
                phasesList.Children.Add(row);
            }
            SyncTokens();
        }

        addPhase.Click += (_, _) =>
        {
            if (!ViewModel.CanUsePhases) return;
            var nextOrder = ViewModel.Phases.Count + 1;
            var baseTarget = Math.Max(1, ViewModel.Target);
            var nextTarget = ViewModel.Phases.Count == 0 ? baseTarget : ViewModel.Phases[^1].TargetValue + Math.Max(1, baseTarget / 2);
            ViewModel.Phases.Add(new HabitPhase(nextOrder, $"Phase {nextOrder}", nextTarget, string.IsNullOrWhiteSpace(ViewModel.Unit) ? null : ViewModel.Unit.Trim(), 14));
            RebuildPhases();
        };
        RebuildPhases();

        var tagsBox = new TextBox { Header = Ui.T("editor.tags"), PlaceholderText = Ui.T("editor.tags.hint"), Text = ViewModel.TagsText ?? string.Empty, CornerRadius = new CornerRadius(9) };
        tagsBox.TextChanged += (_, _) => ViewModel.TagsText = tagsBox.Text;

        var startPicker = new CalendarDatePicker { Header = Ui.T("editor.startDate"), HorizontalAlignment = HorizontalAlignment.Stretch, Date = new DateTimeOffset(ViewModel.StartDate.ToDateTime(TimeOnly.MinValue)) };
        startPicker.DateChanged += (_, args) => { if (args.NewDate is { } d) ViewModel.StartDate = DateOnly.FromDateTime(d.DateTime); };

        panel.Children.Add(phasesList);
        panel.Children.Add(addPhase);
        panel.Children.Add(tagsBox);
        panel.Children.Add(startPicker);

        var scroll = new ScrollViewer { MaxHeight = 360, Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        new Flyout { Content = scroll, Placement = FlyoutPlacementMode.BottomEdgeAlignedRight }.ShowAt(MoreTokenBtn);
    }

    private static Button MakeMenuRow(string text, bool selected, Action onClick)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(new TextBlock { Text = text, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center });
        if (selected)
        {
            var check = new FontIcon { Glyph = "\uE73E", FontSize = 11, Foreground = (Brush)Application.Current.Resources["AccentBrandBrush"] };
            Grid.SetColumn(check, 1);
            row.Children.Add(check);
        }

        var btn = new Button
        {
            Content = row,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(10, 7, 10, 7),
            CornerRadius = new CornerRadius(8),
            Background = selected ? new SolidColorBrush(Windows.UI.Color.FromArgb(24, 255, 255, 255)) : new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0)
        };
        btn.Click += (_, _) => onClick();
        return btn;
    }
}
