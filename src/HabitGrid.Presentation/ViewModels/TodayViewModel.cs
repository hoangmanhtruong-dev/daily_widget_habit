using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Insights;
using HabitGrid.Core.Domain.Momentum;
using HabitGrid.Core.Domain.Phases;
using HabitGrid.Core.Domain.Substeps;
using HabitGrid.Presentation.Services;
using IDayProvider = HabitGrid.Core.Services.IDayProvider;

namespace HabitGrid.Presentation.ViewModels;

public enum TodayViewMode
{
    Compact,
    Tile,
    Matrix
}

public enum TodayFilter
{
    All,
    Pending,
    Done
}

public enum UndoKind
{
    Checked,
    Unchecked,
    Adjusted,
    Skipped,
    Unskipped
}

/// <summary>Một thẻ thói quen trên trang Hôm nay. Được tái sử dụng giữa các lần tải để giao diện chạy được hiệu ứng khi giá trị đổi.</summary>
public sealed partial class HabitTodayItem : ObservableObject
{
    public HabitTodayItem(Habit habit)
    {
        Habit = habit;
    }

    public Habit Habit { get; private set; }

    public Guid Id => Habit.Id;

    public string Name => Habit.Name;

    public string Icon => Habit.Icon.Value;

    public string ColorHue => Habit.ColorHue;

    public HabitKind Kind => Habit.Kind;

    public int Target => PhaseEvaluation?.EffectiveTarget ?? Habit.EffectiveTarget;

    public string? Unit => PhaseEvaluation?.EffectiveUnit ?? Habit.Target.Unit;

    public bool HasSubsteps => Habit.Substeps.Count > 0;

    public bool IsDiscreet => Habit.IsDiscreet;

    [ObservableProperty]
    private int _value;

    [ObservableProperty]
    private int _negativeValue;

    [ObservableProperty]
    private DayStatus _status;

    [ObservableProperty]
    private int _streak;

    [ObservableProperty]
    private StreakUnit _streakUnit;

    [ObservableProperty]
    private bool _atRisk;

    [ObservableProperty]
    private bool _isAtRiskForSecondMiss;

    [ObservableProperty]
    private bool _canGentleRepair;

    [ObservableProperty]
    private int _momentumScore;

    [ObservableProperty]
    private MomentumTrend _momentumTrend;

    [ObservableProperty]
    private IReadOnlyList<MomentumPoint> _momentumCurve = [];

    [ObservableProperty]
    private SubstepProgress? _substepProgress;

    [ObservableProperty]
    private IReadOnlyList<Guid> _completedSubstepIds = [];

    [ObservableProperty]
    private string? _phaseLabel;

    [ObservableProperty]
    private PhaseEvaluation? _phaseEvaluation;

    /// <summary>Thói quen vượt giới hạn gói Free sau khi hạ cấp: xem được, không check-in được (SPEC-V2-10 §5).</summary>
    [ObservableProperty]
    private bool _isReadOnly;

    /// <summary>Thói quen được ghim làm Mục tiêu trọng tâm hôm nay.</summary>
    [ObservableProperty]
    private bool _isGoalOfDay;

    /// <summary>Ghi chú của ngày đang xem (nếu có).</summary>
    [ObservableProperty]
    private string? _todayNote;

    /// <summary>Trạng thái 7 ngày kết thúc ở ngày đang xem (cũ → mới), dùng cho mini heatmap.</summary>
    [ObservableProperty]
    private IReadOnlyList<DayStatus> _lastSevenDays = [];

    public bool HasNote => !string.IsNullOrWhiteSpace(TodayNote);

    public bool IsDone => Status == DayStatus.Done;

    public bool IsSkipped => Status is DayStatus.Skipped or DayStatus.Frozen;

    /// <summary>0..1, dùng cho thanh tiến độ của loại đếm/thời lượng.</summary>
    public double Progress => Kind switch
    {
        HabitKind.Boolean => IsDone ? 1 : 0,
        HabitKind.Quit => Value == 0 ? 1 : 0,
        _ => Math.Clamp(Value / (double)Target, 0, 1)
    };

    /// <summary>Thay dữ liệu thói quen (sau khi sửa) mà vẫn giữ cùng đối tượng thẻ.</summary>
    internal void Replace(Habit habit)
    {
        Habit = habit;
        OnPropertyChanged(string.Empty);
    }

    partial void OnValueChanged(int value) => OnPropertyChanged(nameof(Progress));

    partial void OnTodayNoteChanged(string? value) => OnPropertyChanged(nameof(HasNote));

    partial void OnStatusChanged(DayStatus value)
    {
        OnPropertyChanged(nameof(IsDone));
        OnPropertyChanged(nameof(IsSkipped));
        OnPropertyChanged(nameof(Progress));
    }
}

/// <summary>Nhóm thẻ theo khung giờ. Gồm cả thẻ đã xong: thẻ đổi màu tại chỗ chứ không nhảy sang chỗ khác.</summary>
public sealed record TodayGroup(TimeOfDay TimeOfDay, IReadOnlyList<HabitTodayItem> Items);

/// <summary>Một ngày trong dải tuần.</summary>
public sealed record DayBubble(DateOnly Day, double? Fraction, bool IsToday, bool IsSelected, bool IsFuture);

/// <summary>Thao tác gần nhất để hoàn tác.</summary>
public sealed record UndoEntry(Guid HabitId, string HabitName, DateOnly Day, DayLog? Previous, UndoKind Kind = UndoKind.Checked);

public enum BuddyMood
{
    Sleepy,
    Okay,
    Happy,
    Ecstatic
}

/// <summary>
/// Trang "Hôm nay" (03-UI-REBUILD-GLOW2 §5.2): dải tuần, hero (Buddy + tiến độ), streak tổng, lưới thẻ thói quen
/// theo khung giờ, check-in một chạm cho ngày đang xem (kể cả ngày cũ), bỏ qua, hoàn tác.
/// </summary>
public sealed partial class TodayViewModel : ObservableObject, IDisposable
{
    public const int MaxStackRules = 20;
    public const int MaxLogValue = 100000;

    private readonly IHabitRepository _habits;
    private readonly IDayLogRepository _logs;
    private readonly IDayProvider _dayProvider;
    private readonly IStreakCalculator _streaks;
    private readonly IScheduleCalculator _schedule;
    private readonly IDataChangeBus? _bus;
    private readonly IUiDispatcher _dispatcher;
    private readonly IAppLogger _logger;
    private readonly IProfileRepository? _profile;
    private readonly SemaphoreSlim _loadGate = new(1, 1);
    private readonly ConcurrentDictionary<Guid, byte> _pendingHabits = new();
    private IReadOnlySet<Guid> _readOnly = new HashSet<Guid>();
    private List<HabitTodayItem> _lastScheduled = [];
    private List<HabitTodayItem> _lastUnscheduled = [];

