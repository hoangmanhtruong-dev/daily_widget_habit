using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Gamification;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Controls;
using HabitGrid.WinUI.Plus;
using HabitGrid.WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;

namespace HabitGrid.WinUI.Pages;

/// <summary>
/// Trang Buddy (Graphite Teal Bento):
/// - Sân khấu Mochi pixel-art với nhãn trạng thái cảm xúc kèm emoji
/// - Thanh tiến trình XP & cột mốc tiến hóa (Egg -> Baby -> Teen -> Adult -> Legend)
/// - Tủ phụ kiện, phần thưởng tự tạo, lưới huy hiệu & trạng thái rỗng rõ ràng
/// </summary>
public sealed partial class BuddyPage : Page, ILocalizablePage
{
    private const double SplitFrom = 900;

    private readonly StackPanel _root = new() { Spacing = 16, Padding = new Thickness(24, 14, 24, 24) };
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _moodResetTimer;
    private AccessorySlot _slot = AccessorySlot.Head;
    private bool? _split;
    private Grid? _splitBody;
    private MochiSpriteView? _mochiView;
    private TextBlock? _moodPillText;
    private MochiMood _baseMood = MochiMood.Idle;
    private int _coins;
    private IReadOnlyList<CustomReward> _rewards = [];
    private int _mochiTaps;
    private double _dayProgress;
    private bool _isPerfectDay;

    public BuddyPage()
    {
        ViewModel = App.Host.Get<BuddyViewModel>();
        InitializeComponent();
        NavigationCacheMode = NavigationCacheMode.Disabled;
        Scroll.Content = _root;

        _moodResetTimer = DispatcherQueue.CreateTimer();
        _moodResetTimer.Interval = TimeSpan.FromMilliseconds(1800);
        _moodResetTimer.IsRepeating = false;
        _moodResetTimer.Tick += (_, _) =>
        {
            if (_mochiView is not null)
            {
                _mochiView.Mood = _baseMood;
            }
            UpdateMoodPill(_baseMood);
        };

        SizeChanged += (_, e) =>
        {
            if (_split is { } split && split != (e.NewSize.Width >= SplitFrom))
            {
                Build();
                return;
            }

            if (_split == true && _splitBody is not null && e.NewSize.Height > 0)
            {
                _splitBody.Height = Math.Max(540, e.NewSize.Height - 108);
            }
        };
    }

    public BuddyViewModel ViewModel { get; }

