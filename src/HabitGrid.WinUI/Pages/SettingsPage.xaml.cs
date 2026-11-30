using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Monetization;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.Theming;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Controls;
using HabitGrid.WinUI.Controls.Studio;
using HabitGrid.WinUI.Plus;
using HabitGrid.WinUI.Services;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;

namespace HabitGrid.WinUI.Pages;

/// <summary>
/// Cài đặt (Graphite Teal Bento): thanh mục lục dính trên cùng (Appearance &amp; Pro · Data &amp; AI · Widgets &amp; Focus · Backup &amp; Privacy),
/// Theme Gallery đi kèm Live Theme Preview, Pro Entitlement + Restore trạng thái rõ ràng, Bento Data &amp; AI 2×2 co giãn,
/// Desktop Widgets, Tactile Audio, Sao lưu &amp; Quyền riêng tư.
/// </summary>
public sealed partial class SettingsPage : Page, ILocalizablePage
{
    private readonly ThemeService _theme = App.Host.Get<ThemeService>();
    private readonly StackPanel _root = new() { Spacing = 24, Padding = new Thickness(24, 16, 24, 24) };

    private const double SplitCollapseBelow = 760;
    private readonly Dictionary<string, Border> _tiles = [];
    private static readonly ThemeMode[] ModeOrder = [ThemeMode.System, ThemeMode.Light, ThemeMode.Dark];
    private TextBlock? _lightOnlyNote;
    private bool _building;
    private readonly Dictionary<string, TextBlock> _lockLabels = [];
    private int _level = 1;

    private Grid? _appearanceSplitGrid;
    private FrameworkElement? _appearanceGalleryPane;
    private FrameworkElement? _appearancePreviewPane;
    private bool? _appearanceSingleColumn;

    private Border? _previewCanvas;
    private Border? _previewCard;
    private Border? _previewGlassPill;
    private Border? _previewCta;
    private TextBlock? _previewCtaText;
    private TextBlock? _previewTitleText;
    private TextBlock? _previewModeChipText;
    private TextBlock? _previewHexText;
    private TextBlock? _previewGlassText;
    private TextBlock? _previewCardTitle;
    private TextBlock? _previewCardSub;

    private readonly List<(string Id, Button Btn)> _tocButtons = [];
    private string _activeTocId = "appearance";

    public SettingsPage()
    {
        InitializeComponent();
        Scroll.Content = _root;
        Loaded += (_, _) =>
        {
            if (ActualWidth > 0)
            {
                UpdateAppearanceSplitLayout(ActualWidth);
                UpdateStudioBentoLayout(ActualWidth);
            }
        };
        SizeChanged += (_, e) =>
        {
            if (IsLoaded && e.NewSize.Width > 0)
            {
                UpdateAppearanceSplitLayout(e.NewSize.Width);
                UpdateStudioBentoLayout(e.NewSize.Width);
            }
        };
        Unloaded += (_, _) => _theme.Changed -= OnThemeChanged;
    }

