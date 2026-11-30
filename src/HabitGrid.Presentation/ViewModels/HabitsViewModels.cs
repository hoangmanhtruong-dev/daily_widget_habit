using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Momentum;
using HabitGrid.Core.Domain.Phases;
using HabitGrid.Core.Domain.Substeps;
using IDayProvider = HabitGrid.Core.Services.IDayProvider;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.Templates;

namespace HabitGrid.Presentation.ViewModels;

public enum MatrixDensity
{
    Compact,
    Medium,
    Comfortable
}

public enum HabitsSortMode
{
    Custom,
    BestStreak,
    Rate30,
    NameAsc
}

public enum HabitsUndoKind
{
    Deleted,
    Archived
}

public sealed record HabitsUndoEntry(Guid HabitId, string HabitName, HabitsUndoKind Kind);

/// <summary>Dữ liệu người dùng nhập khi tạo thói quen (bản rút gọn của trình tạo đầy đủ).</summary>
public sealed record HabitDraft(
    string Name,
    HabitIcon Icon,
    HabitKind Kind = HabitKind.Boolean,
    int Target = 1,
    string? Unit = null,
    TimeOfDay TimeOfDay = TimeOfDay.Anytime,
    HabitFrequency? Frequency = null,
    string? ColorHue = null,
    DateOnly? StartDate = null,
    IReadOnlyList<Reminder>? Reminders = null,
    Guid? AreaId = null,
    IReadOnlyList<HabitSubstep>? Substeps = null,
    IReadOnlyList<HabitPhase>? Phases = null,
    bool IsDiscreet = false);

public sealed record CreateHabitResult(Habit? Habit, IReadOnlyList<ValidationError> Errors)
{
    public bool Succeeded => Habit is not null;
}

/// <summary>Tạo thói quen: kiểm tra bằng <see cref="HabitValidator"/>, gán màu, ngày bắt đầu và khóa sắp xếp.</summary>
public sealed class HabitCreationService
{
    /// <summary>12 màu preset của design system (01-DESIGN-SYSTEM §2.2).</summary>
    public static readonly IReadOnlyList<string> PresetColors =
    [
        "#8B5CF6", "#3B82F6", "#10B981", "#84CC16", "#FACC15", "#FB923C",
        "#F43F5E", "#EC4899", "#06B6D4", "#A78BFA", "#A16207", "#64748B"
    ];

    private readonly IHabitRepository _habits;
    private readonly IDayProvider _dayProvider;

    private readonly IEntitlements _entitlements;

    public HabitCreationService(IHabitRepository habits, IDayProvider dayProvider, IEntitlements? entitlements = null)
    {
        _entitlements = entitlements ?? new UnlimitedEntitlements();
        _habits = habits ?? throw new ArgumentNullException(nameof(habits));
        _dayProvider = dayProvider ?? throw new ArgumentNullException(nameof(dayProvider));
    }

    public async Task<CreateHabitResult> CreateAsync(HabitDraft draft, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(draft);

        var existing = await _habits.GetAllAsync(ct);

        if (existing.Count(h => h.IsActive) >= _entitlements.MaxActiveHabits)
        {
            return new CreateHabitResult(null, [new ValidationError("limit.habits", nameof(Habit))]);
        }

        var last = existing.Select(h => h.SortKey).OrderBy(k => k, StringComparer.Ordinal).LastOrDefault();

        var habit = new Habit
        {
            Name = draft.Name.Trim(),
            Icon = draft.Icon,
            Kind = draft.Kind,
            Target = new HabitTarget(
                draft.Kind is HabitKind.Boolean or HabitKind.Quit ? 1 : draft.Target,
                string.IsNullOrWhiteSpace(draft.Unit) ? null : draft.Unit.Trim()),
            Frequency = draft.Frequency ?? new HabitFrequency.Daily(),
            TimeOfDay = draft.TimeOfDay,
            ColorHue = draft.ColorHue ?? PresetColors[existing.Count % PresetColors.Count],
            StartDate = draft.StartDate ?? _dayProvider.GetToday(),
            Reminders = draft.Reminders?.ToList() ?? [],
            AreaId = draft.AreaId,
            Substeps = draft.Substeps?.Take(_entitlements.MaxSubstepsPerHabit).ToList() ?? [],
            Phases = draft.Phases?.ToList() ?? [],
            IsDiscreet = draft.IsDiscreet,
            SortKey = FractionalIndex.After(last)
        };

        var errors = HabitValidator.Validate(habit);
        if (errors.Count > 0)
        {
            return new CreateHabitResult(null, errors);
        }

        await _habits.InsertAsync(habit, ct);
        return new CreateHabitResult(habit, []);
    }
}

