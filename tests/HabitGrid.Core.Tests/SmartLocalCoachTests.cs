using FluentAssertions;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Focus;
using HabitGrid.Core.Domain.Insights;

namespace HabitGrid.Core.Tests;

public sealed class SmartLocalCoachTests
{
    [Fact]
    public void DetectsTimeDrift_WhenAvgCheckInDriftsOver90Minutes()
    {
        var today = new DateOnly(2026, 11, 20);
        var habit = new Habit
        {
            Name = "Stretch",
            Kind = HabitKind.Boolean,
            StartDate = today.AddDays(-20),
            Reminders = [new Reminder(new TimeOnly(7, 0))]
        };

        // User consistently checks in around 10:00 (180 min drift > 90 min) for 7 days.
        var logs = Enumerable.Range(0, 7)
            .Select(i =>
            {
                var day = today.AddDays(-i);
                return new DayLog
                {
                    HabitId = habit.Id,
                    Day = day,
                    Value = 1,
                    Status = DayStatus.Done,
                    CheckedAt = day.ToDateTime(new TimeOnly(10, 0), DateTimeKind.Local)
                };
            })
            .ToList();

        var recs = SmartLocalCoach.Analyze([habit], logs, today);

        var drift = recs.SingleOrDefault(r => r.Kind == CoachRecommendationKind.TimeDrift);
        drift.Should().NotBeNull();
        drift!.HabitId.Should().Be(habit.Id);
        drift.SuggestedReminderTime.Should().Be(new TimeOnly(10, 0));
    }

    [Fact]
    public void DetectsBurnoutShield_WhenCompletionUnder30PercentOver10ScheduledDays()
    {
        var today = new DateOnly(2026, 11, 20);
        var habit = new Habit
        {
            Name = "Read",
            Kind = HabitKind.Count,
            Target = new HabitTarget(20, "pages"),
            StartDate = today.AddDays(-15)
        };

        // Only 2 of last 10 scheduled days Done (20% < 30%)
        var logs = new List<DayLog>
        {
            new() { HabitId = habit.Id, Day = today.AddDays(-2), Value = 20, Status = DayStatus.Done },
            new() { HabitId = habit.Id, Day = today.AddDays(-8), Value = 20, Status = DayStatus.Done }
        };

        var recs = SmartLocalCoach.Analyze([habit], logs, today);

        var burnout = recs.SingleOrDefault(r => r.Kind == CoachRecommendationKind.BurnoutShield);
        burnout.Should().NotBeNull();
        burnout!.Severity.Should().Be(CoachSeverity.Warning);
        burnout.SuggestedTargetValue.Should().Be(10); // 50% of 20
    }

    [Fact]
    public void DetectsMoodAndFocusLiftCorrelations()
    {
        var today = new DateOnly(2026, 11, 25);
        var habit = new Habit
        {
            Name = "Morning Walk",
            Kind = HabitKind.Boolean,
            StartDate = today.AddDays(-20)
        };

        var logs = new List<DayLog>();
        var moods = new Dictionary<DateOnly, int>();
        var focus = new List<FocusRecord>();

        for (var i = 1; i <= 14; i++)
        {
            var day = today.AddDays(-i);
            var isDone = i % 2 == 0; // 7 done, 7 missed
            if (isDone)
            {
                logs.Add(new DayLog { HabitId = habit.Id, Day = day, Value = 1, Status = DayStatus.Done });
                moods[day] = 5;
                focus.Add(new FocusRecord(Guid.NewGuid(), habit.Id, day.ToDateTime(new TimeOnly(9, 0)), day.ToDateTime(new TimeOnly(10, 0)), 60, FocusMode.Pomodoro));
            }
            else
            {
                moods[day] = 3;
                focus.Add(new FocusRecord(Guid.NewGuid(), habit.Id, day.ToDateTime(new TimeOnly(9, 0)), day.ToDateTime(new TimeOnly(9, 20)), 20, FocusMode.Pomodoro));
            }
        }

        var recs = SmartLocalCoach.Analyze([habit], logs, today, focusRecords: focus, dayMoods: moods);

        var moodLift = recs.SingleOrDefault(r => r.Kind == CoachRecommendationKind.MoodLift);
        moodLift.Should().NotBeNull();
        moodLift!.LiftPercent.Should().BeGreaterThan(50);

        var focusLift = recs.SingleOrDefault(r => r.Kind == CoachRecommendationKind.FocusLift);
        focusLift.Should().NotBeNull();
        focusLift!.LiftPercent.Should().BeGreaterThan(100);
    }
}
