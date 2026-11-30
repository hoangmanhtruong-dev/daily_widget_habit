using FluentAssertions;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Focus;
using HabitGrid.Core.Domain.Goals;
using HabitGrid.Core.Domain.ImportExport;
using HabitGrid.Core.Domain.Journal;
using HabitGrid.Core.Domain.Planner;
using Xunit;
using static HabitGrid.Core.Tests.Domain.DomainTestData;

namespace HabitGrid.Core.Tests.V6;

public class ImportExportTests
{
    [Fact]
    public void ExternalImporter_ParsesLoopHabitsAndCheckmarksCsv()
    {
        const string habitsCsv = """
            Position,Name,Question,Description,NumRepetitions,Interval,Color
            1,Meditate,Did you meditate today?,"10 mins quiet breath",1,1,#10B981
            2,Read Books,Did you read?,20 pages,5,7,#F59E0B
            """;

        const string checkmarksCsv = """
            Date,Meditate,Read Books
            2026-11-20,2,2
            2026-11-21,2,3
            2026-11-22,0,2
            """;

        ExternalHabitImporter.DetectFormat(habitsCsv).Should().Be(ImportSourceFormat.LoopHabitsCsv);
        ExternalHabitImporter.DetectFormat(checkmarksCsv).Should().Be(ImportSourceFormat.LoopCheckmarksCsv);

        var imported = ExternalHabitImporter.ImportLoopHabitsAndCheckmarks(habitsCsv, checkmarksCsv, new DateOnly(2026, 11, 25));

        imported.Habits.Should().HaveCount(2);
        imported.Habits[0].Name.Should().Be("Meditate");
        imported.Habits[0].Description.Should().Be("10 mins quiet breath");
        imported.Habits[0].ColorHue.Should().Be("#10B981");
        imported.Habits[0].StartDate.Should().Be(new DateOnly(2026, 11, 20));
        imported.Habits[1].Frequency.Should().BeOfType<HabitFrequency.TimesPerWeek>();

        imported.Logs.Should().HaveCount(5);
        imported.Logs.Count(l => l.Status == DayStatus.Done).Should().Be(4);
        imported.Logs.Count(l => l.Status == DayStatus.Skipped).Should().Be(1);
    }

    [Fact]
    public void ExternalImporter_ParsesTodoistCsv()
    {
        const string todoistCsv = """
            TYPE,CONTENT,DESCRIPTION,PRIORITY,INDENT,AUTHOR,RESPONSIBLE,DATE
            task,"Morning Mobility","10 min stretch",1,1,me,,2026-11-15
            note,"Ignore this note","",4,1,me,,
            task,"Drink 2L Water","",2,1,me,,2026-11-16
            """;

        var imported = ExternalHabitImporter.ImportFromCsv(todoistCsv, Today);

        imported.Format.Should().Be(ImportSourceFormat.TodoistCsv);
        imported.Habits.Should().HaveCount(2);
        imported.Habits.Select(h => h.Name).Should().Equal("Morning Mobility", "Drink 2L Water");
        imported.Habits[0].StartDate.Should().Be(new DateOnly(2026, 11, 15));
    }

    [Fact]
    public void ExternalImporter_ParsesTickTickAndGenericCsv()
    {
        const string tickTickCsv = """
            Folder Name,List Name,Title,Content,Start Date
            Personal,Daily,"Review Goals","Check Q4 milestones",2026-11-10
            """;

        var tick = ExternalHabitImporter.ImportFromCsv(tickTickCsv, Today);
        tick.Format.Should().Be(ImportSourceFormat.TickTickCsv);
        tick.Habits.Should().ContainSingle().Which.Name.Should().Be("Review Goals");

        const string genericCsv = """
            Name,Date,Status,Value,Target,Unit,Note
            Drink Water,2026-11-25,Done,8,8,glasses,"Felt energized"
            Drink Water,2026-11-26,Partial,4,8,glasses,"Busy day"
            """;

        var generic = ExternalHabitImporter.ImportFromCsv(genericCsv, Today);
        generic.Format.Should().Be(ImportSourceFormat.GenericCsv);
        generic.Habits.Should().ContainSingle();
        generic.Habits[0].Kind.Should().Be(HabitKind.Count);
        generic.Habits[0].Target.Value.Should().Be(8);
        generic.Logs.Should().HaveCount(2);
        generic.Logs[0].Status.Should().Be(DayStatus.Done);
        generic.Logs[1].Status.Should().Be(DayStatus.Partial);
        generic.Logs[1].Note.Should().Be("Busy day");
    }