/// <summary>Dịch mã lỗi của Core thành câu cho người dùng.</summary>
public static class ValidationText
{
    public static string For(ILocalizer localizer, ValidationError error)
    {
        var key = $"validation.{error.Code}";
        var text = localizer[key];
        return text.StartsWith('[') ? localizer["validation.generic"] : text;
    }
}

public sealed partial class HabitListItem : ObservableObject
{
    public HabitListItem(Habit habit)
    {
        Habit = habit;
    }

    public Habit Habit { get; }

    public Guid Id => Habit.Id;

    public string Name => Habit.Name;

    public string Icon => Habit.Icon.Value;

    public string ColorHue => Habit.ColorHue;

    public TimeOfDay TimeOfDay => Habit.TimeOfDay;

    public HabitKind Kind => Habit.Kind;

    public Guid? AreaId => Habit.AreaId;

    [ObservableProperty]
    private int _streak;

    [ObservableProperty]
    private StreakUnit _streakUnit;

    /// <summary>Tỷ lệ 30 ngày, 0–100; null khi chưa có dữ liệu.</summary>
    [ObservableProperty]
    private int? _rate30;

    /// <summary>Heatmap 12 tuần cho thẻ sưu tầm.</summary>
    [ObservableProperty]
    private HeatmapData? _heatmap;

    /// <summary>Lĩnh vực được gắn (nếu có).</summary>
    [ObservableProperty]
    private HabitArea? _area;

    /// <summary>Vượt giới hạn gói Free sau khi hạ cấp.</summary>
    [ObservableProperty]
    private bool _isReadOnly;

    /// <summary>Các ô ma trận 14/30 ngày đã dựng sẵn từ lượt tải batch.</summary>
    [ObservableProperty]
    private IReadOnlyList<MatrixCell> _matrixCells = [];

    /// <summary>Điểm Momentum (0..100) hiện tại của thói quen.</summary>
    [ObservableProperty]
    private int _momentumScore;

    public bool IsDiscreet => Habit.IsDiscreet;

    public bool IsArchived => Habit.ArchivedAt is not null;
}

/// <summary>Trang "Thói quen": danh sách, tìm kiếm/lọc/sắp xếp, lĩnh vực, ma trận, lưu trữ/xóa có hoàn tác và đổi vị trí.</summary>
public sealed partial class HabitsViewModel : ObservableObject
{
    private readonly IHabitRepository _habits;
    private readonly IDayLogRepository _logs;
    private readonly IDayProvider _dayProvider;
    private readonly IStreakCalculator _streaks;
    private readonly IStatsCalculator _stats;
    private readonly IUiDispatcher _dispatcher;
    private readonly IAppLogger _logger;
    private readonly SemaphoreSlim _loadGate = new(1, 1);
    private readonly ConcurrentDictionary<string, byte> _pendingMatrixCells = new();
    private List<HabitListItem> _allTabItems = [];

