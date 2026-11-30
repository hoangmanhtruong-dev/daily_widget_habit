using System.Globalization;
using System.Text;

namespace HabitGrid.Core.Domain.ImportExport;

/// <summary>Định dạng nguồn dữ liệu CSV được tự động nhận diện.</summary>
public enum ImportSourceFormat
{
    Unknown = 0,
    GenericCsv = 1,
    LoopHabitsCsv = 2,
    LoopCheckmarksCsv = 3,
    TodoistCsv = 4,
    TickTickCsv = 5
}

/// <summary>Kết quả phân tích tệp CSV bên ngoài thành danh sách <see cref="Habit"/> và <see cref="DayLog"/>.</summary>
public sealed record ImportedHabitSet(
    ImportSourceFormat Format,
    IReadOnlyList<Habit> Habits,
    IReadOnlyList<DayLog> Logs,
    IReadOnlyList<string> Warnings);

/// <summary>
/// Bộ nhập dữ liệu thuần, an toàn bộ nhớ từ Loop Habit Tracker (<c>Habits.csv</c> / <c>Checkmarks.csv</c>),
/// Todoist CSV, TickTick CSV, và CSV chuẩn.
/// </summary>
public static class ExternalHabitImporter
{
    public const int MaxCsvCharacters = 10 * 1024 * 1024; // 10 MB safety cap
    public const int MaxRows = 50_000;

    private static readonly string[] DefaultPalette =
    [
        "#10B981", "#0EA5E9", "#6366F1", "#F59E0B", "#EC4899", "#14B8A6", "#8B5CF6", "#22C55E"
    ];

    /// <summary>Tự nhận diện định dạng CSV dựa trên dòng tiêu đề.</summary>
    public static ImportSourceFormat DetectFormat(string? csvContent)
    {
        if (string.IsNullOrWhiteSpace(csvContent))
        {
            return ImportSourceFormat.Unknown;
        }

        var rows = ParseCsv(csvContent, maxRows: 2);
        if (rows.Count == 0 || rows[0].Count == 0)
        {
            return ImportSourceFormat.Unknown;
        }

        var headers = rows[0].Select(NormalizeHeader).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Loop Habit Tracker Habits.csv: Position,Name,Question,Description,NumRepetitions,Interval,Color
        if (headers.Contains("position") && headers.Contains("name") &&
            (headers.Contains("question") || headers.Contains("numrepetitions") || headers.Contains("interval")))
        {
            return ImportSourceFormat.LoopHabitsCsv;
        }

        // Loop Habit Tracker Checkmarks.csv: Date,<Habit1>,<Habit2>,...
        if (rows[0].Count >= 2 && string.Equals(NormalizeHeader(rows[0][0]), "date", StringComparison.OrdinalIgnoreCase) &&
            !headers.Contains("habit") && !headers.Contains("name") && !headers.Contains("status") && !headers.Contains("value"))
        {
            return ImportSourceFormat.LoopCheckmarksCsv;
        }

        // Todoist CSV: TYPE,CONTENT,DESCRIPTION,PRIORITY,INDENT,AUTHOR,RESPONSIBLE,DATE,...
        if (headers.Contains("type") && headers.Contains("content"))
        {
            return ImportSourceFormat.TodoistCsv;
        }

        // TickTick CSV: Folder Name,List Name,Title,Kind,Tags,Content,Is Check list,Start Date,Due Date,...
        if (headers.Contains("title") && (headers.Contains("folder name") || headers.Contains("list name") || headers.Contains("task id")))
        {
            return ImportSourceFormat.TickTickCsv;
        }

        // Generic CSV: Name or Habit column
        if (headers.Contains("name") || headers.Contains("habit") || headers.Contains("title"))
        {
            return ImportSourceFormat.GenericCsv;
        }

        return ImportSourceFormat.Unknown;
    }

