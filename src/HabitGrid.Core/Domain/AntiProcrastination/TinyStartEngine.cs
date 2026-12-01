namespace HabitGrid.Core.Domain.AntiProcrastination;

/// <summary>Common friction blockers that trigger procrastination before starting a habit or task.</summary>
public enum ProcrastinationBlocker
{
    Overwhelmed = 0,
    TooTired = 1,
    UnclearFirstStep = 2,
    Perfectionism = 3,
    Distracted = 4
}

/// <summary>Calm cognitive reframe and micro-step suggestions for a <see cref="ProcrastinationBlocker"/>.</summary>
public sealed record TinyStartPrompt(
    ProcrastinationBlocker Blocker,
    string BlockerKey,
    string ReframeKey,
    string ReframeMessage,
    IReadOnlyList<string> SuggestedMicroSteps)
{
    public string DefaultMicroStep => SuggestedMicroSteps.Count > 0
        ? SuggestedMicroSteps[0]
        : "Spend just 2 minutes getting started";
}

/// <summary>A concrete 2-minute anti-procrastination starter plan ready for a focus timer.</summary>
public sealed record TinyStartPlan(
    Guid? HabitId,
    string Title,
    ProcrastinationBlocker Blocker,
    string MicroStep,
    int DurationSeconds = TinyStartEngine.DefaultDurationSeconds);

/// <summary>
/// Pure anti-procrastination engine (inspired by calm CBT micro-start workflows):
/// turns inertia into a low-friction 2-minute tiny start.
/// </summary>
public static class TinyStartEngine
{
    public const int DefaultDurationSeconds = 120;
    public const int MinDurationSeconds = 30;
    public const int MaxDurationSeconds = 600;

    private static readonly IReadOnlyDictionary<ProcrastinationBlocker, TinyStartPrompt> Prompts =
        new Dictionary<ProcrastinationBlocker, TinyStartPrompt>
        {
            [ProcrastinationBlocker.Overwhelmed] = new(
                ProcrastinationBlocker.Overwhelmed,
                "tinystart.blocker.overwhelmed",
                "tinystart.reframe.overwhelmed",
                "You do not need to finish the whole thing right now—just shrink the horizon to the next 2 minutes.",
                [
                    "Open the workspace and complete just 1 tiny action",
                    "Write down only the very first bullet point",
                    "Open the editor and write 3 lines"
                ]),
            [ProcrastinationBlocker.TooTired] = new(
                ProcrastinationBlocker.TooTired,
                "tinystart.blocker.tired",
                "tinystart.reframe.tired",
                "Low energy does not require all-or-nothing effort; a gentle 2-minute motion keeps the habit alive.",
                [
                    "Put on running shoes only",
                    "Drink one glass of water and stretch for 2 minutes",
                    "Do the easiest 2-minute version, then decide whether to stop"
                ]),
            [ProcrastinationBlocker.UnclearFirstStep] = new(
                ProcrastinationBlocker.UnclearFirstStep,
                "tinystart.blocker.unclear",
                "tinystart.reframe.unclear",
                "Clarity comes after motion. Spend 2 minutes exploring or naming the very first physical step.",
                [
                    "Open the file or app and list 2 possible next actions",
                    "Read just the first paragraph or issue description",
                    "Write a rough 1-line goal for the next 2 minutes"
                ]),
            [ProcrastinationBlocker.Perfectionism] = new(
                ProcrastinationBlocker.Perfectionism,
                "tinystart.blocker.perfectionism",
                "tinystart.reframe.perfectionism",
                "First drafts are meant to be messy. Give yourself permission to create an imperfect 2-minute start.",
                [
                    "Open the editor and write 3 lines without editing",
                    "Create an ugly draft and promise not to polish yet",
                    "Start a 2-minute rough pass with zero quality expectations"
                ]),
            [ProcrastinationBlocker.Distracted] = new(
                ProcrastinationBlocker.Distracted,
                "tinystart.blocker.distracted",
                "tinystart.reframe.distracted",
                "Attention settles once you anchor to one small window. Commit to 2 minutes before checking anything else.",
                [
                    "Close extra tabs and focus on one window for 2 minutes",
                    "Silence notifications and read just the current step",
                    "Do 2 minutes now, then take a conscious break"
                ])
        };

    public static TinyStartPrompt GetPromptFor(ProcrastinationBlocker blocker) =>
        Prompts.TryGetValue(blocker, out var prompt)
            ? prompt
            : Prompts[ProcrastinationBlocker.Overwhelmed];

    public static IReadOnlyList<TinyStartPrompt> GetAllPrompts() =>
        Enum.GetValues<ProcrastinationBlocker>()
            .Select(GetPromptFor)
            .ToList();

    public static TinyStartPlan CreatePlan(
        string title,
        ProcrastinationBlocker blocker,
        string? microStep = null,
        Guid? habitId = null,
        int durationSeconds = DefaultDurationSeconds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        var prompt = GetPromptFor(blocker);
        var resolvedStep = string.IsNullOrWhiteSpace(microStep)
            ? prompt.DefaultMicroStep
            : microStep.Trim();

        var resolvedDuration = durationSeconds <= 0
            ? DefaultDurationSeconds
            : Math.Clamp(durationSeconds, MinDurationSeconds, MaxDurationSeconds);

        return new TinyStartPlan(
            HabitId: habitId,
            Title: title.Trim(),
            Blocker: blocker,
            MicroStep: resolvedStep,
            DurationSeconds: resolvedDuration);
    }
}
