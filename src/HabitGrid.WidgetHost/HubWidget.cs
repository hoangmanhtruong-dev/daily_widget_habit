using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using HabitGrid.Core.Domain.Widgets;
using HabitGrid.Presentation.Services;

namespace HabitGrid.WidgetHost;

/// <summary>
/// Widget gộp duy nhất, theo bản thiết kế "Buddy Widget". Nhỏ gọn: viên thuốc 288×64 gồm Buddy trong vòng tiến độ, tiêu đề (việc kế tiếp hoặc đồng hồ Focus),
/// dòng phụ luân phiên và một nút tròn làm ngay việc kế tiếp (check, hoặc +1 với thói quen đếm). Mở rộng: Buddy lớn, cấp độ, thanh XP, danh sách Hôm nay
/// (check, và −/+ cho thói quen đếm), Mục tiêu và lưới chuỗi (Plus).
/// </summary>
public sealed partial class HubWidgetWindow : ExtraWidgetWindow
{
    private const double ExpandedWidth = 420;

    private readonly DispatcherTimer _rotate = new() { Interval = TimeSpan.FromSeconds(4) };
    private HubData? _data;
    private int _index;
    private double _shownXp;
    private bool _hopNext;

    public HubWidgetWindow() : base("HabitGrid")
    {
        _rotate.Tick += (_, _) =>
        {
            _index++;

            if (!IsExpanded && _data is not null && CompactLines(_data, Now()).Count > 1)
            {
                Render();
            }
        };
        _rotate.Start();
        Closed += (_, _) => _rotate.Stop();

        var menu = new ContextMenu();
        var placementItem = new MenuItem();
        placementItem.Click += async (_, _) =>
        {
            if (OnChangePlacement is { } change)
            {
                var next = IsIsland ? WidgetPlacementMode.KeepPosition : WidgetPlacementMode.TopCenter;
                await change(next);
            }
        };
        var openItem = new MenuItem();
        openItem.Click += (_, _) => OnOpenApp?.Invoke();
        menu.Items.Add(placementItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(openItem);
        menu.Opened += (_, _) =>
        {
            placementItem.Header = IsIsland ? HostText.MenuFloatFreely : HostText.MenuPinTopCenter;
            openItem.Header = HostText.PanelOpenApp;
        };
        ContextMenu = menu;
    }

    /// <summary>Gọi khi người dùng chuyển nhanh giữa Dynamic Island (giữa mép trên) và thả nổi tự do.</summary>
    public Func<WidgetPlacementMode, Task>? OnChangePlacement { get; set; }

    /// <summary>Gọi khi người dùng bấm một việc (bật/tắt, hoặc +1 với thói quen đếm).</summary>
    public Func<QuickItem, Task>? OnToggle { get; set; }

    /// <summary>Gọi khi người dùng bấm −/+ trên thói quen đếm.</summary>
    public Func<QuickItem, int, Task>? OnAdjust { get; set; }

    /// <summary>Gọi khi người dùng bấm toggle một Quick To-Do.</summary>
    public Func<HabitGrid.Core.Domain.QuickTodo, Task>? OnToggleQuickTodo { get; set; }

    /// <summary>Chế độ Kín đáo toàn cục: che tên thói quen trên Hub / Dynamic Island.</summary>
    public bool GlobalDiscreet { get; set; }

    private string DisplayName(QuickItem item) => WidgetStyle.MaskName(item.Name, item.Habit.IsDiscreet, GlobalDiscreet);

    private string DisplayName(string rawName, bool isDiscreetHabit = false) => WidgetStyle.MaskName(rawName, isDiscreetHabit, GlobalDiscreet);

    public Func<DateTime> Now { get; set; } = () => DateTime.Now;

    /// <summary>Các mục đang hiển thị (để kiểm tra phân gói).</summary>
    public HubSection Sections => (_data is null ? HubSection.None : HubSection.Buddy | HubSection.Today)
                                  | (_data?.Goals is not null ? HubSection.Goals : HubSection.None)
                                  | (_data?.Grid is not null ? HubSection.Grid : HubSection.None);

    private WidgetPlacementMode _placement;

    /// <summary>Vị trí/kiểu hiển thị. Giữa mép trên = "Dynamic Island": trạng thái nghỉ rất nhỏ, nở quanh tâm, không kéo được.</summary>
    public WidgetPlacementMode Placement
    {
        get => _placement;
        set
        {
            if (_placement == value)
            {
                return;
            }

            _placement = value;

            if (_data is not null)
            {
                Render();
                RefreshLayout();
            }
        }
    }

    public bool IsIsland => _placement == WidgetPlacementMode.TopCenter;

    protected override bool CenterAnchored => IsIsland;

    protected override bool NotchTopAttached => IsIsland;

    // Island: rê chuột vào là mở nhanh (hơi trễ để lướt qua mép trên không bật nhầm), rời đi thì thu lại sau nửa giây.
    protected override TimeSpan HoverDelay => IsIsland ? TimeSpan.FromMilliseconds(140) : base.HoverDelay;

    protected override TimeSpan CollapseDelay => IsIsland ? TimeSpan.FromMilliseconds(500) : base.CollapseDelay;

    protected override bool HasHoverLevel => IsIsland;

    // Màu nền Island theo nội dung (Graphite Teal Bento 6.0): xanh ngọc khi xong hết/Focus, hổ phách khi sắp mất chuỗi, xanh dương khi nghỉ.
    private static readonly Color TintDone = Color.FromArgb(0xEE, 0x11, 0x2A, 0x32);
    private static readonly Color TintRisk = Color.FromArgb(0xEE, 0x26, 0x23, 0x28);
    private static readonly Color TintFocus = Color.FromArgb(0xEE, 0x11, 0x28, 0x3B);
    private static readonly Color TintBreak = Color.FromArgb(0xEE, 0x13, 0x24, 0x3C);
    private static readonly Color TintReminder = Color.FromArgb(0xEE, 0x18, 0x26, 0x3F);

    protected override Color? TintFor(ViewLevel level)
    {
        if (!IsIsland || level != ViewLevel.Rest || _data is null)
        {
            return null;
        }

        if (FocusProvider?.Invoke() is { } focus)
        {
            return focus.IsBreak ? TintBreak : TintFocus;
        }

        return BuddyWidgetWindow.MoodFor(_data.Buddy, Now()) switch
        {
            BuddyWidgetWindow.Mood.AllDone => TintDone,
            BuddyWidgetWindow.Mood.AtRisk => TintRisk,
            _ => null
        };
    }

    /// <summary>Mức xem nhanh của Island: danh sách việc hôm nay, cao theo số việc (tối đa <see cref="MaxHoverRows"/> dòng).</summary>
    protected override Size HoverSize => new(WidgetLayout.IslandListWidth, EstimateHoverHeight(_data));

    public const int MaxHoverRows = 7;

    public static double EstimateHoverHeight(HubData? data)
    {
        var rows = data is null ? 1 : Math.Max(1, Math.Min(data.Today.Count, MaxHoverRows));
        var extra = data is not null && data.Today.Count > MaxHoverRows ? 22 : 0;
        return 26 + 30 + (rows * 33) + extra + 8;
    }

    protected override bool CanDrag => !IsIsland;

    protected override Size CompactSize =>
        IsIsland
            ? IslandRestSize()
            : new Size(WidgetLayout.HubWidth, WidgetLayout.HubHeight);

    private Size IslandRestSize()
    {
        if (_miniRest)
        {
            return new Size(WidgetLayout.IslandMiniWidth, WidgetLayout.IslandMiniHeight);
        }

        return CurrentRestState() is RestState.Done or RestState.Free
            ? new Size(WidgetLayout.IslandDoneWidth, WidgetLayout.IslandRestHeight)
            : new Size(WidgetLayout.IslandRestWidth, WidgetLayout.IslandRestHeight);
    }

    protected override Size ExpandedSize => new(IsIsland ? WidgetLayout.IslandPanelWidth : ExpandedWidth, EstimatePanelHeight());

    public void Update(HubData data)
    {
        var previous = _data;
        _data = data;
        _hopNext = previous is not null && data.Buddy.TodayDone > previous.Buddy.TodayDone;

        if (previous is not null && IsIsland)
        {
            NoteLogged(previous, data);
        }

        Render();
        RefreshLayout();
        _shownXp = data.Buddy.XpFraction;

        if (previous is not null)
        {
            AnnounceChanges(previous, data);
        }
    }

    /// <summary>Thông tin phiên Focus đang chạy (đồng hồ chạy ngay trên viên thuốc); null nếu không có phiên.</summary>
    public Func<FocusSnapshot?>? FocusProvider { get; set; }

    private FocusSnapshot? _lastFocus;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };

    /// <summary>
    /// Các sự kiện làm thẻ "nhô lên": check-in xong một việc, xong hết hôm nay, bắt đầu nguy cơ mất chuỗi (lần đầu), Focus bắt đầu/kết thúc.
    /// </summary>
    private void AnnounceChanges(HubData before, HubData after)
    {
        var b = before.Buddy;
        var a = after.Buddy;
        var now = Now();

        if (a.Level > b.Level)
        {
            PeekMessage("⭐", HostText.HubLevelUp(a.Level), 260, TintReminder);
            return;
        }

        if (a.TodayDue > 0 && a.TodayDone >= a.TodayDue && b.TodayDone < b.TodayDue)
        {
            PeekMessage("🎉", HostText.HubAllDonePeek, 240, TintDone);
            return;
        }

        if (a.TodayDone > b.TodayDone && !IsIsland)
        {
            var finished = after.Today.FirstOrDefault(i => i.IsDone && before.Today.Any(o => o.Id == i.Id && !o.IsDone));
            PeekMessage("✔", $"{finished?.Name ?? HostText.Done}  {HostText.Progress(a.TodayDone, a.TodayDue)}", 250, TintDone);
            return;
        }

        if (BuddyWidgetWindow.MoodFor(a, now) == BuddyWidgetWindow.Mood.AtRisk && BuddyWidgetWindow.MoodFor(b, now) != BuddyWidgetWindow.Mood.AtRisk)
        {
            PeekMessage("⚠", HostText.HubAtRisk(after.Today.Count(i => !i.IsDone && !i.IsSkipped)), 290, TintRisk);
        }
    }