    /// <summary>Nguồn danh sách thói quen chỉ đọc (settings dùng chung); null = không giới hạn.</summary>
    public ISettingsStore? Settings { get; init; }

    /// <summary>Dịch vụ ghim Mục tiêu trọng tâm hôm nay (tùy chọn).</summary>
    public GoalOfTheDayService? GoalOfDay { get; init; }

    /// <summary>Dịch vụ tạo thói quen nhanh từ thanh Quick-Add (tùy chọn).</summary>
    public HabitCreationService? Creation { get; init; }

    /// <summary>Đầu mối check-in hợp nhất v5.0 (XP + Xu + Momentum + Phase + Stacking).</summary>
    public CheckInOrchestrator? Orchestrator { get; init; }

    /// <summary>Bộ đệm 370 ngày tránh truy vấn N+1.</summary>
    public RollingLogCache? LogCache { get; init; }

    /// <summary>Dịch vụ Quick To-Do Inbox (tự động Rollover việc tồn sang hôm nay).</summary>
    public QuickTodoService? QuickTodos { get; init; }

    /// <summary>Dịch vụ Sửa chuỗi thân thiện (Gentle Repair).</summary>
    public GentleRepairService? GentleRepair { get; init; }

    /// <summary>Ví xu thưởng sống động.</summary>
    public RewardService? Rewards { get; init; }

    /// <summary>Nguồn dữ liệu Focus cho Smart Local Coach (tùy chọn).</summary>
    public IFocusRepository? Focus { get; init; }

    private readonly Dictionary<Guid, HabitTodayItem> _items = [];
    private string _structure = string.Empty;
    private int _writes;
    private bool _disposed;
    private bool _viewModeLoaded;
    private DateOnly _lastRolloverDay;

    public TodayViewModel(
        IHabitRepository habits,
        IDayLogRepository logs,
        IDayProvider dayProvider,
        IStreakCalculator? streaks = null,
        IScheduleCalculator? schedule = null,
        IDataChangeBus? bus = null,
        IUiDispatcher? dispatcher = null,
        IAppLogger? logger = null,
        IProfileRepository? profile = null)
    {
        _habits = habits ?? throw new ArgumentNullException(nameof(habits));
        _logs = logs ?? throw new ArgumentNullException(nameof(logs));
        _dayProvider = dayProvider ?? throw new ArgumentNullException(nameof(dayProvider));
        _streaks = streaks ?? new StreakCalculator();
        _schedule = schedule ?? new ScheduleCalculator();
        _bus = bus;
        _dispatcher = dispatcher ?? new ImmediateDispatcher();
        _logger = logger ?? NullLogger.Instance;
        _profile = profile;

        if (_bus is not null)
        {
            _bus.Changed += OnDataChanged;
        }
    }

    /// <summary>Thẻ cần làm ở ngày đang xem, nhóm theo khung giờ (gồm cả thẻ đã xong).</summary>
    public ObservableCollection<TodayGroup> Groups { get; } = [];

    /// <summary>Các thẻ đã xong (tập con của <see cref="Groups"/>, tiện cho đếm và kiểm thử).</summary>
    public ObservableCollection<HabitTodayItem> Completed { get; } = [];

    /// <summary>Không có lịch ở ngày đang xem.</summary>
    public ObservableCollection<HabitTodayItem> NotToday { get; } = [];

    /// <summary>Dải tuần hiện tại (Thứ Hai → Chủ Nhật).</summary>
    public ObservableCollection<DayBubble> Week { get; } = [];

    /// <summary>Danh sách Quick To-Do của ngày đang xem (đã tự động Rollover việc tồn).</summary>
    public ObservableCollection<QuickTodo> TodayTodos { get; } = [];

    /// <summary>Các thói quen đang có nguy cơ lỡ 2 ngày liên tiếp (Never Miss Twice).</summary>
    public ObservableCollection<HabitTodayItem> AtRiskItems { get; } = [];

    /// <summary>Hôm nay thật (theo mốc chuyển ngày).</summary>
    public DateOnly Today { get; private set; }

    /// <summary>Ngày đang xem/sửa. Mặc định là hôm nay.</summary>
    public DateOnly SelectedDay { get; private set; }

    public bool IsViewingPast => SelectedDay != default && SelectedDay < Today;

    [ObservableProperty]
    private int _doneCount;

    [ObservableProperty]
    private int _totalCount;

    [ObservableProperty]
    private bool _isEmpty = true;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private UndoEntry? _lastAction;

    [ObservableProperty]
    private HabitStackSuggestion? _activeStackSuggestion;

    [ObservableProperty]
    private string? _errorMessage;

    /// <summary>Số ngày liên tiếp có ít nhất một thói quen xong (hôm nay chưa xong thì chuỗi vẫn sống).</summary>
    [ObservableProperty]
    private int _overallStreak;

    [ObservableProperty]
    private int _freezeTokens;

    [ObservableProperty]
    private string _buddyName = string.Empty;

    [ObservableProperty]
    private long _xp;

    [ObservableProperty]
    private int _level = 1;

    [ObservableProperty]
    private TodayFilter _filter = TodayFilter.All;

    [ObservableProperty]
    private bool _sortUncheckedFirst;

    [ObservableProperty]
    private Guid? _goalOfDayHabitId;

    [ObservableProperty]
    private bool _hasVisibleItems;

    [ObservableProperty]
    private int _scheduledCount;

    [ObservableProperty]
    private int _pendingCount;

    [ObservableProperty]
    private int _doneFilterCount;

    [ObservableProperty]
    private int _coinsBalance;

    [ObservableProperty]
    private int _overallMomentum;

    [ObservableProperty]
    private MomentumResult? _overallMomentumResult;

    [ObservableProperty]
    private CoachRecommendation? _topCoachTip;

    [ObservableProperty]
    private TodayViewMode _viewMode = TodayViewMode.Compact;

    [ObservableProperty]
    private HabitTodayItem? _selectedHabit;

    [ObservableProperty]
    private bool _hasAtRiskHabits;

    [ObservableProperty]
    private IReadOnlyList<Habit> _activeStackChain = [];

    [ObservableProperty]
    private string? _repairStatusMessage;

    [ObservableProperty]
    private bool _repairFailed;

    [ObservableProperty]
    private DateOnly? _lastRepairedDay;

    [ObservableProperty]
    private Guid? _lastRepairHabitId;

    public double ProgressFraction => TotalCount == 0 ? 0 : DoneCount / (double)TotalCount;

    public bool AllDone => TotalCount > 0 && DoneCount == TotalCount;

    public bool CanUndo => LastAction is not null;

    public BuddyMood BuddyMood => !AllDone && TotalCount == 0
        ? BuddyMood.Sleepy
        : AllDone
            ? BuddyMood.Ecstatic
            : DoneCount == 0
                ? BuddyMood.Sleepy
                : ProgressFraction < 0.5 ? BuddyMood.Okay : BuddyMood.Happy;