    [Fact]
    public void ObsidianExporter_RendersDailyNoteWithYamlFrontmatterChecklistFocusAndJournal()
    {
        var h1 = NewHabit(start: Today.AddDays(-10));
        h1.Name = "Deep Work";
        h1.Kind = HabitKind.Duration;
        h1.Target = new HabitTarget(90, "min");

        var h2 = NewHabit(start: Today.AddDays(-10));
        h2.Name = "Evening Walk";

        var logs = new List<DayLog>
        {
            new() { HabitId = h1.Id, Day = Today, Value = 90, Status = DayStatus.Done, Note = "Shipped Core v6" }
        };

        var focusTime = Today.ToDateTime(new TimeOnly(10, 0), DateTimeKind.Local).ToUniversalTime();
        var focus = new List<FocusRecord>
        {
            new(Guid.NewGuid(), h1.Id, focusTime.AddMinutes(-50), focusTime, 50, FocusMode.Flowmodoro)
        };

        var journal = new JournalEntry(Today, "Great flow state today.", Mood: 5, DateTime.UtcNow);
        var ritual = new DailyRitualRecord(Today, HighlightText: "Complete Wave 1 Core", WinNote: "Zero warnings!", EnergyRating: 4);

        var md = ObsidianMarkdownExporter.RenderDailyNote(new DailyExportContext(
            Today,
            [h1, h2],
            logs,
            focus,
            journal,
            ritual,
            AverageHabitStrength: 84.5));

        ObsidianMarkdownExporter.DailyNoteFileName(Today).Should().Be($"{Today:yyyy-MM-dd}.md");
        md.Should().StartWith("---");
        md.Should().Contain($"date: {Today:yyyy-MM-dd}");
        md.Should().Contain("habits_done: 1");
        md.Should().Contain("habits_total: 2");
        md.Should().Contain("focus_minutes: 50");
        md.Should().Contain("mood: 5");
        md.Should().Contain("habit_strength: 84.5");
        md.Should().Contain("- [x] Deep Work (90/90 min) — Shipped Core v6");
        md.Should().Contain("- [ ] Evening Walk");
        md.Should().Contain("Flowmodoro: 50 min — Deep Work");
        md.Should().Contain("Complete Wave 1 Core");
        md.Should().Contain("Great flow state today.");
    }

    [Fact]
    public void ObsidianExporter_RendersGoalsAndHabitsIndex()
    {
        var goalId = Guid.NewGuid();
        var goal = new LifeGoal
        {
            Id = goalId,
            Title = "Build HabitGrid 6.0",
            Horizon = GoalHorizon.Quarter,
            Milestones =
            [
                new GoalMilestone(Guid.NewGuid(), goalId, "Core Engine", IsDone: true),
                new GoalMilestone(Guid.NewGuid(), goalId, "UI Studio", IsDone: false)
            ]
        };

        var habit = NewHabit(start: Today.AddDays(-14));
        habit.Name = "Ship Daily";
        habit.GoalId = goalId;
        var logsByHabit = new Dictionary<Guid, IReadOnlyList<DayLog>>
        {
            [habit.Id] = DoneRange(habit, Today.AddDays(-14), Today).ToList()
        };

        var indexMd = ObsidianMarkdownExporter.RenderGoalsAndHabitsIndex([goal], [habit], logsByHabit, Today);

        ObsidianMarkdownExporter.IndexFileName.Should().Be("Goals & Habits Index.md");
        indexMd.Should().Contain("# Goals & Habits Index");
        indexMd.Should().Contain("Build HabitGrid 6.0");
        indexMd.Should().Contain("| Ship Daily |");
        indexMd.Should().Contain("1/2");
    }
}
