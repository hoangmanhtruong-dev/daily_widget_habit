using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using HabitGrid.Core.Domain;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.Templates;
using DayOfWeekMask = HabitGrid.Core.Models.DayOfWeekMask;
using IDayProvider = HabitGrid.Core.Services.IDayProvider;

namespace HabitGrid.Presentation.ViewModels;

public enum OnboardingStep
{
    Welcome,
    Goals,
    Habits,
    Buddy,
    Reminder
}

public enum ReminderChoice
{
    None,
    Morning,
    Evening,
    Custom
}

public enum OnboardingSchedulePreset
{
    TemplateDefault,
    Daily,
    Weekdays
}

/// <summary>Một thói quen đang được chọn ở bước 3, người dùng sửa nhanh tên, mục tiêu và lịch lặp.</summary>
public sealed partial class PickedHabit : ObservableObject
{
    private bool _updatingLocalizedName;

    public PickedHabit(
        HabitTemplate? template,
        string name,
        string emoji,
        HabitKind kind,
        int target,
        string? unit,
        TimeOfDay time,
        OnboardingSchedulePreset schedulePreset = OnboardingSchedulePreset.TemplateDefault,
        bool isNameCustomized = false)
    {
        Template = template;
        _name = name;
        Emoji = emoji;
        Kind = kind;
        _target = target;
        _unit = unit;
        TimeOfDay = time;
        _schedulePreset = schedulePreset;
        IsNameCustomized = isNameCustomized;
    }

    public HabitTemplate? Template { get; }

    public string Emoji { get; }

    public HabitKind Kind { get; }

    public TimeOfDay TimeOfDay { get; }

    public bool HasNumericTarget => Kind is HabitKind.Count or HabitKind.Duration;

    public bool IsNameCustomized { get; set; }

    [ObservableProperty]
    private string _name;

    [ObservableProperty]
    private int _target;

    [ObservableProperty]
    private string? _unit;

    [ObservableProperty]
    private OnboardingSchedulePreset _schedulePreset = OnboardingSchedulePreset.TemplateDefault;

    partial void OnNameChanged(string value)
    {
        if (!_updatingLocalizedName)
        {
            IsNameCustomized = true;
        }
    }

    public HabitFrequency ResolveFrequency(DateOnly today) => SchedulePreset switch
    {
        OnboardingSchedulePreset.Weekdays => new HabitFrequency.WeekDays(OnboardingViewModel.WeekdaysMask),
        OnboardingSchedulePreset.Daily => new HabitFrequency.Daily(),
        _ => Template?.ToFrequency(today) ?? new HabitFrequency.Daily()
    };

    public void UpdateLocalizedTemplateFields(string language)
    {
        if (Template is null)
        {
            return;
        }

        Unit = Template.Unit(language);
        if (!IsNameCustomized)
        {
            _updatingLocalizedName = true;
            try
            {
                Name = Template.Name(language);
            }
            finally
            {
                _updatingLocalizedName = false;
            }
        }
    }
}

public sealed record OnboardingResult(IReadOnlyList<Habit> Created, IReadOnlyList<ValidationError> Errors)
{
    public bool Succeeded => Errors.Count == 0;
}

/// <summary>
/// Luồng làm quen (02-UX-SCREENS §2): chào → chọn chủ đề → chọn thói quen → đặt tên Buddy & chạm thử → nhắc nhở & Desktop Widget → hoàn tất.
/// Tiến độ được lưu để mở lại giữa chừng.
/// </summary>
public sealed partial class OnboardingViewModel : ObservableObject
{
    public const int MaxTopics = 3;
    public const int MaxPicks = 3;

    public const DayOfWeekMask WeekdaysMask =
        DayOfWeekMask.Monday | DayOfWeekMask.Tuesday | DayOfWeekMask.Wednesday | DayOfWeekMask.Thursday | DayOfWeekMask.Friday;