    partial void OnDoneCountChanged(int value) => RaiseProgress();

    partial void OnTotalCountChanged(int value) => RaiseProgress();

    partial void OnLastActionChanged(UndoEntry? value) => OnPropertyChanged(nameof(CanUndo));

    partial void OnFilterChanged(TodayFilter value) => RebuildGroups();

    partial void OnSortUncheckedFirstChanged(bool value) => RebuildGroups();

    private void RaiseProgress()
    {
        OnPropertyChanged(nameof(ProgressFraction));
        OnPropertyChanged(nameof(AllDone));
        OnPropertyChanged(nameof(BuddyMood));
    }

    public void ClearUndo() => LastAction = null;

    // ------------------------------------------------------------------ chọn ngày

    /// <summary>Xem (và sửa) một ngày trong tuần. Ngày tương lai bị bỏ qua.</summary>
    public async Task SelectDayAsync(DateOnly day)
    {
        var today = _dayProvider.GetToday();
        if (day > today)
        {
            return;
        }

        if (SelectedDay != day)
        {
            LastAction = null;
        }

        SelectedDay = day;
        OnPropertyChanged(nameof(SelectedDay));
        await LoadAsync();
    }

    // ------------------------------------------------------------------ nạp dữ liệu

    [RelayCommand]
    public async Task LoadAsync()
    {
        await _loadGate.WaitAsync();

        try
        {
            _readOnly = Settings is null ? new HashSet<Guid>() : await ReadOnlyHabits.LoadAsync(Settings);
            IsLoading = true;
            ErrorMessage = null;

            var today = _dayProvider.GetToday();
            var rolledOver = Today != default && today != Today;
            var selected = SelectedDay == default || rolledOver && SelectedDay == Today || SelectedDay > today ? today : SelectedDay;

            var habits = await _habits.GetAllActiveAsync();
            var habitIds = habits.Select(h => h.Id).ToList();
            var logsByHabit = LogCache is not null
                ? await LogCache.GetForHabitsAsync(habitIds, today)
                : await _logs.GetAllForHabitsAsync(habitIds);

            if (!_viewModeLoaded && Settings is not null)
            {
                _viewModeLoaded = true;
                var rawMode = await Settings.GetAsync(SettingKeys.TodayViewMode);
                if (Enum.TryParse<TodayViewMode>(rawMode, ignoreCase: true, out var parsedMode))
                {
                    ViewMode = parsedMode;
                }
            }

            IReadOnlyList<QuickTodo> todos = [];
            if (QuickTodos is not null)
            {
                if (_lastRolloverDay != today)
                {
                    await QuickTodos.RolloverPastIncompleteAsync(today);
                    _lastRolloverDay = today;
                }

                todos = await QuickTodos.GetForDayAsync(selected);
            }

            var coins = Rewards is null ? CoinsBalance : await Rewards.GetBalanceAsync();
            var allLogsList = logsByHabit.Values.SelectMany(l => l).ToList();
            var overallMomentum = MomentumCalculator.CalculateOverall(habits, allLogsList, today, windowDays: 30, _schedule);
            var focusRecords = Focus is null ? null : await Focus.GetAllAsync();
            var topCoachTip = SmartLocalCoach.Analyze(habits, allLogsList, today, focusRecords, schedule: _schedule).FirstOrDefault();

            var goalService = ResolveGoalService();
            var goalId = goalService is null ? null : await goalService.GetGoalHabitIdAsync(today);
            var profile = _profile is null ? null : await _profile.GetAsync();
            var week = BuildWeek(habits, logsByHabit, today, selected);
            var streak = ComputeOverallStreak(logsByHabit, today);

            _dispatcher.Post(() =>
            {
                Today = today;
                SelectedDay = selected;
                GoalOfDayHabitId = goalId;
                OnPropertyChanged(nameof(SelectedDay));
                OnPropertyChanged(nameof(IsViewingPast));
                Apply(habits, logsByHabit, today, selected, goalId);

                Week.Clear();
                foreach (var bubble in week)
                {
                    Week.Add(bubble);
                }

                TodayTodos.Clear();
                foreach (var todo in todos)
                {
                    TodayTodos.Add(todo);
                }

                OverallStreak = streak;
                CoinsBalance = coins;
                OverallMomentumResult = overallMomentum;
                OverallMomentum = overallMomentum.CurrentScore;
                TopCoachTip = topCoachTip;

                if (SelectedHabit is not null)
                {
                    SelectedHabit = _items.TryGetValue(SelectedHabit.Id, out var refreshed) ? refreshed : null;
                }

                if (profile is not null)
                {
                    BuddyName = profile.BuddyName;
                    Xp = profile.Xp;
                    Level = profile.Level;
                    FreezeTokens = profile.FreezeTokens;
                }
            });
        }
        catch (Exception ex)
        {
            _logger.Error("Tải trang Hôm nay thất bại", ex);
            ErrorMessage = "error.generic";
        }
        finally
        {
            IsLoading = false;
            _loadGate.Release();
        }
    }

    private GoalOfTheDayService? ResolveGoalService() =>
        GoalOfDay ?? (Settings is not null ? new GoalOfTheDayService(Settings) : null);

    private void Apply(
        IReadOnlyList<Habit> habits,
        IReadOnlyDictionary<Guid, IReadOnlyList<DayLog>> logsByHabit,
        DateOnly today,
        DateOnly selected,
        Guid? goalId)
    {
        var scheduled = new List<HabitTodayItem>();
        var unscheduled = new List<HabitTodayItem>();
        var seen = new HashSet<Guid>();

        foreach (var habit in habits)
        {
            seen.Add(habit.Id);

            // Tái sử dụng thẻ khi thói quen không đổi để giao diện chạy hiệu ứng thay vì dựng lại.
            if (!_items.TryGetValue(habit.Id, out var item))
            {
                item = new HabitTodayItem(habit);
                _items[habit.Id] = item;
            }
            else if (item.Habit.Version != habit.Version)
            {
                item.Replace(habit);
            }

            var habitLogs = logsByHabit.TryGetValue(habit.Id, out var list) ? list : [];
            FillItem(item, habit, habitLogs, today, selected);
            item.IsReadOnly = _readOnly.Contains(habit.Id);
            item.IsGoalOfDay = selected == today && GoalOfTheDayRules.IsGoal(goalId, habit.Id);
            (_schedule.IsScheduled(habit, selected) ? scheduled : unscheduled).Add(item);
        }

        foreach (var gone in _items.Keys.Where(id => !seen.Contains(id)).ToList())
        {
            _items.Remove(gone);
        }

        _lastScheduled = scheduled;
        _lastUnscheduled = unscheduled;

        // Thói quen "cần bỏ" luôn hiển thị (để ghi nhận lần lỡ) nhưng không tính vào tiến độ ngày.
        var trackable = scheduled.Where(i => i.Kind != HabitKind.Quit).ToList();

        Completed.Clear();
        foreach (var item in trackable.Where(i => i.IsDone))
        {
            Completed.Add(item);
        }

        NotToday.Clear();
        foreach (var item in unscheduled)
        {
            NotToday.Add(item);
        }

        AtRiskItems.Clear();
        foreach (var item in scheduled.Where(i => i.IsAtRiskForSecondMiss || i.CanGentleRepair))
        {
            AtRiskItems.Add(item);
        }

        HasAtRiskHabits = AtRiskItems.Count > 0;

        ScheduledCount = scheduled.Count;
        PendingCount = scheduled.Count(i => !i.IsDone && !i.IsSkipped);
        DoneFilterCount = scheduled.Count(i => i.IsDone);
        TotalCount = trackable.Count;
        DoneCount = Completed.Count;
        IsEmpty = habits.Count == 0;

        RebuildGroups();
    }