    private void PeekMessage(string icon, string message, double width, Color? tint = null)
    {
        var row = new Grid { VerticalAlignment = VerticalAlignment.Center };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        var glyph = Emoji(icon, 20);
        glyph.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(glyph);
        var text = Text(message, 13, bold: true);
        text.Margin = new Thickness(10, 0, 0, 0);
        text.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        Peek(row, new Size(IsIsland ? Math.Max(width, WidgetLayout.IslandRestWidth) : Math.Max(width, WidgetLayout.HubWidth), 52), tint: IsIsland ? tint : null);
    }

    private Func<Task>? _reminderDone;
    private Func<Task>? _reminderLater;

    /// <summary>
    /// Nhắc nhở thói quen bung ra từ viên thuốc với hai nút "Xong" và "Để sau". Trả về false nếu lúc này không nhô lên được
    /// (đang mở danh sách/bảng, chế độ sắp xếp…): bên gọi thử lại ở nhịp sau; toast Windows vẫn là dự phòng.
    /// Thẻ ở lại khi chuột nằm trên nó (để kịp bấm) và tự thu sau <paramref name="holdMilliseconds"/> ms nếu không bấm.
    /// </summary>
    public bool ShowReminder(string title, Func<Task> onDone, Func<Task> onLater, int holdMilliseconds = 15000)
    {
        if (!IsIsland || !CanPeek)
        {
            return false;
        }

        _reminderDone = onDone;
        _reminderLater = onLater;

        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var heading = Text(title, 13, bold: true);
        heading.TextTrimming = TextTrimming.CharacterEllipsis;
        stack.Children.Add(heading);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        buttons.Children.Add(PillButton(HostText.Done, primary: true, async () =>
        {
            DismissPeek();
            await onDone();
        }));
        var later = PillButton(HostText.IslandLater, primary: false, async () =>
        {
            DismissPeek();
            await onLater();
        });
        later.Margin = new Thickness(8, 0, 0, 0);
        buttons.Children.Add(later);
        stack.Children.Add(buttons);

        Peek(stack, new Size(Math.Max(320, WidgetLayout.IslandRestWidth), 84), holdMilliseconds, sticky: true, tint: TintReminder);
        return true;
    }

    /// <summary>Bấm nút của thẻ nhắc nhở (cho tự kiểm tra).</summary>
    public async Task InvokeReminderForTestAsync(bool done)
    {
        DismissPeek();
        var action = done ? _reminderDone : _reminderLater;

        if (action is not null)
        {
            await action();
        }
    }

    private static Border PillButton(string text, bool primary, Func<Task> click)
    {
        var label = Text(text, 12, bold: true);
        label.Foreground = WidgetStyle.Brush(primary ? WidgetStyle.OnAccent : WidgetStyle.TextPrimaryDark);
        label.TextTrimming = TextTrimming.None;
        label.HorizontalAlignment = HorizontalAlignment.Center;
        var button = new Border
        {
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(16, 5, 16, 5),
            Cursor = Cursors.Hand,
            Background = primary ? WidgetStyle.AccentGradient() : WidgetStyle.GlassControlFillBrush(dark: true),
            BorderBrush = primary ? Brushes.Transparent : WidgetStyle.SurfaceRimBrush(dark: true),
            BorderThickness = new Thickness(primary ? 0 : 1),
            Child = label
        };
        System.Windows.Automation.AutomationProperties.SetName(button, text);
        button.MouseLeftButtonDown += (_, e) => e.Handled = true;
        button.MouseLeftButtonUp += async (_, e) =>
        {
            e.Handled = true;
            await click();
        };
        return button;
    }

    /// <summary>Mỗi giây: cập nhật đồng hồ Focus trên viên thuốc và nhô lên khi phiên bắt đầu/kết thúc.</summary>
    public void StartLiveActivities()
    {
        _tick.Tick += (_, _) =>
        {
            var focus = FocusProvider?.Invoke();
            var started = focus is not null && _lastFocus is null;
            var ended = focus is null && _lastFocus is not null;
            _lastFocus = focus;

            if (IsExpanded && (started || ended))
            {
                Render();
            }
            else if (started)
            {
                PeekMessage("⏱", HostText.HubFocusStarted(focus!.Habit), 280, TintFocus);
            }
            else if (ended)
            {
                PeekMessage("🎉", HostText.HubFocusEnded, 260, TintDone);
            }
            else if (focus is not null && !IsExpanded && !_peeking)
            {
                Render();
            }
            else if (!_peeking)
            {
                RefreshTint();
            }
        };
        _tick.Start();
        Closed += (_, _) => _tick.Stop();
    }

