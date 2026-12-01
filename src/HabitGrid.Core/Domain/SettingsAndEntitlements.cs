namespace HabitGrid.Core.Domain;

/// <summary>Cài đặt dạng khóa–giá trị, lưu theo máy (không đồng bộ).</summary>
public interface ISettingsStore
{
    Task<string?> GetAsync(string key, CancellationToken ct = default);

    Task SetAsync(string key, string value, CancellationToken ct = default);

    Task RemoveAsync(string key, CancellationToken ct = default);
}

/// <summary>Các khóa cài đặt dùng chung.</summary>
public static class SettingKeys
{
    public const string OnboardingDone = "onboarding.done";
    public const string OnboardingState = "onboarding.state";
    public const string Language = "language";
    public const string DayStartHour = "dayStartHour";
    public const string Theme = "theme";
    public const string ThemeMode = "themeMode";
    public const string ReduceMotion = "reduceMotion";

    /// <summary>"0" tắt, còn lại (hoặc chưa có) = WidgetHost chạy cùng Windows.</summary>
    public const string WidgetsAutoStart = "widgets.autostart";

    public const string GoalOfDayHabitId = "v4.goalOfDay.habitId";
    public const string GoalOfDayDate = "v4.goalOfDay.date";
    public const string CoinsBalance = "v4.wallet.coins";
    public const string RepairTokens = "v4.streak.repairTokens";
    public const string SoundEffects = "v4.soundEffects";
    public const string HabitStacks = "v4.habitStacks";
    public const string SidebarExpanded = "ui.sidebar.expanded";
    public const string UserDisplayName = "user.displayName";
    public const string MotionLevel = "ui.motion.level";

    // v5.0 Fluent Glass Studio
    public const string PrivacyLockEnabled = "v5.privacy.lockEnabled";
    public const string PrivacyPinHash = "v5.privacy.pinHash";
    public const string PrivacyWindowsHello = "v5.privacy.windowsHello";
    public const string DiscreetMode = "v5.privacy.discreetMode";
    public const string TodayViewMode = "v5.ui.todayViewMode";
    public const string MatrixDensity = "v5.ui.matrixDensity";
    public const string CoinsSignature = "v5.integrity.coinsSig";
    public const string PlanSignature = "v5.integrity.planSig";

    // v6.0.0.3 Power-User & Dev Magnet
    public const string LocalWebhookEnabled = "v6.webhook.enabled";
    public const string LocalWebhookPort = "v6.webhook.port";
    public const string LocalWebhookToken = "v6.webhook.token";
    public const string LocalWebhookPinnedHabitId = "v6.webhook.pinnedHabitId";
    public const string GitHubPatProtected = "v6.integrations.githubPat";
    public const string LinearApiKeyProtected = "v6.integrations.linearKey";
}

/// <summary>Giới hạn của gói Free (SPEC-V2-10 §1). Plus có hiện thực riêng ở tầng Platform.</summary>
public sealed class FreeEntitlements : IEntitlements
{
    public const int FreeMaxActiveHabits = 8;
    public const int FreeMaxAreas = 5;
    public const int FreeMaxCustomRewards = 3;
    public const int FreeMaxSubstepsPerHabit = 3;
    public const int FreeMaxActiveGoals = 4;
    public const int FreeMaxDailyTimeBlocks = 5;
    public const int FreeMaxLocalWebhookHabits = 1;

    public int MaxActiveHabits => FreeMaxActiveHabits;

    public int MaxAreas => FreeMaxAreas;

    public int MaxCustomRewards => FreeMaxCustomRewards;

    public int MaxSubstepsPerHabit => FreeMaxSubstepsPerHabit;

    public int MaxActiveGoals => FreeMaxActiveGoals;

    public int MaxRemindersPerHabit => HabitValidator.MaxReminders;

    public bool CanUseAiCoach => false;

    public bool CanUseBinauralAudio => false;

    public bool CanUseProProtocols => false;

    public bool CanUseObsidianAndMcp => false;

    public bool CanUseUnlimitedTimeBlocks => false;

    public bool CanUseIssueSyncAndStandup => false;

    public int MaxLocalWebhookHabits => FreeMaxLocalWebhookHabits;

    /// <summary>Theme miễn phí; theme mở bằng level xét riêng ở <see cref="Monetization.ThemeAccess"/>.</summary>
    public bool CanUseTheme(string themeId) => Monetization.ThemeAccess.FreeThemes.Contains(themeId);
}

/// <summary>Không giới hạn (dùng trong test và cho gói Plus khi đã có Platform).</summary>
public sealed class UnlimitedEntitlements : IEntitlements
{
    public int MaxActiveHabits => int.MaxValue;

    public int MaxAreas => int.MaxValue;

    public int MaxCustomRewards => int.MaxValue;

    public int MaxSubstepsPerHabit => int.MaxValue;

    public int MaxActiveGoals => int.MaxValue;

    public int MaxRemindersPerHabit => HabitValidator.MaxReminders;

    public bool CanUseAiCoach => true;

    public bool CanUseBinauralAudio => true;

    public bool CanUseProProtocols => true;

    public bool CanUseObsidianAndMcp => true;

    public bool CanUseUnlimitedTimeBlocks => true;

    public bool CanUseIssueSyncAndStandup => true;

    public int MaxLocalWebhookHabits => int.MaxValue;

    public bool CanUseTheme(string themeId) => true;
}