    private void RebuildGroups()
    {
        var filtered = Filter switch
        {
            TodayFilter.Pending => _lastScheduled.Where(i => !i.IsDone && !i.IsSkipped).ToList(),
            TodayFilter.Done => _lastScheduled.Where(i => i.IsDone).ToList(),
            _ => _lastScheduled
        };

        var groups = new List<TodayGroup>();
        foreach (var time in new[] { TimeOfDay.Morning, TimeOfDay.Afternoon, TimeOfDay.Evening, TimeOfDay.Anytime })
        {
            var inGroup = filtered.Where(i => i.Habit.TimeOfDay == time).ToList();
            if (inGroup.Count == 0)
            {
                continue;
            }

            if (inGroup.Any(i => i.IsGoalOfDay) || SortUncheckedFirst)
            {
                inGroup = inGroup
                    .OrderByDescending(i => i.IsGoalOfDay)
                    .ThenBy(i => SortUncheckedFirst && (i.IsDone || i.IsSkipped) ? 1 : 0)
                    .ToList();
            }

            groups.Add(new TodayGroup(time, inGroup));
        }

        var structure = string.Join(
            ";",
            groups.Select(g => $"{g.TimeOfDay}:{string.Join(",", g.Items.Select(i => i.Id))}"))
            + "|" + string.Join(",", _lastUnscheduled.Select(i => i.Id));

        if (structure != _structure)
        {
            _structure = structure;
            Groups.Clear();
            foreach (var group in groups)
            {
                Groups.Add(group);
            }
        }

        HasVisibleItems = groups.Count > 0;
    }

    private void FillItem(HabitTodayItem item, Habit habit, IReadOnlyList<DayLog> logs, DateOnly today, DateOnly selected)
    {
        var selectedLog = logs.FirstOrDefault(l => l.Day == selected);

        // Streak & Momentum luôn tính theo hôm nay thật; chỉ giá trị/trạng thái theo ngày đang xem.
        var streak = _streaks.Calculate(habit, logs, today);
        var momentum = MomentumCalculator.Calculate(habit, logs, today, windowDays: 30, _schedule);
        var phase = HabitPhaseEngine.EvaluatePhase(habit, logs, today);

        item.PhaseEvaluation = phase;
        item.PhaseLabel = phase.CurrentPhase?.Label;
        item.Value = selectedLog?.Value ?? 0;
        item.NegativeValue = selectedLog?.NegativeValue ?? 0;
        item.Status = selectedLog?.Status ?? DayStatus.None;
        item.TodayNote = selectedLog?.Note;
        item.CompletedSubstepIds = selectedLog?.CompletedSubstepIds ?? [];
        item.SubstepProgress = habit.Substeps.Count > 0
            ? HabitSubstepRules.EvaluateProgress(habit.Substeps, selectedLog?.CompletedSubstepIds)
            : null;
        item.Streak = streak.Current;
        item.StreakUnit = streak.Unit;
        item.AtRisk = streak.AtRiskToday && selected == today;
        item.IsAtRiskForSecondMiss = selected == today && GentleStreakRules.IsAtRiskForSecondMiss(habit, logs, today, _schedule);
        item.CanGentleRepair = selected == today && GentleStreakRules.FindRepairableMissedDay(habit, logs, today, _schedule) is not null;
        item.MomentumScore = momentum.CurrentScore;
        item.MomentumTrend = momentum.Trend;
        item.MomentumCurve = momentum.Curve;

        var byDay = logs.ToDictionary(l => l.Day, l => l.Status);
        item.LastSevenDays = Enumerable.Range(-6, 7)
            .Select(offset => byDay.GetValueOrDefault(selected.AddDays(offset), DayStatus.None))
            .ToList();
    }

    private List<DayBubble> BuildWeek(
        IReadOnlyList<Habit> habits,
        IReadOnlyDictionary<Guid, IReadOnlyList<DayLog>> logsByHabit,
        DateOnly today,
        DateOnly selected)
    {
        var start = PeriodCalendar.StartOfWeek(today, DayOfWeek.Monday);
        var bubbles = new List<DayBubble>();

        for (var i = 0; i < 7; i++)
        {
            var day = start.AddDays(i);
            var future = day > today;
            double? fraction = null;

            if (!future)
            {
                var total = 0;
                var done = 0;

                foreach (var habit in habits.Where(h => h.Kind != HabitKind.Quit && _schedule.IsScheduled(h, day)))
                {
                    total++;
                    if (logsByHabit.TryGetValue(habit.Id, out var list) && list.Any(l => l.Day == day && l.Status == DayStatus.Done))
                    {
                        done++;
                    }
                }

                fraction = total == 0 ? null : done / (double)total;
            }

            bubbles.Add(new DayBubble(day, fraction, day == today, day == selected, future));
        }

        return bubbles;
    }

    /// <summary>Chuỗi tổng (công thức dùng chung với widget, xem <see cref="HabitGrid.Core.Domain.Streaks.OverallStreak"/>).</summary>
    private static int ComputeOverallStreak(IReadOnlyDictionary<Guid, IReadOnlyList<DayLog>> logsByHabit, DateOnly today) =>
        HabitGrid.Core.Domain.Streaks.OverallStreak.Compute(logsByHabit.Values.SelectMany(l => l), today);

    // ------------------------------------------------------------------ check-in

    /// <summary>Chạm vào thẻ: có/không → đảo; đếm → +1; thời lượng → đảo giữa 0 và mục tiêu; cần bỏ → ghi một lần lỡ.</summary>
    [RelayCommand]
    public async Task CheckInAsync(HabitTodayItem? item)
    {
        if (item is null)
        {
            return;
        }

        if (Orchestrator is not null)
        {
            await RunOrchestratedAsync(item, day => Orchestrator.ToggleAsync(item.Id, day));
            return;
        }

        var wasDone = item.IsDone;
        await ChangeValueAsync(item, (habit, previous) =>
        {
            var current = previous?.Value ?? 0;
            return habit.Kind switch
            {
                HabitKind.Boolean => current > 0 ? 0 : 1,
                HabitKind.Duration => current >= habit.EffectiveTarget ? 0 : habit.EffectiveTarget,
                _ => current + 1
            };
        }, protectFrozen: true);

        var isDoneNow = _items.TryGetValue(item.Id, out var fresh) ? fresh.IsDone : item.IsDone;
        if (!IsViewingPast && !wasDone && isDoneNow)
        {
            await EvaluateHabitStackAsync(item.Id);
        }
    }

