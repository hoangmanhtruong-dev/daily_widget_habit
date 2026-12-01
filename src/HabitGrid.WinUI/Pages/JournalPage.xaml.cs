using HabitGrid.Core.Domain.Journal;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.Theming;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Windows.UI;

namespace HabitGrid.WinUI.Pages;

/// <summary>
/// Trang Nhật ký Graphite Teal Bento:
/// - Desktop (&gt;= 960 DIP): 4* Trái (Danh sách ngày + tìm kiếm trực tiếp) | 8* Phải (Trình soạn thảo nền đặc #1D2A44).
/// - Narrow (&lt; 960 DIP): chuyển mượt giữa Danh sách và Trình soạn thảo qua nút Quay lại (&lt; Nhật ký / &lt; Entries) mà không mất bản nháp.
/// - Giữ nguyên tự lưu 0,8s, Ctrl+S, tiếng Việt Unicode, khóa PIN / Windows Hello và lưu cục bộ.
/// </summary>
public sealed partial class JournalPage : Page, ILocalizablePage
{
    private const double SplitBreakpoint = 960;
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons");

    private static readonly Color[] MoodColors =
    [
        Color.FromArgb(0xFF, 0xF8, 0x71, 0x71), // 1 - Rough
        Color.FromArgb(0xFF, 0xFB, 0xBF, 0x24), // 2 - Low
        Color.FromArgb(0xFF, 0x94, 0xA3, 0xB8), // 3 - Okay
        Color.FromArgb(0xFF, 0x38, 0xBD, 0xF8), // 4 - Good
        Color.FromArgb(0xFF, 0x94, 0xF5, 0xD3), // 5 - Great (Teal)
    ];

    private static readonly (string Emoji, string ViLabel, string EnLabel)[] MoodChoices =
    [
        ("😞", "Tệ", "Rough"),
        ("😕", "Trầm", "Low"),
        ("😐", "Ổn", "Okay"),
        ("🙂", "Tốt", "Good"),
        ("🤩", "Tuyệt", "Great")
    ];

    private readonly ThemeService _theme = App.Host.Get<ThemeService>();
    private readonly DispatcherTimerLite _saveTimer;
    private readonly DispatcherTimerLite _searchTimer;

    private TextBox? _editor;
    private TextBox? _searchBox;
    private StackPanel? _listStack;
    private TextBlock? _status;
    private TextBlock? _statsText;
    private Grid? _splitGrid;
    private ColumnDefinition? _leftColDef;
    private ColumnDefinition? _rightColDef;
    private FrameworkElement? _leftPane;
    private FrameworkElement? _rightPane;
    private Button? _narrowBackBtn;
    private string _pendingSearchQuery = string.Empty;
    private int? _mood;
    private bool _loading;
    private bool _dirty;
    private bool _wide = true;
    private bool _narrowShowingList;

    public JournalPage()
    {
        Model = App.Host.Get<JournalModel>();
        InitializeComponent();
        NavigationCacheMode = NavigationCacheMode.Disabled;
        _saveTimer = new DispatcherTimerLite(DispatcherQueue, TimeSpan.FromMilliseconds(800), async () => await FlushAsync());
        _searchTimer = new DispatcherTimerLite(DispatcherQueue, TimeSpan.FromMilliseconds(200), async () => await RunLiveSearchAsync());
        SizeChanged += (_, e) => ApplyResponsiveState(e.NewSize.Width);
    }

    public JournalModel Model { get; }

    /// <summary>Hoàn tất khi đã nạp và dựng xong (smoke test chờ).</summary>
    public Task Ready { get; private set; } = Task.CompletedTask;