    public HabitsViewModel(
        IHabitRepository habits,
        IDayLogRepository logs,
        IDayProvider dayProvider,
        IStreakCalculator? streaks = null,
        IStatsCalculator? stats = null,
        IUiDispatcher? dispatcher = null,
        IAppLogger? logger = null)
    {
        _habits = habits ?? throw new ArgumentNullException(nameof(habits));
        _logs = logs ?? throw new ArgumentNullException(nameof(logs));
        _dayProvider = dayProvider ?? throw new ArgumentNullException(nameof(dayProvider));
        _streaks = streaks ?? new StreakCalculator();
        _stats = stats ?? new StatsCalculator();
        _dispatcher = dispatcher ?? new ImmediateDispatcher();
        _logger = logger ?? NullLogger.Instance;
    }

    public IEntitlements? Entitlements { get; init; }

    public ISettingsStore? Settings { get; init; }

    public AreaService? AreasService { get; init; }

    public HabitCreationService? Creation { get; init; }

    public RollingLogCache? LogCache { get; init; }

    public CheckInOrchestrator? Orchestrator { get; init; }

    private bool _densityLoaded;

    [ObservableProperty]
    private MatrixDensity _matrixDensity = MatrixDensity.Medium;

    public ObservableCollection<HabitListItem> Items { get; } = [];

    public ObservableCollection<HabitArea> Areas { get; } = [];

    /// <summary>Bộ lọc đang chọn: tất cả / đã lưu trữ.</summary>
    [ObservableProperty]
    private bool _showArchived;

    /// <summary>Số thói quen đang hoạt động.</summary>
    [ObservableProperty]
    private int _activeCount;

    /// <summary>Số thói quen đã lưu trữ (hiện trên chip bộ lọc).</summary>
    [ObservableProperty]
    private int _archivedCount;

    /// <summary>Tỷ lệ hoàn thành TB 30 ngày của các thói quen đang hoạt động.</summary>
    [ObservableProperty]
    private int? _averageRate30;

    /// <summary>Chuỗi cao nhất trong danh sách đang hoạt động.</summary>
    [ObservableProperty]
    private int _bestStreak;

    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    private TimeOfDay? _timeFilter;

    [ObservableProperty]
    private Guid? _areaFilterId;

    [ObservableProperty]
    private HabitsSortMode _sortMode = HabitsSortMode.Custom;

    [ObservableProperty]
    private bool _hasAnyInTab;

    public const int HeatmapWeeks = 12;

    public DateOnly Today => _dayProvider.GetToday();

    public int MaxActiveHabits => (Entitlements ?? new UnlimitedEntitlements()).MaxActiveHabits;

    public bool IsFreeLimited => MaxActiveHabits < 1000;

    public int MatrixDays => (Entitlements ?? new UnlimitedEntitlements()).IsPlus ? MatrixBoardBuilder.PlusDays : MatrixBoardBuilder.FreeDays;

    public bool CanReorder =>
        !ShowArchived
        && SortMode == HabitsSortMode.Custom
        && string.IsNullOrWhiteSpace(SearchQuery)
        && TimeFilter is null
        && AreaFilterId is null;

    partial void OnShowArchivedChanged(bool value)
    {
        OnPropertyChanged(nameof(CanReorder));
        _ = LoadAsync();
    }

    partial void OnSearchQueryChanged(string value)
    {
        OnPropertyChanged(nameof(CanReorder));
        ApplyView();
    }

    partial void OnTimeFilterChanged(TimeOfDay? value)
    {
        OnPropertyChanged(nameof(CanReorder));
        ApplyView();
    }

    partial void OnAreaFilterIdChanged(Guid? value)
    {
        OnPropertyChanged(nameof(CanReorder));
        ApplyView();
    }

    partial void OnSortModeChanged(HabitsSortMode value)
    {
        OnPropertyChanged(nameof(CanReorder));
        ApplyView();
    }

    [ObservableProperty]
    private bool _isEmpty = true;

    /// <summary>Thao tác xóa hoặc lưu trữ gần nhất để hoàn tác trong thời gian ngắn.</summary>
    [ObservableProperty]
    private HabitsUndoEntry? _lastUndo;