    /// <summary>Ghi nhận chiều tiêu cực (−1) cho thói quen Dual (hoạt động ngay cả khi Value == 0).</summary>
    public async Task RecordDualNegativeAsync(HabitTodayItem? item, int delta = 1)
    {
        if (item is null || item.Kind != HabitKind.Dual)
        {
            return;
        }

        if (Orchestrator is not null)
        {
            await RunOrchestratedAsync(item, day => Orchestrator.RecordDualNegativeAsync(item.Id, delta, day));
            return;
        }

        if (item.IsReadOnly)
        {
            ErrorMessage = "plan.readonly";
            return;
        }

        var day = SelectedDay == default ? Today : SelectedDay;
        Interlocked.Increment(ref _writes);
        try
        {
            await _logs.UpdateAsync(item.Id, day, (habit, previous) =>
            {
                var nextNeg = Math.Clamp((previous?.NegativeValue ?? 0) + delta, 0, MaxLogValue);
                var val = previous?.Value ?? 0;
                var normalized = DayLogRules.Normalize(habit, new DayLog
                {
                    HabitId = item.Id,
                    Day = day,
                    Value = val,
                    NegativeValue = nextNeg,
                    CompletedSubstepIds = previous?.CompletedSubstepIds,
                    Note = previous?.Note,
                    Mood = previous?.Mood,
                    CheckedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                });
                return normalized.Value == 0 && normalized.NegativeValue == 0 && normalized.Note is null && normalized.Mood is null
                    ? null
                    : normalized;
            });
        }
        finally
        {
            Interlocked.Decrement(ref _writes);
        }

        await LoadAsync();
    }

    /// <summary>Bật/tắt một bước con (Substep) của thói quen; tick đủ sẽ tự động hoàn thành thói quen cha.</summary>
    public async Task ToggleSubstepAsync(HabitTodayItem? item, Guid substepId)
    {
        if (item is null || !item.HasSubsteps)
        {
            return;
        }

        if (Orchestrator is not null)
        {
            await RunOrchestratedAsync(item, day => Orchestrator.ToggleSubstepAsync(item.Id, substepId, day));
            return;
        }

        if (item.IsReadOnly)
        {
            ErrorMessage = "plan.readonly";
            return;
        }

        var day = SelectedDay == default ? Today : SelectedDay;
        Interlocked.Increment(ref _writes);
        try
        {
            await _logs.UpdateAsync(item.Id, day, (habit, previous) =>
            {
                var nextIds = HabitSubstepRules.ToggleSubstep(habit.Substeps, previous?.CompletedSubstepIds, substepId);
                var progress = HabitSubstepRules.EvaluateProgress(habit.Substeps, nextIds);
                var target = habit.EffectiveTarget;
                var nextValue = habit.Kind == HabitKind.Boolean
                    ? (progress.IsAllCompleted ? 1 : 0)
                    : progress.IsAllCompleted
                        ? target
                        : progress.CompletedCount == 0
                            ? 0
                            : Math.Clamp((int)Math.Round(target * progress.Ratio), 1, Math.Max(1, target - 1));

                var normalized = DayLogRules.Normalize(habit, new DayLog
                {
                    HabitId = item.Id,
                    Day = day,
                    Value = nextValue,
                    NegativeValue = previous?.NegativeValue ?? 0,
                    CompletedSubstepIds = nextIds,
                    Note = previous?.Note,
                    Mood = previous?.Mood,
                    CheckedAt = nextValue > 0 ? DateTime.UtcNow : previous?.CheckedAt,
                    UpdatedAt = DateTime.UtcNow
                });
                return normalized.Value == 0 && normalized.NegativeValue == 0 && nextIds.Count == 0 && normalized.Note is null && normalized.Mood is null
                    ? null
                    : normalized;
            });
        }
        finally
        {
            Interlocked.Decrement(ref _writes);
        }

        await LoadAsync();
    }

    /// <summary>Xóa trạng thái kết quả sửa chuỗi gần nhất (khi người dùng đóng banner).</summary>
    public void ClearRepairStatus()
    {
        RepairFailed = false;
        RepairStatusMessage = null;
        LastRepairedDay = null;
        LastRepairHabitId = null;
    }

    /// <summary>Sửa chuỗi thân thiện (Gentle Repair) cho ngày vừa lỡ trong 48h, trả về kết quả chi tiết.</summary>
    public async Task<(bool Succeeded, DateOnly? RepairedDay, string? ErrorMessage)> TryRepairStreakAsync(
        HabitTodayItem? item,
        CancellationToken ct = default)
    {
        RepairFailed = false;
        RepairStatusMessage = null;

        if (item is null)
        {
            RepairFailed = true;
            RepairStatusMessage = "repair.banner.error";
            return (false, null, "repair.banner.error");
        }

        if (item.IsReadOnly)
        {
            ErrorMessage = "plan.readonly";
            RepairFailed = true;
            RepairStatusMessage = "plan.readonly";
            return (false, null, "plan.readonly");
        }

        var today = Today == default ? _dayProvider.GetToday() : Today;
        var repairService = GentleRepair ?? new GentleRepairService(_habits, _logs, Settings, LogCache);

        Interlocked.Increment(ref _writes);
        try
        {
            var repaired = await repairService.RepairLatestAsync(item.Id, today, ct);
            if (repaired is not null)
            {
                LastRepairedDay = repaired;
                LastRepairHabitId = item.Id;
                RepairFailed = false;
                RepairStatusMessage = "repair.banner.success";
                await LoadAsync();
                return (true, repaired, null);
            }

            LastRepairedDay = null;
            LastRepairHabitId = item.Id;
            RepairFailed = true;
            RepairStatusMessage = "repair.banner.error";
            return (false, null, "repair.banner.error");
        }
        catch (Exception ex)
        {
            _logger.Error($"Sửa chuỗi thất bại cho {item.Name}", ex);
            ErrorMessage = "error.generic";
            LastRepairedDay = null;
            LastRepairHabitId = item.Id;
            RepairFailed = true;
            RepairStatusMessage = "repair.banner.error";
            return (false, null, "repair.banner.error");
        }
        finally
        {
            Interlocked.Decrement(ref _writes);
        }
    }

    /// <summary>Sửa chuỗi thân thiện (Gentle Repair) cho ngày vừa lỡ trong 48h.</summary>
    public async Task<DateOnly?> RepairStreakAsync(HabitTodayItem? item, CancellationToken ct = default)
    {
        var result = await TryRepairStreakAsync(item, ct);
        return result.RepairedDay;
    }