    /// <summary>Ô soạn thảo hiện tại (cho smoke test).</summary>
    public TextBox? Editor => _editor;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _theme.Changed += OnThemeChanged;
        Ready = ReloadAsync(() => Model.LoadAsync());
    }

    protected override async void OnNavigatingFrom(NavigatingCancelEventArgs e)
    {
        base.OnNavigatingFrom(e);
        _theme.Changed -= OnThemeChanged;
        _searchTimer.Stop();
        await FlushAsync();
    }

    private async void OnThemeChanged(object? sender, ThemePalette palette)
    {
        await FlushAsync();
        Build();
    }

    private async Task ReloadAsync(Func<Task> load)
    {
        try
        {
            await FlushAsync();
            await load();
            Build();
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Mở trang Nhật ký lỗi", ex);
        }
    }

    /// <summary>Lưu ngay nếu có thay đổi chưa lưu.</summary>
    public async Task FlushAsync()
    {
        _saveTimer.Stop();

        if (!_dirty || _editor is null)
        {
            return;
        }

        _dirty = false;

        try
        {
            await Model.SaveAsync(_editor.Text, _mood);

            if (_status is not null)
            {
                _status.Text = Ui.T("journal.saved");
            }
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Lưu nhật ký lỗi", ex);

            if (_status is not null)
            {
                _status.Text = Ui.T("journal.failed");
            }
        }
    }

    private static bool IsVi => Ui.CurrentCulture.TwoLetterISOLanguageName.Equals("vi", StringComparison.OrdinalIgnoreCase);

    private static string L(string vi, string en) => IsVi ? vi : en;

    private static Style Sty(string key) => (Style)Application.Current.Resources[key];

    private static Brush Res(string key) => (Brush)Application.Current.Resources[key];

    private static CornerRadius Radius(string key) => (CornerRadius)Application.Current.Resources[key];

    private SolidColorBrush OpaqueEditorBrush() => _theme.Palette.IsDark
        ? new SolidColorBrush(Color.FromArgb(0xFF, 0x1D, 0x2A, 0x44))
        : new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));

    private static Border Hairline() => new()
    {
        Height = 1,
        Background = Res("StrokeSubtleBrush"),
        HorizontalAlignment = HorizontalAlignment.Stretch
    };

    private static FontIcon GlyphIcon(string glyph, double size, Brush? foreground = null)
    {
        var icon = new FontIcon { FontFamily = IconFont, Glyph = glyph, FontSize = size };
        if (foreground is not null)
        {
            icon.Foreground = foreground;
        }
        return icon;
    }

    private void BuildLockOverlay(Services.PrivacyLockService privacy)
    {
        var card = new Border
        {
            Style = Sty("BentoModuleBorder"),
            MaxWidth = 380,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(28, 24, 28, 24)
        };

        var stack = new StackPanel { Spacing = 14 };
        stack.Children.Add(new TextBlock { Text = "🔒", FontSize = 40, HorizontalAlignment = HorizontalAlignment.Center });
        stack.Children.Add(new TextBlock
        {
            Text = Ui.T("privacy.lock.title"),
            Style = Sty("TitleDisplayTextStyle"),
            HorizontalAlignment = HorizontalAlignment.Center
        });
        stack.Children.Add(new TextBlock
        {
            Text = Ui.T("privacy.lock.subtitle"),
            Style = Sty("BodySecondaryTextStyle"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        });

        var pinBox = new PasswordBox
        {
            PlaceholderText = Ui.T("privacy.lock.pinPlaceholder"),
            MaxLength = 6
        };
        var errText = new TextBlock
        {
            Foreground = Res("WarningBrush"),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed
        };

        var unlockBtn = new Button
        {
            Content = Ui.T("privacy.lock.unlock"),
            Style = Sty("PrimaryCtaStyle"),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        unlockBtn.Click += async (_, _) =>
        {
            var res = await privacy.VerifyPinAsync(pinBox.Password);
            if (res.Succeeded)
            {
                Build();
            }
            else if (res.CooldownRemaining > TimeSpan.Zero)
            {
                errText.Text = Ui.Loc.Format("privacy.lock.cooldown", (int)Math.Ceiling(res.CooldownRemaining.TotalSeconds));
                errText.Visibility = Visibility.Visible;
            }
            else
            {
                errText.Text = Ui.T("privacy.lock.wrongPin");
                errText.Visibility = Visibility.Visible;
            }
        };

        stack.Children.Add(pinBox);
        stack.Children.Add(errText);
        stack.Children.Add(unlockBtn);

        if (privacy.IsWindowsHelloEnabled && privacy.CanUseWindowsHello)
        {
            var helloBtn = new Button
            {
                Content = "🪪 " + Ui.T("privacy.lock.windowsHello"),
                Style = Sty("MonochromePillButton"),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            helloBtn.Click += async (_, _) =>
            {
                if (await privacy.UnlockWithWindowsHelloAsync(Ui.T("privacy.lock.subtitle")))
                {
                    Build();
                }
            };
            stack.Children.Add(helloBtn);
        }

        card.Child = stack;
        RootHost.Children.Add(card);
    }

    private void Build()
    {
        RootHost.Children.Clear();
        _splitGrid = null;
        _leftPane = null;
        _rightPane = null;
        _narrowBackBtn = null;

        var privacy = App.Host.Get<Services.PrivacyLockService>();
        if (privacy.RequiresUnlock)
        {
            BuildLockOverlay(privacy);
            return;
        }

        _wide = ActualWidth == 0 || ActualWidth >= SplitBreakpoint;

        _splitGrid = new Grid
        {
            Padding = new Thickness(18, 12, 18, 24),
            ColumnSpacing = 14
        };
        _leftColDef = new ColumnDefinition();
        _rightColDef = new ColumnDefinition();
        _splitGrid.ColumnDefinitions.Add(_leftColDef);
        _splitGrid.ColumnDefinitions.Add(_rightColDef);

        _leftPane = BuildLeftPane();
        Grid.SetColumn(_leftPane, 0);
        _splitGrid.Children.Add(_leftPane);

        _rightPane = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = BuildRightEditorCard()
        };
        Grid.SetColumn(_rightPane, 1);
        _splitGrid.Children.Add(_rightPane);

        RootHost.Children.Add(_splitGrid);
        ApplyResponsiveLayoutVisuals();
    }

    private void ApplyResponsiveState(double width)
    {
        if (width <= 0 || _splitGrid is null) return;
        var wide = width >= SplitBreakpoint;
        if (wide != _wide)
        {
            _wide = wide;
            ApplyResponsiveLayoutVisuals();
        }
    }

    private void ApplyResponsiveLayoutVisuals()
    {
        if (_splitGrid is null || _leftColDef is null || _rightColDef is null || _leftPane is null || _rightPane is null)
        {
            return;
        }

        if (_wide)
        {
            _leftColDef.Width = new GridLength(4, GridUnitType.Star);
            _rightColDef.Width = new GridLength(8, GridUnitType.Star);
            _splitGrid.ColumnSpacing = 14;
            _leftPane.Visibility = Visibility.Visible;
            _rightPane.Visibility = Visibility.Visible;
            if (_narrowBackBtn is not null)
            {
                _narrowBackBtn.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            _splitGrid.ColumnSpacing = 0;
            if (_narrowShowingList)
            {
                _leftColDef.Width = new GridLength(1, GridUnitType.Star);
                _rightColDef.Width = new GridLength(0);
                _leftPane.Visibility = Visibility.Visible;
                _rightPane.Visibility = Visibility.Collapsed;
            }
            else
            {
                _leftColDef.Width = new GridLength(0);
                _rightColDef.Width = new GridLength(1, GridUnitType.Star);
                _leftPane.Visibility = Visibility.Collapsed;
                _rightPane.Visibility = Visibility.Visible;
            }

            if (_narrowBackBtn is not null)
            {
                _narrowBackBtn.Visibility = Visibility.Visible;
            }
        }
    }

    // ---------- Left Pane (4*): Entry List + Live Search ----------

    private FrameworkElement BuildLeftPane()
    {
        var pane = new Border
        {
            Style = Sty("BentoModuleBorder"),
            Padding = new Thickness(0)
        };

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new StackPanel { Spacing = 12, Padding = new Thickness(16, 16, 16, 12) };
        var titleRow = new Grid { ColumnSpacing = 8 };
        titleRow.ColumnDefinitions.Add(new ColumnDefinition());
        titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        titleRow.Children.Add(new TextBlock
        {
            Text = Ui.T("journal.title"),
            Style = Sty("PageTitleStyle"),
            FontSize = 20,
            LineHeight = 26,
            VerticalAlignment = VerticalAlignment.Center
        });

        var nav = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        nav.Children.Add(NavButton("\uE76B", "journal.prev", true, async () =>
        {
            _narrowShowingList = false;
            await Model.ShiftDayAsync(-1);
        }));
        var today = new Button
        {
            Style = Sty("MonochromePillButton"),
            Content = Ui.T("journal.today"),
            FontSize = 12,
            MinHeight = 28,
            Padding = new Thickness(10, 3, 10, 3)
        };
        AutomationProperties.SetName(today, Ui.T("journal.today"));
        today.Click += async (_, _) =>
        {
            _narrowShowingList = false;
            await ReloadAsync(() => Model.LoadAsync(Model.Today));
        };
        nav.Children.Add(today);
        nav.Children.Add(NavButton("\uE76C", "journal.next", Model.CanGoNext, async () =>
        {
            _narrowShowingList = false;
            await Model.ShiftDayAsync(1);
        }));
        Grid.SetColumn(nav, 1);
        titleRow.Children.Add(nav);
        header.Children.Add(titleRow);

        _searchBox = new TextBox
        {
            PlaceholderText = Ui.T("journal.search"),
            Text = Model.Query,
            MaxLength = 60,
            Background = Res("CanvasBrush"),
            BorderBrush = Res("StrokeSubtleBrush"),
            CornerRadius = new CornerRadius(10)
        };
        AutomationProperties.SetName(_searchBox, Ui.T("journal.search"));
        _searchBox.KeyDown += async (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Enter)
            {
                _searchTimer.Stop();
                _pendingSearchQuery = _searchBox.Text;
                await RunLiveSearchAsync();
            }
        };
        _searchBox.TextChanged += (_, _) =>
        {
            _pendingSearchQuery = _searchBox.Text;
            _searchTimer.Restart();
        };
        header.Children.Add(_searchBox);
        Grid.SetRow(header, 0);
        layout.Children.Add(header);

        var divider = Hairline();
        Grid.SetRow(divider, 1);
        layout.Children.Add(divider);

        _listStack = new StackPanel { Spacing = 4, Padding = new Thickness(10, 10, 10, 14) };
        PopulateEntryList();

        var listScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _listStack
        };
        Grid.SetRow(listScroll, 2);
        layout.Children.Add(listScroll);

        pane.Child = layout;
        return pane;
    }

    private async Task RunLiveSearchAsync()
    {
        try
        {
            await Model.SearchAsync(_pendingSearchQuery);
            PopulateEntryList();
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Tìm kiếm nhật ký lỗi", ex);
        }
    }

    private void PopulateEntryList()
    {
        if (_listStack is null) return;
        _listStack.Children.Clear();

        if (Model.Entries.Count == 0)
        {
            _listStack.Children.Add(new TextBlock
            {
                Text = Model.Query.Length > 0 ? Ui.T("journal.noResults") : Ui.T("journal.empty"),
                Style = Sty("BodySecondaryTextStyle"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(8, 8, 8, 8)
            });
            return;
        }

        foreach (var entry in Model.Entries.Take(60))
        {
            _listStack.Children.Add(BuildListRow(entry));
        }
    }

    private Button NavButton(string glyph, string nameKey, bool enabled, Func<Task> action)
    {
        var button = new Button
        {
            Style = Sty("MonochromePillButton"),
            Content = GlyphIcon(glyph, 11),
            Padding = new Thickness(8, 4, 8, 4),
            MinHeight = 28,
            IsEnabled = enabled
        };
        AutomationProperties.SetName(button, Ui.T(nameKey));
        button.Click += async (_, _) => await ReloadAsync(action);
        return button;
    }

    private FrameworkElement BuildListRow(JournalEntry entry)
    {
        var selected = entry.Day == Model.SelectedDay;
        var row = new Grid { ColumnSpacing = 10 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());

        UIElement indicator = entry.Mood is { } m
            ? new Microsoft.UI.Xaml.Shapes.Ellipse
            {
                Width = 9,
                Height = 9,
                Fill = new SolidColorBrush(MoodColors[Math.Clamp(m - 1, 0, MoodColors.Length - 1)]),
                VerticalAlignment = VerticalAlignment.Center
            }
            : GlyphIcon("\uE70F", 12, Res("TextMutedBrush"));
        if (indicator is FrameworkElement fe)
        {
            fe.VerticalAlignment = VerticalAlignment.Center;
        }
        row.Children.Add(indicator);

        var texts = new StackPanel { Spacing = 2 };
        texts.Children.Add(new TextBlock
        {
            Text = Ui.LongDate(entry.Day),
            FontSize = 13,
            FontWeight = selected ? FontWeights.SemiBold : FontWeights.Medium,
            Foreground = selected ? Res("AccentBrandBrush") : Res("TextPrimaryBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        texts.Children.Add(new TextBlock
        {
            Text = entry.Preview(),
            Style = Sty("MetricLabelStyle"),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        Grid.SetColumn(texts, 1);
        row.Children.Add(texts);

        var btn = new Button
        {
            Style = Sty("MacSidebarItemButtonStyle"),
            Height = double.NaN,
            MinHeight = 48,
            Padding = new Thickness(10, 8, 10, 8),
            Background = selected ? Res("AccentTintBrush") : new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderBrush = selected ? Res("BorderActiveBrush") : new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(1),
            Content = row
        };
        AutomationProperties.SetName(btn, $"{Ui.LongDate(entry.Day)}: {entry.Preview(40)}");
        btn.Click += async (_, _) =>
        {
            _narrowShowingList = false;
            await ReloadAsync(() => Model.SelectDayAsync(entry.Day));
        };
        return btn;
    }

    // ---------- Right Pane (8*): Opaque #1D2A44 Journal Editor ----------

    private FrameworkElement BuildRightEditorCard()
    {
        var opaqueBg = OpaqueEditorBrush();

        var stack = new StackPanel
        {
            Spacing = 14,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        // Top bar: Narrow Back button (< Entries) + Date header
        var headerBar = new Grid { ColumnSpacing = 10 };
        headerBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        _narrowBackBtn = new Button
        {
            Style = Sty("MonochromePillButton"),
            Content = "‹ " + L("Nhật ký", "Entries"),
            Padding = new Thickness(12, 5, 12, 5),
            MinHeight = 32,
            FontSize = 12.5,
            Visibility = _wide ? Visibility.Collapsed : Visibility.Visible
        };
        AutomationProperties.SetName(_narrowBackBtn, L("Quay lại danh sách nhật ký", "Back to entries list"));
        _narrowBackBtn.Click += (_, _) =>
        {
            _narrowShowingList = true;
            ApplyResponsiveLayoutVisuals();
        };
        Grid.SetColumn(_narrowBackBtn, 0);
        headerBar.Children.Add(_narrowBackBtn);

        var dateTitle = new TextBlock
        {
            Text = Ui.LongDate(Model.SelectedDay),
            Style = Sty("PageTitleStyle"),
            FontSize = 24,
            LineHeight = 30,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetColumn(dateTitle, 1);
        headerBar.Children.Add(dateTitle);
        stack.Children.Add(headerBar);

        // Mood picker with explicit text labels alongside emojis
        _mood = Model.Current?.Mood;
        var moodsWrap = new HabitGrid.WinUI.Controls.WrapPanel
        {
            HorizontalSpacing = 6,
            VerticalSpacing = 6
        };
        var moodButtons = new List<Button>();

        for (var i = 0; i < MoodColors.Length; i++)
        {
            var value = i + 1;
            var color = MoodColors[i];
            var (emoji, viLabel, enLabel) = MoodChoices[i];
            var labelText = L(viLabel, enLabel);

            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(new TextBlock { Text = emoji, FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
            content.Children.Add(new TextBlock { Text = labelText, FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });

            var btn = new Button
            {
                Content = content,
                Padding = new Thickness(10, 5, 10, 5),
                MinHeight = 30,
                CornerRadius = new CornerRadius(999),
                BorderThickness = new Thickness(1)
            };
            AutomationProperties.SetName(btn, $"{Ui.T("detail.day.mood")}: {labelText} ({value}/5)");
            ApplyMoodButtonVisual(btn, _mood == value, color);
            btn.Click += (_, _) =>
            {
                _mood = _mood == value ? null : value;
                for (var j = 0; j < moodButtons.Count; j++)
                {
                    ApplyMoodButtonVisual(moodButtons[j], _mood == j + 1, MoodColors[j]);
                }
                MarkDirty();
            };
            moodButtons.Add(btn);
            moodsWrap.Children.Add(btn);
        }

        stack.Children.Add(moodsWrap);

        // Formatting toolbar
        var toolbarBorder = new Border
        {
            BorderBrush = Res("StrokeSubtleBrush"),
            BorderThickness = new Thickness(0, 1, 0, 1),
            Padding = new Thickness(0, 8, 0, 8)
        };
        var tools = new HabitGrid.WinUI.Controls.WrapPanel { HorizontalSpacing = 6, VerticalSpacing = 6 };

        foreach (var (glyph, key, insert) in new (string, string, Func<string>)[]
        {
            ("\uE8FD", "journal.tool.bullet", () => "• "),
            ("\uE73A", "journal.tool.todo", () => "☐ "),
            ("\uE823", "journal.tool.time", () => DateTime.Now.ToString("HH:mm", Ui.CurrentCulture) + " "),
            ("\uEB51", "journal.tool.grateful", () => Ui.T("journal.tool.grateful.text") + " ")
        })
        {
            var labelRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            labelRow.Children.Add(GlyphIcon(glyph, 12, Res("TextSecondaryBrush")));
            labelRow.Children.Add(new TextBlock { Text = Ui.T(key), FontSize = 12, Foreground = Res("TextPrimaryBrush") });

            var button = new Button
            {
                Style = Sty("MonochromePillButton"),
                Background = Res("SurfaceBrush"),
                Content = labelRow,
                Padding = new Thickness(10, 4, 10, 4),
                MinHeight = 30
            };
            AutomationProperties.SetName(button, Ui.T(key));
            button.Click += (_, _) => InsertAtCaret(insert());
            tools.Children.Add(button);
        }

        toolbarBorder.Child = tools;
        stack.Children.Add(toolbarBorder);

        // Guided Reflection Prompts
        var prompts = new HabitGrid.WinUI.Controls.WrapPanel { HorizontalSpacing = 6, VerticalSpacing = 6 };
        prompts.Children.Add(new TextBlock
        {
            Text = Ui.T("journal.prompts.title").ToUpperInvariant(),
            Style = Sty("SectionHeaderStyle"),
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0)
        });
        foreach (var prompt in HabitGrid.Core.Domain.JournalPrompts.GetForDay(Model.SelectedDay))
        {
            var cat = Ui.T(prompt.CategoryKey);
            var question = Ui.T(prompt.TextKey);
            var chip = new Button
            {
                Style = Sty("MonochromePillButton"),
                Background = Res("SurfaceBrush"),
                CornerRadius = new CornerRadius(999),
                Content = cat,
                Padding = new Thickness(11, 4, 11, 4),
                MinHeight = 28,
                FontSize = 11.5
            };
            ToolTipService.SetToolTip(chip, question);
            AutomationProperties.SetName(chip, $"{cat}: {question}");
            chip.Click += (_, _) => InsertAtCaret($"> {question}\n");
            prompts.Children.Add(chip);
        }
        stack.Children.Add(prompts);

        // Opaque multi-line Journal Editor (Vietnamese Unicode safe)
        _loading = true;
        _editor = new TextBox
        {
            Text = Model.Current?.Text ?? string.Empty,
            PlaceholderText = Ui.T("journal.placeholder"),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 300,
            FontFamily = (FontFamily)Application.Current.Resources["UiVariableFont"],
            FontSize = 15,
            Padding = new Thickness(4, 8, 4, 14),
            Background = opaqueBg,
            Foreground = Res("TextPrimaryBrush"),
            BorderBrush = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            MaxLength = JournalRules.MaxLength
        };
        _editor.Resources["TextControlBorderThemeThicknessFocused"] = new Thickness(0);
        _editor.Resources["TextControlBackgroundPointerOver"] = opaqueBg;
        _editor.Resources["TextControlBackgroundFocused"] = opaqueBg;
        _editor.Resources["TextControlBorderBrushPointerOver"] = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        _editor.Resources["TextControlBorderBrushFocused"] = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        _loading = false;
        AutomationProperties.SetName(_editor, Ui.T("journal.title"));
        _editor.TextChanged += (_, _) => MarkDirty();
        _editor.KeyDown += async (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.S && Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down))
            {
                e.Handled = true;
                await FlushAsync();
            }
        };
        stack.Children.Add(_editor);

        // Footer (status + Tabular word/char count + Ctrl+S hint)
        var footerHost = new Border
        {
            BorderBrush = Res("StrokeSubtleBrush"),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 10, 0, 2)
        };
        var footer = new Grid();
        footer.ColumnDefinitions.Add(new ColumnDefinition());
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _status = new TextBlock
        {
            Style = Sty("MetricLabelStyle"),
            Text = Model.Current is null ? string.Empty : Ui.T("journal.saved"),
            VerticalAlignment = VerticalAlignment.Center
        };
        footer.Children.Add(_status);

        var rightMeta = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        _statsText = new TextBlock
        {
            Style = Sty("MetricLabelStyle"),
            VerticalAlignment = VerticalAlignment.Center
        };
        Typography.SetNumeralAlignment(_statsText, FontNumeralAlignment.Tabular);
        UpdateWordCount();
        rightMeta.Children.Add(_statsText);

        var kbdHint = new Border
        {
            Background = Res("Surface2Brush"),
            BorderBrush = Res("StrokeSubtleBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 2, 6, 2),
            Child = new TextBlock
            {
                Text = "Ctrl+S",
                FontSize = 11,
                Foreground = Res("TextMutedBrush")
            }
        };
        rightMeta.Children.Add(kbdHint);

        Grid.SetColumn(rightMeta, 1);
        footer.Children.Add(rightMeta);
        footerHost.Child = footer;
        stack.Children.Add(footerHost);

        // Lower Mood Trend + Moments strip
        stack.Children.Add(Hairline());

        var extras = new Grid { ColumnSpacing = 20, Margin = new Thickness(0, 2, 0, 0) };
        extras.ColumnDefinitions.Add(new ColumnDefinition());
        extras.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
        extras.ColumnDefinitions.Add(new ColumnDefinition());

        var moodChart = BuildMoodChart(opaqueBg);
        Grid.SetColumn(moodChart, 0);
        extras.Children.Add(moodChart);

        var midLine = new Border
        {
            Width = 1,
            Background = Res("StrokeSubtleBrush"),
            VerticalAlignment = VerticalAlignment.Stretch
        };
        Grid.SetColumn(midLine, 1);
        extras.Children.Add(midLine);

        var moments = BuildMoments();
        Grid.SetColumn(moments, 2);
        extras.Children.Add(moments);

        stack.Children.Add(extras);

        return new Border
        {
            Background = opaqueBg,
            BorderBrush = Res("StrokeSubtleBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(24, 20, 24, 20),
            Child = stack
        };
    }

    private static void ApplyMoodButtonVisual(Button btn, bool active, Color color)
    {
        btn.Background = active
            ? new SolidColorBrush(Color.FromArgb(0x28, color.R, color.G, color.B))
            : Res("SurfaceBrush");
        btn.BorderBrush = active
            ? new SolidColorBrush(Color.FromArgb(0xCC, color.R, color.G, color.B))
            : Res("StrokeSubtleBrush");
        btn.Foreground = active ? Res("TextPrimaryBrush") : Res("TextSecondaryBrush");
    }

    /// <summary>Chèn chữ vào vị trí con trỏ; đang ở giữa dòng mà chèn gạch đầu dòng/việc cần làm thì xuống dòng trước.</summary>
    private void InsertAtCaret(string text)
    {
        if (_editor is null)
        {
            return;
        }

        var caret = _editor.SelectionStart;
        var before = _editor.Text[..caret];
        var lineStart = before.Length == 0 || before.EndsWith('\r') || before.EndsWith('\n');
        var insert = (!lineStart && text is "• " or "☐ " ? "\r" : string.Empty) + text;
        _editor.Text = before + insert + _editor.Text[caret..];
        _editor.SelectionStart = caret + insert.Length;
        _editor.Focus(FocusState.Programmatic);
    }

    /// <summary>Biểu đồ tâm trạng 30 ngày.</summary>
    private FrameworkElement BuildMoodChart(Brush dotStroke)
    {
        var stack = new StackPanel { Spacing = 10 };
        stack.Children.Add(new TextBlock
        {
            Text = Ui.T("journal.mood.title").ToUpperInvariant(),
            Style = Sty("SectionHeaderStyle"),
            TextWrapping = TextWrapping.Wrap
        });

        var points = Model.MoodTrend;

        if (points.Count == 0)
        {
            stack.Children.Add(new TextBlock { Text = Ui.T("journal.mood.empty"), Style = Sty("BodySecondaryTextStyle"), TextWrapping = TextWrapping.Wrap });
            return stack;
        }

        const double width = 220, height = 108;
        var canvas = new Canvas { Width = width, Height = height, HorizontalAlignment = HorizontalAlignment.Center };
        var first = Model.Today.AddDays(-(JournalModel.MoodDays - 1));
        double X(DateOnly day) => (day.DayNumber - first.DayNumber) / (double)(JournalModel.MoodDays - 1) * (width - 12) + 6;
        double Y(int mood) => height - 8 - ((mood - 1) / 4.0 * (height - 16));

        for (var m = 1; m <= 5; m++)
        {
            var line = new Microsoft.UI.Xaml.Shapes.Line { X1 = 0, X2 = width, Y1 = Y(m), Y2 = Y(m), Stroke = Res("StrokeSubtleBrush"), StrokeThickness = 1 };
            canvas.Children.Add(line);
        }

        var poly = new Microsoft.UI.Xaml.Shapes.Polyline { Stroke = Res("AccentBrandBrush"), StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round };

        foreach (var (day, mood) in points)
        {
            poly.Points.Add(new Windows.Foundation.Point(X(day), Y(mood)));
        }

        canvas.Children.Add(poly);

        foreach (var (day, mood) in points)
        {
            var dot = new Microsoft.UI.Xaml.Shapes.Ellipse
            {
                Width = 8,
                Height = 8,
                Fill = new SolidColorBrush(MoodColors[Math.Clamp(mood - 1, 0, MoodColors.Length - 1)]),
                Stroke = dotStroke,
                StrokeThickness = 1.5
            };
            Canvas.SetLeft(dot, X(day) - 4);
            Canvas.SetTop(dot, Y(mood) - 4);
            ToolTipService.SetToolTip(dot, $"{Ui.LongDate(day)} · {mood}/5");
            canvas.Children.Add(dot);
        }

        AutomationProperties.SetName(canvas, Ui.Loc.Format("journal.mood.summary", points.Count, Math.Round(points.Average(p => p.Mood), 1)));
        stack.Children.Add(canvas);

        var legend = new Grid();
        legend.ColumnDefinitions.Add(new ColumnDefinition());
        legend.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        legend.Children.Add(new TextBlock { Text = Ui.T("journal.mood.from"), Style = Sty("MetricLabelStyle"), FontSize = 11 });
        var today = new TextBlock { Text = Ui.T("journal.today"), Style = Sty("MetricLabelStyle"), FontSize = 11 };
        Grid.SetColumn(today, 1);
        legend.Children.Add(today);
        stack.Children.Add(legend);
        return stack;
    }

    /// <summary>Ảnh khoảnh khắc (mọi thói quen) của ngày đang xem.</summary>
    private FrameworkElement BuildMoments()
    {
        var stack = new StackPanel { Spacing = 10 };
        stack.Children.Add(new TextBlock
        {
            Text = Ui.T("journal.moments.title").ToUpperInvariant(),
            Style = Sty("SectionHeaderStyle"),
            TextWrapping = TextWrapping.Wrap
        });
        var moments = App.Host.Get<MomentService>().Store.All().Where(m => m.Day == Model.SelectedDay).Take(4).ToList();

        if (moments.Count == 0)
        {
            stack.Children.Add(new TextBlock { Text = Ui.T("journal.moments.empty"), Style = Sty("BodySecondaryTextStyle"), TextWrapping = TextWrapping.Wrap });
            return stack;
        }

        var grid = new Grid { ColumnSpacing = 8, RowSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition());

        for (var i = 0; i < moments.Count; i++)
        {
            var image = new Image { Stretch = Stretch.UniformToFill, Height = 88 };
            var frame = new Border
            {
                CornerRadius = Radius("MacControlRadius"),
                BorderBrush = Res("StrokeSubtleBrush"),
                BorderThickness = new Thickness(1),
                Child = image,
                Background = Res("Surface2Brush")
            };
            Grid.SetColumn(frame, i % 2);
            Grid.SetRow(frame, i / 2);
            grid.Children.Add(frame);
            var path = moments[i].Path;
            _ = LoadThumbAsync(image, path);
        }

        stack.Children.Add(grid);
        return stack;
    }

    private static async Task LoadThumbAsync(Image image, string path)
    {
        try
        {
            image.Source = await HabitGrid.WinUI.Moments.MomentCapture.LoadNowAsync(path, 240);
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Nạp ảnh khoảnh khắc cho nhật ký lỗi", ex);
        }
    }

    public void RefreshLanguage()
    {
        Build();
    }

    private void MarkDirty()
    {
        if (_loading)
        {
            return;
        }

        _dirty = true;
        UpdateWordCount();

        if (_status is not null)
        {
            _status.Text = Ui.T("journal.saving");
        }

        _saveTimer.Restart();
    }

    private void UpdateWordCount()
    {
        if (_statsText is null || _editor is null)
        {
            return;
        }

        var text = _editor.Text;
        var chars = text.Length;
        var words = string.IsNullOrWhiteSpace(text) ? 0 : text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        _statsText.Text = Ui.Loc.Format("journal.words_chars", words, chars);
    }
}

/// <summary>Bộ hẹn giờ một lần dùng lại (khởi động lại mỗi lần gõ) trên luồng giao diện.</summary>
internal sealed class DispatcherTimerLite
{
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _timer;

    public DispatcherTimerLite(Microsoft.UI.Dispatching.DispatcherQueue queue, TimeSpan interval, Func<Task> action)
    {
        _timer = queue.CreateTimer();
        _timer.Interval = interval;
        _timer.IsRepeating = false;
        _timer.Tick += async (_, _) => await action();
    }

    public void Restart()
    {
        _timer.Stop();
        _timer.Start();
    }

    public void Stop() => _timer.Stop();
}