    private readonly HabitCreationService _creation;
    private readonly IProfileRepository _profile;
    private readonly ISettingsStore _settings;
    private readonly IDayProvider _dayProvider;
    private readonly ILocalizer _localizer;
    private string _defaultBuddyName;
    private bool _starterPicksSeeded;

    public OnboardingViewModel(
        HabitCreationService creation,
        IProfileRepository profile,
        ISettingsStore settings,
        IDayProvider dayProvider,
        ILocalizer localizer)
    {
        _creation = creation ?? throw new ArgumentNullException(nameof(creation));
        _profile = profile ?? throw new ArgumentNullException(nameof(profile));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _dayProvider = dayProvider ?? throw new ArgumentNullException(nameof(dayProvider));
        _localizer = localizer ?? throw new ArgumentNullException(nameof(localizer));

        _buddyColor = HabitCreationService.PresetColors[0];
        _defaultBuddyName = localizer["onboarding.buddy.default"];
        _buddyName = _defaultBuddyName;

        Picked.CollectionChanged += (_, _) =>
        {
            NormalizePreviewCheckIn();
            OnPropertyChanged(nameof(CanGoNext));
        };
    }

    public static IReadOnlyList<HabitTopic> AllTopics { get; } = Enum.GetValues<HabitTopic>();

    public static int StepCount => Enum.GetValues<OnboardingStep>().Length;

    public HashSet<HabitTopic> SelectedTopics { get; } = [];

    /// <summary>Mẫu gợi ý theo các chủ đề đã chọn.</summary>
    public ObservableCollection<HabitTemplate> Suggestions { get; } = [];

    public ObservableCollection<PickedHabit> Picked { get; } = [];

    [ObservableProperty]
    private OnboardingStep _step = OnboardingStep.Welcome;

    [ObservableProperty]
    private string _buddyName;

    [ObservableProperty]
    private string _buddyColor;

    [ObservableProperty]
    private ReminderChoice _reminderChoice = ReminderChoice.Evening;

    [ObservableProperty]
    private TimeOnly _customReminderTime = new(19, 30);

    [ObservableProperty]
    private bool _previewCheckedIn;

    [ObservableProperty]
    private int _previewCheckedIndex = -1;

    [ObservableProperty]
    private bool _enableDesktopWidget = true;

    [ObservableProperty]
    private bool _isBusy;

    public int StepIndex => (int)Step;

    public bool CanGoBack => Step != OnboardingStep.Welcome;

    public bool IsLastStep => Step == OnboardingStep.Reminder;

    /// <summary>Bước hiện tại đã đủ điều kiện để đi tiếp chưa.</summary>
    public bool CanGoNext => Step switch
    {
        OnboardingStep.Goals => SelectedTopics.Count >= 1,
        OnboardingStep.Habits => Picked.Count >= 1 && Picked.All(p => !string.IsNullOrWhiteSpace(p.Name)),
        OnboardingStep.Buddy => !string.IsNullOrWhiteSpace(BuddyName),
        _ => true
    };

