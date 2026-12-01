using HabitGrid.Core.Domain.Goals;
using HabitGrid.Core.Domain.Planner;

namespace HabitGrid.Core.Domain.Protocols;

/// <summary>Bản thiết kế mục tiêu cuộc đời đi kèm trong một ProtocolPack.</summary>
public sealed record GoalBlueprint(
    string Title,
    string Description,
    string Icon,
    string ColorHex,
    GoalHorizon Horizon,
    IReadOnlyList<string> Milestones);

/// <summary>Bản thiết kế thói quen đi kèm trong một ProtocolPack.</summary>
public sealed record HabitBlueprint(
    string Name,
    HabitIcon Icon,
    string ColorHex,
    HabitKind Kind = HabitKind.Boolean,
    int TargetValue = 1,
    string? Unit = null,
    TimeOfDay TimeOfDay = TimeOfDay.Anytime,
    int? DefaultDurationMinutes = null,
    string? Description = null);

/// <summary>Khung giờ Time-Block gợi ý đi kèm trong một ProtocolPack.</summary>
public sealed record RecommendedBlock(
    string Title,
    int StartMinute,
    int DurationMinutes,
    string ColorHex,
    int? HabitBlueprintIndex = null);

/// <summary>Một gói lộ trình 1-chạm (Protocol Marketplace).</summary>
public sealed record ProtocolPack(
    string Id,
    string Title,
    string Subtitle,
    string Category,
    int DurationDays,
    bool IsPro,
    string AccentHex,
    string Icon,
    GoalBlueprint Goal,
    IReadOnlyList<HabitBlueprint> Habits,
    IReadOnlyList<RecommendedBlock> RecommendedBlocks);

/// <summary>Kết quả khởi tạo một <see cref="ProtocolPack"/> thành dữ liệu thật trong ứng dụng.</summary>
public sealed record ProtocolInstantiation(
    LifeGoal Goal,
    IReadOnlyList<GoalMilestone> Milestones,
    IReadOnlyList<Habit> Habits,
    IReadOnlyList<TimeBlockItem> TimeBlocks);

