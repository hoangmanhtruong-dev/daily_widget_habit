using HabitGrid.Core.Domain;

namespace HabitGrid.Presentation.Services;

/// <summary>
/// Bộ đệm bộ nhớ trong giữ lịch sử <see cref="DayLog"/> 370 ngày gần nhất theo lô (<see cref="IDayLogRepository.GetRangeForHabitsAsync"/>).
/// Lắng nghe <see cref="IDataChangeBus"/> để tự làm mới/hủy hiệu lực đúng thói quen thay đổi, loại bỏ vòng lặp N+1.
/// </summary>
public sealed class RollingLogCache : IDisposable
{
    public const int DefaultWindowDays = 370;

    private readonly IDayLogRepository _logs;
    private readonly IDataChangeBus? _bus;
    private readonly int _windowDays;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<Guid, List<DayLog>> _byHabit = [];

    private DateOnly _windowStart;
    private DateOnly _windowEnd;
    private bool _disposed;

    public RollingLogCache(
        IDayLogRepository logs,
        IDataChangeBus? bus = null,
        int windowDays = DefaultWindowDays)
    {
        _logs = logs ?? throw new ArgumentNullException(nameof(logs));
        ArgumentOutOfRangeException.ThrowIfLessThan(windowDays, 1);
        _bus = bus;
        _windowDays = windowDays;

        if (_bus is not null)
        {
            _bus.Changed += OnDataChanged;
        }
    }

    public int WindowDays => _windowDays;

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<DayLog>>> GetForHabitsAsync(
        IReadOnlyCollection<Guid> habitIds,
        DateOnly today,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(habitIds);
        if (habitIds.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<DayLog>>();
        }

        await _gate.WaitAsync(ct);
        try
        {
            EnsureWindowLocked(today);

            var missing = new List<Guid>();
            var uniqueIds = habitIds.Distinct().ToList();
            foreach (var id in uniqueIds)
            {
                if (!_byHabit.ContainsKey(id))
                {
                    missing.Add(id);
                }
            }

            if (missing.Count > 0)
            {
                var fetched = await _logs.GetRangeForHabitsAsync(missing, _windowStart, _windowEnd, ct);
                foreach (var id in missing)
                {
                    _byHabit[id] = fetched.TryGetValue(id, out var list) ? [.. list] : [];
                }
            }

            var result = new Dictionary<Guid, IReadOnlyList<DayLog>>(uniqueIds.Count);
            foreach (var id in uniqueIds)
            {
                result[id] = _byHabit.TryGetValue(id, out var cached) ? cached.ToList() : [];
            }

            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<DayLog>> GetForHabitAsync(
        Guid habitId,
        DateOnly today,
        CancellationToken ct = default)
    {
        var map = await GetForHabitsAsync([habitId], today, ct);
        return map.TryGetValue(habitId, out var list) ? list : [];
    }

    /// <summary>Cập nhật vi sai một bản ghi vào bộ đệm nếu thói quen đang được cache.</summary>
    public void UpsertLocal(DayLog log)
    {
        ArgumentNullException.ThrowIfNull(log);
        if (_disposed)
        {
            return;
        }

        _gate.Wait();
        try
        {
            if (_windowEnd == default || log.Day < _windowStart || log.Day > _windowEnd)
            {
                return;
            }

            if (!_byHabit.TryGetValue(log.HabitId, out var list))
            {
                return;
            }

            var index = list.FindIndex(l => l.Day == log.Day);
            if (index >= 0)
            {
                list[index] = log;
            }
            else
            {
                list.Add(log);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Xóa vi sai một bản ghi khỏi bộ đệm nếu thói quen đang được cache.</summary>
    public void RemoveLocal(Guid habitId, DateOnly day)
    {
        if (_disposed)
        {
            return;
        }

        _gate.Wait();
        try
        {
            if (_byHabit.TryGetValue(habitId, out var list))
            {
                list.RemoveAll(l => l.Day == day);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Hủy hiệu lực toàn bộ cache hoặc chỉ một thói quen.</summary>
    public void Invalidate(Guid? habitId = null)
    {
        if (_disposed)
        {
            return;
        }

        _gate.Wait();
        try
        {
            if (habitId is { } id)
            {
                _byHabit.Remove(id);
            }
            else
            {
                _byHabit.Clear();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private void EnsureWindowLocked(DateOnly today)
    {
        if (_windowEnd == today)
        {
            return;
        }

        _windowEnd = today;
        _windowStart = today.AddDays(-(_windowDays - 1));
        _byHabit.Clear();
    }

    private void OnDataChanged(object? sender, DataChange change)
    {
        if (_disposed)
        {
            return;
        }

        if (change.Entity == DataEntity.DayLog)
        {
            var key = change.Key ?? string.Empty;
            var sep = key.IndexOf('|');
            var habitPart = sep > 0 ? key[..sep] : key;
            if (Guid.TryParse(habitPart, out var habitId))
            {
                Invalidate(habitId);
                return;
            }

            Invalidate();
            return;
        }

        if (change.Entity is DataEntity.Habit or DataEntity.Everything)
        {
            Invalidate();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_bus is not null)
        {
            _bus.Changed -= OnDataChanged;
        }

        _gate.Dispose();
    }
}