    /// <summary>Thói quen vừa xóa (tương thích ngược với các bài test cũ).</summary>
    [ObservableProperty]
    private Guid? _lastDeletedId;

    [ObservableProperty]
    private string? _errorMessage;

    partial void OnLastUndoChanged(HabitsUndoEntry? value)
    {
        LastDeletedId = value is { Kind: HabitsUndoKind.Deleted } ? value.HabitId : null;
    }

    public void ClearUndo() => LastUndo = null;

    [RelayCommand]
    public async Task LoadAsync()
    {
        await _loadGate.WaitAsync();
        try
        {
            ErrorMessage = null;
            var today = _dayProvider.GetToday();
            var all = await _habits.GetAllAsync();
            var areas = AreasService is null ? [] : await AreasService.GetAllAsync();
            var areaById = areas.ToDictionary(a => a.Id);
            var readOnly = Settings is null ? new HashSet<Guid>() : await ReadOnlyHabits.LoadAsync(Settings);

            var activeHabits = all.Where(h => h.IsActive).ToList();
            var archivedCount = all.Count(h => h.IsArchived);
            var tabHabits = all
                .Where(h => h.DeletedAt is null && (h.ArchivedAt is not null) == ShowArchived)
                .OrderBy(h => h.SortKey, StringComparer.Ordinal)
                .ToList();

            var idsToLoad = tabHabits.Select(h => h.Id).Concat(activeHabits.Select(h => h.Id)).Distinct().ToList();
            var logsByHabit = LogCache is not null
                ? await LogCache.GetForHabitsAsync(idsToLoad, today)
                : await _logs.GetAllForHabitsAsync(idsToLoad);
            var matrixDays = MatrixDays;

            if (!_densityLoaded && Settings is not null)
            {
                _densityLoaded = true;
                var rawDensity = await Settings.GetAsync(SettingKeys.MatrixDensity);
                if (Enum.TryParse<MatrixDensity>(rawDensity, ignoreCase: true, out var parsedDensity))
                {
                    MatrixDensity = parsedDensity;
                }
            }

            var items = new List<HabitListItem>(tabHabits.Count);
            foreach (var habit in tabHabits)
            {
                var logs = logsByHabit.TryGetValue(habit.Id, out var list) ? list : [];
                var streak = _streaks.Calculate(habit, logs, today);
                var rate = _stats.CompletionRate(habit, logs, today.AddDays(-29), today);
                var momentum = MomentumCalculator.Calculate(habit, logs, today);

                items.Add(new HabitListItem(habit)
                {
                    Heatmap = HeatmapBuilder.Build(habit, logs, today, HeatmapWeeks),
                    MatrixCells = MatrixBoardBuilder.BuildRow(habit, logs, today, matrixDays),
                    Streak = streak.Current,
                    StreakUnit = streak.Unit,
                    Rate30 = rate is { } r ? (int)Math.Round(r * 100) : null,
                    MomentumScore = momentum.CurrentScore,
                    Area = habit.AreaId is { } aid && areaById.TryGetValue(aid, out var area) ? area : null,
                    IsReadOnly = readOnly.Contains(habit.Id)
                });
            }

            // KPI tổng quan luôn phản ánh thói quen đang hoạt động.
            var activeRates = new List<int>();
            var bestStreak = 0;
            foreach (var habit in activeHabits)
            {
                var logs = logsByHabit.TryGetValue(habit.Id, out var list) ? list : [];
                var streak = _streaks.Calculate(habit, logs, today);
                if (streak.Current > bestStreak)
                {
                    bestStreak = streak.Current;
                }

                var rate = _stats.CompletionRate(habit, logs, today.AddDays(-29), today);
                if (rate is { } r)
                {
                    activeRates.Add((int)Math.Round(r * 100));
                }
            }

            int? avgRate = activeRates.Count > 0 ? (int)Math.Round(activeRates.Average()) : null;

            _dispatcher.Post(() =>
            {
                Areas.Clear();
                foreach (var a in areas)
                {
                    Areas.Add(a);
                }

                _allTabItems = items;
                ActiveCount = activeHabits.Count;
                ArchivedCount = archivedCount;
                AverageRate30 = avgRate;
                BestStreak = bestStreak;
                HasAnyInTab = items.Count > 0;

                if (AreaFilterId is { } fid && !areaById.ContainsKey(fid))
                {
                    AreaFilterId = null;
                }
                else
                {
                    ApplyView();
                }
            });
        }
        catch (Exception ex)
        {
            _logger.Error("Tải danh sách thói quen thất bại", ex);
            ErrorMessage = "error.generic";
        }
        finally
        {
            _loadGate.Release();
        }
    }

