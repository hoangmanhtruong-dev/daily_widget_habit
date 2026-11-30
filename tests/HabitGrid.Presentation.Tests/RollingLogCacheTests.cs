using FluentAssertions;
using HabitGrid.Core.Domain;
using HabitGrid.Presentation.Services;

namespace HabitGrid.Presentation.Tests;

public sealed class RollingLogCacheTests
{
    private sealed class CountingDayLogRepository : IDayLogRepository
    {
        private readonly IDayLogRepository _inner;

        public CountingDayLogRepository(IDayLogRepository inner) => _inner = inner;

        public int BatchRangeCalls { get; private set; }

        public Task<DayLog?> GetAsync(Guid habitId, DateOnly day, CancellationToken ct = default) =>
            _inner.GetAsync(habitId, day, ct);

        public Task<IReadOnlyList<DayLog>> GetRangeAsync(Guid habitId, DateOnly from, DateOnly to, CancellationToken ct = default) =>
            _inner.GetRangeAsync(habitId, from, to, ct);

        public Task<IReadOnlyList<DayLog>> GetAllForHabitAsync(Guid habitId, CancellationToken ct = default) =>
            _inner.GetAllForHabitAsync(habitId, ct);

        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<DayLog>>> GetRangeForHabitsAsync(
            IReadOnlyCollection<Guid> habitIds,
            DateOnly from,
            DateOnly to,
            CancellationToken ct = default)
        {
            BatchRangeCalls++;
            return _inner.GetRangeForHabitsAsync(habitIds, from, to, ct);
        }

        public Task<IReadOnlyList<DayLog>> GetForDayAsync(DateOnly day, CancellationToken ct = default) =>
            _inner.GetForDayAsync(day, ct);

        public Task UpsertAsync(DayLog log, CancellationToken ct = default) =>
            _inner.UpsertAsync(log, ct);

        public Task DeleteAsync(Guid habitId, DateOnly day, CancellationToken ct = default) =>
            _inner.DeleteAsync(habitId, day, ct);

        public Task<DayLog?> UpdateAsync(Guid habitId, DateOnly day, Func<Habit, DayLog?, DayLog?> update, CancellationToken ct = default) =>
            _inner.UpdateAsync(habitId, day, update, ct);
    }

    [Fact]
    public async Task RepeatedReads_HitInMemoryCache_WithoutExtraDbQueries()
    {
        using var f = new AppFixture();
        var h1 = await f.AddAsync("A", startDaysAgo: 10);
        var h2 = await f.AddAsync("B", startDaysAgo: 10);
        await f.LogAsync(h1, AppFixture.Today, 1);
        await f.LogAsync(h2, AppFixture.Today.AddDays(-1), 1);

        var counting = new CountingDayLogRepository(f.Logs);
        using var cache = new RollingLogCache(counting, f.Bus);

        var first = await cache.GetForHabitsAsync([h1.Id, h2.Id], AppFixture.Today);
        var second = await cache.GetForHabitsAsync([h1.Id, h2.Id], AppFixture.Today);

        counting.BatchRangeCalls.Should().Be(1);
        first[h1.Id].Should().ContainSingle(l => l.Day == AppFixture.Today);
        second[h2.Id].Should().ContainSingle(l => l.Day == AppFixture.Today.AddDays(-1));
    }

    [Fact]
    public async Task DataChangeBus_InvalidatesOnlyAffectedHabit_AndReloadsFreshLog()
    {
        using var f = new AppFixture();
        var h1 = await f.AddAsync("A", startDaysAgo: 5);
        var h2 = await f.AddAsync("B", startDaysAgo: 5);

        var counting = new CountingDayLogRepository(f.Logs);
        using var cache = new RollingLogCache(counting, f.Bus);

        await cache.GetForHabitsAsync([h1.Id, h2.Id], AppFixture.Today);
        counting.BatchRangeCalls.Should().Be(1);

        // Ghi log mới cho h1 -> DayLogRepository phát sự kiện trên f.Bus -> chỉ h1 bị invalidate
        await f.LogAsync(h1, AppFixture.Today, 1);

        // Đọc riêng h2 vẫn trúng cache (không gọi DB)
        await cache.GetForHabitAsync(h2.Id, AppFixture.Today);
        counting.BatchRangeCalls.Should().Be(1);

        // Đọc h1 tải lại đúng dữ liệu mới
        var reloadedH1 = await cache.GetForHabitAsync(h1.Id, AppFixture.Today);
        counting.BatchRangeCalls.Should().Be(2);
        reloadedH1.Should().ContainSingle(l => l.Day == AppFixture.Today && l.Status == DayStatus.Done);
    }

    [Fact]
    public async Task DayRollover_ResetsCacheWindowCleanly()
    {
        using var f = new AppFixture();
        var h = await f.AddAsync("A", startDaysAgo: 5);

        var counting = new CountingDayLogRepository(f.Logs);
        using var cache = new RollingLogCache(counting, f.Bus);

        await cache.GetForHabitAsync(h.Id, AppFixture.Today);
        counting.BatchRangeCalls.Should().Be(1);

        await cache.GetForHabitAsync(h.Id, AppFixture.Today.AddDays(1));
        counting.BatchRangeCalls.Should().Be(2);
    }
}