    /// <summary>Hoàn tất khi dữ liệu đã nạp và giao diện đã dựng (smoke test chờ tín hiệu này).</summary>
    public Task Ready { get; private set; } = Task.CompletedTask;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        Ready = LoadAsync();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        _moodResetTimer.Stop();
    }

    public void RefreshLanguage()
    {
        Build();
    }

    private Wardrobe _wardrobe = new([], new Dictionary<AccessorySlot, BuddyAccessory>());

    private async Task LoadAsync()
    {
        try
        {
            await ViewModel.LoadAsync();
            _wardrobe = await App.Host.Get<BuddyWardrobeService>().GetAsync();
            var rewardService = App.Host.Get<RewardService>();
            _coins = await rewardService.GetBalanceAsync();
            _rewards = await rewardService.GetRewardsAsync();
            var today = App.Host.Get<TodayViewModel>();
            if (today.TotalCount == 0)
            {
                await today.LoadAsync();
            }
            _dayProgress = today.TotalCount > 0 ? (double)today.DoneCount / today.TotalCount : 0;
            _isPerfectDay = today.AllDone && today.TotalCount > 0;
            Build();
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Mở trang Buddy lỗi", ex);
        }
    }

    private Brush OpaqueInsetBrush() =>
        App.Host.Get<ThemeService>().Palette.IsDark ? Ui.Brush("#1D2A44") : Brush("Surface2Brush");

    private void Build()
    {
        _root.Children.Clear();
        _moodResetTimer.Stop();
        var split = ActualWidth == 0 || ActualWidth >= SplitFrom;
        _split = split;
        Scroll.VerticalScrollMode = split ? ScrollMode.Disabled : ScrollMode.Enabled;
        Scroll.VerticalScrollBarVisibility = split ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        _root.Children.Add(new TextBlock { Text = Ui.T("buddy.title"), Style = Sty("PageTitleStyle") });

        if (!string.IsNullOrWhiteSpace(ViewModel.ErrorMessage))
        {
            var retryBtn = new Button
            {
                Content = Ui.Loc.Language == "vi" ? "Thử lại" : "Retry",
                Style = Sty("MonochromePillButton"),
                MinHeight = 30
            };
            AutomationProperties.SetName(retryBtn, "Retry loading Buddy");
            retryBtn.Click += async (_, _) => await LoadAsync();

            var errGrid = new Grid { ColumnSpacing = 12 };
            errGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            errGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            errGrid.Children.Add(new TextBlock
            {
                Text = ViewModel.ErrorMessage,
                Foreground = Brush("WarningBrush"),
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetColumn(retryBtn, 1);
            errGrid.Children.Add(retryBtn);

            _root.Children.Add(new Border
            {
                Style = Sty("BentoModuleBorder"),
                BorderBrush = Ui.BrushWithAlpha("#FBBF24", 120),
                Padding = new Thickness(14, 10, 14, 10),
                Child = errGrid
            });
        }

        var right = new StackPanel { Spacing = 16, Padding = new Thickness(0, 0, 0, split ? 24 : 0) };
        right.Children.Add(WrapBentoCard(BuildWardrobe()));
        right.Children.Add(WrapBentoCard(BuildRewardsCard()));
        right.Children.Add(WrapBentoCard(BuildBadges()));

        if (!split)
        {
            _splitBody = null;
            _root.Children.Add(BuildHero(vertical: false));
            _root.Children.Add(right);
            return;
        }

        var body = new Grid { ColumnSpacing = 16 };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.35, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.65, GridUnitType.Star) });
        body.Children.Add(BuildHero(vertical: true));

        var scroller = new ScrollViewer
        {
            Content = right,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(0, 0, 6, 0)
        };
        Grid.SetColumn(scroller, 1);
        body.Children.Add(scroller);

        body.Height = Math.Max(540, ActualHeight - 108);
        _splitBody = body;
        _root.Children.Add(body);
    }

    private static Border WrapBentoCard(UIElement child) => new()
    {
        Style = Sty("BentoModuleBorder"),
        Padding = new Thickness(18, 16, 18, 16),
        Child = child
    };

    private static (string Emoji, string Label) MoodDisplay(MochiMood mood)
    {
        var isVi = Ui.Loc.Language == "vi";
        return mood switch
        {
            MochiMood.Happy => ("😄", isVi ? "Vui vẻ" : "Happy"),
            MochiMood.Jump => ("🤩", isVi ? "Hào hứng" : "Excited"),
            MochiMood.Sleep => ("😴", isVi ? "Đang nghỉ" : "Resting"),
            _ => ("🙂", isVi ? "Thư thái" : "Calm")
        };
    }

    private void UpdateMoodPill(MochiMood mood)
    {
        if (_moodPillText is not null)
        {
            var (emoji, label) = MoodDisplay(mood);
            _moodPillText.Text = $"{emoji} {label}";
        }
    }

    private UIElement BuildHero(bool vertical)
    {
        var isNight = DateTime.Now.Hour >= 22 || DateTime.Now.Hour < 6;
        _baseMood = _isPerfectDay ? MochiMood.Happy : isNight ? MochiMood.Sleep : MochiMood.Idle;
        var reaction = MochiInteractionEngine.React(_mochiTaps, _dayProgress, _isPerfectDay, isNight);
        var insetBrush = OpaqueInsetBrush();

        var stage = new Border
        {
            Style = Sty("BentoModuleBorder"),
            Padding = new Thickness(0),
            MinHeight = 220,
            VerticalAlignment = vertical ? VerticalAlignment.Top : VerticalAlignment.Stretch
        };

        var content = new Grid
        {
            Padding = new Thickness(20, 20, 20, 20),
            ColumnSpacing = 20,
            RowSpacing = 16,
            VerticalAlignment = VerticalAlignment.Center
        };

        if (vertical)
        {
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }
        else
        {
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            content.ColumnDefinitions.Add(new ColumnDefinition());
        }

        _mochiView = new MochiSpriteView(_baseMood, 128d)
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        var avatarHost = new Border
        {
            Width = 156,
            Height = 156,
            CornerRadius = new CornerRadius(18),
            Background = insetBrush,
            BorderBrush = Brush("BorderActiveBrush"),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsTabStop = true,
            UseSystemFocusVisuals = true,
            Child = _mochiView
        };
        ToolTipService.SetToolTip(avatarHost, Ui.T("mochi.tap.hint"));

        var worn = _wardrobe.Worn.Count == 0 ? string.Empty : ", " + string.Join(", ", _wardrobe.Worn.Values.Select(a => Ui.T("accessory." + a.Id)));
        var (_, baseMoodLabel) = MoodDisplay(_baseMood);
        AutomationProperties.SetName(avatarHost, $"{ViewModel.Name}, {Ui.T("stage." + ViewModel.Stage.ToString().ToLowerInvariant())}, {baseMoodLabel}{worn}");
        content.Children.Add(avatarHost);

        var info = new StackPanel { Spacing = 10, VerticalAlignment = VerticalAlignment.Center };

        // Name + Level + Stage + Explicit Mood Badge (Emoji + Text Label)
        var nameBlock = new StackPanel
        {
            Spacing = 6,
            HorizontalAlignment = vertical ? HorizontalAlignment.Center : HorizontalAlignment.Left
        };
        nameBlock.Children.Add(new TextBlock
        {
            Text = ViewModel.Name,
            Style = Sty("PageTitleStyle"),
            FontSize = 24,
            HorizontalAlignment = vertical ? HorizontalAlignment.Center : HorizontalAlignment.Left
        });

        var levelRow = new Controls.WrapPanel
        {
            HorizontalSpacing = 6,
            VerticalSpacing = 6,
            HorizontalAlignment = vertical ? HorizontalAlignment.Center : HorizontalAlignment.Left
        };

        var levelLabel = new TextBlock
        {
            Text = Ui.Loc.Format("buddy.level", ViewModel.Level),
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("AccentBrandBrush")
        };
        Typography.SetNumeralAlignment(levelLabel, FontNumeralAlignment.Tabular);
        levelRow.Children.Add(new Border
        {
            Background = Brush("AccentTintBrush"),
            BorderBrush = Brush("BorderActiveBrush"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(9, 3, 9, 3),
            CornerRadius = new CornerRadius(999),
            Child = levelLabel
        });

        levelRow.Children.Add(new Border
        {
            Background = insetBrush,
            BorderBrush = Brush("StrokeSubtleBrush"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(9, 3, 9, 3),
            CornerRadius = new CornerRadius(999),
            Child = new TextBlock
            {
                Text = Ui.T("stage." + ViewModel.Stage.ToString().ToLowerInvariant()),
                FontSize = 11.5,
                Foreground = Brush("TextSecondaryBrush")
            }
        });

        var (moodEmoji, moodText) = MoodDisplay(_baseMood);
        _moodPillText = new TextBlock
        {
            Text = $"{moodEmoji} {moodText}",
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("TextPrimaryBrush")
        };
        levelRow.Children.Add(new Border
        {
            Background = insetBrush,
            BorderBrush = Brush("BorderActiveBrush"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(9, 3, 9, 3),
            CornerRadius = new CornerRadius(999),
            Child = _moodPillText
        });

        nameBlock.Children.Add(levelRow);
        info.Children.Add(nameBlock);

        // Equipped accessories summary (if any)
        if (_wardrobe.Worn.Count > 0)
        {
            var wornRow = new Controls.WrapPanel
            {
                HorizontalSpacing = 6,
                VerticalSpacing = 6,
                HorizontalAlignment = vertical ? HorizontalAlignment.Center : HorizontalAlignment.Left
            };
            foreach (var (_, accessory) in _wardrobe.Worn)
            {
                wornRow.Children.Add(new Border
                {
                    Background = insetBrush,
                    BorderBrush = Brush("BorderActiveBrush"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(999),
                    Padding = new Thickness(9, 3, 9, 3),
                    Child = new TextBlock
                    {
                        Text = Ui.T("accessory." + accessory.Id),
                        FontSize = 11,
                        Foreground = Brush("TextSecondaryBrush")
                    }
                });
            }
            info.Children.Add(wornRow);
        }

        // Dialogue bubble
        var bubbleText = new TextBlock
        {
            Text = Ui.T(reaction.DialogueKey),
            FontSize = 13,
            Foreground = Brush("TextPrimaryBrush"),
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = vertical ? TextAlignment.Center : TextAlignment.Left
        };
        var bubble = new Border
        {
            Background = insetBrush,
            BorderBrush = Brush("StrokeSubtleBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 9, 12, 9),
            Child = bubbleText
        };
        info.Children.Add(bubble);

        if (ViewModel.TotalXp == 0 && ViewModel.OverallStreak == 0)
        {
            info.Children.Add(new Border
            {
                Background = Brush("AccentTintBrush"),
                BorderBrush = Brush("BorderActiveBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 7, 10, 7),
                Child = new TextBlock
                {
                    Text = Ui.Loc.Language == "vi"
                        ? "💡 Check-in thói quen đầu tiên hôm nay để tích XP, nhận Xu và nâng cấp Mochi!"
                        : "💡 Complete your first check-in today to earn XP, coins, and evolve Mochi!",
                    FontSize = 11.5,
                    Foreground = Brush("TextPrimaryBrush"),
                    TextWrapping = TextWrapping.Wrap
                }
            });
        }

        if (reaction.IsDiscoveryUnlocked && reaction.DiscoveryKey is { } dKey)
        {
            var discRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            discRow.Children.Add(new FontIcon { Glyph = "\uE734", FontSize = 12, Foreground = Brush("AccentBrandBrush") });
            discRow.Children.Add(new TextBlock
            {
                Text = $"{Ui.T("mochi.discovery.title")}: {Ui.T(dKey)}",
                FontSize = 12,
                Foreground = Brush("TextPrimaryBrush"),
                TextWrapping = TextWrapping.Wrap
            });
            info.Children.Add(new Border
            {
                Background = Brush("AccentTintBrush"),
                BorderBrush = Brush("BorderActiveBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 6, 10, 6),
                Child = discRow
            });
        }

        void PetMochi()
        {
            _mochiTaps++;
            var next = MochiInteractionEngine.React(_mochiTaps, _dayProgress, _isPerfectDay, isNight);
            bubbleText.Text = Ui.T(next.DialogueKey);

            var excited = _mochiTaps % 3 == 0 || _isPerfectDay;
            var petMood = excited ? MochiMood.Jump : MochiMood.Happy;
            if (_mochiView is not null)
            {
                _mochiView.Mood = petMood;
                _moodResetTimer.Stop();
                _moodResetTimer.Start();
            }
            UpdateMoodPill(petMood);

            Motion.SpringPop(avatarHost, 0.92f);
            Motion.SpringPop(bubble, 0.97f);
            PlayTactilePetAudio(_mochiTaps % 3 == 0);
        }

        avatarHost.Tapped += (_, _) => PetMochi();
        avatarHost.KeyDown += (_, e) =>
        {
            if (e.Key is Windows.System.VirtualKey.Space or Windows.System.VirtualKey.Enter)
            {
                PetMochi();
                e.Handled = true;
            }
        };

        // XP Progress bar + Evolution Milestones
        var xpSection = new StackPanel { Spacing = 8 };
        var xpHeader = new Grid();
        xpHeader.ColumnDefinitions.Add(new ColumnDefinition());
        xpHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        xpHeader.Children.Add(new TextBlock
        {
            Text = "XP",
            Style = Sty("SectionHeaderStyle"),
            FontSize = 11
        });
        var xpValue = new TextBlock
        {
            Text = ViewModel.Level >= 100
                ? Ui.T("buddy.maxlevel")
                : Ui.Loc.Format("buddy.xp", ViewModel.XpIntoLevel, ViewModel.XpForNextLevel),
            Style = Sty("MetricLabelStyle"),
            Foreground = Brush("TextSecondaryBrush")
        };
        Typography.SetNumeralAlignment(xpValue, FontNumeralAlignment.Tabular);
        Grid.SetColumn(xpValue, 1);
        xpHeader.Children.Add(xpValue);
        xpSection.Children.Add(xpHeader);

        var track = new Grid
        {
            Height = 7,
            CornerRadius = new CornerRadius(4),
            Background = Brush("HeatEmptyBrush")
        };
        var fill = new Border
        {
            CornerRadius = new CornerRadius(4),
            Background = Brush("AccentBrandBrush"),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        track.Children.Add(fill);
        track.SizeChanged += (_, e) => fill.Width = e.NewSize.Width * ViewModel.LevelProgress;
        AutomationProperties.SetName(track, Ui.T("buddy.xp"));
        xpSection.Children.Add(track);

        // Evolution Milestones Strip (Lv 1 -> 5 -> 15 -> 30 -> 50)
        xpSection.Children.Add(BuildXpMilestonesStrip(insetBrush));

        info.Children.Add(new Border
        {
            BorderBrush = Brush("StrokeSubtleBrush"),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 12, 0, 0),
            Margin = new Thickness(0, 4, 0, 0),
            Child = xpSection
        });

        // 3 hairline-separated tabular stats (Freeze, Streak, Coins)
        var statsGrid = new Grid { ColumnSpacing = 0 };
        statsGrid.ColumnDefinitions.Add(new ColumnDefinition());
        statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        statsGrid.ColumnDefinitions.Add(new ColumnDefinition());
        statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        statsGrid.ColumnDefinitions.Add(new ColumnDefinition());

        AddStatPill(statsGrid, 0, "\uE9CA", ViewModel.FreezeTokens.ToString(Ui.CurrentCulture), Ui.Loc.Format("buddy.freeze", ViewModel.FreezeTokens));
        AddVerticalStatDivider(statsGrid, 1);
        AddStatPill(statsGrid, 2, "\uE734", ViewModel.OverallStreak.ToString(Ui.CurrentCulture), Ui.Loc.Format("buddy.streak", ViewModel.OverallStreak));
        AddVerticalStatDivider(statsGrid, 3);
        AddStatPill(statsGrid, 4, "\uE8C7", _coins.ToString(Ui.CurrentCulture), Ui.Loc.Format("rewards.coins", _coins));
        info.Children.Add(new Border
        {
            BorderBrush = Brush("StrokeSubtleBrush"),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 12, 0, 0),
            Margin = new Thickness(0, 4, 0, 0),
            Child = statsGrid
        });

        if (vertical)
        {
            Grid.SetRow(info, 1);
        }
        else
        {
            Grid.SetColumn(info, 1);
        }

        content.Children.Add(info);
        stage.Child = content;
        return stage;
    }

    private UIElement BuildXpMilestonesStrip(Brush insetBrush)
    {
        var milestones = new (BuddyStage Stage, int MinLevel)[]
        {
            (BuddyStage.Egg, 1),
            (BuddyStage.Baby, 5),
            (BuddyStage.Teen, 15),
            (BuddyStage.Adult, 30),
            (BuddyStage.Legend, 50)
        };

        var wrap = new Controls.WrapPanel { HorizontalSpacing = 6, VerticalSpacing = 6 };
        foreach (var (msStage, minLv) in milestones)
        {
            var reached = ViewModel.Level >= minLv;
            var current = ViewModel.Stage == msStage;
            var stageLabel = Ui.T("stage." + msStage.ToString().ToLowerInvariant());
            var txt = new TextBlock
            {
                Text = $"{stageLabel} · Lv {minLv}",
                FontSize = 10.5,
                FontWeight = current ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = current
                    ? Brush("AccentBrandBrush")
                    : reached
                        ? Brush("TextPrimaryBrush")
                        : Brush("TextMutedBrush")
            };
            Typography.SetNumeralAlignment(txt, FontNumeralAlignment.Tabular);

            wrap.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(999),
                Padding = new Thickness(7, 2, 7, 2),
                Background = current ? Brush("AccentTintBrush") : insetBrush,
                BorderBrush = current ? Brush("BorderActiveBrush") : Brush("StrokeSubtleBrush"),
                BorderThickness = new Thickness(1),
                Opacity = reached ? 1.0 : 0.65,
                Child = txt
            });
        }

        var next = milestones.FirstOrDefault(m => ViewModel.Level < m.MinLevel);
        var stack = new StackPanel { Spacing = 5 };
        stack.Children.Add(wrap);
        var nextHint = next.MinLevel > 0
            ? (Ui.Loc.Language == "vi"
                ? $"Mốc tiếp theo: {Ui.T("stage." + next.Stage.ToString().ToLowerInvariant())} ở Lv {next.MinLevel} (còn {next.MinLevel - ViewModel.Level} cấp)"
                : $"Next milestone: {Ui.T("stage." + next.Stage.ToString().ToLowerInvariant())} at Lv {next.MinLevel} ({next.MinLevel - ViewModel.Level} lv left)")
            : (Ui.Loc.Language == "vi" ? "Đã đạt mốc tiến hóa cao nhất!" : "Highest evolution milestone reached!");

        var hintText = new TextBlock
        {
            Text = nextHint,
            FontSize = 11,
            Foreground = Brush("TextMutedBrush")
        };
        Typography.SetNumeralAlignment(hintText, FontNumeralAlignment.Tabular);
        stack.Children.Add(hintText);
        return stack;
    }

    private static void AddVerticalStatDivider(Grid host, int col)
    {
        var line = new Border
        {
            Width = 1,
            Background = Brush("StrokeSubtleBrush"),
            Margin = new Thickness(8, 2, 8, 2)
        };
        Grid.SetColumn(line, col);
        host.Children.Add(line);
    }

    private static void AddStatPill(Grid host, int col, string glyph, string metric, string caption)
    {
        var inner = new StackPanel { Spacing = 3, Padding = new Thickness(4, 0, 4, 0) };
        var top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center };
        top.Children.Add(BuildTintedCircleIcon(glyph, 22, 11));
        var num = new TextBlock
        {
            Text = metric,
            Style = Sty("MetricNumberStyle"),
            FontSize = 18,
            LineHeight = 22
        };
        Typography.SetNumeralAlignment(num, FontNumeralAlignment.Tabular);
        top.Children.Add(num);
        inner.Children.Add(top);
        inner.Children.Add(new TextBlock
        {
            Text = caption,
            Style = Sty("MetricLabelStyle"),
            FontSize = 11,
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        AutomationProperties.SetName(inner, caption);
        Grid.SetColumn(inner, col);
        host.Children.Add(inner);
    }

    private static Border BuildTintedCircleIcon(string glyph, double diameter, double iconSize, bool muted = false) => new()
    {
        Width = diameter,
        Height = diameter,
        CornerRadius = new CornerRadius(diameter / 2),
        Background = muted ? Brush("Surface2Brush") : Brush("AccentTintBrush"),
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center,
        Child = new FontIcon
        {
            Glyph = glyph,
            FontSize = iconSize,
            Foreground = muted ? Brush("TextMutedBrush") : Brush("AccentBrandBrush"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        }
    };

    private static void PlayTactilePetAudio(bool excited)
    {
        try
        {
            var audio = App.Host.Services.GetService<IAudioFeedbackService>()
                     ?? App.Host.Services.GetService<AudioFeedbackService>();
            if (audio is not null)
            {
                if (excited)
                {
                    audio.PlayCheckIn();
                }
                else
                {
                    audio.PlayPop();
                }
                return;
            }
        }
        catch
        {
            // Fallback below
        }

        _ = AppSound.PlayAsync(SoundToneKind.CheckInPop);
    }

    private FrameworkElement BuildRewardsCard()
    {
        var insetBrush = OpaqueInsetBrush();
        var stack = new StackPanel { Spacing = 12 };
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(new TextBlock { Text = Ui.T("rewards.title").ToUpperInvariant(), Style = Sty("SectionHeaderStyle"), VerticalAlignment = VerticalAlignment.Center });

        var coinRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        coinRow.Children.Add(new FontIcon { Glyph = "\uE8C7", FontSize = 12, Foreground = Brush("AccentBrandBrush") });
        var coinText = new TextBlock
        {
            Text = Ui.Loc.Format("rewards.coins", _coins),
            Style = Sty("MetricLabelStyle"),
            Foreground = Brush("TextPrimaryBrush")
        };
        Typography.SetNumeralAlignment(coinText, FontNumeralAlignment.Tabular);
        coinRow.Children.Add(coinText);
        Grid.SetColumn(coinRow, 1);
        header.Children.Add(coinRow);
        stack.Children.Add(header);

        var status = new TextBlock { Style = Sty("BodySecondaryTextStyle"), Visibility = Visibility.Collapsed, TextWrapping = TextWrapping.Wrap };

        var addRow = new Grid { ColumnSpacing = 8 };
        addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
        addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var titleBox = new TextBox { PlaceholderText = Ui.T("rewards.add"), MaxLength = 60, CornerRadius = Radius("RadiusMd") };
        var costBox = new NumberBox { Value = 30, Minimum = RewardWallet.MinCostCoins, Maximum = RewardWallet.MaxCostCoins, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact };
        var addBtn = new Button
        {
            Content = new FontIcon { Glyph = "\uE710", FontSize = 13 },
            Style = Sty("PrimaryCtaStyle"),
            MinHeight = 32,
            Padding = new Thickness(12, 6, 12, 6)
        };
        AutomationProperties.SetName(titleBox, Ui.T("rewards.add"));
        AutomationProperties.SetName(costBox, Ui.T("rewards.title"));
        AutomationProperties.SetName(addBtn, Ui.T("rewards.add"));
        Grid.SetColumn(costBox, 1);
        Grid.SetColumn(addBtn, 2);
        addRow.Children.Add(titleBox);
        addRow.Children.Add(costBox);
        addRow.Children.Add(addBtn);
        stack.Children.Add(addRow);

        addBtn.Click += async (_, _) =>
        {
            var svc = App.Host.Get<RewardService>();
            var cost = double.IsNaN(costBox.Value) ? 30 : (int)costBox.Value;
            var (result, _) = await svc.SaveRewardAsync(null, titleBox.Text, string.Empty, cost);

            if (result == RewardResult.LimitReached)
            {
                status.Text = Ui.T("rewards.limit");
                status.Visibility = Visibility.Visible;
                return;
            }

            if (result == RewardResult.Ok)
            {
                _rewards = await svc.GetRewardsAsync();
                Build();
            }
        };

        if (_rewards.Count == 0)
        {
            stack.Children.Add(new Border
            {
                Background = insetBrush,
                BorderBrush = Brush("StrokeSubtleBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 12, 14, 12),
                Child = new TextBlock
                {
                    Text = Ui.Loc.Language == "vi"
                        ? "🎁 Chưa có phần thưởng tự tạo nào — thêm một phần thưởng phía trên để đổi bằng Xu!"
                        : "🎁 No custom rewards yet — add a treat above and redeem it with coins earned from check-ins!",
                    FontSize = 12,
                    Foreground = Brush("TextSecondaryBrush"),
                    TextWrapping = TextWrapping.Wrap
                }
            });
        }

        for (var idx = 0; idx < _rewards.Count; idx++)
        {
            var reward = _rewards[idx];
            var row = new Grid { ColumnSpacing = 12, Padding = new Thickness(0, 10, 0, 10) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            row.Children.Add(BuildTintedCircleIcon("\uE728", 30, 14));

            var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
            label.Children.Add(new TextBlock { Text = reward.Title, FontSize = 13, Foreground = Brush("TextPrimaryBrush"), TextTrimming = TextTrimming.CharacterEllipsis });
            var costLabel = new TextBlock { Text = Ui.Loc.Format("rewards.coins", reward.CostCoins), Style = Sty("MetricLabelStyle"), FontSize = 11 };
            Typography.SetNumeralAlignment(costLabel, FontNumeralAlignment.Tabular);
            label.Children.Add(costLabel);
            Grid.SetColumn(label, 1);
            row.Children.Add(label);

            var redeemBtn = new Button
            {
                Content = Ui.T("rewards.redeem"),
                Style = Sty("MonochromePillButton"),
                MinHeight = 28,
                Padding = new Thickness(10, 4, 10, 4),
                IsEnabled = RewardWallet.CanRedeem(_coins, reward.CostCoins)
            };
            AutomationProperties.SetName(redeemBtn, $"{Ui.T("rewards.redeem")}: {reward.Title}");
            redeemBtn.Click += async (_, _) =>
            {
                var svc = App.Host.Get<RewardService>();
                var (res, next) = await svc.RedeemAsync(reward.Id);
                if (res == RewardResult.Ok)
                {
                    _coins = next;
                    PlayTactilePetAudio(excited: true);
                    Build();
                }
                else
                {
                    status.Text = Ui.T("rewards.insufficient");
                    status.Visibility = Visibility.Visible;
                }
            };
            Grid.SetColumn(redeemBtn, 2);
            row.Children.Add(redeemBtn);

            stack.Children.Add(new Border
            {
                BorderBrush = Brush("StrokeSubtleBrush"),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Child = row
            });
        }

        stack.Children.Add(status);
        return stack;
    }

    private FrameworkElement BuildBadges()
    {
        var stack = new StackPanel { Spacing = 12 };
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(new TextBlock { Text = Ui.T("buddy.badges").ToUpperInvariant(), Style = Sty("SectionHeaderStyle") });
        var countText = new TextBlock
        {
            Text = Ui.Loc.Format("buddy.badges.count", ViewModel.UnlockedCount, ViewModel.TotalCount),
            Style = Sty("MetricLabelStyle")
        };
        Typography.SetNumeralAlignment(countText, FontNumeralAlignment.Tabular);
        Grid.SetColumn(countText, 1);
        header.Children.Add(countText);
        stack.Children.Add(header);

        if (ViewModel.Badges.Count == 0)
        {
            stack.Children.Add(new TextBlock
            {
                Text = Ui.Loc.Language == "vi" ? "Chưa có huy hiệu nào." : "No achievements available yet.",
                Style = Sty("BodySecondaryTextStyle")
            });
            return stack;
        }

        var repeater = new ItemsRepeater
        {
            Layout = new UniformGridLayout
            {
                MinItemWidth = 220,
                MinColumnSpacing = 10,
                MinRowSpacing = 10,
                ItemsStretch = UniformGridLayoutItemsStretch.Fill
            }
        };
        repeater.ItemsSource = ViewModel.Badges
            .OrderByDescending(b => b.Unlocked)
            .ThenBy(b => b.Hidden)
            .Select(BuildBadge)
            .ToList();
        stack.Children.Add(repeater);
        return stack;
    }

    /// <summary>Tủ phụ kiện: bấm đeo/tháo; món chưa mở ghi rõ điều kiện; món Plus mở paywall.</summary>
    private UIElement BuildWardrobe()
    {
        var stack = new StackPanel { Spacing = 12 };
        stack.Children.Add(new TextBlock { Text = Ui.T("wardrobe.title").ToUpperInvariant(), Style = Sty("SectionHeaderStyle") });
        stack.Children.Add(new TextBlock { Text = Ui.T("wardrobe.hint"), Style = Sty("MetricLabelStyle"), TextWrapping = TextWrapping.Wrap });

        var tabTrack = new Border
        {
            Style = Sty("SubHubSegmentedBar")
        };
        var tabs = new Grid { ColumnSpacing = 2 };
        var slots = Enum.GetValues<AccessorySlot>();

        for (var i = 0; i < slots.Length; i++)
        {
            var slot = slots[i];
            var active = slot == _slot;
            tabs.ColumnDefinitions.Add(new ColumnDefinition());
            var count = _wardrobe.Items.Count(x => x.Accessory.Slot == slot);
            var label = $"{Ui.T("wardrobe.slot." + slot)} ({count})";
            var tab = new Button
            {
                Content = label,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                MinHeight = 28,
                Padding = new Thickness(8, 3, 8, 3),
                FontSize = 12,
                CornerRadius = new CornerRadius(9),
                BorderThickness = new Thickness(1),
                Background = active ? Brush("AccentTintBrush") : new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderBrush = active ? Brush("BorderActiveBrush") : new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                Foreground = active ? Brush("AccentBrandBrush") : Brush("TextSecondaryBrush"),
                FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal
            };
            AutomationProperties.SetName(tab, label);
            tab.Click += (_, _) =>
            {
                _slot = slot;
                Build();
            };
            Grid.SetColumn(tab, i);
            tabs.Children.Add(tab);
        }

        tabTrack.Child = tabs;
        stack.Children.Add(tabTrack);

        var slotItems = _wardrobe.Items.Where(i => i.Accessory.Slot == _slot).Select(BuildAccessoryTile).ToList();
        if (slotItems.Count == 0)
        {
            stack.Children.Add(new TextBlock
            {
                Text = Ui.Loc.Language == "vi" ? "Chưa có phụ kiện ở mục này." : "No accessories in this slot yet.",
                Style = Sty("BodySecondaryTextStyle")
            });
        }
        else
        {
            stack.Children.Add(new ItemsRepeater
            {
                ItemsSource = slotItems,
                Layout = new UniformGridLayout
                {
                    MinItemWidth = 124,
                    MinItemHeight = 122,
                    MinColumnSpacing = 8,
                    MinRowSpacing = 8,
                    ItemsStretch = UniformGridLayoutItemsStretch.Fill,
                    MaximumRowsOrColumns = 4
                }
            });
        }

        return stack;
    }

    private UIElement BuildAccessoryTile(WardrobeItem item)
    {
        var a = item.Accessory;
        var name = Ui.T("accessory." + a.Id);
        var requirement = a.Unlock switch
        {
            AccessoryUnlockKind.Level => Ui.Loc.Format("wardrobe.unlock.level", a.RequiredLevel),
            AccessoryUnlockKind.Badge => Ui.Loc.Format("wardrobe.unlock.badge", Ui.T($"badge.{a.Requirement}.name")),
            AccessoryUnlockKind.Seasonal => Ui.Loc.Format("wardrobe.unlock.season", Ui.T("season." + a.Season), Seasons.FirstMonth(a.Season!.Value)),
            _ => Ui.T("wardrobe.unlock.plus")
        };

        var text = new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center };
        if (item.Owned)
        {
            text.Children.Add(BuildTintedCircleIcon(AccessoryGlyph(a), 36, 16, muted: !item.Equipped));
        }
        else
        {
            text.Children.Add(BuildTintedCircleIcon("\uE72E", 36, 15, muted: true));
        }

        text.Children.Add(new TextBlock
        {
            Text = name,
            FontSize = 12.5,
            FontWeight = item.Equipped ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = item.Owned ? Brush("TextPrimaryBrush") : Brush("TextSecondaryBrush"),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center
        });
        text.Children.Add(new TextBlock
        {
            Text = item.Equipped ? Ui.T("wardrobe.worn") : item.Owned ? string.Empty : requirement,
            FontSize = 11,
            MaxWidth = 118,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            Foreground = item.Equipped ? Brush("AccentBrandBrush") : Brush("TextMutedBrush")
        });

        var button = new Button
        {
            Content = text,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(8, 10, 8, 10),
            CornerRadius = new CornerRadius(12),
            Background = item.Equipped ? Brush("AccentTintBrush") : OpaqueInsetBrush(),
            BorderBrush = item.Equipped ? Brush("BorderActiveBrush") : Brush("StrokeSubtleBrush"),
            BorderThickness = new Thickness(1)
        };
        AutomationProperties.SetName(button, $"{name}, {(item.Equipped ? Ui.T("wardrobe.worn") : item.Owned ? string.Empty : requirement)}");
        button.Click += async (_, _) =>
        {
            if (!item.Owned && a.Unlock is AccessoryUnlockKind.Plus or AccessoryUnlockKind.Seasonal)
            {
                await PaywallDialog.ShowAsync(XamlRoot, PaywallSource.Menu);
            }

            await App.Host.Get<BuddyWardrobeService>().ToggleAsync(a.Id);
            _wardrobe = await App.Host.Get<BuddyWardrobeService>().GetAsync();
            var rewardService = App.Host.Get<RewardService>();
            _coins = await rewardService.GetBalanceAsync();
            _rewards = await rewardService.GetRewardsAsync();
            PlayTactilePetAudio(excited: false);
            Build();
        };
        return button;
    }

    /// <summary>Đeo một món cho smoke test (bỏ qua paywall).</summary>
    public async Task<EquipResult> ToggleAccessoryForTestAsync(string id)
    {
        var result = await App.Host.Get<BuddyWardrobeService>().ToggleAsync(id);
        _wardrobe = await App.Host.Get<BuddyWardrobeService>().GetAsync();
        Build();
        return result;
    }

    private UIElement BuildBadge(BadgeItem badge)
    {
        var name = badge.Hidden ? Ui.T("badge.secret.name") : Ui.T($"badge.{badge.Id}.name");
        var description = badge.Hidden ? Ui.T("badge.secret.desc") : Ui.T($"badge.{badge.Id}.desc");

        var iconFrame = new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(17),
            Background = badge.Unlocked ? Brush("AccentTintBrush") : Brush("Surface2Brush"),
            VerticalAlignment = VerticalAlignment.Top,
            Child = new FontIcon
            {
                Glyph = badge.Hidden ? "\uE897" : GroupGlyph(badge.Group),
                FontSize = 15,
                Foreground = badge.Unlocked ? Brush("AccentBrandBrush") : Brush("TextMutedBrush"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };

        var title = new TextBlock
        {
            Text = name,
            Style = Sty("CardTitleTextStyle"),
            FontSize = 13.5,
            TextWrapping = TextWrapping.Wrap,
            MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var body = new TextBlock
        {
            Text = description,
            Style = Sty("MetricLabelStyle"),
            TextWrapping = TextWrapping.Wrap,
            MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        var text = new StackPanel { Spacing = 2 };
        text.Children.Add(title);
        text.Children.Add(body);

        if (badge.Unlocked)
        {
            if (badge.TierCount > 1)
            {
                text.Children.Add(new TextBlock
                {
                    Text = Ui.T($"badge.tier.{Math.Clamp(badge.Tier, 1, 3)}"),
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brush("AccentBrandBrush")
                });
            }
        }
        else if (!badge.Hidden)
        {
            var prog = new TextBlock
            {
                Text = Ui.Loc.Format("badge.progress", Math.Min(badge.Progress, badge.Target), badge.Target),
                FontSize = 11,
                Foreground = Brush("TextMutedBrush")
            };
            Typography.SetNumeralAlignment(prog, FontNumeralAlignment.Tabular);
            text.Children.Add(prog);
        }

        var row = new Grid { ColumnSpacing = 12 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(iconFrame);
        Grid.SetColumn(text, 1);
        row.Children.Add(text);

        var card = new Border
        {
            Background = badge.Unlocked ? Brush("BentoModuleBrush") : OpaqueInsetBrush(),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 11, 12, 11),
            Child = row,
            Opacity = badge.Unlocked ? 1 : 0.72,
            BorderBrush = badge.Unlocked ? Brush("BorderActiveBrush") : Brush("StrokeSubtleBrush"),
            BorderThickness = new Thickness(1)
        };
        AutomationProperties.SetName(card, $"{name}. {description}");
        return card;
    }

    private static string AccessoryGlyph(BuddyAccessory accessory) => accessory.Slot switch
    {
        AccessorySlot.Head => "\uE734",
        AccessorySlot.Face => "\uE890",
        AccessorySlot.Neck => "\uE7B8",
        _ => "\uE735"
    };

    private static string GroupGlyph(string group) => group switch
    {
        "start" => "\uE734",
        "streak" => "\uECAD",
        "volume" => "\uE7B8",
        "time" => "\uE823",
        "discovery" => "\uE707",
        _ => "\uE735"
    };

    private static Style Sty(string key) => (Style)Application.Current.Resources[key];

    private static Brush Brush(string key) => (Brush)Application.Current.Resources[key];

    private static CornerRadius Radius(string key) => (CornerRadius)Application.Current.Resources[key];
}
