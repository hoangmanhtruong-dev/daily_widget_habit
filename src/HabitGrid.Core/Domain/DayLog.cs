namespace HabitGrid.Core.Domain;

/// <summary>Ghi nhận của một thói quen trong một ngày logic (thay Entry v1). Khóa (HabitId, Day).</summary>
public sealed record DayLog
{
    public const int MaxNoteLength = 500;

    public Guid HabitId { get; init; }

    public DateOnly Day { get; init; }

    /// <summary>Boolean 0/1; Count số lần; Duration số phút; Quit số lần lỡ; Dual số lần tích cực (+).</summary>
    public int Value { get; init; }

    /// <summary>Số lần tiêu cực (−) trong ngày cho thói quen Dual (cho phép &gt; 0 ngay cả khi Value == 0).</summary>
    public int NegativeValue { get; init; }

    /// <summary>Danh sách Id các bước con (Substeps) đã tick hoàn thành trong ngày.</summary>
    public IReadOnlyList<Guid>? CompletedSubstepIds { get; init; }

    public DayStatus Status { get; init; }

    public string? Note { get; init; }

    /// <summary>Mood 1–5.</summary>
    public int? Mood { get; init; }

    /// <summary>Thời điểm check gần nhất (UTC), dùng cho thống kê theo giờ.</summary>
    public DateTime? CheckedAt { get; init; }

    public DateTime UpdatedAt { get; init; } = DateTime.UtcNow;

    public Hlc Version { get; init; }
}