    /// <summary>Các dòng luân phiên ở dạng nhỏ gọn. Tối còn việc: dòng đầu là cảnh báo giữ chuỗi.</summary>
    public static IReadOnlyList<string> CompactLines(HubData data, DateTime now)
    {
        var lines = new List<string>();
        var buddy = data.Buddy;
        var mood = BuddyWidgetWindow.MoodFor(buddy, now);
        var pending = data.Today.Where(i => !i.IsDone && !i.IsSkipped).ToList();

        if (mood == BuddyWidgetWindow.Mood.AtRisk)
        {
            lines.Add(HostText.HubAtRisk(pending.Count));
        }

        lines.Add(buddy.TodayDue == 0 ? HostText.NothingDue : mood == BuddyWidgetWindow.Mood.AllDone ? HostText.AllDone : $"{HostText.Today}  {HostText.Progress(buddy.TodayDone, buddy.TodayDue)}");

        if (buddy.XpNeed > 0)
        {
            lines.Add($"{HostText.BuddyLevel(buddy.Level)} · {buddy.XpInto}/{buddy.XpNeed} XP");
        }

        if (data.Goals is { } goals)
        {
            lines.AddRange(GoalsWidgetWindow.Rotation(goals).Select(r => $"{r.Label} · {r.Detail}"));
        }

        return lines;
    }

    private static Color MoodColor(BuddyWidgetWindow.Mood mood) => mood switch
    {
        BuddyWidgetWindow.Mood.AllDone => WidgetStyle.AccentMint,
        BuddyWidgetWindow.Mood.AtRisk => WidgetStyle.Amber,
        _ => WidgetStyle.AccentTeal
    };

    /// <summary>Nút tròn kính mờ Graphite (viền hairline 1px) dùng cho −, +, thu gọn. Bấm không làm đổi trạng thái giữ-mở của cả widget.</summary>
    private static Border RoundButton(string glyph, double size, Func<Task> click, Color? fill = null, double fontSize = 14, Brush? brush = null, Brush? borderBrush = null)
    {
        var button = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Cursor = Cursors.Hand,
            Background = brush ?? (fill is { } c ? WidgetStyle.Brush(c) : WidgetStyle.GlassControlFillBrush(dark: true)),
            BorderBrush = borderBrush ?? WidgetStyle.SurfaceRimBrush(dark: true),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new ScaleTransform(1, 1)
        };
        var label = Text(glyph, fontSize, bold: true);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;
        label.TextAlignment = TextAlignment.Center;
        label.TextTrimming = TextTrimming.None;
        button.Child = label;