/// <summary>
/// Thư viện 12 lộ trình dựng sẵn (3 Free + 9 PRO) giúp người dùng thiết lập Goal + bộ Habits + Time-Blocks trong 1 chạm.
/// </summary>
public static class ProtocolCatalog
{
    public static IReadOnlyList<ProtocolPack> All { get; } =
    [
        // === 3 FREE PROTOCOLS ===
        new ProtocolPack(
            Id: "morning-kickstart",
            Title: "Morning Kickstart",
            Subtitle: "Build an unshakable 45-minute launchpad before checking notifications.",
            Category: "Routine",
            DurationDays: 21,
            IsPro: false,
            AccentHex: "#10B981",
            Icon: "🌅",
            Goal: new GoalBlueprint(
                Title: "Own Every Morning",
                Description: "Complete a calm, phone-free morning ritual for 21 consecutive days.",
                Icon: "🌅",
                ColorHex: "#10B981",
                Horizon: GoalHorizon.Month,
                Milestones:
                [
                    "Complete 7 phone-free mornings",
                    "Reach 14 days of consistent wake-up rhythm",
                    "Hit 21-day morning mastery"
                ]),
            Habits:
            [
                new HabitBlueprint("Hydrate on Wake", HabitIcon.Emoji("💧"), "#0EA5E9", HabitKind.Boolean, 1, null, TimeOfDay.Morning, 5, "Drink 500ml water right after waking."),
                new HabitBlueprint("10-Min Mobility", HabitIcon.Emoji("🧘"), "#10B981", HabitKind.Duration, 10, "min", TimeOfDay.Morning, 10, "Gentle stretching and sunlight."),
                new HabitBlueprint("Top 3 Priorities", HabitIcon.Emoji("🎯"), "#6366F1", HabitKind.Boolean, 1, null, TimeOfDay.Morning, 10, "Define today's 3 non-negotiable outcomes.")
            ],
            RecommendedBlocks:
            [
                new RecommendedBlock("Morning Launch Ritual", 420, 30, "#10B981", 1),
                new RecommendedBlock("Daily Planning", 450, 15, "#6366F1", 2)
            ]),

        new ProtocolPack(
            Id: "deep-hydration",
            Title: "Deep Hydration",
            Subtitle: "Maintain steady cognitive energy with effortless daily hydration checkpoints.",
            Category: "Health",
            DurationDays: 30,
            IsPro: false,
            AccentHex: "#0EA5E9",
            Icon: "💧",
            Goal: new GoalBlueprint(
                Title: "30-Day Optimal Hydration",
                Description: "Hit 8 glasses of water daily and eliminate afternoon energy crashes.",
                Icon: "💧",
                ColorHex: "#0EA5E9",
                Horizon: GoalHorizon.Month,
                Milestones:
                [
                    "7 days hitting 8 glasses",
                    "Zero sugary drinks for 14 days",
                    "30 days of consistent hydration"
                ]),
            Habits:
            [
                new HabitBlueprint("Drink Water", HabitIcon.Emoji("💧"), "#0EA5E9", HabitKind.Count, 8, "glasses", TimeOfDay.Anytime, 5, "8 glasses spread evenly through the day."),
                new HabitBlueprint("Electrolyte Morning Glass", HabitIcon.Emoji("⚡"), "#14B8A6", HabitKind.Boolean, 1, null, TimeOfDay.Morning, 5)
            ],
            RecommendedBlocks:
            [
                new RecommendedBlock("Morning Hydration Check", 450, 15, "#0EA5E9", 0),
                new RecommendedBlock("Afternoon Hydration Reset", 870, 15, "#0EA5E9", 0)
            ]),

        new ProtocolPack(
            Id: "daily-reader",
            Title: "Daily Reader",
            Subtitle: "Turn 20 quiet minutes a day into 12+ books finished every year.",
            Category: "Learning",
            DurationDays: 30,
            IsPro: false,
            AccentHex: "#F59E0B",
            Icon: "📖",
            Goal: new GoalBlueprint(
                Title: "Read 12 Books This Year",
                Description: "Build a frictionless daily reading habit with evening wind-down pages.",
                Icon: "📖",
                ColorHex: "#F59E0B",
                Horizon: GoalHorizon.Year,
                Milestones:
                [
                    "Finish Book #1",
                    "Finish Book #6 (Halfway)",
                    "Finish Book #12"
                ]),
            Habits:
            [
                new HabitBlueprint("Read Non-Fiction", HabitIcon.Emoji("📖"), "#F59E0B", HabitKind.Count, 20, "pages", TimeOfDay.Evening, 25, "Read 20 pages before sleep."),
                new HabitBlueprint("Capture 1 Key Insight", HabitIcon.Emoji("📝"), "#10B981", HabitKind.Boolean, 1, null, TimeOfDay.Evening, 5)
            ],
            RecommendedBlocks:
            [
                new RecommendedBlock("Evening Reading Session", 1260, 30, "#F59E0B", 0)
            ]),

        // === 9 PRO PROTOCOLS ===
        new ProtocolPack(
            Id: "75-soft",
            Title: "75 Soft Challenge",
            Subtitle: "Sustainable mental toughness: daily movement, clean nutrition, hydration, and reading.",
            Category: "Fitness",
            DurationDays: 75,
            IsPro: true,
            AccentHex: "#10B981",
            Icon: "🔥",
            Goal: new GoalBlueprint(
                Title: "Complete 75 Soft Challenge",
                Description: "Build lasting physical and mental discipline over 75 balanced days.",
                Icon: "🔥",
                ColorHex: "#10B981",
                Horizon: GoalHorizon.Quarter,
                Milestones:
                [
                    "Day 25 checkpoint completed",
                    "Day 50 checkpoint completed",
                    "Day 75 graduation"
                ]),
            Habits:
            [
                new HabitBlueprint("45-Min Workout", HabitIcon.Emoji("🏋️"), "#10B981", HabitKind.Duration, 45, "min", TimeOfDay.Morning, 45, "Strength, cardio, or active recovery."),
                new HabitBlueprint("Drink 3L Water", HabitIcon.Emoji("💧"), "#0EA5E9", HabitKind.Count, 6, "bottles", TimeOfDay.Anytime, 5),
                new HabitBlueprint("Clean Nutrition", HabitIcon.Emoji("🥗"), "#22C55E", HabitKind.Boolean, 1, null, TimeOfDay.Anytime),
                new HabitBlueprint("Read 10 Pages", HabitIcon.Emoji("📚"), "#F59E0B", HabitKind.Count, 10, "pages", TimeOfDay.Evening, 20)
            ],
            RecommendedBlocks:
            [
                new RecommendedBlock("45-Min Training Block", 420, 45, "#10B981", 0),
                new RecommendedBlock("Evening Reading", 1260, 20, "#F59E0B", 3)
            ]),

        new ProtocolPack(
            Id: "huberman-morning",
            Title: "Huberman Morning & Sleep",
            Subtitle: "Science-backed circadian alignment: morning sunlight, delayed caffeine, and NSDR.",
            Category: "Biohacking",
            DurationDays: 30,
            IsPro: true,
            AccentHex: "#38BDF8",
            Icon: "☀️",
            Goal: new GoalBlueprint(
                Title: "Master Circadian Energy",
                Description: "Anchor cortisol and melatonin rhythms for deep focus by day and restorative sleep by night.",
                Icon: "☀️",
                ColorHex: "#38BDF8",
                Horizon: GoalHorizon.Quarter,
                Milestones:
                [
                    "10 days of outdoor morning sunlight",
                    "Consistent caffeine cutoff for 21 days",
                    "30 days of restorative sleep hygiene"
                ]),
            Habits:
            [
                new HabitBlueprint("Outdoor Sunlight (10m)", HabitIcon.Emoji("☀️"), "#F59E0B", HabitKind.Duration, 10, "min", TimeOfDay.Morning, 10, "View morning sky within 60 mins of waking."),
                new HabitBlueprint("Delay Caffeine 90m", HabitIcon.Emoji("☕"), "#D97706", HabitKind.Boolean, 1, null, TimeOfDay.Morning),
                new HabitBlueprint("NSDR / Yoga Nidra", HabitIcon.Emoji("🧠"), "#38BDF8", HabitKind.Duration, 15, "min", TimeOfDay.Afternoon, 15),
                new HabitBlueprint("No Screens Before Bed", HabitIcon.Emoji("🌙"), "#6366F1", HabitKind.Boolean, 1, null, TimeOfDay.Evening, 30)
            ],
            RecommendedBlocks:
            [
                new RecommendedBlock("Morning Sunlight Walk", 420, 15, "#F59E0B", 0),
                new RecommendedBlock("Afternoon NSDR Reset", 840, 15, "#38BDF8", 2),
                new RecommendedBlock("Dim Lights & Wind Down", 1290, 30, "#6366F1", 3)
            ]),

        new ProtocolPack(
            Id: "dev-deep-work",
            Title: "Dev Deep Work",
            Subtitle: "Protect two 90-minute maker blocks daily with zero Slack/inbox interruptions.",
            Category: "Productivity",
            DurationDays: 30,
            IsPro: true,
            AccentHex: "#6366F1",
            Icon: "💻",
            Goal: new GoalBlueprint(
                Title: "Ship High-Leverage Engineering Work",
                Description: "Sustain 3+ hours of uninterrupted Flowmodoro coding every weekday.",
                Icon: "💻",
                ColorHex: "#6366F1",
                Horizon: GoalHorizon.Quarter,
                Milestones:
                [
                    "Log 20 hours of Deep Work",
                    "Ship flagship feature with zero burnout",
                    "Log 60 hours of Deep Work"
                ]),
            Habits:
            [
                new HabitBlueprint("Deep Work Block #1", HabitIcon.Emoji("⚡"), "#6366F1", HabitKind.Duration, 90, "min", TimeOfDay.Morning, 90, "Hardest architecture/coding task first."),
                new HabitBlueprint("Deep Work Block #2", HabitIcon.Emoji("🧠"), "#0EA5E9", HabitKind.Duration, 90, "min", TimeOfDay.Afternoon, 90),
                new HabitBlueprint("Code Review & Shutdown", HabitIcon.Emoji("✅"), "#10B981", HabitKind.Boolean, 1, null, TimeOfDay.Evening, 20)
            ],
            RecommendedBlocks:
            [
                new RecommendedBlock("Deep Work Sprint #1", 540, 90, "#6366F1", 0),
                new RecommendedBlock("Deep Work Sprint #2", 840, 90, "#0EA5E9", 1),
                new RecommendedBlock("PR Review & Evening Shutdown", 1050, 30, "#10B981", 2)
            ]),

        new ProtocolPack(
            Id: "dopamine-reset-14d",
            Title: "14-Day Dopamine Reset",
            Subtitle: "Reclaim attention span by cutting doomscrolling and rebuilding deep boredom tolerance.",
            Category: "Mindfulness",
            DurationDays: 14,
            IsPro: true,
            AccentHex: "#14B8A6",
            Icon: "🧘",
            Goal: new GoalBlueprint(
                Title: "Reclaim Focus & Quiet Mind",
                Description: "Break compulsive short-form scrolling loops over 14 intentional days.",
                Icon: "🧘",
                ColorHex: "#14B8A6",
                Horizon: GoalHorizon.Month,
                Milestones:
                [
                    "3 days without short-form feeds",
                    "7 days of screen-free mornings",
                    "14-day attention reset complete"
                ]),
            Habits:
            [
                new HabitBlueprint("No Short-Form Feeds", HabitIcon.Emoji("📵"), "#EF4444", HabitKind.Quit, 1, null, TimeOfDay.Anytime),
                new HabitBlueprint("Silent Walk (20m)", HabitIcon.Emoji("🚶"), "#14B8A6", HabitKind.Duration, 20, "min", TimeOfDay.Afternoon, 20, "Walk with no podcasts or phone."),
                new HabitBlueprint("10-Min Stillness", HabitIcon.Emoji("🫧"), "#0EA5E9", HabitKind.Duration, 10, "min", TimeOfDay.Morning, 10)
            ],
            RecommendedBlocks:
            [
                new RecommendedBlock("Morning Stillness", 450, 15, "#0EA5E9", 2),
                new RecommendedBlock("No-Phone Walk", 1020, 20, "#14B8A6", 1)
            ]),

        new ProtocolPack(
            Id: "exam-sprint-30d",
            Title: "Exam Sprint 30D",
            Subtitle: "Active recall, spaced repetition, and timed mock sessions for peak exam performance.",
            Category: "Learning",
            DurationDays: 30,
            IsPro: true,
            AccentHex: "#8B5CF6",
            Icon: "🎓",
            Goal: new GoalBlueprint(
                Title: "Ace Target Certification / Exam",
                Description: "Master all syllabus modules with daily active recall and weekly practice tests.",
                Icon: "🎓",
                ColorHex: "#8B5CF6",
                Horizon: GoalHorizon.Month,
                Milestones:
                [
                    "Complete 50% of syllabus active recall",
                    "Score 85%+ on timed mock exam",
                    "Finish final review pass"
                ]),
            Habits:
            [
                new HabitBlueprint("Active Recall Study", HabitIcon.Emoji("📝"), "#8B5CF6", HabitKind.Duration, 60, "min", TimeOfDay.Morning, 60),
                new HabitBlueprint("Spaced Repetition Deck", HabitIcon.Emoji("🗂️"), "#0EA5E9", HabitKind.Count, 30, "cards", TimeOfDay.Afternoon, 20),
                new HabitBlueprint("Practice Problems", HabitIcon.Emoji("🧮"), "#10B981", HabitKind.Count, 10, "problems", TimeOfDay.Evening, 30)
            ],
            RecommendedBlocks:
            [
                new RecommendedBlock("Active Recall Block", 540, 60, "#8B5CF6", 0),
                new RecommendedBlock("Flashcards Review", 840, 20, "#0EA5E9", 1),
                new RecommendedBlock("Timed Practice Set", 1140, 30, "#10B981", 2)
            ]),

        new ProtocolPack(
            Id: "creator-consistency",
            Title: "Creator Consistency",
            Subtitle: "Publish relentlessly with daily idea capture, writing sprints, and distribution.",
            Category: "Creative",
            DurationDays: 60,
            IsPro: true,
            AccentHex: "#EC4899",
            Icon: "✍️",
            Goal: new GoalBlueprint(
                Title: "Publish 30 High-Signal Pieces",
                Description: "Build a reliable creative output machine without waiting for inspiration.",
                Icon: "✍️",
                ColorHex: "#EC4899",
                Horizon: GoalHorizon.Quarter,
                Milestones:
                [
                    "Publish first 5 pieces",
                    "Publish 15 pieces & review analytics",
                    "Reach 30 published pieces"
                ]),
            Habits:
            [
                new HabitBlueprint("Writing / Creation Sprint", HabitIcon.Emoji("✍️"), "#EC4899", HabitKind.Duration, 45, "min", TimeOfDay.Morning, 45),
                new HabitBlueprint("Capture 3 Ideas", HabitIcon.Emoji("💡"), "#F59E0B", HabitKind.Count, 3, "ideas", TimeOfDay.Anytime, 10),
                new HabitBlueprint("Engage & Distribute", HabitIcon.Emoji("📣"), "#0EA5E9", HabitKind.Duration, 15, "min", TimeOfDay.Afternoon, 15)
            ],
            RecommendedBlocks:
            [
                new RecommendedBlock("Morning Creation Sprint", 510, 45, "#EC4899", 0),
                new RecommendedBlock("Distribution & Audience Reply", 960, 15, "#0EA5E9", 2)
            ]),

        new ProtocolPack(
            Id: "mindful-calisthenics",
            Title: "Mindful Calisthenics",
            Subtitle: "Progressive bodyweight strength, joint mobility, and breath control anywhere.",
            Category: "Fitness",
            DurationDays: 45,
            IsPro: true,
            AccentHex: "#22C55E",
            Icon: "🤸",
            Goal: new GoalBlueprint(
                Title: "Bodyweight Strength & Mobility",
                Description: "Develop lean functional strength and pain-free posture in 45 days.",
                Icon: "🤸",
                ColorHex: "#22C55E",
                Horizon: GoalHorizon.Quarter,
                Milestones:
                [
                    "20 clean push-ups & 60s plank",
                    "15 days of unbroken mobility flow",
                    "Complete 45-day progression"
                ]),
            Habits:
            [
                new HabitBlueprint("Calisthenics Session", HabitIcon.Emoji("💪"), "#22C55E", HabitKind.Duration, 30, "min", TimeOfDay.Morning, 30),
                new HabitBlueprint("Joint Mobility Flow", HabitIcon.Emoji("🧘"), "#14B8A6", HabitKind.Duration, 10, "min", TimeOfDay.Evening, 10),
                new HabitBlueprint("Hit Protein Target", HabitIcon.Emoji("🥩"), "#F59E0B", HabitKind.Boolean, 1, null, TimeOfDay.Anytime)
            ],
            RecommendedBlocks:
            [
                new RecommendedBlock("Calisthenics Training", 450, 30, "#22C55E", 0),
                new RecommendedBlock("Evening Mobility", 1230, 15, "#14B8A6", 1)
            ]),

        new ProtocolPack(
            Id: "financial-hygiene",
            Title: "Financial Hygiene",
            Subtitle: "Daily 5-minute expense awareness, impulse pause, and weekly net-worth review.",
            Category: "Finance",
            DurationDays: 90,
            IsPro: true,
            AccentHex: "#EAB308",
            Icon: "💰",
            Goal: new GoalBlueprint(
                Title: "Clarity & Savings Momentum",
                Description: "Track every expense effortlessly and boost monthly savings rate.",
                Icon: "💰",
                ColorHex: "#EAB308",
                Horizon: GoalHorizon.Quarter,
                Milestones:
                [
                    "30 days of zero untracked spending",
                    "Build 1-month emergency buffer",
                    "Complete 90-day savings audit"
                ]),
            Habits:
            [
                new HabitBlueprint("Log Daily Expenses", HabitIcon.Emoji("🧾"), "#EAB308", HabitKind.Boolean, 1, null, TimeOfDay.Evening, 5),
                new HabitBlueprint("Zero Impulse Buys", HabitIcon.Emoji("🛡️"), "#10B981", HabitKind.Quit, 1, null, TimeOfDay.Anytime),
                new HabitBlueprint("Read Market / Finance Note", HabitIcon.Emoji("📈"), "#0EA5E9", HabitKind.Duration, 10, "min", TimeOfDay.Morning, 10)
            ],
            RecommendedBlocks:
            [
                new RecommendedBlock("Evening Expense Check", 1200, 15, "#EAB308", 0)
            ]),

        new ProtocolPack(
            Id: "polyglot-20min",
            Title: "Polyglot 20-Min",
            Subtitle: "Daily immersion, vocabulary recall, and 5 minutes of speaking out loud.",
            Category: "Learning",
            DurationDays: 60,
            IsPro: true,
            AccentHex: "#06B6D4",
            Icon: "🌍",
            Goal: new GoalBlueprint(
                Title: "Conversational Fluency Milestone",
                Description: "Accumulate 20+ hours of focused target-language immersion and speaking.",
                Icon: "🌍",
                ColorHex: "#06B6D4",
                Horizon: GoalHorizon.Quarter,
                Milestones:
                [
                    "Master top 300 core words",
                    "Hold a 5-minute unbroken monologue",
                    "Finish 60-day immersion streak"
                ]),
            Habits:
            [
                new HabitBlueprint("Comprehensible Listening", HabitIcon.Emoji("🎧"), "#06B6D4", HabitKind.Duration, 15, "min", TimeOfDay.Morning, 15),
                new HabitBlueprint("Vocabulary Flashcards", HabitIcon.Emoji("🃏"), "#6366F1", HabitKind.Count, 15, "words", TimeOfDay.Afternoon, 10),
                new HabitBlueprint("Speak Out Loud (5m)", HabitIcon.Emoji("🗣️"), "#10B981", HabitKind.Duration, 5, "min", TimeOfDay.Evening, 5)
            ],
            RecommendedBlocks:
            [
                new RecommendedBlock("Language Listening", 480, 15, "#06B6D4", 0),
                new RecommendedBlock("Speaking Practice", 1170, 15, "#10B981", 2)
            ])
    ];

