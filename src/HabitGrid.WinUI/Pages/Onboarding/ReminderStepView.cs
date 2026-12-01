using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Controls;
using HabitGrid.WinUI.Controls.Studio;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HabitGrid.WinUI.Pages.Onboarding;

/// <summary>Bước 5 — Chọn lịch nhắc nhở, bật/tắt Desktop Widget khi khởi động Windows, và hiển thị lỗi nếu hoàn tất thất bại.</summary>
public sealed class ReminderStepView : UserControl
{
    private static readonly string[] ReminderKeys =
    [
        "reminder.none",
        "reminder.morning",
        "reminder.evening",
        "reminder.custom"
    ];

    private readonly OnboardingViewModel _vm;
    private readonly TextBlock _titleBlock;
    private readonly TextBlock _bodyBlock;
    private readonly Border _chipHost = new();
    private readonly TimePicker _timePicker;
    private readonly TextBlock _widgetTitleBlock;
    private readonly TextBlock _widgetBodyBlock;
    private readonly TextBlock _widgetToggleLabel;
    private readonly ToggleSwitch _widgetToggle;
    private readonly StudioToastControl _errorBar;

    private ChipGroup? _reminderChips;
    private string? _chipsLanguage;
    private bool _syncing;

    public ReminderStepView(OnboardingViewModel vm)
    {
        _vm = vm ?? throw new ArgumentNullException(nameof(vm));
        IsTabStop = false;

        var root = new StackPanel
        {
            Spacing = 14,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        var header = new StackPanel { Spacing = 4 };
        _titleBlock = new TextBlock
        {
            Style = ResStyle("PageTitleStyle"),
            TextWrapping = TextWrapping.Wrap
        };
        _bodyBlock = new TextBlock
        {
            Style = ResStyle("BodySecondaryTextStyle"),
            TextWrapping = TextWrapping.Wrap
        };
        header.Children.Add(_titleBlock);
        header.Children.Add(_bodyBlock);
        root.Children.Add(header);

        root.Children.Add(_chipHost);

        _timePicker = new TimePicker
        {
            ClockIdentifier = "24HourClock",
            MinuteIncrement = 5,
            Visibility = Visibility.Collapsed
        };
        _timePicker.TimeChanged += (_, e) =>
        {
            if (_syncing)
            {
                return;
            }

            _vm.CustomReminderTime = TimeOnly.FromTimeSpan(e.NewTime);
            StateChanged?.Invoke(this, EventArgs.Empty);
        };
        root.Children.Add(_timePicker);

        // Desktop Widget GlassCard
        _widgetTitleBlock = new TextBlock
        {
            Style = ResStyle("CardTitleTextStyle"),
            FontSize = 15,
            VerticalAlignment = VerticalAlignment.Center
        };
        _widgetBodyBlock = new TextBlock
        {
            Style = ResStyle("BodySecondaryTextStyle"),
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 19
        };
        _widgetToggleLabel = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = ResBrush("TextPrimaryBrush"),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        _widgetToggle = new ToggleSwitch
        {
            OnContent = string.Empty,
            OffContent = string.Empty,
            MinWidth = 0,
            VerticalAlignment = VerticalAlignment.Center
        };
        _widgetToggle.Toggled += (_, _) =>
        {
            if (_syncing)
            {
                return;
            }

            _vm.EnableDesktopWidget = _widgetToggle.IsOn;
            StateChanged?.Invoke(this, EventArgs.Empty);
        };

        var widgetToggleRow = new Grid { ColumnSpacing = 12, Margin = new Thickness(0, 4, 0, 0) };
        widgetToggleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        widgetToggleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        widgetToggleRow.Children.Add(_widgetToggleLabel);
        Grid.SetColumn(_widgetToggle, 1);
        widgetToggleRow.Children.Add(_widgetToggle);

        var widgetStack = new StackPanel { Spacing = 8 };
        widgetStack.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Children =
            {
                new Border
                {
                    Width = 30,
                    Height = 30,
                    CornerRadius = new CornerRadius(15),
                    Background = ResBrush("AccentTintBrush"),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new FontIcon
                    {
                        Glyph = "\uE718",
                        FontSize = 14,
                        Foreground = ResBrush("AccentBrandBrush"),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                },
                _widgetTitleBlock
            }
        });
        widgetStack.Children.Add(_widgetBodyBlock);
        widgetStack.Children.Add(widgetToggleRow);

        var widgetSection = new Border
        {
            Background = ResBrush("InspectorBrush"),
            BorderBrush = ResBrush("BorderSubtleBrush"),
            BorderThickness = new Thickness(0, 1, 0, 1),
            Padding = new Thickness(0, 14, 0, 14),
            Child = widgetStack
        };
        root.Children.Add(widgetSection);

        _errorBar = new StudioToastControl
        {
            Severity = InfoBarSeverity.Warning,
            IsOpen = false,
            IsClosable = true
        };
        root.Children.Add(_errorBar);

        Content = root;

        Refresh();
    }

    public event EventHandler? StateChanged;

    public void ShowError(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            _errorBar.IsOpen = false;
            _errorBar.Message = string.Empty;
        }
        else
        {
            _errorBar.Message = message;
            _errorBar.IsOpen = true;
        }
    }

    public void Refresh()
    {
        _syncing = true;
        try
        {
            _titleBlock.Text = Ui.T("onboarding.reminder.title");
            _bodyBlock.Text = Ui.T("onboarding.reminder.body");

            var lang = Ui.Loc.Language;
            if (_reminderChips is null || !string.Equals(_chipsLanguage, lang, StringComparison.OrdinalIgnoreCase))
            {
                _chipsLanguage = lang;
                _reminderChips = BuildReminderChips();
                _chipHost.Child = _reminderChips;
            }

            _reminderChips.SelectedIndex = (int)_vm.ReminderChoice;

            _timePicker.Time = _vm.CustomReminderTime.ToTimeSpan();
            _timePicker.Visibility = _vm.ReminderChoice == ReminderChoice.Custom ? Visibility.Visible : Visibility.Collapsed;
            AutomationProperties.SetName(_timePicker, Ui.T("reminder.custom"));

            _widgetTitleBlock.Text = Ui.T("onboarding.widget.title");
            _widgetBodyBlock.Text = Ui.T("onboarding.widget.body");

            var toggleLabel = Ui.T("onboarding.widget.toggle");
            _widgetToggleLabel.Text = toggleLabel;
            _widgetToggle.IsOn = _vm.EnableDesktopWidget;
            AutomationProperties.SetName(_widgetToggle, toggleLabel);
        }
        finally
        {
            _syncing = false;
        }
    }

    private ChipGroup BuildReminderChips()
    {
        var group = new ChipGroup { MinChipWidth = 145 };
        foreach (var key in ReminderKeys)
        {
            group.Add(Ui.T(key));
        }

        group.SelectionChanged += (_, _) =>
        {
            if (_syncing || group.SelectedIndex < 0)
            {
                return;
            }

            _vm.ReminderChoice = (ReminderChoice)group.SelectedIndex;
            _timePicker.Visibility = _vm.ReminderChoice == ReminderChoice.Custom ? Visibility.Visible : Visibility.Collapsed;
            StateChanged?.Invoke(this, EventArgs.Empty);
        };

        return group;
    }

    private static Style ResStyle(string key) => (Style)Application.Current.Resources[key];

    private static Brush ResBrush(string key) => (Brush)Application.Current.Resources[key];
}