    private void ApplyView()
    {
        IEnumerable<HabitListItem> query = _allTabItems;

        if (!string.IsNullOrWhiteSpace(SearchQuery))
        {
            var term = SearchQuery.Trim();
            query = query.Where(i => i.Name.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        if (TimeFilter is { } tf)
        {
            query = query.Where(i => i.TimeOfDay == tf);
        }

        if (AreaFilterId is { } aid)
        {
            query = query.Where(i => i.AreaId == aid);
        }

        query = SortMode switch
        {
            HabitsSortMode.BestStreak => query.OrderByDescending(i => i.Streak).ThenBy(i => i.Habit.SortKey, StringComparer.Ordinal),
            HabitsSortMode.Rate30 => query.OrderByDescending(i => i.Rate30 ?? -1).ThenBy(i => i.Habit.SortKey, StringComparer.Ordinal),
            HabitsSortMode.NameAsc => query.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase),
            _ => query.OrderBy(i => i.Habit.SortKey, StringComparer.Ordinal)
        };

        var filtered = query.ToList();
        Items.Clear();
        foreach (var item in filtered)
        {
            Items.Add(item);
        }

        IsEmpty = Items.Count == 0;
    }

    private async Task<bool> WouldExceedFreeLimitAsync()
    {
        var max = MaxActiveHabits;
        if (max >= int.MaxValue)
        {
            return false;
        }

        var active = await _habits.CountActiveAsync();
        if (active >= max)
        {
            ErrorMessage = "limit.habits";
            return true;
        }

        return false;
    }

    [RelayCommand]
    public async Task ArchiveAsync(HabitListItem? item)
    {
        if (item is null)
        {
            return;
        }

        try
        {
            ErrorMessage = null;
            await _habits.ArchiveAsync(item.Id);
            LastUndo = new HabitsUndoEntry(item.Id, item.Name, HabitsUndoKind.Archived);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            _logger.Error($"Lưu trữ thói quen lỗi: {item.Name}", ex);
            ErrorMessage = "error.generic";
        }
    }

    [RelayCommand]
    public async Task UnarchiveAsync(HabitListItem? item)
    {
        if (item is null)
        {
            return;
        }

        try
        {
            ErrorMessage = null;
            if (await WouldExceedFreeLimitAsync())
            {
                return;
            }

            await _habits.UnarchiveAsync(item.Id);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            _logger.Error($"Khôi phục thói quen lỗi: {item.Name}", ex);
            ErrorMessage = "error.generic";
        }
    }

    /// <summary>Nhân bản một thói quen (tôn trọng giới hạn gói Free).</summary>
    public async Task<bool> DuplicateAsync(HabitListItem? item, string suffix = "(copy)")
    {
        if (item is null)
        {
            return false;
        }

        try
        {
            ErrorMessage = null;
            if (await WouldExceedFreeLimitAsync())
            {
                return false;
            }

            var cleanSuffix = string.IsNullOrWhiteSpace(suffix) ? "(copy)" : suffix.Trim();
            var baseName = item.Name.Trim();
            var maxBase = Math.Max(1, HabitValidator.MaxNameLength - cleanSuffix.Length - 1);
            if (baseName.Length > maxBase)
            {
                baseName = baseName[..maxBase].TrimEnd();
            }

            var newName = $"{baseName} {cleanSuffix}";
            var creator = Creation ?? new HabitCreationService(_habits, _dayProvider, Entitlements ?? new UnlimitedEntitlements());
            var draft = new HabitDraft(
                newName,
                item.Habit.Icon,
                item.Habit.Kind,
                item.Habit.EffectiveTarget,
                item.Habit.Target.Unit,
                item.Habit.TimeOfDay,
                item.Habit.Frequency,
                item.Habit.ColorHue,
                _dayProvider.GetToday(),
                item.Habit.Reminders,
                item.Habit.AreaId);

            var result = await creator.CreateAsync(draft);
            if (!result.Succeeded)
            {
                ErrorMessage = result.Errors.FirstOrDefault()?.Code ?? "error.generic";
                return false;
            }

            await LoadAsync();
            return true;
        }
        catch (Exception ex)
        {
            _logger.Error($"Nhân bản thói quen lỗi: {item.Name}", ex);
            ErrorMessage = "error.generic";
            return false;
        }
    }

    /// <summary>Gắn hoặc gỡ lĩnh vực (HabitArea) cho một thói quen.</summary>
    public async Task AssignAreaAsync(HabitListItem? item, Guid? areaId)
    {
        if (item is null)
        {
            return;
        }

        try
        {
            ErrorMessage = null;
            var latest = await _habits.GetByIdAsync(item.Id);
            if (latest is null)
            {
                return;
            }

            latest.AreaId = areaId;
            await _habits.UpdateAsync(latest);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            _logger.Error($"Gắn lĩnh vực lỗi: {item.Name}", ex);
            ErrorMessage = "error.generic";
        }
    }

    /// <summary>Đánh dấu trực tiếp một ô ngày trên bảng Ma trận (chống double-click và tôn trọng ReadOnlyHabits).</summary>
    public async Task<bool> ToggleMatrixDayAsync(HabitListItem? item, DateOnly day)
    {
        if (item is null)
        {
            return false;
        }

        if (item.IsReadOnly)
        {
            ErrorMessage = "plan.readonly";
            return false;
        }

        var key = $"{item.Id:N}:{day:yyyyMMdd}";
        if (!_pendingMatrixCells.TryAdd(key, 0))
        {
            return false;
        }

        try
        {
            ErrorMessage = null;
            if (Orchestrator is not null)
            {
                await Orchestrator.ToggleAsync(item.Id, day);
            }
            else
            {
                var checkIn = new CheckInService(_logs, Settings);
                await checkIn.ToggleAsync(item.Id, day);
            }
            await LoadAsync();
            return true;
        }
        catch (Exception ex)
        {
            _logger.Error($"Check-in ma trận lỗi: {item.Name}", ex);
            ErrorMessage = "error.generic";
            return false;
        }
        finally
        {
            _pendingMatrixCells.TryRemove(key, out _);
        }
    }

    /// <summary>Dịch lên/xuống một vị trí (thay thế kéo-thả cho bàn phím và trình đọc màn hình).</summary>
    public Task MoveByAsync(HabitListItem item, int delta)
    {
        if (!CanReorder)
        {
            return Task.CompletedTask;
        }

        var index = Items.IndexOf(item);
        return index < 0 ? Task.CompletedTask : MoveAsync(item, Math.Clamp(index + delta, 0, Items.Count - 1));
    }

    [RelayCommand]
    public async Task DeleteAsync(HabitListItem? item)
    {
        if (item is null)
        {
            return;
        }

        try
        {
            ErrorMessage = null;
            await _habits.SoftDeleteAsync(item.Id);
            LastUndo = new HabitsUndoEntry(item.Id, item.Name, HabitsUndoKind.Deleted);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            _logger.Error($"Xóa thói quen lỗi: {item.Name}", ex);
            ErrorMessage = "error.generic";
        }
    }

    /// <summary>Hoàn tác lần xóa hoặc lưu trữ gần nhất (kiểm tra giới hạn gói Free trước khi khôi phục).</summary>
    [RelayCommand]
    public async Task UndoLastAsync()
    {
        if (LastUndo is not { } undo)
        {
            return;
        }

        try
        {
            ErrorMessage = null;
            if (undo.Kind == HabitsUndoKind.Archived || !ShowArchived)
            {
                if (await WouldExceedFreeLimitAsync())
                {
                    return;
                }
            }

            if (undo.Kind == HabitsUndoKind.Deleted)
            {
                await _habits.RestoreAsync(undo.HabitId);
            }
            else
            {
                await _habits.UnarchiveAsync(undo.HabitId);
            }

            LastUndo = null;
            await LoadAsync();
        }
        catch (Exception ex)
        {
            _logger.Error("Hoàn tác thất bại", ex);
            ErrorMessage = "error.generic";
        }
    }

    [RelayCommand]
    public Task UndoDeleteAsync() => UndoLastAsync();

    /// <summary>Đặt <paramref name="item"/> vào vị trí <paramref name="newIndex"/>. Chỉ ghi một dòng nhờ fractional index.</summary>
    public async Task MoveAsync(HabitListItem item, int newIndex)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!CanReorder)
        {
            return;
        }