    /// <summary>Phân tích một tệp CSV bất kỳ (tự động nhận diện Loop, Todoist, TickTick, hoặc Generic).</summary>
    public static ImportedHabitSet ImportFromCsv(string? csvContent, DateOnly? fallbackStartDate = null)
    {
        if (string.IsNullOrWhiteSpace(csvContent))
        {
            return new ImportedHabitSet(ImportSourceFormat.Unknown, [], [], ["CSV content is empty."]);
        }

        if (csvContent.Length > MaxCsvCharacters)
        {
            return new ImportedHabitSet(
                ImportSourceFormat.Unknown,
                [],
                [],
                [$"CSV exceeds maximum supported size ({MaxCsvCharacters / (1024 * 1024)} MB)."]);
        }

        var format = DetectFormat(csvContent);
        var startDate = fallbackStartDate ?? DateOnly.FromDateTime(DateTime.Now);
        var rows = ParseCsv(csvContent, MaxRows);

        return format switch
        {
            ImportSourceFormat.LoopHabitsCsv => ParseLoopHabits(rows, startDate),
            ImportSourceFormat.LoopCheckmarksCsv => ParseLoopCheckmarks(rows, startDate, existingHabits: null),
            ImportSourceFormat.TodoistCsv => ParseTodoist(rows, startDate),
            ImportSourceFormat.TickTickCsv => ParseTickTick(rows, startDate),
            ImportSourceFormat.GenericCsv => ParseGeneric(rows, startDate),
            _ => new ImportedHabitSet(ImportSourceFormat.Unknown, [], [], ["Unrecognized CSV header format."])
        };
    }

    /// <summary>
    /// Kết hợp đồng thời <c>Habits.csv</c> và <c>Checkmarks.csv</c> xuất từ Loop Habit Tracker
    /// để giữ nguyên mô tả, màu sắc, mục tiêu và toàn bộ lịch sử check-in từng ngày.
    /// </summary>
    public static ImportedHabitSet ImportLoopHabitsAndCheckmarks(
        string? habitsCsv,
        string? checkmarksCsv,
        DateOnly? fallbackStartDate = null)
    {
        var startDate = fallbackStartDate ?? DateOnly.FromDateTime(DateTime.Now);
        var warnings = new List<string>();
        var habits = new List<Habit>();

        if (!string.IsNullOrWhiteSpace(habitsCsv))
        {
            var parsedHabits = ParseLoopHabits(ParseCsv(habitsCsv, MaxRows), startDate);
            habits.AddRange(parsedHabits.Habits);
            warnings.AddRange(parsedHabits.Warnings);
        }

        if (string.IsNullOrWhiteSpace(checkmarksCsv))
        {
            return new ImportedHabitSet(ImportSourceFormat.LoopHabitsCsv, habits, [], warnings);
        }

        var merged = ParseLoopCheckmarks(ParseCsv(checkmarksCsv, MaxRows), startDate, habits);
        warnings.AddRange(merged.Warnings);

        return new ImportedHabitSet(ImportSourceFormat.LoopCheckmarksCsv, merged.Habits, merged.Logs, warnings);
    }

    private static ImportedHabitSet ParseLoopHabits(IReadOnlyList<IReadOnlyList<string>> rows, DateOnly startDate)
    {
        var warnings = new List<string>();
        if (rows.Count <= 1)
        {
            return new ImportedHabitSet(ImportSourceFormat.LoopHabitsCsv, [], [], warnings);
        }

        var map = HeaderIndex(rows[0]);
        var habits = new List<Habit>();

        for (var r = 1; r < rows.Count; r++)
        {
            var row = rows[r];
            var name = Cell(row, map, "name");
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var description = FirstNonEmpty(Cell(row, map, "description"), Cell(row, map, "question"));
            var color = NormalizeColor(Cell(row, map, "color"), habits.Count);
            var numReps = ParseInt(Cell(row, map, "numrepetitions"));
            var interval = ParseInt(Cell(row, map, "interval"));
            var targetVal = ParseInt(Cell(row, map, "targetvalue"));
            var unit = Cell(row, map, "unit");

            var kind = targetVal is > 1 ? HabitKind.Count : HabitKind.Boolean;
            var frequency = BuildLoopFrequency(numReps, interval, startDate);

            habits.Add(new Habit
            {
                Id = Guid.CreateVersion7(),
                Name = name.Trim(),
                Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
                ColorHue = color,
                Kind = kind,
                Target = new HabitTarget(kind == HabitKind.Count ? targetVal!.Value : 1, string.IsNullOrWhiteSpace(unit) ? null : unit.Trim()),
                Frequency = frequency,
                StartDate = startDate
            });
        }

        return new ImportedHabitSet(ImportSourceFormat.LoopHabitsCsv, habits, [], warnings);
    }

