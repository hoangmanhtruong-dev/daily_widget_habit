namespace HabitGrid.Core.Domain.Substeps;

/// <summary>Một bước con (checklist item) nằm trong thói quen.</summary>
public sealed record HabitSubstep(Guid Id, string Title, int SortOrder = 0);

/// <summary>Tiến độ hoàn thành các bước con trong một ngày.</summary>
public sealed record SubstepProgress(
    int CompletedCount,
    int TotalCount,
    double Ratio,
    bool IsAllCompleted,
    DayStatus SuggestedStatus);

/// <summary>Quy tắc checklist bước con: Free tối đa 3 bước/thói quen, Pro không giới hạn; tự động tính tỷ lệ hoàn thành.</summary>
public static class HabitSubstepRules
{
    public const int FreeMaxPerHabit = FreeEntitlements.FreeMaxSubstepsPerHabit;
    public const int MaxTitleLength = 80;

    public static int MaxAllowed(bool isPlus) => isPlus ? int.MaxValue : FreeMaxPerHabit;

    public static int MaxAllowed(IEntitlements entitlements)
    {
        ArgumentNullException.ThrowIfNull(entitlements);
        return entitlements.MaxSubstepsPerHabit;
    }

    public static bool CanAdd(int currentCount, IEntitlements entitlements)
    {
        ArgumentNullException.ThrowIfNull(entitlements);
        return currentCount >= 0 && currentCount < entitlements.MaxSubstepsPerHabit;
    }

    public static bool CanAdd(int currentCount, bool isPlus) =>
        currentCount >= 0 && currentCount < MaxAllowed(isPlus);

    public static bool IsValidTitle(string? title) =>
        !string.IsNullOrWhiteSpace(title) && title.Trim().Length <= MaxTitleLength;

    public static SubstepProgress EvaluateProgress(
        IReadOnlyList<HabitSubstep> substeps,
        IReadOnlyCollection<Guid>? completedIds)
    {
        ArgumentNullException.ThrowIfNull(substeps);

        if (substeps.Count == 0)
        {
            return new SubstepProgress(0, 0, 0.0, false, DayStatus.None);
        }

        var validIds = substeps.Select(s => s.Id).ToHashSet();
        var completed = completedIds is null
            ? 0
            : completedIds.Where(validIds.Contains).Distinct().Count();

        var total = substeps.Count;
        var ratio = completed / (double)total;
        var isAll = completed == total;
        var suggested = isAll
            ? DayStatus.Done
            : completed * 2 >= total
                ? DayStatus.Partial
                : DayStatus.None;

        return new SubstepProgress(completed, total, ratio, isAll, suggested);
    }

    public static IReadOnlyList<Guid> ToggleSubstep(
        IReadOnlyList<HabitSubstep> substeps,
        IReadOnlyCollection<Guid>? currentCompletedIds,
        Guid substepId)
    {
        ArgumentNullException.ThrowIfNull(substeps);

        var validIds = substeps.Select(s => s.Id).ToHashSet();
        var result = currentCompletedIds is null
            ? []
            : currentCompletedIds.Where(validIds.Contains).Distinct().ToList();

        if (!validIds.Contains(substepId))
        {
            return result;
        }

        if (!result.Remove(substepId))
        {
            result.Add(substepId);
        }

        return result;
    }
}