        button.MouseEnter += (_, _) => ScaleTo(button, 1.08);
        button.MouseLeave += (_, _) => ScaleTo(button, 1);
        button.MouseLeftButtonDown += (_, e) => e.Handled = true;
        button.MouseLeftButtonUp += async (_, e) =>
        {
            e.Handled = true;
            WidgetStyle.PlayBounce(button, 0.92);
            await click();
        };
        return button;
    }

    /// <summary>
    /// Nút hành động kính mờ Graphite kèm vòng tiến độ vi mô màu xanh ngọc (Graphite Teal Bento 6.0):
    /// viền hairline 1px, biểu tượng sắc nét và ánh sáng dịu khi hoạt động hoặc rê chuột.
    /// </summary>
    private static UIElement GlassActionPill(QuickItem next, Func<Task> click)
    {
        const double size = 36;
        var hasProgress = next.IsNumeric && next.Target > 0 && next.Value > 0;
        var fraction = hasProgress ? Math.Clamp(next.Value / (double)next.Target, 0.0, 1.0) : 0.0;

        var normalBg = WidgetStyle.Brush(hasProgress ? Color.FromArgb(0x28, 0x2D, 0xD4, 0xBF) : WidgetStyle.DockGlassColor(dark: true));
        var hoverBg = WidgetStyle.Brush(Color.FromArgb(0x3D, 0x2D, 0xD4, 0xBF));
        var normalBorder = hasProgress ? WidgetStyle.AccentBorderBrush(0x88) : WidgetStyle.SurfaceRimBrush(dark: true);
        var hoverBorder = WidgetStyle.AccentBorderBrush(0xCC);

        var pill = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Cursor = Cursors.Hand,
            Background = normalBg,
            BorderBrush = normalBorder,
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new ScaleTransform(1, 1)
        };

        var label = Text(next.IsNumeric ? "+" : "✓", 15, bold: true);
        label.Foreground = WidgetStyle.Brush(hasProgress ? WidgetStyle.AccentMint : WidgetStyle.TextPrimaryDark);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;
        label.TextAlignment = TextAlignment.Center;
        label.TextTrimming = TextTrimming.None;

        var content = new Grid { Width = size - 2, Height = size - 2 };
        if (hasProgress)
        {
            content.Children.Add(Ring(fraction, size - 4, 2, WidgetStyle.AccentMint, label));
            pill.Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = WidgetStyle.AccentTeal,
                BlurRadius = 10,
                ShadowDepth = 0,
                Opacity = 0.35
            };
        }
        else
        {
            content.Children.Add(label);
        }

        pill.Child = content;

        pill.MouseEnter += (_, _) =>
        {
            pill.Background = hoverBg;
            pill.BorderBrush = hoverBorder;
            label.Foreground = WidgetStyle.Brush(WidgetStyle.AccentMint);
            pill.Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = WidgetStyle.AccentTeal,
                BlurRadius = 12,
                ShadowDepth = 0,
                Opacity = 0.45
            };
            ScaleTo(pill, 1.07);
        };
        pill.MouseLeave += (_, _) =>
        {
            pill.Background = normalBg;
            pill.BorderBrush = normalBorder;
            label.Foreground = WidgetStyle.Brush(hasProgress ? WidgetStyle.AccentMint : WidgetStyle.TextPrimaryDark);
            pill.Effect = hasProgress
                ? new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = WidgetStyle.AccentTeal,
                    BlurRadius = 10,
                    ShadowDepth = 0,
                    Opacity = 0.35
                }
                : null;
            ScaleTo(pill, 1);
        };
        pill.MouseLeftButtonDown += (_, e) => e.Handled = true;
        pill.MouseLeftButtonUp += async (_, e) =>
        {
            e.Handled = true;
            WidgetStyle.PlayBounce(pill, 0.92);
            await click();
        };

        return pill;
    }

    private static void ScaleTo(UIElement element, double scale)
    {
        if (element.RenderTransform is not ScaleTransform transform)
        {
            return;
        }

        if (!Animations)
        {
            transform.ScaleX = transform.ScaleY = scale;
            return;
        }

        var animation = new DoubleAnimation(scale, TimeSpan.FromMilliseconds(140)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        transform.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
        transform.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
    }

    protected override UIElement BuildCompact()
    {
        if (IsIsland)
        {
            return BuildIslandRest();
        }

        var data = _data!;
        var now = Now();
        var mood = BuddyWidgetWindow.MoodFor(data.Buddy, now);
        var pending = data.Today.Where(i => !i.IsDone && !i.IsSkipped).ToList();
        var next = pending.FirstOrDefault();
        var focus = FocusProvider?.Invoke();

        var ring = Ring(mood == BuddyWidgetWindow.Mood.AllDone ? 1 : data.Buddy.TodayDue == 0 ? 0 : data.Buddy.TodayFraction, 48, 4, MoodColor(mood), BuddyWidgetWindow.BuildAvatar(data.Buddy, 0.4));

        if (mood == BuddyWidgetWindow.Mood.AtRisk)
        {
            ring.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.55, new Duration(TimeSpan.FromMilliseconds(900))) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
        }

        if (focus is not null)
        {
            // Live Activity: đồng hồ Focus chạy ngay trên viên thuốc, vòng tiến độ màu xanh ngọc.
            ring = Ring(focus.Fraction, 48, 4, focus.IsBreak ? Color.FromRgb(96, 165, 250) : Color.FromRgb(45, 212, 191), Emoji(focus.IsBreak ? "☕" : "⏱", 18));
        }

        var lines = CompactLines(data, now);
        var title = focus is not null
            ? focus.Display
            : next is not null ? DisplayName(next) : data.Buddy.TodayDue == 0 ? HostText.NothingDue : HostText.AllDone;
        var others = lines.Where(l => l != title).ToList();
        var subtitle = focus is not null ? focus.Habit ?? string.Empty : others.Count == 0 ? string.Empty : others[_index % others.Count];

        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 8, 0) };
        texts.Children.Add(Text(title, 14, bold: true));
        texts.Children.Add(Text(subtitle, 11, opacity: 0.7));

        var row = new Grid { VerticalAlignment = VerticalAlignment.Center };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(ring);
        Grid.SetColumn(texts, 1);
        row.Children.Add(texts);

        if (focus is null && next is not null && OnToggle is { } act)
        {
            // Nút hành động kính mờ đơn sắc + vòng tiến độ vi mô emerald (Obsidian Carbon 6.0).
            var button = GlassActionPill(next, () => act(next));
            Grid.SetColumn(button, 2);
            row.Children.Add(button);
        }

        return row;
    }

    /// <summary>Các trạng thái của viên thuốc nghỉ (kiểu Island), từ ưu tiên cao xuống thấp: Focus, vừa ghi nhận, xong/rảnh, sắp hết ngày, mặc định.</summary>
    public enum RestState
    {
        Normal,
        Risk,
        Logged,
        Focus,
        Done,
        Free
    }

    /// <summary>Kiểu "siêu gọn": chỉ Buddy và các chip (cài đặt <c>widgets.restmini</c>).</summary>
    public bool MiniRest
    {
        get => _miniRest;
        set
        {
            if (_miniRest == value)
            {
                return;
            }

            _miniRest = value;

            if (_data is not null && IsIsland)
            {
                Render();
                RefreshLayout();
            }
        }
    }

    private bool _miniRest;
    private string? _loggedName;
    private string? _loggedText;
    private DateTime _loggedUntil;
    private readonly DispatcherTimer _loggedTimer = new() { Interval = TimeSpan.FromSeconds(5) };

    /// <summary>Trạng thái hiện tại của viên thuốc nghỉ.</summary>
    public RestState CurrentRestState()
    {
        if (_data is null)
        {
            return RestState.Normal;
        }

        var now = Now();

        if (FocusProvider?.Invoke() is not null)
        {
            return RestState.Focus;
        }

        if (_loggedText is not null && now < _loggedUntil)
        {
            return RestState.Logged;
        }

        var buddy = _data.Buddy;

        if (buddy.TodayDue == 0)
        {
            return RestState.Free;
        }

        return BuddyWidgetWindow.MoodFor(buddy, now) switch
        {
            BuddyWidgetWindow.Mood.AllDone => RestState.Done,
            BuddyWidgetWindow.Mood.AtRisk => RestState.Risk,
            _ => RestState.Normal
        };
    }

    /// <summary>Ghi nhận việc vừa làm (thêm 1 lần đếm hoặc check xong) để viên thuốc hiện "+1 · 5/8" trong vài giây.</summary>
    private void NoteLogged(HubData before, HubData after)
    {
        foreach (var item in after.Today)
        {
            var old = before.Today.FirstOrDefault(o => o.Id == item.Id);

            if (old is null)
            {
                continue;
            }

            var increased = item.IsNumeric && item.Value > old.Value;
            var completed = !old.IsDone && item.IsDone;

            if (!increased && !completed)
            {
                continue;
            }

            _loggedName = DisplayName(item);
            _loggedText = item.IsNumeric
                ? $"+{Math.Max(1, item.Value - old.Value)} · {item.Value}/{item.Target}"
                : $"✓ · {HostText.Progress(after.Buddy.TodayDone, after.Buddy.TodayDue)}";
            _loggedUntil = Now().AddSeconds(5);
            _loggedTimer.Stop();
            _loggedTimer.Start();
            return;
        }
    }

    private void EnsureLoggedTimer()
    {
        if (_loggedTimerHooked)
        {
            return;
        }

        _loggedTimerHooked = true;
        _loggedTimer.Tick += (_, _) =>
        {
            _loggedTimer.Stop();
            _loggedText = null;
            _loggedName = null;

            if (_data is not null && !_peeking && !IsExpanded)
            {
                Render();
                RefreshLayout();
            }
        };
        Closed += (_, _) => _loggedTimer.Stop();
    }

    private bool _loggedTimerHooked;

    private static readonly Color Accent = WidgetStyle.AccentTeal;
    private static readonly Color Green = WidgetStyle.AccentMint;
    private static readonly Color Amber = WidgetStyle.Amber;
    private static readonly Color Teal = WidgetStyle.AccentTeal;
    private static readonly Color Blue = WidgetStyle.SkyBright;

    private static Border Chip(UIElement content, Color fill, Func<Task>? click = null, Brush? brush = null, Brush? borderBrush = null)
    {
        var chip = new Border
        {
            Height = 26,
            MinWidth = 34,
            CornerRadius = new CornerRadius(13),
            Padding = new Thickness(10, 0, 10, 0),
            Margin = new Thickness(6, 0, 0, 0),
            Background = brush ?? new SolidColorBrush(fill),
            BorderBrush = borderBrush ?? Brushes.Transparent,
            BorderThickness = new Thickness(borderBrush is null ? 0 : 1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = content
        };

        if (click is not null)
        {
            chip.Cursor = Cursors.Hand;
            chip.MouseLeftButtonDown += (_, e) => e.Handled = true;
            chip.MouseLeftButtonUp += async (_, e) =>
            {
                e.Handled = true;
                WidgetStyle.PlayBounce(chip, 0.93);
                await click();
            };
        }

        return chip;
    }

    private static TextBlock ChipText(string text, Color? color = null)
    {
        var label = Text(text, 12, bold: true);
        label.TextTrimming = TextTrimming.None;
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;

        if (color is { } c)
        {
            label.Foreground = new SolidColorBrush(c);
        }

        return label;
    }

    /// <summary>
    /// Viên thuốc nghỉ của "Dynamic Island" (6 trạng thái): vòng Buddy + tên việc + dòng phụ + chip "+1", "✓ n/m", "🔥 chuỗi".
    /// Mặc định "4/8 · còn 6g30 hôm nay"; sắp hết ngày (vòng vàng nhấp nháy); vừa ghi nhận "+1 · 5/8"; Focus "Đang focus · 24:59";
    /// xong hết (vòng xanh, bỏ +1); và siêu gọn (chỉ Buddy và chip).
    /// </summary>
    private UIElement BuildIslandRest()
    {
        EnsureLoggedTimer();
        var data = _data!;
        var now = Now();
        var buddy = data.Buddy;
        var focus = FocusProvider?.Invoke();
        var state = CurrentRestState();
        var next = data.Today.FirstOrDefault(i => !i.IsDone && !i.IsSkipped);
        var mini = _miniRest;
        var ringSize = mini ? 20 : 22;

        Grid ring;

        if (focus is not null)
        {
            ring = Ring(focus.Fraction, ringSize, 2.5, focus.IsBreak ? Blue : Teal, Emoji(focus.IsBreak ? "☕" : "⏱", mini ? 10 : 11));
        }
        else
        {
            var done = state is RestState.Done;
            var color = done ? Green : state == RestState.Risk ? Amber : Teal;
            var fraction = done ? 1 : buddy.TodayDue == 0 ? 0 : buddy.TodayFraction;
            ring = Ring(fraction, ringSize, 2.5, color, BuddyWidgetWindow.BuildAvatar(buddy, mini ? 0.17 : 0.19));

            if (state == RestState.Risk && Animations)
            {
                ring.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.55, new Duration(TimeSpan.FromMilliseconds(900))) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
            }
        }

        ring.VerticalAlignment = VerticalAlignment.Center;

        var chips = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };

        if (!mini && focus is null && state is not (RestState.Done or RestState.Free) && next is not null && OnToggle is { } act)
        {
            chips.Children.Add(CompactIslandChip(CompactIslandChipText(next.IsNumeric ? "+1" : "✓", Green), Color.FromArgb(0x28, 0x2D, 0xD4, 0xBF), () => act(next), borderBrush: WidgetStyle.AccentBorderBrush(0x70)));
        }

        if (buddy.Streak > 0)
        {
            var flame = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            flame.Children.Add(Emoji("🔥", 10));
            var days = CompactIslandChipText(buddy.Streak.ToString(CultureInfo.InvariantCulture), Amber);
            days.Margin = new Thickness(3, 0, 0, 0);
            flame.Children.Add(days);
            chips.Children.Add(CompactIslandChip(flame, Color.FromArgb(0x2E, 0xFB, 0xBF, 0x24)));
        }

        var row = new Grid { VerticalAlignment = VerticalAlignment.Center };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = mini ? GridLength.Auto : new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(ring);

        if (mini)
        {
            Grid.SetColumn(chips, 2);
            chips.Margin = new Thickness(4, 0, 0, 0);
            row.Children.Add(chips);
            return row;
        }

        string labelText;
        Color? labelColor = null;

        switch (state)
        {
            case RestState.Focus:
                var habitLabel = focus!.Habit is not null ? DisplayName(focus.Habit) : (next is not null ? DisplayName(next) : "Focus");
                labelText = $"{focus.Clock} · {habitLabel}{(focus.Paused ? " ⏸" : string.Empty)}";
                labelColor = focus.IsBreak ? Blue : Teal;
                break;
            case RestState.Logged:
                labelText = $"{_loggedName ?? (next is not null ? DisplayName(next) : string.Empty)} · ✓";
                labelColor = Green;
                break;
            case RestState.Done:
                labelText = HostText.IslandDoneTitle;
                labelColor = Green;
                break;
            case RestState.Free:
                labelText = HostText.IslandFreeTitle;
                break;
            default:
                labelText = next is not null ? DisplayName(next) : HostText.IslandFreeTitle;
                labelColor = state == RestState.Risk ? Amber : null;
                break;
        }

        var title = Text(labelText, 11.5, bold: true);
        title.VerticalAlignment = VerticalAlignment.Center;
        title.Margin = new Thickness(7, 0, 4, 0);
        System.Windows.Documents.Typography.SetNumeralAlignment(title, FontNumeralAlignment.Tabular);

        if (labelColor is { } lc)
        {
            title.Foreground = new SolidColorBrush(lc);
        }

        Grid.SetColumn(title, 1);
        row.Children.Add(title);
        Grid.SetColumn(chips, 2);
        row.Children.Add(chips);
        return row;
    }

    private static Border CompactIslandChip(UIElement content, Color fill, Func<Task>? click = null, Brush? borderBrush = null)
    {
        var chip = new Border
        {
            Height = 20,
            MinWidth = 24,
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(7, 0, 7, 0),
            Margin = new Thickness(4, 0, 0, 0),
            Background = new SolidColorBrush(fill),
            BorderBrush = borderBrush ?? Brushes.Transparent,
            BorderThickness = new Thickness(borderBrush is null ? 0 : 1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = content
        };

        if (click is not null)
        {
            chip.Cursor = Cursors.Hand;
            chip.MouseLeftButtonDown += (_, e) => e.Handled = true;
            chip.MouseLeftButtonUp += async (_, e) =>
            {
                e.Handled = true;
                WidgetStyle.PlayBounce(chip, 0.93);
                await click();
            };
        }

        return chip;
    }

    private static TextBlock CompactIslandChipText(string text, Color color)
    {
        var label = Text(text, 10.5, bold: true);
        label.TextTrimming = TextTrimming.None;
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;
        label.Foreground = new SolidColorBrush(color);
        return label;
    }

    /// <summary>
    /// Mức xem nhanh của Island (rê chuột): tiêu đề "Hôm nay n/m" kèm chuỗi ngày, rồi danh sách việc hôm nay để check tại chỗ
    /// (thói quen đếm có −/+). Bấm vào vùng trống của thẻ để mở bảng đầy đủ bên dưới.
    /// </summary>
    protected override UIElement BuildHover()
    {
        var data = _data!;
        var buddy = data.Buddy;
        var stack = new StackPanel();

        var header = new Grid { Height = 24 };
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = Text($"{HostText.Today.ToUpperInvariant()}  {buddy.TodayDone}/{buddy.TodayDue}", 11, bold: true, opacity: 0.7);
        title.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(title);

        if (buddy.Streak > 0)
        {
            var streak = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            streak.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(Color.FromRgb(251, 146, 60)), VerticalAlignment = VerticalAlignment.Center });
            var days = Text(HostText.IslandStreak(buddy.Streak), 11, bold: true);
            days.Margin = new Thickness(5, 0, 0, 0);
            streak.Children.Add(days);
            Grid.SetColumn(streak, 1);
            header.Children.Add(streak);
        }

        stack.Children.Add(header);

        if (data.Today.Count == 0)
        {
            stack.Put(Text(HostText.NothingDue, 12, opacity: 0.8), 8);
            return stack;
        }

        foreach (var item in data.Today.Take(MaxHoverRows))
        {
            stack.Put(TodayRow(item), 3);
        }

        if (data.Today.Count > MaxHoverRows)
        {
            stack.Put(Text(HostText.IslandMore(data.Today.Count - MaxHoverRows), 11, opacity: 0.6), 2);
        }

        return stack;
    }

    /// <summary>Thanh XP: phần lấp đầy chạy từ giá trị đã hiện lần trước tới giá trị mới (không chạy khi tắt hoạt ảnh).</summary>
    private Border XpBar(double fraction, double width)
    {
        var track = new Border { Height = 8, Width = width, CornerRadius = new CornerRadius(4), Background = WidgetStyle.TrackBrush(dark: true), HorizontalAlignment = HorizontalAlignment.Left };
        var fill = new Border
        {
            CornerRadius = new CornerRadius(4),
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = fraction * width,
            Background = WidgetStyle.AccentGradient()
        };
        track.Child = fill;

        if (Animations && Math.Abs(fraction - _shownXp) > 0.001)
        {
            fill.BeginAnimation(WidthProperty, new DoubleAnimation(_shownXp * width, fraction * width, TimeSpan.FromMilliseconds(650)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        return track;
    }

    /// <summary>Buddy nảy lên rồi rơi xuống (bấm vào, hoặc sau khi check xong một việc).</summary>
    internal static void Hop(TranslateTransform transform)
    {
        if (!Animations)
        {
            return;
        }

        var animation = new DoubleAnimation(0, -12, TimeSpan.FromMilliseconds(170))
        {
            AutoReverse = true,
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        transform.BeginAnimation(TranslateTransform.YProperty, animation);
    }

    private UIElement TodayRow(QuickItem item)
    {
        var done = item.IsDone;
        var box = new Border
        {
            Width = 20,
            Height = 20,
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(done ? 0 : 1.5),
            BorderBrush = new SolidColorBrush(done ? Colors.Transparent : Color.FromArgb(0x88, 0xB8, 0xC7, 0xE0)),
            Background = done ? WidgetStyle.AccentGradient() : Brushes.Transparent,
            VerticalAlignment = VerticalAlignment.Center
        };

        if (done)
        {
            var tick = Text("✓", 11.5, bold: true);
            tick.Foreground = WidgetStyle.Brush(WidgetStyle.OnAccent);
            tick.HorizontalAlignment = HorizontalAlignment.Center;
            tick.VerticalAlignment = VerticalAlignment.Center;
            tick.TextTrimming = TextTrimming.None;
            box.Child = tick;
        }

        var emoji = Emoji(WidgetStyle.ExtractEmoji(item.Habit.Icon.Value), 13);
        emoji.VerticalAlignment = VerticalAlignment.Center;
        emoji.Margin = new Thickness(8, 0, 5, 0);

        var label = Text(DisplayName(item), 13, opacity: done || item.IsSkipped ? 0.72 : 1);

        if (done)
        {
            label.TextDecorations = TextDecorations.Strikethrough;
        }

        var row = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand, Height = 30 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(box);
        Grid.SetColumn(emoji, 1);
        row.Children.Add(emoji);
        label.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(label, 2);
        row.Children.Add(label);

        if (item.IsNumeric && !item.IsSkipped && OnAdjust is { } adjust)
        {
            // Thói quen đếm: −/+ và giá trị hiện tại trên mục tiêu.
            var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            controls.Children.Add(RoundButton("−", 22, () => adjust(item, -1), fontSize: 13));
            var value = Text($"{item.Value}/{item.Target}", 11, bold: true, opacity: 0.88);
            value.Margin = new Thickness(8, 0, 8, 0);
            value.VerticalAlignment = VerticalAlignment.Center;
            controls.Children.Add(value);
            controls.Children.Add(RoundButton("+", 22, () => adjust(item, 1), fill: Color.FromArgb(0x28, 0x2D, 0xD4, 0xBF), fontSize: 13, borderBrush: WidgetStyle.AccentBorderBrush(0x70)));
            Grid.SetColumn(controls, 3);
            row.Children.Add(controls);
        }
        else
        {
            // Bấm dòng = check/bỏ check; chặn sự kiện để không đổi trạng thái giữ-mở của cả widget.
            row.MouseLeftButtonUp += async (_, e) =>
            {
                e.Handled = true;
                WidgetStyle.PlayBounce(row, 0.97);

                if (OnToggle is { } toggle && !item.IsSkipped)
                {
                    await toggle(item);
                }
            };
        }

        return row;
    }
}