    public static IReadOnlyList<ProtocolPack> FreePacks { get; } = All.Where(p => !p.IsPro).ToList();

    public static IReadOnlyList<ProtocolPack> ProPacks { get; } = All.Where(p => p.IsPro).ToList();

    public static ProtocolPack? Find(string? id) =>
        string.IsNullOrWhiteSpace(id)
            ? null
            : All.FirstOrDefault(p => string.Equals(p.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Chuyển một <see cref="ProtocolPack"/> thành bộ <see cref="LifeGoal"/>, <see cref="GoalMilestone"/>,
    /// <see cref="Habit"/> (đã gắn <c>GoalId</c>) và <see cref="TimeBlockItem"/> cho ngày <paramref name="startDate"/>.
    /// </summary>
    public static ProtocolInstantiation Instantiate(ProtocolPack pack, DateOnly startDate, DateTime? nowUtc = null)
    {
        ArgumentNullException.ThrowIfNull(pack);

        var timestamp = nowUtc ?? DateTime.UtcNow;
        var goalId = Guid.CreateVersion7();

        var milestones = pack.Goal.Milestones
            .Select((title, index) => new GoalMilestone(
                Id: Guid.CreateVersion7(),
                GoalId: goalId,
                Title: title,
                IsDone: false,
                Position: index,
                CompletedAtUtc: null))
            .ToList();

        var goal = new LifeGoal
        {
            Id = goalId,
            Title = pack.Goal.Title,
            Description = pack.Goal.Description,
            Icon = pack.Goal.Icon,
            ColorHex = pack.Goal.ColorHex,
            Horizon = pack.Goal.Horizon,
            TargetDate = startDate.AddDays(pack.DurationDays),
            Status = GoalStatus.Active,
            CreatedAtUtc = timestamp,
            UpdatedAtUtc = timestamp,
            Milestones = milestones
        };

        var habits = new List<Habit>(pack.Habits.Count);
        foreach (var bp in pack.Habits)
        {
            habits.Add(new Habit
            {
                Id = Guid.CreateVersion7(),
                Name = bp.Name,
                Description = bp.Description,
                Icon = bp.Icon,
                ColorHue = bp.ColorHex,
                Kind = bp.Kind,
                Target = new HabitTarget(bp.TargetValue, bp.Unit),
                TimeOfDay = bp.TimeOfDay,
                StartDate = startDate,
                GoalId = goalId,
                DefaultDurationMinutes = bp.DefaultDurationMinutes,
                CreatedAt = timestamp,
                UpdatedAt = timestamp
            });
        }

        var blocks = new List<TimeBlockItem>(pack.RecommendedBlocks.Count);
        foreach (var rb in pack.RecommendedBlocks)
        {
            Guid? linkedHabitId = rb.HabitBlueprintIndex is { } idx && idx >= 0 && idx < habits.Count
                ? habits[idx].Id
                : null;

            blocks.Add(new TimeBlockItem(
                Id: Guid.CreateVersion7(),
                Day: startDate,
                StartMinute: rb.StartMinute,
                DurationMinutes: rb.DurationMinutes,
                Title: rb.Title,
                HabitId: linkedHabitId,
                TodoId: null,
                ColorHex: rb.ColorHex,
                IsDone: false,
                ActualSeconds: 0,
                CreatedAtUtc: timestamp));
        }

        return new ProtocolInstantiation(goal, milestones, habits, blocks);
    }
}