    public void RefreshLanguage() => Build();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        Build();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        _theme.Changed -= OnThemeChanged;
    }

    private void OnThemeChanged(object? sender, ThemePalette palette) =>
        DispatcherQueue.TryEnqueue(UpdateThemePreview);

    private void Build()
    {
        _building = true;
        _theme.Changed -= OnThemeChanged;
        _root.Children.Clear();
        _tiles.Clear();
        _lockLabels.Clear();
        _tocButtons.Clear();
        _appearanceSplitGrid = null;
        _appearanceGalleryPane = null;
        _appearancePreviewPane = null;
        _appearanceSingleColumn = null;

        var appearanceSection = new StackPanel { Spacing = 16 };
        var dataAiSection = new StackPanel { Spacing = 16 };
        var widgetsFocusSection = new StackPanel { Spacing = 16 };
        var backupPrivacySection = new StackPanel { Spacing = 16 };

        // 1. Appearance & Pro
        appearanceSection.Children.Add(BuildSectionBanner("appearance", "APPEARANCE & PRO", Ui.T("settings.theme")));
        appearanceSection.Children.Add(BuildPlusCard());
        appearanceSection.Children.Add(BuildAppearanceGroup());
        appearanceSection.Children.Add(BuildProfileGroup());
        appearanceSection.Children.Add(BuildLanguageGroup());

        // 2. Data & AI
        dataAiSection.Children.Add(BuildStudioEcosystemGroup());

        // 3. Widgets & Focus
        widgetsFocusSection.Children.Add(BuildSectionBanner("widgets", "WIDGETS & FOCUS", Ui.T("settings.widgets")));
        widgetsFocusSection.Children.Add(BuildWidgetsGroup());
        widgetsFocusSection.Children.Add(BuildTactileAudioGroup());
        widgetsFocusSection.Children.Add(BuildRemindersAndHotkeysGroup());

        // 4. Backup & Privacy
        backupPrivacySection.Children.Add(BuildSectionBanner("backup", "BACKUP & PRIVACY", Ui.T("backup.title")));
        backupPrivacySection.Children.Add(BuildBackupCard());
        backupPrivacySection.Children.Add(BuildVacationAndFreezeGroup());
        backupPrivacySection.Children.Add(BuildPrivacyAndSupportGroup());

        _root.Children.Add(appearanceSection);
        _root.Children.Add(dataAiSection);
        _root.Children.Add(widgetsFocusSection);
        _root.Children.Add(backupPrivacySection);

        BuildStickyToc(
            ("appearance", "Appearance & Pro", "\uE790", appearanceSection),
            ("data", "Data & AI", "\uE99A", dataAiSection),
            ("widgets", "Widgets & Focus", "\uE737", widgetsFocusSection),
            ("backup", "Backup & Privacy", "\uE72E", backupPrivacySection));

        UpdateTiles();
        UpdateThemePreview();
        _theme.Changed += OnThemeChanged;
        _building = false;
    }

    private void BuildStickyToc(params (string Id, string Label, string Glyph, FrameworkElement Anchor)[] items)
    {
        TocHost.Children.Clear();
        TocHost.RowDefinitions.Clear();
        TocHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        TocHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var title = new TextBlock
        {
            Text = Ui.T("settings.title"),
            Style = Res("PageTitleStyle"),
            FontSize = 24,
            LineHeight = 30
        };
        TocHost.Children.Add(title);

        var pillRow = new HabitGrid.WinUI.Controls.WrapPanel
        {
            HorizontalSpacing = 8,
            VerticalSpacing = 8,
            Margin = new Thickness(0, 10, 0, 0)
        };

        foreach (var (id, label, glyph, anchor) in items)
        {
            var btn = new Button
            {
                Content = IconLabel(glyph, label),
                Padding = new Thickness(12, 6, 12, 6),
                MinHeight = 32,
                CornerRadius = new CornerRadius(999),
                BorderThickness = new Thickness(1)
            };
            AutomationProperties.SetName(btn, label);
            var capturedId = id;
            var capturedAnchor = anchor;
            btn.Click += (_, _) =>
            {
                _activeTocId = capturedId;
                RefreshTocVisuals();
                capturedAnchor.StartBringIntoView(new BringIntoViewOptions
                {
                    AnimationDesired = _theme.AnimationsEnabled,
                    VerticalAlignmentRatio = 0.0f
                });
            };
            _tocButtons.Add((id, btn));
            pillRow.Children.Add(btn);
        }

        Grid.SetRow(pillRow, 1);
        TocHost.Children.Add(pillRow);
        RefreshTocVisuals();
    }

    private void RefreshTocVisuals()
    {
        var activeBg = Brush("AccentTintBrush");
        var activeBorder = Brush("BorderActiveBrush");
        var activeFg = Brush("AccentBrandBrush");
        var idleBg = Brush("Surface1Brush");
        var idleBorder = Brush("StrokeSubtleBrush");
        var idleFg = Brush("TextSecondaryBrush");

        foreach (var (id, btn) in _tocButtons)
        {
            var isActive = string.Equals(id, _activeTocId, StringComparison.Ordinal);
            btn.Background = isActive ? activeBg : idleBg;
            btn.BorderBrush = isActive ? activeBorder : idleBorder;
            btn.Foreground = isActive ? activeFg : idleFg;
            btn.FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }

    private static StackPanel BuildSectionBanner(string id, string kicker, string title) => new()
    {
        Name = $"Section_{id}",
        Spacing = 2,
        Margin = new Thickness(2, 4, 0, 0),
        Children =
        {
            new TextBlock
            {
                Text = kicker,
                Style = Res("SectionHeaderStyle")
            },
            new TextBlock
            {
                Text = title,
                FontFamily = (FontFamily)Application.Current.Resources["UiVariableFont"],
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush("TextPrimaryBrush")
            }
        }
    };

    // ------------------------------------------------------------------ Profile Group (Display Name)

    private UIElement BuildProfileGroup()
    {
        var group = CreateGroup(Ui.T("settings.profile.title"));
        var store = App.Host.Get<ISettingsStore>();

        var nameBox = new TextBox
        {
            PlaceholderText = Ui.T("settings.profile.namePlaceholder"),
            MaxLength = 40,
            MinWidth = 220,
            CornerRadius = new CornerRadius(10)
        };
        AutomationProperties.SetName(nameBox, Ui.T("settings.profile.nameLabel"));

        _ = LoadNameAsync();
        async Task LoadNameAsync()
        {
            var current = await store.GetAsync(SettingKeys.UserDisplayName);
            if (!string.IsNullOrEmpty(current))
            {
                nameBox.Text = current;
            }
        }

        nameBox.TextChanged += async (_, _) =>
        {
            if (_building) return;
            await store.SetAsync(SettingKeys.UserDisplayName, nameBox.Text.Trim());
        };

        AddSettingRow(group, Ui.T("settings.profile.nameLabel"), Ui.T("settings.profile.nameDesc"), nameBox, first: true);

        // Giờ bắt đầu ngày mới (00:00..05:00)
        var dayProvider = App.Host.Get<HabitGrid.Core.Services.IDynamicDayProvider>();
        var dayStartBox = new ComboBox { MinWidth = 140 };
        AutomationProperties.SetName(dayStartBox, Ui.T("settings.dayStart.title"));
        for (var h = 0; h <= 5; h++)
        {
            dayStartBox.Items.Add($"{h:00}:00");
        }
        dayStartBox.SelectedIndex = Math.Clamp(dayProvider.DayStartHour, 0, 5);
        dayStartBox.SelectionChanged += async (_, _) =>
        {
            if (_building || dayStartBox.SelectedIndex < 0) return;
            var hour = Math.Clamp(dayStartBox.SelectedIndex, 0, 5);
            dayProvider.UpdateDayStartHour(hour);
            await store.SetAsync(SettingKeys.DayStartHour, hour.ToString(System.Globalization.CultureInfo.InvariantCulture));
            _ = HostLink.NotifyDayStartChangedAsync(hour);
            await App.Host.Get<TodayViewModel>().LoadAsync();
        };
        AddSettingRow(group, Ui.T("settings.dayStart.title"), Ui.T("settings.dayStart.desc"), dayStartBox);
        return group.Outer;
    }

    // ------------------------------------------------------------------ Appearance Group + Live Preview

    private UIElement BuildAppearanceGroup()
    {
        var group = CreateGroup(Ui.T("settings.theme"));

        // Left pane: Theme tiles + Mode + Accent/Font + Glass + Motion
        var galleryStack = new StackPanel { Spacing = 10 };
        var tiles = new HabitGrid.WinUI.Controls.WrapPanel { HorizontalSpacing = 10, VerticalSpacing = 10 };
        foreach (var theme in Themes.All)
        {
            tiles.Children.Add(CreateTile(theme));
        }
        galleryStack.Children.Add(tiles);
        _lightOnlyNote = new TextBlock { Text = Ui.T("settings.pastel.note"), Style = Res("MetricLabelStyle"), TextWrapping = TextWrapping.Wrap };
        galleryStack.Children.Add(_lightOnlyNote);

        // Mode row (Segmented Control: System | Light | Dark)
        var modeTrack = new Border
        {
            Style = Res("MacSegmentedTrackStyle"),
            MaxWidth = 360,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        var modeGrid = new Grid { ColumnSpacing = 2 };
        var modeKeys = new[] { "settings.mode.system", "settings.mode.light", "settings.mode.dark" };
        var modeButtons = new List<(ThemeMode Mode, Button Btn)>();

        for (var i = 0; i < ModeOrder.Length; i++)
        {
            var mode = ModeOrder[i];
            var label = Ui.T(modeKeys[i]);
            modeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var btn = new Button
            {
                Content = label,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                MinWidth = 88,
                MinHeight = 28,
                Padding = new Thickness(10, 4, 10, 4),
                FontSize = 12.5,
                CornerRadius = Radius("MacSegmentedRadius"),
                BorderThickness = new Thickness(1)
            };
            AutomationProperties.SetName(btn, label);
            ApplySegmentedVisual(btn, _theme.Mode == mode);
            btn.Click += async (_, _) =>
            {
                if (_building) return;
                await _theme.SetAsync(_theme.Theme, mode, XamlRoot.Content as FrameworkElement);
                foreach (var (m, b) in modeButtons)
                {
                    ApplySegmentedVisual(b, m == _theme.Mode);
                }
                UpdateThemePreview();
            };
            modeButtons.Add((mode, btn));
            Grid.SetColumn(btn, i);
            modeGrid.Children.Add(btn);
        }
        modeTrack.Child = modeGrid;

        var galleryAndMode = new StackPanel { Spacing = 14 };
        galleryAndMode.Children.Add(galleryStack);
        galleryAndMode.Children.Add(new StackPanel
        {
            Spacing = 6,
            Children =
            {
                new TextBlock { Text = Ui.T("settings.mode"), FontSize = 13, FontWeight = FontWeights.Medium, Foreground = Brush("TextPrimaryBrush") },
                modeTrack
            }
        });

        var previewCard = BuildLiveThemePreviewCard();

        _appearanceGalleryPane = galleryAndMode;
        _appearancePreviewPane = previewCard;
        _appearanceSplitGrid = new Grid { ColumnSpacing = 16, RowSpacing = 14 };
        _appearanceSplitGrid.Children.Add(galleryAndMode);
        _appearanceSplitGrid.Children.Add(previewCard);
        _appearanceSingleColumn = null;
        UpdateAppearanceSplitLayout(ActualWidth > 0 ? ActualWidth : 1040);

        AddGroupRow(group, _appearanceSplitGrid, first: true);

        // Custom accent & font (partial SettingsPage.Appearance.cs)
        AppendAccentAndFontRows(group);

        // Acrylic Glass strength
        var glassValue = new TextBlock
        {
            Text = $"{_theme.GlassStrength}%",
            Style = Res("MetricLabelStyle"),
            Foreground = Brush("TextPrimaryBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            MinWidth = 38,
            TextAlignment = TextAlignment.Right
        };
        Typography.SetNumeralAlignment(glassValue, FontNumeralAlignment.Tabular);
        var glass = new Slider
        {
            Minimum = 0,
            Maximum = 100,
            StepFrequency = 5,
            Value = _theme.GlassStrength,
            MinWidth = 140,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(glass, Ui.T("settings.glass"));
        glass.ValueChanged += async (_, e) =>
        {
            glassValue.Text = $"{(int)e.NewValue}%";
            if (!_building)
            {
                await _theme.SetGlassAsync((int)e.NewValue, XamlRoot.Content as FrameworkElement);
                UpdateThemePreview();
            }
        };
        var glassRow = new Grid { ColumnSpacing = 12 };
        glassRow.ColumnDefinitions.Add(new ColumnDefinition());
        glassRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        glassRow.Children.Add(glass);
        Grid.SetColumn(glassValue, 1);
        glassRow.Children.Add(glassValue);
        AddSettingRow(group, Ui.T("settings.glass"), Ui.T("settings.glass.hint"), glassRow);

        // Motion level (Full / Reduced / Off)
        var motionTrack = new Border
        {
            Style = Res("MacSegmentedTrackStyle"),
            MaxWidth = 360,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        var motionGrid = new Grid { ColumnSpacing = 2 };
        var motionOptions = new (MotionLevel Level, string Key)[]
        {
            (MotionLevel.Full, "settings.motion.full"),
            (MotionLevel.Reduced, "settings.motion.reduced"),
            (MotionLevel.Off, "settings.motion.off")
        };
        var motionBtns = new List<(Button Btn, MotionLevel Level)>();
        for (var i = 0; i < motionOptions.Length; i++)
        {
            motionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var opt = motionOptions[i];
            var label = Ui.T(opt.Key);
            var btn = new Button
            {
                Content = label,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(12, 6, 12, 6),
                FontSize = 12.5,
                BorderThickness = new Thickness(0)
            };
            AutomationProperties.SetName(btn, label);
            Grid.SetColumn(btn, i);
            motionGrid.Children.Add(btn);
            motionBtns.Add((btn, opt.Level));
        }

        void RefreshMotionButtons()
        {
            foreach (var (b, lvl) in motionBtns)
            {
                var active = _theme.UserMotionLevel == lvl;
                b.Background = active
                    ? Brush("AccentBrandBrush")
                    : new SolidColorBrush(Windows.UI.Color.FromArgb(0, 0, 0, 0));
                b.Foreground = active
                    ? Brush("OnAccentBrush")
                    : Brush("TextSecondaryBrush");
            }
        }

        foreach (var (b, lvl) in motionBtns)
        {
            var captured = lvl;
            b.Click += async (_, _) =>
            {
                if (_building) return;
                await _theme.SetMotionLevelAsync(captured);
                RefreshMotionButtons();
            };
        }

        RefreshMotionButtons();
        motionTrack.Child = motionGrid;
        AddSettingRow(group, Ui.T("settings.motion"), Ui.T("settings.motion.hint"), motionTrack);

        return group.Outer;
    }

    private Border BuildLiveThemePreviewCard()
    {
        _previewTitleText = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("TextPrimaryBrush"),
            VerticalAlignment = VerticalAlignment.Center
        };
        _previewModeChipText = new TextBlock
        {
            FontSize = 10.5,
            FontWeight = FontWeights.Bold,
            Foreground = Brush("AccentBrandBrush"),
            VerticalAlignment = VerticalAlignment.Center
        };
        var modePill = new Border
        {
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(8, 2, 8, 2),
            Background = Brush("AccentTintBrush"),
            BorderBrush = Brush("BorderActiveBrush"),
            BorderThickness = new Thickness(1),
            Child = _previewModeChipText
        };

        var header = new Grid { ColumnSpacing = 8 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(_previewTitleText);
        Grid.SetColumn(modePill, 1);
        header.Children.Add(modePill);

        _previewHexText = new TextBlock
        {
            FontFamily = new FontFamily("Consolas"),
            FontSize = 10.5,
            Foreground = Brush("TextMutedBrush"),
            TextWrapping = TextWrapping.Wrap
        };

        _previewCardTitle = new TextBlock
        {
            Text = "Deep Work · 25m",
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("TextPrimaryBrush")
        };
        _previewCardSub = new TextBlock
        {
            Text = "12 day streak · +20 XP",
            FontSize = 11,
            Foreground = Brush("TextSecondaryBrush")
        };

        _previewCtaText = new TextBlock
        {
            Text = "Check in",
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("OnAccentBrush")
        };
        _previewCta = new Border
        {
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(12, 6, 12, 6),
            Background = Brush("AccentBrandBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _previewCtaText
        };

        var cardRow = new Grid { ColumnSpacing = 10 };
        cardRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cardRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        cardRow.Children.Add(new StackPanel
        {
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _previewCardTitle, _previewCardSub }
        });
        Grid.SetColumn(_previewCta, 1);
        cardRow.Children.Add(_previewCta);

        _previewCard = new Border
        {
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12, 10, 12, 10),
            Background = Brush("Surface1Brush"),
            BorderBrush = Brush("StrokeSubtleBrush"),
            BorderThickness = new Thickness(1),
            Child = cardRow
        };

        _previewGlassText = new TextBlock
        {
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("TextSecondaryBrush"),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _previewGlassPill = new Border
        {
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(12, 6, 12, 6),
            Background = Brush("DockGlassBrush"),
            BorderBrush = Brush("GlassRimBrush"),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = _previewGlassText
        };

        _previewCanvas = new Border
        {
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12),
            Background = Brush("CanvasBrush"),
            BorderBrush = Brush("StrokeSubtleBrush"),
            BorderThickness = new Thickness(1),
            Child = new StackPanel
            {
                Spacing = 10,
                Children =
                {
                    _previewHexText,
                    _previewCard,
                    _previewGlassPill
                }
            }
        };

        var outer = new Border
        {
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(14),
            Background = Brush("Surface2Brush"),
            BorderBrush = Brush("StrokeSubtleBrush"),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Top,
            Child = new StackPanel
            {
                Spacing = 10,
                Children =
                {
                    new TextBlock
                    {
                        Text = "LIVE PREVIEW",
                        Style = Res("SectionHeaderStyle")
                    },
                    header,
                    _previewCanvas
                }
            }
        };

        return outer;
    }

    private void UpdateThemePreview()
    {
        if (_previewCanvas is null || _previewTitleText is null || _previewModeChipText is null ||
            _previewHexText is null || _previewCard is null || _previewGlassPill is null ||
            _previewGlassText is null || _previewCta is null || _previewCtaText is null ||
            _previewCardTitle is null || _previewCardSub is null)
        {
            return;
        }

        var p = _theme.Palette;
        var t = _theme.Effective;

        _previewTitleText.Text = Ui.T(t.NameKey);
        _previewTitleText.Foreground = Brush("TextPrimaryBrush");
        _previewModeChipText.Text = p.IsDark ? "DARK" : "LIGHT";
        _previewModeChipText.Foreground = Brush("AccentBrandBrush");

        _previewCanvas.Background = Brush("CanvasBrush");
        _previewCanvas.BorderBrush = Brush("StrokeSubtleBrush");

        _previewHexText.Text = $"Canvas {p.Canvas} · Card {p.Surface}";
        _previewHexText.Foreground = Brush("TextMutedBrush");

        _previewCard.Background = Brush("Surface1Brush");
        _previewCard.BorderBrush = Brush("StrokeSubtleBrush");
        _previewCardTitle.Foreground = Brush("TextPrimaryBrush");
        _previewCardSub.Foreground = Brush("TextSecondaryBrush");

        _previewCta.Background = Brush("AccentBrandBrush");
        _previewCtaText.Foreground = Brush("OnAccentBrush");

        _previewGlassPill.Background = _theme.GlassStrength > 0 ? Brush("DockGlassBrush") : Brush("Surface2Brush");
        _previewGlassPill.BorderBrush = Brush("GlassRimBrush");
        _previewGlassText.Text = $"Today · Focus · +  ·  Glass {_theme.GlassStrength}%";
        _previewGlassText.Foreground = Brush("TextSecondaryBrush");
    }

    private void UpdateAppearanceSplitLayout(double availableWidth)
    {
        if (_appearanceSplitGrid is null || _appearanceGalleryPane is null || _appearancePreviewPane is null)
        {
            return;
        }

        var singleColumn = availableWidth > 0 && availableWidth < SplitCollapseBelow;
        if (_appearanceSingleColumn == singleColumn)
        {
            return;
        }

        _appearanceSingleColumn = singleColumn;
        _appearanceSplitGrid.ColumnDefinitions.Clear();
        _appearanceSplitGrid.RowDefinitions.Clear();

        if (singleColumn)
        {
            _appearanceSplitGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _appearanceSplitGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _appearanceSplitGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(_appearanceGalleryPane, 0);
            Grid.SetColumn(_appearanceGalleryPane, 0);
            Grid.SetRow(_appearancePreviewPane, 1);
            Grid.SetColumn(_appearancePreviewPane, 0);
        }
        else
        {
            _appearanceSplitGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.45, GridUnitType.Star) });
            _appearanceSplitGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _appearanceSplitGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(_appearanceGalleryPane, 0);
            Grid.SetColumn(_appearanceGalleryPane, 0);
            Grid.SetRow(_appearancePreviewPane, 0);
            Grid.SetColumn(_appearancePreviewPane, 1);
        }
    }

    // ------------------------------------------------------------------ Tactile Audio Group

    private UIElement BuildTactileAudioGroup()
    {
        var audio = App.Host.Get<IAudioFeedbackService>();
        var group = CreateGroup(Ui.T("settings.sound"));

        // Row 1: Enable / Mute toggle
        var soundToggle = new ToggleSwitch
        {
            IsOn = !audio.IsMuted,
            OnContent = string.Empty,
            OffContent = string.Empty,
            MinWidth = 0
        };
        AutomationProperties.SetName(soundToggle, Ui.T("settings.sound"));

        // Row 2: Tactile Soundpack segmented selector (Mechanical / Zen / Cyber)
        var packs = new (SoundPackProfile Profile, string Label, string Subtitle)[]
        {
            (SoundPackProfile.Mechanical, "Mechanical", "Thocky switch"),
            (SoundPackProfile.Zen, "Zen", "Singing bowl"),
            (SoundPackProfile.Cyber, "Cyber", "HUD ping")
        };

        var packTrack = new Border
        {
            Style = Res("MacSegmentedTrackStyle")
        };
        var packGrid = new Grid { ColumnSpacing = 2 };
        var packButtons = new List<(SoundPackProfile Profile, Button Btn)>();

        for (var i = 0; i < packs.Length; i++)
        {
            var (profile, label, subtitle) = packs[i];
            packGrid.ColumnDefinitions.Add(new ColumnDefinition());
            var inner = new StackPanel { Spacing = 1, HorizontalAlignment = HorizontalAlignment.Center };
            inner.Children.Add(new TextBlock { Text = label, FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Center });
            inner.Children.Add(new TextBlock { Text = subtitle, FontSize = 10.5, Foreground = Brush("TextMutedBrush"), HorizontalAlignment = HorizontalAlignment.Center });

            var btn = new Button
            {
                Content = inner,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(8, 6, 8, 6),
                CornerRadius = Radius("MacSegmentedRadius"),
                BorderThickness = new Thickness(1)
            };
            AutomationProperties.SetName(btn, $"Soundpack {label}");
            ApplySegmentedVisual(btn, audio.SoundPack == profile);
            btn.Click += (_, _) =>
            {
                audio.SoundPack = profile;
                foreach (var (p, b) in packButtons)
                {
                    ApplySegmentedVisual(b, p == profile);
                }
                if (!audio.IsMuted)
                {
                    audio.PlayCheckIn();
                }
            };
            packButtons.Add((profile, btn));
            Grid.SetColumn(btn, i);
            packGrid.Children.Add(btn);
        }
        packTrack.Child = packGrid;

        // Row 3: Volume slider + tabular readout + Preview button
        var volValue = new TextBlock
        {
            Text = $"{(int)Math.Round(audio.Volume * 100)}%",
            Style = Res("MetricLabelStyle"),
            Foreground = Brush("TextPrimaryBrush"),
            MinWidth = 38,
            TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        Typography.SetNumeralAlignment(volValue, FontNumeralAlignment.Tabular);

        var volSlider = new Slider
        {
            Minimum = 0,
            Maximum = 100,
            StepFrequency = 5,
            Value = Math.Round(audio.Volume * 100),
            IsEnabled = !audio.IsMuted,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(volSlider, "Tactile Audio Volume");
        volSlider.ValueChanged += (_, e) =>
        {
            volValue.Text = $"{(int)e.NewValue}%";
            if (!_building)
            {
                audio.Volume = e.NewValue / 100.0;
            }
        };

        var previewBtn = new Button
        {
            Style = Res("MacSecondaryButtonStyle"),
            Content = IconLabel("\uE768", "Test"),
            MinHeight = 30,
            Padding = new Thickness(10, 4, 10, 4),
            IsEnabled = !audio.IsMuted
        };
        AutomationProperties.SetName(previewBtn, "Test Tactile Audio");
        previewBtn.Click += (_, _) => audio.PlayCheckIn();

        var volRow = new Grid { ColumnSpacing = 10 };
        volRow.ColumnDefinitions.Add(new ColumnDefinition());
        volRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        volRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        volRow.Children.Add(volSlider);
        Grid.SetColumn(volValue, 1);
        volRow.Children.Add(volValue);
        Grid.SetColumn(previewBtn, 2);
        volRow.Children.Add(previewBtn);

        soundToggle.Toggled += (_, _) =>
        {
            if (_building) return;
            audio.IsMuted = !soundToggle.IsOn;
            volSlider.IsEnabled = soundToggle.IsOn;
            previewBtn.IsEnabled = soundToggle.IsOn;
            packTrack.Opacity = soundToggle.IsOn ? 1.0 : 0.45;
            if (soundToggle.IsOn)
            {
                audio.PlayPop();
            }
        };
        packTrack.Opacity = !audio.IsMuted ? 1.0 : 0.45;

        _ = SyncAudioUiAsync();
        async Task SyncAudioUiAsync()
        {
            await audio.InitializeAsync();
            var prev = _building;
            _building = true;
            soundToggle.IsOn = !audio.IsMuted;
            volSlider.Value = Math.Round(audio.Volume * 100);
            volValue.Text = $"{(int)Math.Round(audio.Volume * 100)}%";
            volSlider.IsEnabled = !audio.IsMuted;
            previewBtn.IsEnabled = !audio.IsMuted;
            packTrack.Opacity = !audio.IsMuted ? 1.0 : 0.45;
            foreach (var (p, b) in packButtons)
            {
                ApplySegmentedVisual(b, p == audio.SoundPack);
            }
            _building = prev;
        }

        AddInlineRow(group, Ui.T("settings.sound"), Ui.T("settings.sound.hint"), soundToggle, first: true);
        AddSettingRow(group, "Soundpack", "Mechanical · Zen · Cyber", packTrack);
        AddSettingRow(group, "Volume", null, volRow);

        return group.Outer;
    }

    private static void ApplySegmentedVisual(Button btn, bool active)
    {
        btn.Background = active ? Brush("MacSegmentedActiveBrush") : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        btn.BorderBrush = active ? Brush("BorderSubtleBrush") : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        btn.Foreground = active ? Brush("TextPrimaryBrush") : Brush("TextSecondaryBrush");
        btn.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
    }

    // ------------------------------------------------------------------ Language Group

    private UIElement BuildLanguageGroup()
    {
        var group = CreateGroup(Ui.T("settings.language"));
        var language = new ChipGroup { MinChipWidth = 110, HorizontalAlignment = HorizontalAlignment.Stretch };
        var langs = new[] { ("vi", "settings.lang.vi"), ("en", "settings.lang.en"), ("ja", "settings.lang.ja"), ("ko", "settings.lang.ko") };

        foreach (var (_, key) in langs)
        {
            language.Add(Ui.T(key));
        }

        language.SelectedIndex = Math.Max(0, Array.FindIndex(langs, l => l.Item1 == Ui.Loc.Language));
        language.SelectionChanged += async (_, _) =>
        {
            if (!_building && App.MainWindowInstance is { } window && language.SelectedIndex >= 0 && language.SelectedIndex < langs.Length)
            {
                await window.SetLanguageAsync(langs[language.SelectedIndex].Item1);
            }
        };
        AddGroupRow(group, language, first: true);
        return group.Outer;
    }

    // ------------------------------------------------------------------ Widgets Group

    private UIElement BuildWidgetsGroup()
    {
        var settingsStore = App.Host.Get<ISettingsStore>();
        var isPlus = App.Host.Get<PlusService>().Status.IsPlus;
        var group = CreateGroup(Ui.T("settings.widgets"));

        var autostart = new ToggleSwitch { OnContent = string.Empty, OffContent = string.Empty, MinWidth = 0 };
        AutomationProperties.SetName(autostart, Ui.T("settings.autostart"));
        _ = LoadAutostartAsync();
        async Task LoadAutostartAsync() => autostart.IsOn = await settingsStore.GetAsync(SettingKeys.WidgetsAutoStart) != "0";
        autostart.Toggled += async (_, _) =>
        {
            if (!_building)
            {
                await settingsStore.SetAsync(SettingKeys.WidgetsAutoStart, autostart.IsOn ? "1" : "0");
            }
        };
        AddInlineRow(group, Ui.T("settings.autostart"), Ui.T("settings.autostart.hint"), autostart, first: true);

        var momentToggle = new ToggleSwitch { OnContent = string.Empty, OffContent = string.Empty, MinWidth = 0 };
        AutomationProperties.SetName(momentToggle, Ui.T("settings.momentWidget"));
        _ = LoadMomentAsync();
        async Task LoadMomentAsync() => momentToggle.IsOn = await settingsStore.GetAsync("widgets.moment.enabled") != "0";
        momentToggle.Toggled += async (_, _) =>
        {
            if (_building) return;
            if (momentToggle.IsOn && !App.Host.Get<PlusService>().Status.IsPlus && !await PaywallDialog.ShowAsync(XamlRoot, PaywallSource.Settings))
            {
                momentToggle.IsOn = false;
                return;
            }
            await settingsStore.SetAsync("widgets.moment.enabled", momentToggle.IsOn ? "1" : "0");
            HostLink.EnsureRunning();
        };
        AddInlineRowWithBadge(group, Ui.T("settings.momentWidget"), Ui.T("settings.momentWidget.hint"), isPlus ? null : SharedStates.ProLockBadge("PRO"), momentToggle);

        var extraStack = new StackPanel { Spacing = 8 };
        var extraHeader = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        extraHeader.Children.Add(new TextBlock { Text = Ui.T("settings.widgets.limits"), Style = Res("MetricLabelStyle"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        if (!isPlus)
        {
            extraHeader.Children.Add(SharedStates.ProLockBadge("PRO"));
        }
        extraStack.Children.Add(extraHeader);

        foreach (var kind in Enum.GetValues<HabitGrid.Core.Domain.Widgets.ExtraWidget>())
        {
            var key = HabitGrid.Core.Domain.Widgets.WidgetRules.EnabledKey(kind);
            var label = Ui.T("settings.widget." + kind);
            var toggle = new ToggleSwitch { OnContent = label, OffContent = label };
            AutomationProperties.SetName(toggle, label);
            _ = LoadExtraAsync();
            async Task LoadExtraAsync() => toggle.IsOn = HabitGrid.Core.Domain.Widgets.WidgetRules.IsEnabled(await settingsStore.GetAsync(key));
            toggle.Toggled += async (_, _) =>
            {
                if (_building) return;
                if (toggle.IsOn && !App.Host.Get<PlusService>().Status.IsPlus && !await PaywallDialog.ShowAsync(XamlRoot, PaywallSource.Settings))
                {
                    toggle.IsOn = false;
                    return;
                }
                await settingsStore.SetAsync(key, toggle.IsOn ? "1" : "0");
                HostLink.EnsureRunning();
            };
            extraStack.Children.Add(toggle);
        }
        AddGroupRow(group, extraStack);

        var widgetGlass = new ToggleSwitch { OnContent = string.Empty, OffContent = string.Empty, MinWidth = 0 };
        AutomationProperties.SetName(widgetGlass, Ui.T("settings.widgetGlass"));
        _ = LoadWidgetGlassAsync();
        async Task LoadWidgetGlassAsync() => widgetGlass.IsOn = await settingsStore.GetAsync("widgets.glass") == "1";
        widgetGlass.Toggled += async (_, _) =>
        {
            if (!_building)
            {
                await settingsStore.SetAsync("widgets.glass", widgetGlass.IsOn ? "1" : "0");
                HostLink.EnsureRunning();
                _ = HostLink.NotifyThemeOrLanguageChangedAsync();
            }
        };
        var glassEntitlementPill = new Border
        {
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(8, 2, 8, 2),
            Background = Brush("AccentTintBrush"),
            BorderBrush = Brush("BorderActiveBrush"),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = isPlus ? "PRO · GLASS & ISLAND" : "FREE · OPAQUE FALLBACK READY",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = Brush("AccentBrandBrush")
            }
        };
        AddInlineRowWithBadge(group, Ui.T("settings.widgetGlass"), "Graphite Teal Glass / Dynamic Island", glassEntitlementPill, widgetGlass);

        // Layout
        var layoutChips = new ChipGroup { MinChipWidth = 180, MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
        var layoutModes = Enum.GetValues<HabitGrid.Core.Domain.Widgets.WidgetLayoutMode>();
        foreach (var mode in layoutModes) layoutChips.Add(Ui.T("settings.layout." + mode));
        var loadingLayout = true;
        layoutChips.SelectedIndex = Array.IndexOf(layoutModes, HabitGrid.Core.Domain.Widgets.WidgetLayoutMode.Hub);
        layoutChips.SelectionChanged += async (_, _) =>
        {
            if (_building || loadingLayout || layoutChips.SelectedIndex < 0) return;
            await settingsStore.SetAsync(HabitGrid.Core.Domain.Widgets.WidgetLayoutModes.SettingKey, HabitGrid.Core.Domain.Widgets.WidgetLayoutModes.ToStored(layoutModes[layoutChips.SelectedIndex]));
            HostLink.EnsureRunning();
            _ = HostLink.NotifyThemeOrLanguageChangedAsync();
        };
        AddSettingRow(group, Ui.T("settings.layout"), Ui.T("settings.layout.hint"), layoutChips);

        // Placement
        var placementChips = new ChipGroup { MinChipWidth = 180, MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
        var placements = Enum.GetValues<HabitGrid.Core.Domain.Widgets.WidgetPlacementMode>();
        foreach (var placement in placements) placementChips.Add(Ui.T("settings.placement." + placement));
        var loadingPlacement = true;
        placementChips.SelectedIndex = Array.IndexOf(placements, HabitGrid.Core.Domain.Widgets.WidgetPlacementMode.TopCenter);
        placementChips.SelectionChanged += async (_, _) =>
        {
            if (_building || loadingPlacement || placementChips.SelectedIndex < 0) return;
            await settingsStore.SetAsync(HabitGrid.Core.Domain.Widgets.WidgetPlacements.SettingKey, HabitGrid.Core.Domain.Widgets.WidgetPlacements.ToStored(placements[placementChips.SelectedIndex]));
            HostLink.EnsureRunning();
            _ = HostLink.NotifyThemeOrLanguageChangedAsync();
        };
        AddSettingRow(group, Ui.T("settings.placement"), Ui.T("settings.placement.hint"), placementChips);

        // Rest mini
        var miniChips = new ChipGroup { MinChipWidth = 140, MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
        miniChips.Add(Ui.T("settings.restmini.full"));
        miniChips.Add(Ui.T("settings.restmini.mini"));
        var loadingMini = true;
        miniChips.SelectedIndex = 0;
        miniChips.SelectionChanged += async (_, _) =>
        {
            if (_building || loadingMini || miniChips.SelectedIndex < 0) return;
            await settingsStore.SetAsync("widgets.restmini", miniChips.SelectedIndex == 1 ? "1" : "0");
            HostLink.EnsureRunning();
            _ = HostLink.NotifyThemeOrLanguageChangedAsync();
        };
        AddSettingRow(group, Ui.T("settings.restmini"), null, miniChips);

        // Pin
        var pinChips = new ChipGroup { MinChipWidth = 170, MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
        var pinChoices = Enum.GetValues<HabitGrid.Core.Domain.Widgets.PinChoice>();
        foreach (var choice in pinChoices) pinChips.Add(Ui.T("settings.pin." + choice));
        var loadingPin = true;
        pinChips.SelectedIndex = Array.IndexOf(pinChoices, HabitGrid.Core.Domain.Widgets.PinChoices.Default);
        pinChips.SelectionChanged += async (_, _) =>
        {
            if (_building || loadingPin || pinChips.SelectedIndex < 0) return;
            await settingsStore.SetAsync(HabitGrid.Core.Domain.Widgets.PinChoices.SettingKey, HabitGrid.Core.Domain.Widgets.PinChoices.ToStored(pinChoices[pinChips.SelectedIndex]));
            HostLink.EnsureRunning();
            _ = HostLink.NotifyThemeOrLanguageChangedAsync();
        };
        AddSettingRow(group, Ui.T("settings.pin"), Ui.T("settings.pin.hint"), pinChips);

        _ = LoadWidgetOptionsAsync();
        async Task LoadWidgetOptionsAsync()
        {
            try
            {
                var currentLayout = HabitGrid.Core.Domain.Widgets.WidgetLayoutModes.Parse(await settingsStore.GetAsync(HabitGrid.Core.Domain.Widgets.WidgetLayoutModes.SettingKey));
                var currentPlacement = HabitGrid.Core.Domain.Widgets.WidgetPlacements.Parse(await settingsStore.GetAsync(HabitGrid.Core.Domain.Widgets.WidgetPlacements.SettingKey));
                var restMini = await settingsStore.GetAsync("widgets.restmini") == "1" ? 1 : 0;
                var currentPin = HabitGrid.Core.Domain.Widgets.PinChoices.Parse(await settingsStore.GetAsync(HabitGrid.Core.Domain.Widgets.PinChoices.SettingKey));

                layoutChips.SelectedIndex = Array.IndexOf(layoutModes, currentLayout);
                placementChips.SelectedIndex = Array.IndexOf(placements, currentPlacement);
                miniChips.SelectedIndex = restMini;
                pinChips.SelectedIndex = Array.IndexOf(pinChoices, currentPin);
            }
            catch
            {
                // Giữ giá trị mặc định nếu không đọc được.
            }
            finally
            {
                loadingLayout = false;
                loadingPlacement = false;
                loadingMini = false;
                loadingPin = false;
            }
        }

        return group.Outer;
    }

    // ------------------------------------------------------------------ Reminders & Hotkeys Group

    private UIElement BuildRemindersAndHotkeysGroup()
    {
        var store = App.Host.Get<ISettingsStore>();
        var group = CreateGroup(Ui.T("settings.reminders"));

        var remStack = new StackPanel { Spacing = 10 };
        remStack.Children.Add(new TextBlock { Text = Ui.T("settings.reminders.hint"), Style = Res("MetricLabelStyle"), TextWrapping = TextWrapping.Wrap });

        var enabled = new ToggleSwitch { OnContent = Ui.T("settings.reminders.enabled"), OffContent = Ui.T("settings.reminders.enabled") };
        var quiet = new ToggleSwitch { OnContent = Ui.T("settings.quiet"), OffContent = Ui.T("settings.quiet") };
        var from = new TimePicker { Header = Ui.T("settings.quiet.from"), ClockIdentifier = "24HourClock", MinuteIncrement = 15 };
        var to = new TimePicker { Header = Ui.T("settings.quiet.to"), ClockIdentifier = "24HourClock", MinuteIncrement = 15 };
        var rescue = new ToggleSwitch { OnContent = Ui.T("settings.rescue"), OffContent = Ui.T("settings.rescue") };
        var morning = new ToggleSwitch { OnContent = Ui.T("settings.morning"), OffContent = Ui.T("settings.morning") };
        var morningAt = new TimePicker { Header = Ui.T("settings.morning.at"), ClockIdentifier = "24HourClock", MinuteIncrement = 5 };

        foreach (var (control, key) in new (FrameworkElement, string)[]
        {
            (enabled, "settings.reminders.enabled"),
            (quiet, "settings.quiet"),
            (from, "settings.quiet.from"),
            (to, "settings.quiet.to"),
            (rescue, "settings.rescue"),
            (morning, "settings.morning"),
            (morningAt, "settings.morning.at")
        })
        {
            AutomationProperties.SetName(control, Ui.T(key));
        }

        var quietRow = new HabitGrid.WinUI.Controls.WrapPanel { HorizontalSpacing = 12, VerticalSpacing = 10 };
        quietRow.Children.Add(from);
        quietRow.Children.Add(to);

        remStack.Children.Add(enabled);
        remStack.Children.Add(quiet);
        remStack.Children.Add(quietRow);
        remStack.Children.Add(rescue);
        remStack.Children.Add(morning);
        remStack.Children.Add(morningAt);
        AddGroupRow(group, remStack, first: true);

        var loadingRem = true;
        _ = LoadRemAsync();
        async Task LoadRemAsync()
        {
            var settings = await ReminderSettingsStore.LoadAsync(store);
            enabled.IsOn = await ReminderSettingsStore.RemindersEnabledAsync(store);
            quiet.IsOn = settings.QuietHoursEnabled;
            from.Time = settings.QuietStart.ToTimeSpan();
            to.Time = settings.QuietEnd.ToTimeSpan();
            rescue.IsOn = settings.StreakRescue;
            morning.IsOn = settings.MorningSummary;
            morningAt.Time = settings.MorningSummaryAt.ToTimeSpan();
            loadingRem = false;
        }
        async Task SaveRemAsync()
        {
            if (loadingRem || _building) return;
            await store.SetAsync(ReminderSettingsStore.RemindersEnabledKey, enabled.IsOn ? "1" : "0");
            await ReminderSettingsStore.SaveAsync(store, new HabitGrid.Core.Domain.Reminders.ReminderSettings
            {
                QuietHoursEnabled = quiet.IsOn,
                QuietStart = TimeOnly.FromTimeSpan(from.Time),
                QuietEnd = TimeOnly.FromTimeSpan(to.Time),
                StreakRescue = rescue.IsOn,
                MorningSummary = morning.IsOn,
                MorningSummaryAt = TimeOnly.FromTimeSpan(morningAt.Time)
            });
            HostLink.EnsureRunning();
        }
        enabled.Toggled += async (_, _) => await SaveRemAsync();
        quiet.Toggled += async (_, _) => await SaveRemAsync();
        rescue.Toggled += async (_, _) => await SaveRemAsync();
        morning.Toggled += async (_, _) => await SaveRemAsync();
        from.TimeChanged += async (_, _) => await SaveRemAsync();
        to.TimeChanged += async (_, _) => await SaveRemAsync();
        morningAt.TimeChanged += async (_, _) => await SaveRemAsync();

        var hkStack = new StackPanel { Spacing = 8 };
        hkStack.Children.Add(new TextBlock { Text = Ui.T("settings.hotkeys"), FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Brush("TextPrimaryBrush"), TextWrapping = TextWrapping.Wrap });
        hkStack.Children.Add(new TextBlock { Text = Ui.T("settings.hotkeys.hint"), Style = Res("MetricLabelStyle"), TextWrapping = TextWrapping.Wrap });

        foreach (var (enabledKey, registeredKey, label) in new[]
        {
            (ReminderSettingsStore.QuickHotKeyEnabledKey, "hotkey.quick.registered", "settings.hotkey.quick"),
            (ReminderSettingsStore.FocusHotKeyEnabledKey, "hotkey.focus.registered", "settings.hotkey.focus")
        })
        {
            var toggle = new ToggleSwitch { OnContent = Ui.T(label), OffContent = Ui.T(label) };
            AutomationProperties.SetName(toggle, Ui.T(label));
            var status = new TextBlock { Style = Res("MetricLabelStyle"), Margin = new Thickness(0, -4, 0, 2) };
            var loading = true;
            _ = LoadHkAsync();
            async Task LoadHkAsync()
            {
                toggle.IsOn = await store.GetAsync(enabledKey) != "0";
                var registered = await store.GetAsync(registeredKey);
                status.Text = string.IsNullOrEmpty(registered) ? Ui.T("settings.hotkey.none") : Ui.Loc.Format("settings.hotkey.registered", registered);
                loading = false;
            }
            toggle.Toggled += async (_, _) =>
            {
                if (!loading && !_building)
                {
                    await store.SetAsync(enabledKey, toggle.IsOn ? "1" : "0");
                }
            };
            hkStack.Children.Add(toggle);
            hkStack.Children.Add(status);
        }
        hkStack.Children.Add(new TextBlock { Text = Ui.T("settings.shortcuts.inapp"), Style = Res("MetricLabelStyle"), TextWrapping = TextWrapping.Wrap });
        AddGroupRow(group, hkStack);

        return group.Outer;
    }

    // ------------------------------------------------------------------ Vacation & Auto-Freeze Group

    private UIElement BuildVacationAndFreezeGroup()
    {
        var group = CreateGroup(Ui.T("settings.vacation"));
        AppendVacationRow(group);

        var autoFreeze = new ToggleSwitch { OnContent = string.Empty, OffContent = string.Empty, MinWidth = 0 };
        AutomationProperties.SetName(autoFreeze, Ui.T("settings.freeze.auto"));
        var gamification = App.Host.Get<GamificationService>();
        _ = LoadAutoFreezeAsync();
        async Task LoadAutoFreezeAsync() => autoFreeze.IsOn = await gamification.GetAutoFreezeAsync();
        autoFreeze.Toggled += async (_, _) =>
        {
            if (!_building)
            {
                await gamification.SetAutoFreezeAsync(autoFreeze.IsOn);
            }
        };
        AddInlineRow(group, Ui.T("settings.freeze.auto"), Ui.T("settings.freeze.hint"), autoFreeze);

        return group.Outer;
    }

    // ------------------------------------------------------------------ Privacy & Support Group

    private UIElement BuildPrivacyAndSupportGroup()
    {
        var group = CreateGroup(Ui.T("privacy.title"));
        AppendPrivacyRow(group);

        var supportStack = new StackPanel { Spacing = 8 };
        supportStack.Children.Add(new TextBlock { Text = Ui.T("settings.support"), FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Brush("TextPrimaryBrush"), TextWrapping = TextWrapping.Wrap });
        supportStack.Children.Add(new TextBlock { Text = Ui.Loc.Format("settings.support.version", CrashReporting.AppVersion), Style = Res("MetricLabelStyle"), TextWrapping = TextWrapping.Wrap });
        supportStack.Children.Add(new TextBlock { Text = Ui.T("settings.support.hint"), Style = Res("MetricLabelStyle"), TextWrapping = TextWrapping.Wrap });
        var logs = new Button { Content = Ui.T("settings.support.logs"), Style = Res("MacSecondaryButtonStyle"), HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(logs, Ui.T("settings.support.logs"));
        logs.Click += (_, _) => CrashReporting.OpenFolder();
        supportStack.Children.Add(logs);
        AddGroupRow(group, supportStack);

        return group.Outer;
    }

    // ------------------------------------------------------------------ Plus Entitlement Card

    private UIElement BuildPlusCard()
    {
        var plus = App.Host.Get<PlusService>();
        var group = CreateGroup(Ui.T("settings.plus"));
        var body = new StackPanel { Spacing = 12 };

        var status = new TextBlock { FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = Brush("TextPrimaryBrush"), TextWrapping = TextWrapping.Wrap };
        var entitlementSummary = new TextBlock { Style = Res("MetricLabelStyle"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
        var tierBadgeHost = new ContentControl { VerticalAlignment = VerticalAlignment.Center };

        var recheckBanner = SharedStates.StatusBanner(StatusKind.Error, Ui.T("settings.plus.recheck"));
        recheckBanner.Visibility = Visibility.Collapsed;

        var restoreBanner = SharedStates.StatusBanner(StatusKind.Info, string.Empty);
        restoreBanner.Visibility = Visibility.Collapsed;

        var upgrade = new Button
        {
            Content = Ui.T("settings.plus.upgrade"),
            Style = Res("PrimaryCtaStyle"),
            MinHeight = 36,
            Padding = new Thickness(18, 8, 18, 8)
        };
        var restore = new Button { Content = Ui.T("plus.restore"), Style = Res("MacSecondaryButtonStyle"), MinHeight = 36 };
        var choose = new Button { Content = Ui.T("settings.plus.choose"), Style = Res("MacSecondaryButtonStyle"), MinHeight = 36, Visibility = Visibility.Collapsed };
        AutomationProperties.SetName(upgrade, Ui.T("settings.plus.upgrade"));
        AutomationProperties.SetName(restore, Ui.T("plus.restore"));
        AutomationProperties.SetName(choose, Ui.T("settings.plus.choose"));

        var bannerHeader = new Grid { ColumnSpacing = 12 };
        bannerHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bannerHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bannerHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var badgeIcon = new Border
        {
            Width = 38,
            Height = 38,
            CornerRadius = new CornerRadius(12),
            Background = Brush("AccentTintBrush"),
            BorderBrush = Brush("BorderActiveBrush"),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new FontIcon
            {
                Glyph = "\uE734",
                FontSize = 16,
                Foreground = Brush("AccentBrandBrush"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        bannerHeader.Children.Add(badgeIcon);

        var statusStack = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        statusStack.Children.Add(status);
        statusStack.Children.Add(entitlementSummary);
        Grid.SetColumn(statusStack, 1);
        bannerHeader.Children.Add(statusStack);

        Grid.SetColumn(tierBadgeHost, 2);
        bannerHeader.Children.Add(tierBadgeHost);

        void Render()
        {
            var s = plus.Status;
            var rawStatus = s.Tier == PlusTier.Promo
                ? Ui.Loc.Format("settings.plus.promo", plus.PromoDaysLeft)
                : s.IsPlus ? Ui.Loc.Format("settings.plus.active", Ui.T("settings.plus.tier." + s.Tier)) : Ui.T("settings.plus.free");
            status.Text = rawStatus.Replace("🎁", string.Empty).Trim();

            entitlementSummary.Text = s.IsPlus
                ? "Entitlement: Unlimited Habits & Goals · Obsidian Vault · Local MCP · Binaural Beats · Pro Themes"
                : "Entitlement: Free Tier (5 Habits · 2 Goals · 3 Planner Blocks · 1 Localhost Webhook)";

            if (s.IsPlus)
            {
                tierBadgeHost.Content = new Border
                {
                    CornerRadius = new CornerRadius(999),
                    Padding = new Thickness(9, 3, 9, 3),
                    Background = Brush("AccentTintBrush"),
                    BorderBrush = Brush("BorderActiveBrush"),
                    BorderThickness = new Thickness(1),
                    Child = new TextBlock
                    {
                        Text = s.Tier == PlusTier.Promo ? "PROMO PRO" : "PRO ACTIVE",
                        FontSize = 10,
                        FontWeight = FontWeights.Bold,
                        CharacterSpacing = 40,
                        Foreground = Brush("AccentBrandBrush")
                    }
                };
            }
            else
            {
                tierBadgeHost.Content = SharedStates.ProLockBadge("FREE");
            }

            recheckBanner.Visibility = s.NeedsRecheck ? Visibility.Visible : Visibility.Collapsed;
            upgrade.Visibility = s.IsPlus && s.Tier != PlusTier.Promo ? Visibility.Collapsed : Visibility.Visible;
        }

        async Task RunRestoreAsync()
        {
            restore.IsEnabled = false;
            SharedStates.UpdateStatusBanner(restoreBanner, StatusKind.Loading, Ui.T("plus.restore") + "…");
            restoreBanner.Visibility = Visibility.Visible;

            try
            {
                var vm = new PaywallViewModel(plus, PaywallSource.Settings);
                var ok = await vm.RestoreAsync();
                var msg = vm.MessageKey is { } key ? Ui.T(key) : Ui.T("plus.msg.nothing");

                if (!ok)
                {
                    SharedStates.UpdateStatusBanner(
                        restoreBanner,
                        StatusKind.Error,
                        msg,
                        Ui.T("plus.restore"),
                        () => _ = RunRestoreAsync());
                }
                else
                {
                    var kind = vm.MessageKey == "plus.msg.restored" ? StatusKind.Success : StatusKind.Info;
                    SharedStates.UpdateStatusBanner(restoreBanner, kind, msg);
                }

                restoreBanner.Visibility = Visibility.Visible;
                Render();
                UpdateTiles();
            }
            catch (Exception ex)
            {
                SharedStates.UpdateStatusBanner(
                    restoreBanner,
                    StatusKind.Error,
                    ex.Message,
                    Ui.T("plus.restore"),
                    () => _ = RunRestoreAsync());
                restoreBanner.Visibility = Visibility.Visible;
            }
            finally
            {
                restore.IsEnabled = true;
            }
        }

        upgrade.Click += async (_, _) =>
        {
            await PaywallDialog.ShowAsync(XamlRoot, PaywallSource.Settings);
            Render();
            UpdateTiles();
        };
        restore.Click += async (_, _) => await RunRestoreAsync();
        choose.Click += async (_, _) => await ChooseRunningDialog.ShowAsync(XamlRoot);

        _ = LoadAsync();
        async Task LoadAsync()
        {
            _level = (await App.Host.Get<IProfileRepository>().GetAsync()).Level;
            var allowance = await plus.GetAllowanceAsync();
            choose.Visibility = allowance.ReadOnly.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateTiles();
        }

        var buttons = new HabitGrid.WinUI.Controls.WrapPanel { HorizontalSpacing = 8, VerticalSpacing = 8 };
        buttons.Children.Add(upgrade);
        buttons.Children.Add(restore);
        buttons.Children.Add(choose);

        body.Children.Add(bannerHeader);
        body.Children.Add(recheckBanner);
        body.Children.Add(buttons);
        body.Children.Add(restoreBanner);
        Render();
        AddGroupRow(group, body, first: true);
        return group.Outer;
    }

    // ------------------------------------------------------------------ Graphite Teal Bento Group Helpers

    private static (StackPanel Outer, StackPanel Rows) CreateGroup(string title)
    {
        var outer = new StackPanel { Spacing = 8 };
        outer.Children.Add(new TextBlock
        {
            Text = title.ToUpperInvariant(),
            Style = Res("SectionHeaderStyle"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(2, 0, 0, 0)
        });
        var rows = new StackPanel { Spacing = 0 };
        outer.Children.Add(new Border
        {
            Background = Brush("BentoModuleBrush"),
            BorderBrush = Brush("StrokeSubtleBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18),
            Child = rows
        });
        return (outer, rows);
    }

    private static void AddGroupRow((StackPanel Outer, StackPanel Rows) group, UIElement content, bool first = false)
    {
        if (!first)
        {
            group.Rows.Children.Add(new Border
            {
                Height = 1,
                Background = Brush("BorderSubtleBrush"),
                Margin = new Thickness(16, 0, 16, 0)
            });
        }

        group.Rows.Children.Add(new Border
        {
            Padding = new Thickness(16, 13, 16, 13),
            Child = content
        });
    }

    private static void AddSettingRow((StackPanel Outer, StackPanel Rows) group, string title, string? hint, UIElement control, bool first = false)
    {
        var stack = new StackPanel { Spacing = 8 };
        var header = new StackPanel { Spacing = 2 };
        header.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.Medium, Foreground = Brush("TextPrimaryBrush"), TextWrapping = TextWrapping.Wrap });
        if (!string.IsNullOrWhiteSpace(hint))
        {
            header.Children.Add(new TextBlock { Text = hint, Style = Res("MetricLabelStyle"), TextWrapping = TextWrapping.Wrap });
        }
        stack.Children.Add(header);
        stack.Children.Add(control);
        AddGroupRow(group, stack, first);
    }

    private static void AddInlineRow((StackPanel Outer, StackPanel Rows) group, string title, string? hint, FrameworkElement trailing, bool first = false) =>
        AddInlineRowWithBadge(group, title, hint, null, trailing, first);

    private static void AddInlineRowWithBadge((StackPanel Outer, StackPanel Rows) group, string title, string? hint, UIElement? badge, FrameworkElement trailing, bool first = false)
    {
        var row = new Grid { ColumnSpacing = 14 };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        titleRow.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.Medium, Foreground = Brush("TextPrimaryBrush"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        if (badge is not null)
        {
            titleRow.Children.Add(badge);
        }

        var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(titleRow);
        if (!string.IsNullOrWhiteSpace(hint))
        {
            text.Children.Add(new TextBlock { Text = hint, Style = Res("MetricLabelStyle"), TextWrapping = TextWrapping.Wrap });
        }
        row.Children.Add(text);

        trailing.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(trailing, 1);
        row.Children.Add(trailing);
        AddGroupRow(group, row, first);
    }

    private static StackPanel IconLabel(string glyph, string text)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(new FontIcon { Glyph = glyph, FontSize = 12 });
        panel.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        return panel;
    }

    private static Style Res(string key) => (Style)Application.Current.Resources[key];

    private static Brush Brush(string key) => (Brush)Application.Current.Resources[key];

    private static CornerRadius Radius(string key) => (CornerRadius)Application.Current.Resources[key];

    // ------------------------------------------------------------------ Theme Tiles

    private UIElement CreateTile(ThemeDefinition theme)
    {
        var isMacOS = string.Equals(theme.Id, Themes.MacOS.Id, StringComparison.OrdinalIgnoreCase);
        var palette = isMacOS ? (theme.Light ?? theme.Dark!) : (theme.Dark ?? theme.Light!);
        var name = Ui.T(theme.NameKey);

        var swatch = new Border
        {
            Height = 36,
            CornerRadius = Radius("MacControlRadius"),
            Background = Ui.GradientBrush(new GradientStops(palette.AccentStart, palette.AccentEnd, palette.AccentEnd, 0))
        };

        var canvas = new Border
        {
            Height = 14,
            CornerRadius = new CornerRadius(4),
            Background = Ui.Brush(theme.Light is { } light && (theme.Dark is null || isMacOS) ? light.Canvas : palette.Canvas),
            BorderBrush = Brush("BorderSubtleBrush"),
            BorderThickness = new Thickness(1)
        };

        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        titleRow.Children.Add(new TextBlock
        {
            Text = name,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("TextPrimaryBrush"),
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        var lockLabel = new TextBlock { FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Brush("TextMutedBrush"), TextWrapping = TextWrapping.Wrap };
        _lockLabels[theme.Id] = lockLabel;

        var content = new StackPanel { Spacing = 5, Width = 114 };
        content.Children.Add(swatch);
        content.Children.Add(canvas);
        content.Children.Add(titleRow);
        content.Children.Add(lockLabel);

        var tile = new Border
        {
            Padding = new Thickness(8),
            CornerRadius = Radius("MacGroupRadius"),
            BorderThickness = new Thickness(1.5),
            Background = Brush("Surface2Brush"),
            Child = content,
            IsTabStop = true,
            UseSystemFocusVisuals = true
        };
        AutomationProperties.SetName(tile, name);
        AutomationProperties.SetAccessibilityView(tile, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Control);

        async void Apply()
        {
            if (_building) return;

            if (!ThemeAccess.IsUnlocked(theme.Id, App.Host.Get<PlusService>().Status.IsPlus, _level)
                && !await PaywallDialog.ShowAsync(XamlRoot, PaywallSource.Theme, ThemeAccess.UnlockLevel(theme.Id)))
            {
                return;
            }

            _theme.Override = null;
            await _theme.SetAsync(theme, _theme.Mode, XamlRoot.Content as FrameworkElement);
            UpdateTiles();
            UpdateThemePreview();
        }

        tile.Tapped += (_, _) => Apply();
        tile.KeyDown += (_, e) =>
        {
            if (e.Key is Windows.System.VirtualKey.Enter or Windows.System.VirtualKey.Space)
            {
                Apply();
                e.Handled = true;
            }
        };

        _tiles[theme.Id] = tile;
        return tile;
    }

    private void UpdateTiles()
    {
        var isPlus = App.Host.Get<PlusService>().Status.IsPlus;

        foreach (var (id, lockLabel) in _lockLabels)
        {
            var unlocked = ThemeAccess.IsUnlocked(id, isPlus, _level);
            lockLabel.Text = unlocked ? string.Empty
                : ThemeAccess.UnlockLevel(id) is { } level ? Ui.Loc.Format("theme.locked.level", level) : Ui.T("theme.locked");
            lockLabel.Visibility = unlocked ? Visibility.Collapsed : Visibility.Visible;
        }

        if (_lightOnlyNote is not null)
        {
            _lightOnlyNote.Visibility = _theme.Theme.Dark is null ? Visibility.Visible : Visibility.Collapsed;
        }

        foreach (var (id, tile) in _tiles)
        {
            var selected = id == _theme.Theme.Id;
            tile.BorderBrush = selected ? Brush("AccentBrandBrush") : Brush("BorderSubtleBrush");
            tile.Background = selected ? Brush("AccentTintBrush") : Brush("Surface2Brush");
        }
    }
}