    /// <summary>Thêm nhanh một Quick To-Do cho ngày đang xem.</summary>
    public async Task<QuickTodo?> AddQuickTodoAsync(string title, CancellationToken ct = default)
    {
        if (QuickTodos is null || string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var day = SelectedDay == default ? _dayProvider.GetToday() : SelectedDay;
        var created = await QuickTodos.AddAsync(title, day, ct);
        if (created is not null)
        {
            await LoadAsync();
        }

        return created;
    }

    /// <summary>Đánh dấu xong / chưa xong cho một Quick To-Do (tự động cộng/thu hồi xu).</summary>
    public async Task ToggleQuickTodoAsync(QuickTodo? todo, CancellationToken ct = default)
    {
        if (QuickTodos is null || todo is null)
        {
            return;
        }

        await QuickTodos.ToggleAsync(todo, ct);
        await LoadAsync();
    }

    /// <summary>Xóa một Quick To-Do.</summary>
    public async Task DeleteQuickTodoAsync(QuickTodo? todo, CancellationToken ct = default)
    {
        if (QuickTodos is null || todo is null)
        {
            return;
        }

        await QuickTodos.DeleteAsync(todo.Id, ct);
        await LoadAsync();
    }

    /// <summary>Chuyển đổi chế độ hiển thị trang Hôm nay (Compact / Tile / Matrix) và lưu cài đặt.</summary>
    public async Task SetViewModeAsync(TodayViewMode mode, CancellationToken ct = default)
    {
        ViewMode = mode;
        if (Settings is not null)
        {
            await Settings.SetAsync(SettingKeys.TodayViewMode, mode.ToString(), ct);
        }
    }

    private async Task RunOrchestratedAsync(HabitTodayItem item, Func<DateOnly, Task<CheckInOutcome>> action)
    {
        if (item.IsReadOnly)
        {
            ErrorMessage = "plan.readonly";
            return;
        }

        if (!_pendingHabits.TryAdd(item.Id, 0))
        {
            return;
        }

        var day = SelectedDay == default ? Today : SelectedDay;
        Interlocked.Increment(ref _writes);
        try
        {
            var outcome = await action(day);
            if (!outcome.Succeeded)
            {
                ErrorMessage = outcome.ErrorCode ?? "error.generic";
                return;
            }

            var kind = outcome.NewLog?.Status == DayStatus.Done && outcome.PreviousLog?.Status != DayStatus.Done
                ? UndoKind.Checked
                : (outcome.NewLog?.Value ?? 0) == 0 && (outcome.PreviousLog?.Value ?? 0) > 0
                    ? UndoKind.Unchecked
                    : UndoKind.Adjusted;
            LastAction = new UndoEntry(item.Id, item.Name, day, outcome.PreviousLog, kind);
            CoinsBalance = outcome.CoinsBalance;

            if (!IsViewingPast && outcome.StackSuggestion is not null)
            {
                ActiveStackSuggestion = outcome.StackSuggestion;
                ActiveStackChain = outcome.StackChain ?? [];
            }
        }
        catch (Exception ex)
        {
            _logger.Error($"Check-in thất bại cho {item.Name}", ex);
            ErrorMessage = "error.generic";
            return;
        }
        finally
        {
            Interlocked.Decrement(ref _writes);
            _pendingHabits.TryRemove(item.Id, out _);
        }

        await LoadAsync();
    }

    public async Task<IReadOnlyList<HabitStackRule>> GetStackRulesAsync(CancellationToken ct = default)
    {
        if (Settings is null)
        {
            return [];
        }

        var raw = await Settings.GetAsync(SettingKeys.HabitStacks, ct);
        return HabitStackRules.ParseRules(raw);
    }

    public async Task<bool> SaveStackRuleAsync(Guid triggerHabitId, Guid nextHabitId, CancellationToken ct = default)
    {
        if (Settings is null || triggerHabitId == Guid.Empty || nextHabitId == Guid.Empty || triggerHabitId == nextHabitId)
        {
            return false;
        }

        var current = (await GetStackRulesAsync(ct)).ToList();
        if (current.Any(r => r.TriggerHabitId == triggerHabitId && r.NextHabitId == nextHabitId))
        {
            return true;
        }

        if (current.Count >= MaxStackRules)
        {
            ErrorMessage = "stack.limit";
            return false;
        }

        current.Add(new HabitStackRule(Guid.NewGuid(), triggerHabitId, nextHabitId));
        await Settings.SetAsync(SettingKeys.HabitStacks, HabitStackRules.SerializeRules(current), ct);
        return true;
    }

    public void DismissStackSuggestion() => ActiveStackSuggestion = null;

    /// <summary>Ghim hoặc bỏ ghim Mục tiêu trọng tâm hôm nay.</summary>
    public async Task ToggleGoalOfDayAsync(HabitTodayItem? item, CancellationToken ct = default)
    {
        if (item is null || item.IsReadOnly)
        {
            return;
        }

        var service = ResolveGoalService();
        if (service is null)
        {
            return;
        }

        var today = Today == default ? _dayProvider.GetToday() : Today;
        var next = GoalOfTheDayRules.IsGoal(GoalOfDayHabitId, item.Id) ? (Guid?)null : item.Id;

        try
        {
            await service.SetGoalAsync(next, today, ct);
            GoalOfDayHabitId = next;
            foreach (var entry in _items.Values)
            {
                entry.IsGoalOfDay = SelectedDay == today && GoalOfTheDayRules.IsGoal(next, entry.Id);
            }

            RebuildGroups();
        }
        catch (Exception ex)
        {
            _logger.Error("Cập nhật mục tiêu trong ngày thất bại", ex);
            ErrorMessage = "error.generic";
        }
    }

    /// <summary>Tạo nhanh một thói quen từ danh sách Gợi ý (Stage 2).</summary>
    public async Task<bool> AddSuggestedHabitAsync(
        SuggestedHabitTemplate template,
        string localizedName,
        string? localizedUnit,
        CancellationToken ct = default)
    {
        if (Creation is null || string.IsNullOrWhiteSpace(localizedName))
        {
            return false;
        }

        Interlocked.Increment(ref _writes);
        try
        {
            var draft = new HabitDraft(
                localizedName.Trim(),
                HabitIcon.Emoji(template.Emoji),
                template.Kind,
                template.Target,
                localizedUnit,
                template.TimeOfDay,
                new HabitFrequency.Daily());

            var result = await Creation.CreateAsync(draft, ct);
            if (!result.Succeeded)
            {
                ErrorMessage = result.Errors.FirstOrDefault()?.Code ?? "error.generic";
                return false;
            }
        }
        catch (Exception ex)
        {
            _logger.Error($"Thêm gợi ý {localizedName} thất bại", ex);
            ErrorMessage = "error.generic";
            return false;
        }
        finally
        {
            Interlocked.Decrement(ref _writes);
        }

        await LoadAsync();
        return true;
    }

    /// <summary>Nạp dữ liệu heatmap 12–16 tuần (batch query, không N+1) và danh sách habit đang hoạt động.</summary>
    public async Task<(TodayHeatmapGrid Grid, IReadOnlyList<Habit> ActiveHabits)> LoadHeatmapAsync(
        int weeks = 16,
        Guid? filterHabitId = null,
        CancellationToken ct = default)
    {
        var active = await _habits.GetAllActiveAsync(ct);
        var ids = active.Select(h => h.Id).ToArray();
        var logs = ids.Length > 0
            ? await _logs.GetAllForHabitsAsync(ids, ct)
            : new Dictionary<Guid, IReadOnlyList<DayLog>>();
        var today = _dayProvider.GetToday();
        var grid = TodayHeatmapBuilder.Build(active, logs, _schedule, today, weeks, filterHabitId);
        return (grid, active);
    }

    /// <summary>Tạo nhanh một thói quen Có/Không từ thanh Quick-Add trên trang Hôm nay.</summary>
    public async Task<bool> QuickAddHabitAsync(string? rawName, CancellationToken ct = default)
    {
        var trimmed = rawName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            ErrorMessage = "name.empty";
            return false;
        }

        if (Creation is null)
        {
            ErrorMessage = "error.generic";
            return false;
        }

        Interlocked.Increment(ref _writes);
        try
        {
            var draft = new HabitDraft(
                trimmed,
                HabitIcon.Emoji("✨"),
                HabitKind.Boolean,
                1,
                null,
                TimeOfDay.Anytime,
                new HabitFrequency.Daily());

            var result = await Creation.CreateAsync(draft, ct);
            if (!result.Succeeded)
            {
                ErrorMessage = result.Errors.FirstOrDefault()?.Code ?? "error.generic";
                return false;
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Thêm nhanh thói quen thất bại", ex);
            ErrorMessage = "error.generic";
            return false;
        }
        finally
        {
            Interlocked.Decrement(ref _writes);
        }

        await LoadAsync();
        return true;
    }

    /// <summary>Đọc nhật ký của một thói quen trong ngày đang xem (cho DayEditorFlyout).</summary>
    public Task<DayLog?> GetDayLogAsync(Guid habitId, DateOnly day, CancellationToken ct = default) =>
        _logs.GetAsync(habitId, day, ct);

    /// <summary>Lưu chi tiết ngày (giá trị, bỏ qua, ghi chú, tâm trạng) từ DayEditorFlyout ngay trên trang Hôm nay.</summary>
    public async Task<bool> SaveDayDetailsAsync(
        HabitTodayItem item,
        int value,
        bool skipped,
        string? note,
        int? mood,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (item.IsReadOnly)
        {
            ErrorMessage = "plan.readonly";
            return false;
        }

        var day = SelectedDay == default ? Today : SelectedDay;
        if (!_pendingHabits.TryAdd(item.Id, 0))
        {
            return false;
        }

        var clamped = Math.Clamp(value, 0, MaxLogValue);
        var cleanNote = string.IsNullOrWhiteSpace(note)
            ? null
            : note.Trim().Length > DayLog.MaxNoteLength
                ? note.Trim()[..DayLog.MaxNoteLength]
                : note.Trim();
        var cleanMood = mood is >= 1 and <= 5 ? mood : null;

        Interlocked.Increment(ref _writes);
        try
        {
            var allLogs = skipped ? await _logs.GetAllForHabitAsync(item.Id, ct) : null;
            var limitBlocked = false;
            UndoEntry? undo = null;

            await _logs.UpdateAsync(item.Id, day, (habit, previous) =>
            {
                if (skipped && previous?.Status != DayStatus.Skipped && allLogs is not null && !DayLogRules.CanSkip(allLogs, day))
                {
                    limitBlocked = true;
                    return previous;
                }

                DayLog log;
                if (skipped)
                {
                    log = new DayLog
                    {
                        HabitId = item.Id,
                        Day = day,
                        Value = 0,
                        Status = DayStatus.Skipped,
                        Note = cleanNote,
                        Mood = cleanMood
                    };
                }
                else
                {
                    log = DayLogRules.Normalize(habit, new DayLog
                    {
                        HabitId = item.Id,
                        Day = day,
                        Value = clamped,
                        Status = DayStatus.None,
                        Note = cleanNote,
                        Mood = cleanMood,
                        CheckedAt = clamped > 0 ? DateTime.UtcNow : null
                    });
                }

                var isBlank = log.Value == 0 && log.Note is null && log.Mood is null &&
                              log.Status is DayStatus.None or DayStatus.Done;
                var kind = skipped ? UndoKind.Skipped : UndoKind.Adjusted;
                undo = new UndoEntry(item.Id, item.Name, day, previous, kind);
                return isBlank ? null : log;
            }, ct);

            if (limitBlocked)
            {
                ErrorMessage = "skip.limit";
                return false;
            }

            if (undo is not null)
            {
                LastAction = undo;
            }
        }
        catch (Exception ex)
        {
            _logger.Error($"Lưu chi tiết ngày thất bại cho {item.Name}", ex);
            ErrorMessage = "error.generic";
            return false;
        }
        finally
        {
            Interlocked.Decrement(ref _writes);
            _pendingHabits.TryRemove(item.Id, out _);
        }

        await LoadAsync();
        return true;
    }

    /// <summary>Lưu trữ thói quen sau khi người dùng đã xác nhận.</summary>
    public async Task ArchiveHabitAsync(HabitTodayItem? item, CancellationToken ct = default)
    {
        if (item is null)
        {
            return;
        }

        Interlocked.Increment(ref _writes);
        try
        {
            await _habits.ArchiveAsync(item.Id, ct);
            if (GoalOfTheDayRules.IsGoal(GoalOfDayHabitId, item.Id))
            {
                var today = Today == default ? _dayProvider.GetToday() : Today;
                if (ResolveGoalService() is { } service)
                {
                    await service.SetGoalAsync(null, today, ct);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Error($"Lưu trữ thói quen thất bại cho {item.Name}", ex);
            ErrorMessage = "error.generic";
            return;
        }
        finally
        {
            Interlocked.Decrement(ref _writes);
        }

        await LoadAsync();
    }

    private async Task EvaluateHabitStackAsync(Guid completedHabitId)
    {
        var rules = await GetStackRulesAsync();
        if (rules.Count == 0)
        {
            return;
        }

        var doneMap = _items.ToDictionary(kv => kv.Key, kv => kv.Value.IsDone);
        var habitMap = _items.ToDictionary(kv => kv.Key, kv => kv.Value.Habit);
        ActiveStackSuggestion = HabitStackRules.FindSuggestion(completedHabitId, rules, doneMap, habitMap);
    }

    /// <summary>Giảm một đơn vị (menu của loại đếm, hoặc xóa một lần lỡ của loại cần bỏ).</summary>
    [RelayCommand]
    public async Task DecrementAsync(HabitTodayItem? item)
    {
        if (item is null)
        {
            return;
        }

        await ChangeValueAsync(item,
            (_, previous) => previous is { Value: > 0 } ? previous.Value - 1 : null,
            protectFrozen: true);
    }

    /// <summary>Đặt giá trị cụ thể cho ngày đang xem (giới hạn 0..100000).</summary>
    public Task SetValueAsync(HabitTodayItem item, int newValue) =>
        ChangeValueAsync(item, (_, _) => Math.Clamp(newValue, 0, MaxLogValue), protectFrozen: false);

    private async Task ChangeValueAsync(HabitTodayItem item, Func<Habit, DayLog?, int?> getValue, bool protectFrozen)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (item.IsReadOnly)
        {
            ErrorMessage = "plan.readonly";
            return;
        }

        if (!_pendingHabits.TryAdd(item.Id, 0))
        {
            return;
        }

        var day = SelectedDay == default ? Today : SelectedDay;
        Interlocked.Increment(ref _writes);

        try
        {
            UndoEntry? undo = null;
            await _logs.UpdateAsync(item.Id, day, (habit, previous) =>
            {
                if (protectFrozen && previous?.Status == DayStatus.Frozen)
                {
                    return previous;
                }

                if (getValue(habit, previous) is not int rawValue)
                {
                    return previous;
                }

                var newValue = Math.Clamp(rawValue, 0, MaxLogValue);
                var keepManualStatus = previous is { Status: DayStatus.Skipped or DayStatus.Frozen } && newValue <= 0;
                var log = DayLogRules.Normalize(habit, new DayLog
                {
                    HabitId = item.Id,
                    Day = day,
                    Value = newValue,
                    Note = previous?.Note,
                    Mood = previous?.Mood,
                    Status = keepManualStatus ? previous!.Status : DayStatus.None,
                    CheckedAt = newValue > 0 ? DateTime.UtcNow : null
                });

                var isBlank = log.Value == 0 && log.Note is null && log.Mood is null &&
                              log.Status is DayStatus.None or DayStatus.Done;
                if (!isBlank || previous is not null)
                {
                    var kind = log.Status == DayStatus.Done && previous?.Status != DayStatus.Done
                        ? UndoKind.Checked
                        : newValue == 0 && (previous?.Value ?? 0) > 0
                            ? UndoKind.Unchecked
                            : UndoKind.Adjusted;
                    undo = new UndoEntry(item.Id, item.Name, day, previous, kind);
                }

                return isBlank ? null : log;
            });

            if (undo is not null)
            {
                LastAction = undo;
            }
        }
        catch (Exception ex)
        {
            _logger.Error($"Check-in thất bại cho {item.Name}", ex);
            ErrorMessage = "error.generic";
            return;
        }
        finally
        {
            Interlocked.Decrement(ref _writes);
            _pendingHabits.TryRemove(item.Id, out _);
        }

        await LoadAsync();
    }

    /// <summary>Bỏ qua (hoặc bỏ đánh dấu bỏ qua) ngày đang xem một cách atomic. Tối đa 2 lần/7 ngày cho mỗi thói quen.</summary>
    [RelayCommand]
    public async Task SkipAsync(HabitTodayItem? item)
    {
        if (item is null)
        {
            return;
        }

        if (item.IsReadOnly)
        {
            ErrorMessage = "plan.readonly";
            return;
        }

        if (!_pendingHabits.TryAdd(item.Id, 0))
        {
            return;
        }

        var day = SelectedDay == default ? Today : SelectedDay;
        Interlocked.Increment(ref _writes);

        try
        {
            var all = await _logs.GetAllForHabitAsync(item.Id);
            var limitBlocked = false;
            UndoEntry? undo = null;

            await _logs.UpdateAsync(item.Id, day, (_, previous) =>
            {
                if (previous is { Status: DayStatus.Skipped })
                {
                    undo = new UndoEntry(item.Id, item.Name, day, previous, UndoKind.Unskipped);
                    if (previous.Note is null && previous.Mood is null)
                    {
                        return null;
                    }

                    return previous with { Value = 0, Status = DayStatus.None, CheckedAt = null };
                }

                if (!DayLogRules.CanSkip(all, day))
                {
                    limitBlocked = true;
                    return previous;
                }

                undo = new UndoEntry(item.Id, item.Name, day, previous, UndoKind.Skipped);
                return new DayLog
                {
                    HabitId = item.Id,
                    Day = day,
                    Value = 0,
                    Status = DayStatus.Skipped,
                    Note = previous?.Note,
                    Mood = previous?.Mood
                };
            });

            if (limitBlocked)
            {
                ErrorMessage = "skip.limit";
                return;
            }

            if (undo is not null)
            {
                LastAction = undo;
            }
        }
        catch (Exception ex)
        {
            _logger.Error($"Bỏ qua thất bại cho {item.Name}", ex);
            ErrorMessage = "error.generic";
            return;
        }
        finally
        {
            Interlocked.Decrement(ref _writes);
            _pendingHabits.TryRemove(item.Id, out _);
        }

        await LoadAsync();
    }

    /// <summary>Hoàn tác thao tác gần nhất (tôn trọng ReadOnlyHabits).</summary>
    [RelayCommand]
    public async Task UndoAsync()
    {
        var action = LastAction;
        if (action is null)
        {
            return;
        }

        if (Settings is not null)
        {
            _readOnly = await ReadOnlyHabits.LoadAsync(Settings);
        }

        if (_readOnly.Contains(action.HabitId))
        {
            ErrorMessage = "plan.readonly";
            return;
        }

        Interlocked.Increment(ref _writes);

        try
        {
            if (action.Previous is null)
            {
                await _logs.DeleteAsync(action.HabitId, action.Day);
            }
            else
            {
                await _logs.UpsertAsync(action.Previous);
            }

            LastAction = null;
        }
        catch (Exception ex)
        {
            _logger.Error("Hoàn tác thất bại", ex);
            ErrorMessage = "error.generic";
            return;
        }
        finally
        {
            Interlocked.Decrement(ref _writes);
        }

        await LoadAsync();
    }

    // ------------------------------------------------------------------ làm mới theo dữ liệu

    private void OnDataChanged(object? sender, DataChange change)
    {
        // Thay đổi do chính mình gây ra đã được nạp lại ở cuối thao tác.
        if (_disposed || Volatile.Read(ref _writes) > 0)
        {
            return;
        }

        if (change.Entity is DataEntity.Habit or DataEntity.DayLog or DataEntity.Profile or DataEntity.Everything)
        {
            _ = LoadAsync();
        }
    }

    public void Dispose()
    {
        _disposed = true;

        if (_bus is not null)
        {
            _bus.Changed -= OnDataChanged;
        }

        _loadGate.Dispose();
    }
}