    private static ImportedHabitSet ParseLoopCheckmarks(
        IReadOnlyList<IReadOnlyList<string>> rows,
        DateOnly fallbackStartDate,
        List<Habit>? existingHabits)
    {
        var warnings = new List<string>();
        if (rows.Count == 0 || rows[0].Count < 2)
        {
            return new ImportedHabitSet(ImportSourceFormat.LoopCheckmarksCsv, existingHabits ?? [], [], ["Checkmarks CSV has no habit columns."]);
        }

        var habits = existingHabits is not null ? new List<Habit>(existingHabits) : new List<Habit>();
        var byName = habits.ToDictionary(h => h.Name, StringComparer.OrdinalIgnoreCase);

        var header = rows[0];
        var columnHabits = new Habit?[header.Count];

        for (var c = 1; c < header.Count; c++)
        {
            var colName = header[c].Trim();
            if (string.IsNullOrWhiteSpace(colName))
            {
                continue;
            }

            if (!byName.TryGetValue(colName, out var habit))
            {
                habit = new Habit
                {
                    Id = Guid.CreateVersion7(),
                    Name = colName,
                    ColorHue = DefaultPalette[habits.Count % DefaultPalette.Length],
                    Kind = HabitKind.Boolean,
                    StartDate = fallbackStartDate
                };
                habits.Add(habit);
                byName[colName] = habit;
            }

            columnHabits[c] = habit;
        }

        var logs = new List<DayLog>();
        var earliestByHabit = new Dictionary<Guid, DateOnly>();

        for (var r = 1; r < rows.Count; r++)
        {
            var row = rows[r];
            if (row.Count == 0 || !TryParseDate(row[0], out var day))
            {
                continue;
            }

            for (var c = 1; c < Math.Min(row.Count, columnHabits.Length); c++)
            {
                var habit = columnHabits[c];
                if (habit is null)
                {
                    continue;
                }

                var raw = row[c].Trim();
                if (string.IsNullOrEmpty(raw))
                {
                    continue;
                }

                if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var code))
                {
                    continue;
                }

                // Loop Checkmarks.csv encoding:
                // 0 = NO / UNKNOWN, 1 = YES_AUTO, 2 = YES_MANUAL, 3 = SKIP
                // Values >= 1000 represent numerical habit values scaled by 1000.
                DayLog? log = null;
                if (code == 2 || code == 1)
                {
                    log = new DayLog
                    {
                        HabitId = habit.Id,
                        Day = day,
                        Value = habit.EffectiveTarget,
                        Status = DayStatus.Done
                    };
                }
                else if (code == 3)
                {
                    log = new DayLog
                    {
                        HabitId = habit.Id,
                        Day = day,
                        Value = 0,
                        Status = DayStatus.Skipped
                    };
                }
                else if (code >= 1000)
                {
                    var val = Math.Max(1, (int)Math.Round(code / 1000.0));
                    if (habit.Kind == HabitKind.Boolean)
                    {
                        habit.Kind = HabitKind.Count;
                        habit.Target = new HabitTarget(Math.Max(1, val), habit.Target.Unit);
                    }

                    log = new DayLog
                    {
                        HabitId = habit.Id,
                        Day = day,
                        Value = val,
                        Status = val >= habit.EffectiveTarget ? DayStatus.Done : DayStatus.Partial
                    };
                }

                if (log is not null)
                {
                    logs.Add(log);
                    if (!earliestByHabit.TryGetValue(habit.Id, out var minDay) || day < minDay)
                    {
                        earliestByHabit[habit.Id] = day;
                    }
                }
            }
        }

        foreach (var habit in habits)
        {
            if (earliestByHabit.TryGetValue(habit.Id, out var earliest) && earliest < habit.StartDate)
            {
                habit.StartDate = earliest;
            }
        }

        return new ImportedHabitSet(ImportSourceFormat.LoopCheckmarksCsv, habits, logs, warnings);
    }

    private static ImportedHabitSet ParseTodoist(IReadOnlyList<IReadOnlyList<string>> rows, DateOnly startDate)
    {
        var warnings = new List<string>();
        if (rows.Count <= 1)
        {
            return new ImportedHabitSet(ImportSourceFormat.TodoistCsv, [], [], warnings);
        }

        var map = HeaderIndex(rows[0]);
        var habits = new List<Habit>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var r = 1; r < rows.Count; r++)
        {
            var row = rows[r];
            var type = Cell(row, map, "type");
            if (!string.IsNullOrWhiteSpace(type) && !string.Equals(type.Trim(), "task", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var content = Cell(row, map, "content");
            if (string.IsNullOrWhiteSpace(content))
            {
                continue;
            }

            var name = content.Trim();
            if (!seen.Add(name))
            {
                continue;
            }

            var description = Cell(row, map, "description");
            var dateStr = Cell(row, map, "date");
            var habitStart = TryParseDate(dateStr, out var parsed) ? parsed : startDate;

            habits.Add(new Habit
            {
                Id = Guid.CreateVersion7(),
                Name = name,
                Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
                ColorHue = DefaultPalette[habits.Count % DefaultPalette.Length],
                Kind = HabitKind.Boolean,
                StartDate = habitStart
            });
        }

        return new ImportedHabitSet(ImportSourceFormat.TodoistCsv, habits, [], warnings);
    }

    private static ImportedHabitSet ParseTickTick(IReadOnlyList<IReadOnlyList<string>> rows, DateOnly startDate)
    {
        var warnings = new List<string>();
        if (rows.Count <= 1)
        {
            return new ImportedHabitSet(ImportSourceFormat.TickTickCsv, [], [], warnings);
        }

        var map = HeaderIndex(rows[0]);
        var habits = new List<Habit>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var r = 1; r < rows.Count; r++)
        {
            var row = rows[r];
            var title = Cell(row, map, "title");
            if (string.IsNullOrWhiteSpace(title))
            {
                continue;
            }

            var name = title.Trim();
            if (!seen.Add(name))
            {
                continue;
            }

            var content = Cell(row, map, "content");
            var startStr = FirstNonEmpty(Cell(row, map, "start date"), Cell(row, map, "due date"));
            var habitStart = TryParseDate(startStr, out var parsed) ? parsed : startDate;

            habits.Add(new Habit
            {
                Id = Guid.CreateVersion7(),
                Name = name,
                Description = string.IsNullOrWhiteSpace(content) ? null : content.Trim(),
                ColorHue = DefaultPalette[habits.Count % DefaultPalette.Length],
                Kind = HabitKind.Boolean,
                StartDate = habitStart
            });
        }

        return new ImportedHabitSet(ImportSourceFormat.TickTickCsv, habits, [], warnings);
    }

    private static ImportedHabitSet ParseGeneric(IReadOnlyList<IReadOnlyList<string>> rows, DateOnly startDate)
    {
        var warnings = new List<string>();
        if (rows.Count <= 1)
        {
            return new ImportedHabitSet(ImportSourceFormat.GenericCsv, [], [], warnings);
        }

        var map = HeaderIndex(rows[0]);
        var habits = new List<Habit>();
        var byName = new Dictionary<string, Habit>(StringComparer.OrdinalIgnoreCase);
        var logs = new List<DayLog>();

        for (var r = 1; r < rows.Count; r++)
        {
            var row = rows[r];
            var name = FirstNonEmpty(Cell(row, map, "name"), Cell(row, map, "habit"), Cell(row, map, "title"));
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            name = name.Trim();
            if (!byName.TryGetValue(name, out var habit))
            {
                var target = ParseInt(Cell(row, map, "target")) ?? 1;
                var unit = Cell(row, map, "unit");
                var color = NormalizeColor(Cell(row, map, "color"), habits.Count);
                var desc = Cell(row, map, "description");
                var kind = ParseKind(Cell(row, map, "kind"), target);

                habit = new Habit
                {
                    Id = Guid.CreateVersion7(),
                    Name = name,
                    Description = string.IsNullOrWhiteSpace(desc) ? null : desc.Trim(),
                    ColorHue = color,
                    Kind = kind,
                    Target = new HabitTarget(Math.Max(1, target), string.IsNullOrWhiteSpace(unit) ? null : unit.Trim()),
                    StartDate = startDate
                };
                habits.Add(habit);
                byName[name] = habit;
            }

            var dateCell = Cell(row, map, "date");
            if (TryParseDate(dateCell, out var day))
            {
                if (day < habit.StartDate)
                {
                    habit.StartDate = day;
                }

                var statusCell = Cell(row, map, "status");
                var valueCell = Cell(row, map, "value");
                var noteCell = Cell(row, map, "note");
                var (status, val) = ResolveGenericDayLog(habit, statusCell, valueCell);

                if (status != DayStatus.None)
                {
                    logs.Add(new DayLog
                    {
                        HabitId = habit.Id,
                        Day = day,
                        Value = val,
                        Status = status,
                        Note = string.IsNullOrWhiteSpace(noteCell) ? null : noteCell.Trim()
                    });
                }
            }
        }

        return new ImportedHabitSet(ImportSourceFormat.GenericCsv, habits, logs, warnings);
    }

    /// <summary>Bộ đọc CSV chuẩn RFC 4180 (hỗ trợ ngoặc kép, dấu phẩy trong chuỗi, escape <c>""</c>, BOM).</summary>
    internal static List<IReadOnlyList<string>> ParseCsv(string content, int maxRows = MaxRows)
    {
        var result = new List<IReadOnlyList<string>>();
        if (string.IsNullOrEmpty(content))
        {
            return result;
        }

        var span = content.AsSpan();
        var index = span.Length > 0 && span[0] == '\uFEFF' ? 1 : 0;
        var currentRow = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;

        while (index < span.Length && result.Count < maxRows)
        {
            var ch = span[index];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (index + 1 < span.Length && span[index + 1] == '"')
                    {
                        field.Append('"');
                        index += 2;
                    }
                    else
                    {
                        inQuotes = false;
                        index++;
                    }
                }
                else
                {
                    field.Append(ch);
                    index++;
                }
            }
            else
            {
                if (ch == '"' && field.Length == 0)
                {
                    inQuotes = true;
                    index++;
                }
                else if (ch == ',')
                {
                    currentRow.Add(field.ToString());
                    field.Clear();
                    index++;
                }
                else if (ch is '\r' or '\n')
                {
                    currentRow.Add(field.ToString());
                    field.Clear();
                    if (currentRow.Any(c => !string.IsNullOrWhiteSpace(c)))
                    {
                        result.Add(currentRow);
                    }

                    currentRow = new List<string>();
                    if (ch == '\r' && index + 1 < span.Length && span[index + 1] == '\n')
                    {
                        index += 2;
                    }
                    else
                    {
                        index++;
                    }
                }
                else
                {
                    field.Append(ch);
                    index++;
                }
            }
        }

        if ((field.Length > 0 || currentRow.Count > 0) && result.Count < maxRows)
        {
            currentRow.Add(field.ToString());
            if (currentRow.Any(c => !string.IsNullOrWhiteSpace(c)))
            {
                result.Add(currentRow);
            }
        }

        return result;
    }

    private static HabitFrequency BuildLoopFrequency(int? numReps, int? interval, DateOnly anchor)
    {
        if (numReps is > 0 && interval is > 0)
        {
            if (interval == 1)
            {
                return new HabitFrequency.Daily();
            }

            if (interval == 7 && numReps < 7)
            {
                return new HabitFrequency.TimesPerWeek(numReps.Value);
            }

            if (interval == 30 && numReps < 30)
            {
                return new HabitFrequency.TimesPerMonth(numReps.Value);
            }

            if (numReps == 1 && interval > 1)
            {
                return new HabitFrequency.EveryNDays(Math.Clamp(interval.Value, 2, 30), anchor);
            }
        }

        return new HabitFrequency.Daily();
    }

    private static (DayStatus Status, int Value) ResolveGenericDayLog(Habit habit, string? statusCell, string? valueCell)
    {
        var parsedVal = ParseInt(valueCell);
        if (!string.IsNullOrWhiteSpace(statusCell))
        {
            var s = statusCell.Trim().ToLowerInvariant();
            if (s is "done" or "yes" or "true" or "completed" or "1")
            {
                return (DayStatus.Done, parsedVal ?? habit.EffectiveTarget);
            }

            if (s is "skipped" or "skip")
            {
                return (DayStatus.Skipped, 0);
            }

            if (s is "frozen" or "freeze")
            {
                return (DayStatus.Frozen, 0);
            }

            if (s is "partial")
            {
                return (DayStatus.Partial, Math.Max(1, parsedVal ?? 1));
            }

            if (s is "failed" or "fail")
            {
                return (DayStatus.Failed, parsedVal ?? 1);
            }

            if (s is "none" or "no" or "false" or "0")
            {
                return (DayStatus.None, 0);
            }
        }

        if (parsedVal is > 0)
        {
            return parsedVal.Value >= habit.EffectiveTarget
                ? (DayStatus.Done, parsedVal.Value)
                : (DayStatus.Partial, parsedVal.Value);
        }

        return (DayStatus.None, 0);
    }

    private static HabitKind ParseKind(string? kindCell, int target)
    {
        if (!string.IsNullOrWhiteSpace(kindCell) && Enum.TryParse<HabitKind>(kindCell.Trim(), ignoreCase: true, out var kind))
        {
            return kind;
        }

        return target > 1 ? HabitKind.Count : HabitKind.Boolean;
    }

    private static Dictionary<string, int> HeaderIndex(IReadOnlyList<string> headerRow)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < headerRow.Count; i++)
        {
            var key = NormalizeHeader(headerRow[i]);
            if (!string.IsNullOrEmpty(key) && !map.ContainsKey(key))
            {
                map[key] = i;
            }
        }

        return map;
    }

    private static string NormalizeHeader(string raw) =>
        raw.Trim().Trim('\uFEFF');

    private static string? Cell(IReadOnlyList<string> row, Dictionary<string, int> map, string header) =>
        map.TryGetValue(header, out var idx) && idx < row.Count ? row[idx] : null;

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    private static int? ParseInt(string? raw) =>
        int.TryParse(raw?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static bool TryParseDate(string? raw, out DateOnly day)
    {
        day = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var trimmed = raw.Trim();
        if (DateOnly.TryParseExact(trimmed, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
        {
            return true;
        }

        if (trimmed.Length >= 10 && DateOnly.TryParseExact(trimmed[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
        {
            return true;
        }

        if (DateTime.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var dt))
        {
            day = DateOnly.FromDateTime(dt);
            return true;
        }

        return false;
    }

    private static string NormalizeColor(string? raw, int index)
    {
        if (!string.IsNullOrWhiteSpace(raw))
        {
            var c = raw.Trim();
            if (c.StartsWith('#') && c.Length == 7)
            {
                return c.ToUpperInvariant();
            }
        }

        return DefaultPalette[index % DefaultPalette.Length];
    }
}