        var ordered = Items.Where(i => i.Id != item.Id).ToList();
        newIndex = Math.Clamp(newIndex, 0, ordered.Count);

        // Dữ liệu có khóa trùng/đảo thứ tự ở bất kỳ đâu: đánh lại toàn bộ khóa một lần cho chắc.
        var healthy = ordered
            .Select(i => i.Habit.SortKey)
            .Zip(ordered.Select(i => i.Habit.SortKey).Skip(1), (a, b) => string.CompareOrdinal(a, b) < 0)
            .All(ok => ok);

        if (!healthy)
        {
            ordered.Insert(newIndex, item);
            var keys = FractionalIndex.Generate(null, null, ordered.Count);

            for (var i = 0; i < ordered.Count; i++)
            {
                await _habits.SetSortKeyAsync(ordered[i].Id, keys[i]);
            }
        }
        else
        {
            var before = newIndex > 0 ? ordered[newIndex - 1].Habit.SortKey : null;
            var after = newIndex < ordered.Count ? ordered[newIndex].Habit.SortKey : null;
            await _habits.SetSortKeyAsync(item.Id, FractionalIndex.Between(before, after));
        }

        await LoadAsync();
    }

    /// <summary>Đổi mật độ ô của Matrix Board và lưu cài đặt.</summary>
    public async Task SetMatrixDensityAsync(MatrixDensity density, CancellationToken ct = default)
    {
        MatrixDensity = density;
        if (Settings is not null)
        {
            await Settings.SetAsync(SettingKeys.MatrixDensity, density.ToString(), ct);
        }
    }

    /// <summary>Áp dụng một Habit Pack (3–4 thói quen kèm Sub-steps) trong một chạm, tôn trọng giới hạn gói hiện tại.</summary>
    public async Task<int> ApplyHabitPackAsync(HabitPack pack, string language = "vi", CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ErrorMessage = null;

        var entitlements = Entitlements ?? new UnlimitedEntitlements();
        var creator = Creation ?? new HabitCreationService(_habits, _dayProvider, entitlements);
        var today = _dayProvider.GetToday();
        var created = 0;

        foreach (var item in pack.Items)
        {
            var draft = item.ToDraft(language, today);
            var result = await creator.CreateAsync(draft, ct);
            if (!result.Succeeded)
            {
                ErrorMessage = result.Errors.FirstOrDefault()?.Code ?? "error.generic";
                break;
            }

            created++;
        }

        if (created > 0)
        {
            await LoadAsync();
        }

        return created;
    }
}