    partial void OnStepChanged(OnboardingStep value)
    {
        OnPropertyChanged(nameof(StepIndex));
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(IsLastStep));
        OnPropertyChanged(nameof(CanGoNext));
    }

    partial void OnBuddyNameChanged(string value) => OnPropertyChanged(nameof(CanGoNext));

    // ------------------------------------------------------------------ chọn chủ đề / thói quen

    /// <summary>Bật/tắt chủ đề. Trả về false khi đã đủ <see cref="MaxTopics"/> và đang cố thêm chủ đề mới.</summary>
    public bool ToggleTopic(HabitTopic topic)
    {
        if (!SelectedTopics.Remove(topic))
        {
            if (SelectedTopics.Count >= MaxTopics)
            {
                return false;
            }

            SelectedTopics.Add(topic);
        }

        RefreshSuggestions();
        OnPropertyChanged(nameof(CanGoNext));
        return true;
    }

    private void RefreshSuggestions()
    {
        Suggestions.Clear();
        foreach (var template in HabitTemplates.For(SelectedTopics))
        {
            Suggestions.Add(template);
        }
    }

    public bool IsPicked(HabitTemplate template) => Picked.Any(p => p.Template?.Id == template.Id);

    /// <summary>Chọn/bỏ một mẫu. Trả về false khi đã đủ <see cref="MaxPicks"/>.</summary>
    public bool TogglePick(HabitTemplate template)
    {
        var existing = Picked.FirstOrDefault(p => p.Template?.Id == template.Id);
        if (existing is not null)
        {
            Picked.Remove(existing);
            OnPropertyChanged(nameof(CanGoNext));
            return true;
        }

        if (Picked.Count >= MaxPicks)
        {
            return false;
        }

        var language = _localizer.Language;
        Picked.Add(new PickedHabit(
            template,
            template.Name(language),
            template.Emoji,
            template.Kind,
            template.Target,
            template.Unit(language),
            template.TimeOfDay));

        OnPropertyChanged(nameof(CanGoNext));
        return true;
    }

    /// <summary>Thêm thói quen tự đặt tên (loại có/không).</summary>
    public bool AddCustom(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || Picked.Count >= MaxPicks)
        {
            return false;
        }

        Picked.Add(new PickedHabit(
            null,
            name.Trim(),
            "✨",
            HabitKind.Boolean,
            1,
            null,
            TimeOfDay.Anytime,
            OnboardingSchedulePreset.TemplateDefault,
            isNameCustomized: true));
        OnPropertyChanged(nameof(CanGoNext));
        return true;
    }

    public void RemovePicked(PickedHabit habit)
    {
        Picked.Remove(habit);
        OnPropertyChanged(nameof(CanGoNext));
    }

    /// <summary>Chạm thử check-in trên Live Preview (chỉ trạng thái UI, không ghi DayLog).</summary>
    public bool TogglePreviewCheckIn(int habitIndex = 0)
    {
        if (habitIndex < 0)
        {
            return false;
        }

        var upperBound = Picked.Count > 0 ? Picked.Count : MaxPicks;
        if (habitIndex >= upperBound)
        {
            return false;
        }

        if (PreviewCheckedIn && PreviewCheckedIndex == habitIndex)
        {
            PreviewCheckedIn = false;
            PreviewCheckedIndex = -1;
            return false;
        }

        PreviewCheckedIndex = habitIndex;
        PreviewCheckedIn = true;
        return true;
    }

    private void NormalizePreviewCheckIn()
    {
        if (!PreviewCheckedIn)
        {
            if (PreviewCheckedIndex != -1)
            {
                PreviewCheckedIndex = -1;
            }

            return;
        }

        if (Picked.Count == 0)
        {
            PreviewCheckedIn = false;
            PreviewCheckedIndex = -1;
            return;
        }

        if (PreviewCheckedIndex < 0 || PreviewCheckedIndex >= Picked.Count)
        {
            PreviewCheckedIndex = Picked.Count - 1;
        }
    }

    /// <summary>Cập nhật ngôn ngữ mới cho tên Buddy mặc định, danh sách gợi ý và các mẫu chưa sửa tay.</summary>
    public void RefreshLocalization()
    {
        var nextDefaultBuddyName = _localizer["onboarding.buddy.default"];
        if (string.Equals(BuddyName?.Trim(), _defaultBuddyName, StringComparison.Ordinal))
        {
            BuddyName = nextDefaultBuddyName;
        }

        _defaultBuddyName = nextDefaultBuddyName;
        RefreshSuggestions();

        var language = _localizer.Language;
        foreach (var pick in Picked)
        {
            pick.UpdateLocalizedTemplateFields(language);
        }
    }

    private void SeedStarterPicksIfEmpty()
    {
        if (_starterPicksSeeded || SelectedTopics.Count == 0)
        {
            return;
        }

        if (Picked.Count > 0)
        {
            _starterPicksSeeded = true;
            return;
        }

        const int maxStarterPicks = 2;

        foreach (var topic in AllTopics)
        {
            if (!SelectedTopics.Contains(topic))
            {
                continue;
            }

            var first = HabitTemplates.All.FirstOrDefault(t => t.Topic == topic && !IsPicked(t));
            if (first is not null && TogglePick(first) && Picked.Count >= maxStarterPicks)
            {
                break;
            }
        }

        if (Picked.Count < maxStarterPicks)
        {
            foreach (var template in HabitTemplates.For(SelectedTopics))
            {
                if (IsPicked(template))
                {
                    continue;
                }

                if (!TogglePick(template) || Picked.Count >= maxStarterPicks)
                {
                    break;
                }
            }
        }

        _starterPicksSeeded = true;
    }

    // ------------------------------------------------------------------ điều hướng

    /// <summary>Sang bước kế. Ở bước cuối thì không làm gì (hãy gọi <see cref="FinishAsync"/>).</summary>
    public async Task<bool> NextAsync()
    {
        if (!CanGoNext || IsLastStep)
        {
            return false;
        }

        var nextStep = (OnboardingStep)((int)Step + 1);
        if (Step == OnboardingStep.Goals && nextStep == OnboardingStep.Habits)
        {
            SeedStarterPicksIfEmpty();
        }

        Step = nextStep;
        await SaveStateAsync();
        return true;
    }

    public async Task BackAsync()
    {
        if (!CanGoBack)
        {
            return;
        }

        Step = (OnboardingStep)((int)Step - 1);
        await SaveStateAsync();
    }

    /// <summary>Bỏ qua onboarding (người dùng có dữ liệu cũ hoặc muốn tự làm). Không tạo gì.</summary>
    public async Task SkipAsync()
    {
        await _settings.SetAsync(SettingKeys.OnboardingDone, "1");
        await _settings.RemoveAsync(SettingKeys.OnboardingState);
    }

    // ------------------------------------------------------------------ hoàn tất

    public TimeOnly? ReminderTime => ReminderChoice switch
    {
        ReminderChoice.Morning => new TimeOnly(8, 0),
        ReminderChoice.Evening => new TimeOnly(20, 0),
        ReminderChoice.Custom => CustomReminderTime,
        _ => null
    };

    /// <summary>Tạo các thói quen đã chọn, lưu Buddy, đánh dấu hoàn tất.</summary>
    public async Task<OnboardingResult> FinishAsync()
    {
        if (IsBusy)
        {
            return new OnboardingResult([], []);
        }

        IsBusy = true;

        try
        {
            var today = _dayProvider.GetToday();
            var reminders = ReminderTime is { } time ? new[] { new Reminder(time) } : null;
            var created = new List<Habit>();

            foreach (var pick in Picked)
            {
                var draft = new HabitDraft(
                    pick.Name,
                    HabitIcon.Emoji(pick.Emoji),
                    pick.Kind,
                    pick.Target,
                    pick.Unit,
                    pick.TimeOfDay,
                    pick.ResolveFrequency(today),
                    null,
                    null,
                    reminders);

                var result = await _creation.CreateAsync(draft);
                if (!result.Succeeded)
                {
                    return new OnboardingResult(created, result.Errors);
                }

                created.Add(result.Habit!);
            }

            var profile = await _profile.GetAsync();
            await _profile.SaveAsync(profile with
            {
                BuddyName = BuddyName.Trim(),
                BuddyColor = BuddyColor
            });

            await _settings.SetAsync(SettingKeys.WidgetsAutoStart, EnableDesktopWidget ? "1" : "0");
            await _settings.SetAsync(SettingKeys.OnboardingDone, "1");
            await _settings.RemoveAsync(SettingKeys.OnboardingState);
            return new OnboardingResult(created, []);
        }
        finally
        {
            IsBusy = false;
        }
    }

    // ------------------------------------------------------------------ lưu/khôi phục tiến độ

    private sealed record PickedState(string? TemplateId, string Name, int Target, string? SchedulePreset = null);

    private sealed record State(
        int Step,
        List<string> Topics,
        List<PickedState> Picks,
        string BuddyName,
        string BuddyColor,
        string Reminder,
        string CustomTime,
        bool? EnableDesktopWidget = null);

    private async Task SaveStateAsync()
    {
        var state = new State(
            (int)Step,
            SelectedTopics.Select(t => t.ToString()).ToList(),
            Picked.Select(p => new PickedState(p.Template?.Id, p.Name, p.Target, p.SchedulePreset.ToString())).ToList(),
            BuddyName,
            BuddyColor,
            ReminderChoice.ToString(),
            CustomReminderTime.ToString("HH:mm"),
            EnableDesktopWidget);

        await _settings.SetAsync(SettingKeys.OnboardingState, JsonSerializer.Serialize(state, DomainJson.Options));
    }

    /// <summary>Khôi phục tiến độ đã lưu (nếu có). Dữ liệu hỏng thì bắt đầu lại từ đầu.</summary>
    public async Task RestoreAsync()
    {
        var raw = await _settings.GetAsync(SettingKeys.OnboardingState);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        try
        {
            var state = JsonSerializer.Deserialize<State>(raw, DomainJson.Options);
            if (state is null)
            {
                return;
            }

            SelectedTopics.Clear();
            foreach (var name in state.Topics ?? [])
            {
                if (Enum.TryParse<HabitTopic>(name, out var topic))
                {
                    SelectedTopics.Add(topic);
                }
            }

            RefreshSuggestions();

            Picked.Clear();
            var language = _localizer.Language;
            foreach (var pick in state.Picks ?? [])
            {
                var template = pick.TemplateId is null ? null : HabitTemplates.Find(pick.TemplateId);
                var preset = Enum.TryParse<OnboardingSchedulePreset>(pick.SchedulePreset, ignoreCase: true, out var parsedPreset)
                    ? parsedPreset
                    : OnboardingSchedulePreset.TemplateDefault;
                var isNameCustomized = template is null ||
                    (!string.Equals(pick.Name, template.Name("vi"), StringComparison.Ordinal) &&
                     !string.Equals(pick.Name, template.Name("en"), StringComparison.Ordinal));

                Picked.Add(template is null
                    ? new PickedHabit(null, pick.Name, "✨", HabitKind.Boolean, 1, null, TimeOfDay.Anytime, preset, isNameCustomized: true)
                    : new PickedHabit(template, pick.Name, template.Emoji, template.Kind, pick.Target, template.Unit(language), template.TimeOfDay, preset, isNameCustomized));
            }

            BuddyName = state.BuddyName ?? _defaultBuddyName;
            BuddyColor = string.IsNullOrWhiteSpace(state.BuddyColor) ? HabitCreationService.PresetColors[0] : state.BuddyColor;
            ReminderChoice = Enum.TryParse<ReminderChoice>(state.Reminder, out var choice) ? choice : ReminderChoice.Evening;
            CustomReminderTime = TimeOnly.TryParse(state.CustomTime, out var custom) ? custom : CustomReminderTime;
            EnableDesktopWidget = state.EnableDesktopWidget ?? true;
            Step = Enum.IsDefined((OnboardingStep)state.Step) ? (OnboardingStep)state.Step : OnboardingStep.Welcome;
            _starterPicksSeeded = Picked.Count > 0 || Step >= OnboardingStep.Habits;
            OnPropertyChanged(nameof(CanGoNext));
        }
        catch (JsonException)
        {
            await _settings.RemoveAsync(SettingKeys.OnboardingState);
        }
    }

    /// <summary>Cần chạy onboarding khi chưa hoàn tất và chưa có thói quen nào (ví dụ người dùng đã nhập từ v1 thì bỏ qua).</summary>
    public static async Task<bool> IsNeededAsync(ISettingsStore settings, IHabitRepository habits)
    {
        if (await settings.GetAsync(SettingKeys.OnboardingDone) == "1")
        {
            return false;
        }

        if ((await habits.GetAllAsync()).Count > 0)
        {
            await settings.SetAsync(SettingKeys.OnboardingDone, "1");
            return false;
        }

        return true;
    }
}
