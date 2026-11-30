using System.Diagnostics;
using IDayProvider = HabitGrid.Core.Services.IDayProvider;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.AntiProcrastination;
using HabitGrid.Core.Domain.Challenges;
using HabitGrid.Core.Domain.Insights;
using HabitGrid.Platform.Webhook;
using HabitGrid.Presentation.Services;
using HabitGrid.Presentation.Templates;
using HabitGrid.Presentation.Theming;
using HabitGrid.Presentation.ViewModels;
using HabitGrid.WinUI.Controls;
using HabitGrid.WinUI.Controls.Studio;
using HabitGrid.WinUI.Pages;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace HabitGrid.WinUI;

/// <summary>
/// Chế độ <c>--smoke</c>: chạy toàn bộ hành trình người dùng mới trên giao diện thật rồi xuất ảnh chụp từng bước:
/// onboarding → Hôm nay → check-in/hoàn tác → tạo thói quen → sửa thói quen → mọi trang.
/// Đây là bài kiểm tra "dựng XAML thật" mà bản v1 đã thiếu (SPEC-V2-11). Thoát 0 nếu đạt, khác 0 nếu có lỗi.
/// Từ chối chạy khi không đặt <c>HABITGRID_DATA_DIR</c> vì smoke test ghi dữ liệu.
/// </summary>
public static class SmokeRunner
{
    private static int _shotNo;

    public static async Task RunAsync(MainWindow window)
    {
        var logger = App.Host.Get<IAppLogger>();

        try
        {
            if (!AppPaths.IsCustomDataDir)
            {
                throw new InvalidOperationException(
                    $"Smoke test ghi dữ liệu nên bắt buộc đặt {AppPaths.DataDirVariable}; từ chối chạy trên dữ liệu thật.");
            }

            await Task.Delay(800);

            // Chụp ảnh cho hồ sơ Store: HABITGRID_SMOKE_SIZE=1600x1000 đổi cỡ cửa sổ, HABITGRID_SMOKE_LANG=vi|en đổi ngôn ngữ trước khi chụp.
            if (Environment.GetEnvironmentVariable("HABITGRID_SMOKE_SIZE")?.Split('x') is [var width, var height]
                && int.TryParse(width, out var w) && int.TryParse(height, out var h))
            {
                window.AppWindow.Resize(new Windows.Graphics.SizeInt32(w, h));
                await Task.Delay(500);
            }

            if (Environment.GetEnvironmentVariable("HABITGRID_SMOKE_LANG") is { Length: > 0 } language)
            {
                await window.SetLanguageAsync(language);
            }

            if (Environment.GetEnvironmentVariable("HABITGRID_SMOKE_MODE") is { Length: > 0 } smokeMode)
            {
                var mode = smokeMode.Trim().ToLowerInvariant() switch
                {
                    "light" => ThemeMode.Light,
                    "dark" => ThemeMode.Dark,
                    _ => ThemeMode.System
                };
                await window.SetThemeAsync(Themes.CandyBento, mode);
                await Task.Delay(300);
            }

            GamificationCoordinator.DialogsEnabled = false;
            var celebrations = 0;
            App.Host.Get<GamificationService>().Celebrated += (_, _) => celebrations++;
            var stepTimings = new List<(string Name, double Ms)>();

            await RunTimedStepAsync("onboarding", () => OnboardingJourneyAsync(window, logger), stepTimings, logger);
            await RunTimedStepAsync("plan", () => FreePlanThenLegacyPromoAsync(logger), stepTimings, logger);
            await RunTimedStepAsync("checkin", () => CheckInRoundTripAsync(window, logger), stepTimings, logger);
            await RunTimedStepAsync("editor", () => EditorJourneyAsync(window, logger), stepTimings, logger);

            await RunTimedStepAsync("pages-smoke", async () =>
            {
                foreach (var key in new[] { PageKeys.Today, PageKeys.Planner, PageKeys.Goals, PageKeys.Focus, PageKeys.Insights, PageKeys.Settings })
                {
                    await GoToAsync(window, key);
                    await SnapAsync(window, $"page-{key}");
                    logger.Info($"SMOKE page {key} OK");
                }
            }, stepTimings, logger);

            await GoToAsync(window, PageKeys.Today);
            await Task.Delay(500);
            await SnapAsync(window, "v6-today-bento");

            await RunTimedStepAsync("planner-hub", () => PlannerHubJourneyAsync(window, logger), stepTimings, logger);
            await RunTimedStepAsync("goals-hub", () => GoalsHubJourneyAsync(window, logger), stepTimings, logger);
            await RunTimedStepAsync("calendar", () => CalendarJourneyAsync(window, logger), stepTimings, logger);
            await RunTimedStepAsync("journal", () => JournalJourneyAsync(window, logger), stepTimings, logger);
            await RunTimedStepAsync("focus", () => FocusJourneyAsync(window, logger), stepTimings, logger);
            await RunTimedStepAsync("dashboard", () => DashboardJourneyAsync(window, logger), stepTimings, logger);
            await RunTimedStepAsync("detail", () => DetailJourneyAsync(window, logger), stepTimings, logger);
            await RunTimedStepAsync("buddy", () => BuddyJourneyAsync(window, logger, () => celebrations), stepTimings, logger);
            await RunTimedStepAsync("shortcuts", () => ShortcutsJourneyAsync(window, logger), stepTimings, logger);
            await RunTimedStepAsync("plus", () => PlusJourneyAsync(window, logger), stepTimings, logger);
            await RunTimedStepAsync("insights", () => InsightsJourneyAsync(window, logger), stepTimings, logger);
            await RunTimedStepAsync("moments", () => MomentsJourneyAsync(window, logger), stepTimings, logger);
            await RunTimedStepAsync("batch1", () => BatchOneJourneyAsync(window, logger), stepTimings, logger);
            await RunTimedStepAsync("challenge", () => ChallengeJourneyAsync(window, logger), stepTimings, logger);
            await RunTimedStepAsync("weekly", () => WeeklyJourneyAsync(window, logger), stepTimings, logger);
            await RunTimedStepAsync("wrapped", () => WrappedJourneyAsync(window, logger), stepTimings, logger);
            await RunTimedStepAsync("accessibility", () => AccessibilityAuditAsync(window, logger), stepTimings, logger);

            // Obsidian Carbon Dark + Warm Paper Light + Curated Pro Themes
            await RunTimedStepAsync("themes", async () =>
            {
                var variants = new (ThemeDefinition Theme, ThemeMode Mode, string Name)[]
                {
                    (Themes.Obsidian, ThemeMode.Dark, "obsidian-carbon"),
                    (Themes.Obsidian, ThemeMode.Light, "warm-paper"),
                    (Themes.MidnightTitanium, ThemeMode.Dark, "midnight-titanium"),
                    (Themes.TokyoRain, ThemeMode.Dark, "tokyo-rain"),
                    (Themes.NordicPine, ThemeMode.Dark, "nordic-pine"),
                    (Themes.EspressoGold, ThemeMode.Dark, "espresso-gold")
                };

                foreach (var (theme, mode, name) in variants)
                {
                    await window.SetThemeAsync(theme, mode);
                    await GoToAsync(window, PageKeys.Today);
                    await Task.Delay(450);
                    await SnapAsync(window, $"theme-{name}");
                }

                await window.SetThemeAsync(Themes.Obsidian, ThemeMode.Dark);
                logger.Info("SMOKE themes OK");
            }, stepTimings, logger);

            var phaseBSnapshot = await RunTimedStepAsync("phaseB", () => PhaseBJourneyAsync(window, logger), stepTimings, logger);
            await RunTimedStepAsync("phaseE-focus-palette-dock", () => PhaseEJourneyAsync(window, logger), stepTimings, logger);

            await RunTimedStepAsync("settings", () => SettingsJourneyAsync(window, logger), stepTimings, logger);

            // Chỉ khi HABITGRID_SMOKE_ERASE=1 (một lượt smoke riêng ở CI): xóa sạch dữ liệu của thư mục smoke nên phải chạy CUỐI
            // và không được dùng chung thư mục với bước WidgetHost self-test (cần dữ liệu smoke còn nguyên).
            if (Environment.GetEnvironmentVariable("HABITGRID_SMOKE_ERASE") == "1")
            {
                await RunTimedStepAsync("erase", () => EraseJourneyAsync(logger), stepTimings, logger);
            }
            else
            {
                await RunTimedStepAsync("reopen", () => VerifyPhaseBPersistenceAfterReopenAsync(window.DispatcherQueue, logger, phaseBSnapshot), stepTimings, logger);
            }

            LogStepTimingSummary(stepTimings, logger);
            logger.Info("SMOKE OK");
            Environment.Exit(0);
        }
        catch (Exception ex)
        {
            logger.Error("SMOKE FAILED", ex);
            Environment.Exit(2);
        }
    }

    // ------------------------------------------------------------------ onboarding

    private static async Task OnboardingJourneyAsync(MainWindow window, IAppLogger logger)
    {
        Require(window.IsOnboarding, "Dữ liệu trống nhưng không thấy onboarding.");
        var page = window.CurrentOnboardingPage ?? throw new InvalidOperationException("Không có trang onboarding.");
        var vm = page.ViewModel;
        await Task.Delay(500);
        await SnapAsync(window, "onboarding-1-welcome");

        await page.GoNextAsync();
        Require(vm.Step == OnboardingStep.Goals && page.IsPanelVisible(OnboardingStep.Goals), "Không sang được bước chủ đề.");
        Require(!vm.CanGoNext, "Chưa chọn chủ đề mà vẫn đi tiếp được.");
        vm.ToggleTopic(HabitTopic.Fitness);
        vm.ToggleTopic(HabitTopic.Mind);
        page.RefreshForSmoke();
        await Task.Delay(700);
        await SnapAsync(window, "onboarding-2-goals");

        await page.GoNextAsync();
        Require(vm.Step == OnboardingStep.Habits && page.IsPanelVisible(OnboardingStep.Habits), "Không sang được bước thói quen.");
        Require(vm.Suggestions.Count >= 16, "Thiếu gợi ý thói quen.");
        Require(vm.Picked.Count == 2, $"Kỳ vọng tự chọn sẵn 2 thói quen mẫu, thực tế {vm.Picked.Count}.");

        foreach (var seeded in vm.Picked.ToList())
        {
            vm.RemovePicked(seeded);
        }

        Require(!vm.CanGoNext, "Đã xóa hết thói quen nhưng vẫn đi tiếp được.");
        vm.TogglePick(HabitTemplates.Find("fit.gym")!);
        vm.TogglePick(HabitTemplates.Find("mind.meditate")!);
        var gymPick = vm.Picked.First(p => p.Template?.Id == "fit.gym");
        gymPick.SchedulePreset = OnboardingSchedulePreset.Weekdays;
        Require(gymPick.ResolveFrequency(App.Host.Get<IDayProvider>().GetToday()) is HabitFrequency.WeekDays,
            "Lịch T2-T6 chưa ánh xạ đúng sang HabitFrequency.WeekDays.");
        page.RefreshForSmoke();
        await Task.Delay(700);
        await SnapAsync(window, "onboarding-3-habits");
        // Trả lịch fit.gym (Boolean) về mặc định để luôn xuất hiện trên Hôm nay kể cả cuối tuần khi chạy CheckInRoundTripAsync.
        gymPick.SchedulePreset = OnboardingSchedulePreset.TemplateDefault;

        await page.GoNextAsync();
        Require(vm.Step == OnboardingStep.Buddy && page.IsPanelVisible(OnboardingStep.Buddy), "Không sang được bước Buddy.");
        vm.BuddyName = "Mochi";
        vm.TogglePreviewCheckIn(0);
        Require(vm.PreviewCheckedIn, "Chạm thử check-in trên preview không bật PreviewCheckedIn.");
        page.RefreshForSmoke();
        await Task.Delay(700);
        await SnapAsync(window, "onboarding-4-buddy");

        await page.GoNextAsync();
        Require(vm.Step == OnboardingStep.Reminder && page.IsPanelVisible(OnboardingStep.Reminder), "Không sang được bước nhắc nhở.");
        Require(vm.EnableDesktopWidget, "Công tắc Desktop Widget phải mặc định bật.");
        await Task.Delay(700);
        await SnapAsync(window, "onboarding-5-reminder");

        await page.FinishAsync();
        await Task.Delay(1200);

        Require(!window.IsOnboarding, "Onboarding xong nhưng vẫn ở chế độ onboarding.");
        var habits = await App.Host.Get<IHabitRepository>().GetAllActiveAsync();
        Require(habits.Count == 2, $"Kỳ vọng 2 thói quen sau onboarding, thực tế {habits.Count}.");
        Require((await App.Host.Get<IProfileRepository>().GetAsync()).BuddyName == "Mochi", "Tên Buddy không được lưu.");
        var settings = App.Host.Get<ISettingsStore>();
        Require(await settings.GetAsync(SettingKeys.OnboardingDone) == "1", "Chưa đánh dấu onboarding xong.");
        Require(await settings.GetAsync(SettingKeys.WidgetsAutoStart) == "1", "Chưa lưu bật Desktop Widget khi khởi động.");
        Require(window.CurrentPageKey == PageKeys.Today, "Sau onboarding không vào trang Hôm nay.");

        var todayVm = App.Host.Get<TodayViewModel>();
        await todayVm.LoadAsync();
        Require(todayVm.DoneCount == 0, $"Preview check-in không được ghi vào DB (DoneCount={todayVm.DoneCount}).");

        await SnapAsync(window, "today-after-onboarding");
        logger.Info("SMOKE onboarding OK");
    }

    // ------------------------------------------------------------------ check-in

    private static async Task CheckInRoundTripAsync(MainWindow window, IAppLogger logger)
    {
        var logs = App.Host.Get<IDayLogRepository>();
        var today = App.Host.Get<TodayViewModel>();

        await today.LoadAsync();
        await Task.Delay(400);

        // Kiểm tra 3 chế độ xem v5.0 (Compact -> Matrix -> Tile) rồi về Tile cho bài kiểm tra HabitCard.
        await today.SetViewModeAsync(TodayViewMode.Compact);
        await Task.Delay(250);
        await SnapAsync(window, "today-compact");
        await today.SetViewModeAsync(TodayViewMode.Matrix);
        await Task.Delay(250);
        await today.SetViewModeAsync(TodayViewMode.Tile);
        await Task.Delay(400);

        var pending = today.Groups.SelectMany(g => g.Items).FirstOrDefault(i => i.Kind == HabitKind.Boolean)
                      ?? throw new InvalidOperationException("Không có thói quen kiểu có/không để check-in.");

        // Kiểm tra Goal of the Day + bộ lọc nhanh trên trang Hôm nay (vẫn trả về All trước khi check-in).
        await today.ToggleGoalOfDayAsync(pending);
        Require(pending.IsGoalOfDay && today.GoalOfDayHabitId == pending.Id, "Không ghim được Goal of the Day.");
        today.Filter = TodayFilter.Pending;
        Require(today.HasVisibleItems && today.Groups.SelectMany(g => g.Items).Any(i => i.Id == pending.Id), "Bộ lọc Chưa xong không hiển thị thẻ.");
        today.Filter = TodayFilter.All;
        await Task.Delay(300);

        var doneBefore = today.DoneCount;
        var button = FindCards(window.Content).FirstOrDefault(c => c.Item?.Id == pending.Id)
                     ?? throw new InvalidOperationException("Không tìm thấy nút check trên giao diện.");

        // Xác nhận thẻ thói quen đầu tiên nằm trong viewport ban đầu (above the fold).
        var cardTop = button.TransformToVisual(window.Content).TransformPoint(new Windows.Foundation.Point(0, 0)).Y;
        Require(cardTop < Math.Max(680, window.Bounds.Height - 80), $"Thẻ thói quen đầu tiên bị đẩy xuống dưới fold (Y={cardTop:0}).");

        await button.PerformClickAsync();
        await Task.Delay(900);

        var saved = await logs.GetAsync(pending.Id, today.Today)
                    ?? throw new InvalidOperationException("Bấm nút nhưng DB không có ghi nhận.");

        Require(saved.Status == DayStatus.Done && today.DoneCount == doneBefore + 1,
            $"Sau check-in kỳ vọng Done và DoneCount {doneBefore + 1}, thực tế {saved.Status} / {today.DoneCount}.");
        await SnapAsync(window, "today-checked");
        logger.Info("SMOKE check-in OK");

        await today.UndoAsync();
        await Task.Delay(500);
        Require(await logs.GetAsync(pending.Id, today.Today) is null && today.DoneCount == doneBefore, "Hoàn tác không đưa dữ liệu về trạng thái trước.");
        logger.Info("SMOKE undo OK");

        // Trạng thái dở dang của thẻ số (thanh tiến độ), rồi hoàn thành cả ngày (hero ăn mừng), rồi xem ngày cũ.
        var numeric = today.Groups.SelectMany(g => g.Items).FirstOrDefault(i => i.Kind is HabitKind.Duration or HabitKind.Count);
        if (numeric is not null)
        {
            await today.SetValueAsync(numeric, Math.Max(1, numeric.Target / 3));
            await Task.Delay(700);
            AssertCardsMatchViewModel(window, today);
        await SnapAsync(window, "today-partial");
            Require(numeric.Status != DayStatus.Done && numeric.Progress > 0, "Thẻ số không hiện tiến độ dở dang.");
        }

        foreach (var item in today.Groups.SelectMany(g => g.Items).Where(i => !i.IsDone && i.Kind != HabitKind.Quit).ToList())
        {
            var card = FindCards(window.Content).First(c => c.Item?.Id == item.Id);
            await card.PerformClickAsync();
            await Task.Delay(500);
        }

        await Task.Delay(700);
        Require(today.AllDone, "Check hết mà chưa AllDone.");
        Require(today.BuddyMood == BuddyMood.Ecstatic, "Buddy không ăn mừng khi xong hết.");
        AssertCardsMatchViewModel(window, today);
        await SnapAsync(window, "today-all-done");
        logger.Info("SMOKE all-done OK");

        await today.SelectDayAsync(today.Today.AddDays(-1));
        await Task.Delay(700);
        Require(today.IsViewingPast, "Không chuyển sang xem ngày cũ.");
        await SnapAsync(window, "today-past-day");
        await today.SelectDayAsync(today.Today);
        await Task.Delay(400);
        logger.Info("SMOKE past-day OK");
    }

    // ------------------------------------------------------------------ tạo / sửa thói quen

    private static async Task EditorJourneyAsync(MainWindow window, IAppLogger logger)
    {
        var habits = App.Host.Get<IHabitRepository>();
        var root = window.Content as FrameworkElement ?? throw new InvalidOperationException("Cửa sổ chưa có nội dung.");

        // --- tạo mới ---
        var createTask = HabitEditorDialog.ShowAsync(root.XamlRoot);
        await Task.Delay(700);
        var view = FindEditorView(root) ?? throw new InvalidOperationException("Hộp thoại tạo thói quen không mở được.");

        view.ViewModel.Name = "Đọc sách (smoke)";
        view.ViewModel.Kind = HabitKind.Duration;
        view.ViewModel.Target = 25;
        view.ViewModel.FrequencyType = FrequencyType.WeekDays;
        view.ViewModel.WeekDays = Core.Models.DayOfWeekMask.Monday | Core.Models.DayOfWeekMask.Wednesday | Core.Models.DayOfWeekMask.Friday;
        view.ViewModel.TimeOfDay = TimeOfDay.Evening;
        view.ViewModel.ColorHue = "#EC4899";
        view.ViewModel.AddReminder();
        await Task.Delay(600);
        await SnapElementAsync(view.FullContent, "editor-new");

        Require(await view.TrySaveAsync(), "Lưu thói quen mới thất bại.");
        CloseDialogs(root);
        Require(await createTask is not null, "Hộp thoại không trả về thói quen đã lưu.");

        var created = (await habits.GetAllActiveAsync()).FirstOrDefault(h => h.Name == "Đọc sách (smoke)")
                      ?? throw new InvalidOperationException("Thói quen mới không có trong DB.");
        Require(created.Kind == HabitKind.Duration && created.Target.Value == 25, "Loại/mục tiêu không được lưu.");
        Require(created.Frequency is HabitFrequency.WeekDays, "Tần suất không được lưu.");
        Require(created.Reminders.Count == 1, "Nhắc nhở không được lưu.");
        logger.Info("SMOKE editor create OK");

        // --- dữ liệu không hợp lệ phải được chặn ---
        var invalidTask = HabitEditorDialog.ShowAsync(root.XamlRoot);
        await Task.Delay(600);
        var invalidView = FindEditorView(root) ?? throw new InvalidOperationException("Không mở được hộp thoại lần hai.");
        Require(!await invalidView.TrySaveAsync(), "Lưu thói quen không tên lại thành công.");
        await Task.Delay(300);
        await SnapElementAsync(invalidView.FullContent, "editor-error");
        CloseDialogs(root);
        await invalidTask;
        logger.Info("SMOKE editor validation OK");

        // --- sửa ---
        var editTask = HabitEditorDialog.ShowAsync(root.XamlRoot, created);
        await Task.Delay(700);
        var editView = FindEditorView(root) ?? throw new InvalidOperationException("Hộp thoại sửa không mở được.");
        Require(editView.ViewModel.IsEditing && editView.ViewModel.Name == "Đọc sách (smoke)", "Hộp thoại sửa không nạp đúng dữ liệu.");
        editView.ViewModel.Name = "Đọc sách (đã sửa)";
        editView.ViewModel.FrequencyType = FrequencyType.TimesPerWeek;
        editView.ViewModel.TimesPerWeek = 4;
        await Task.Delay(400);
        await SnapElementAsync(editView.FullContent, "editor-edit");

        Require(await editView.TrySaveAsync(), "Lưu chỉnh sửa thất bại.");
        CloseDialogs(root);
        await editTask;

        var edited = await habits.GetByIdAsync(created.Id);
        Require(edited!.Name == "Đọc sách (đã sửa)" && edited.Frequency is HabitFrequency.TimesPerWeek { Times: 4 }, "Chỉnh sửa không được lưu.");
        Require(edited.Id == created.Id, "Sửa không được đổi Id.");
        logger.Info("SMOKE editor edit OK");
    }

    // ------------------------------------------------------------------ trang Thói quen + chi tiết

    private static async Task DetailJourneyAsync(MainWindow window, IAppLogger logger)
    {
        await SeedHistoryAsync();
        await GoToAsync(window, PageKeys.Habits);
        await Task.Delay(500);

        var cards = FindAll<HabitCollectionCard>(window.Content).Where(c => c.Item is not null).ToList();
        var habits = App.Host.Get<HabitsViewModel>();
        Require(cards.Count > 0 && cards.Count == habits.Items.Count,
            $"Trang Thói quen hiển thị {cards.Count} thẻ nhưng view model có {habits.Items.Count}.");
        Require(cards.All(c => c.Item!.Heatmap is { Weeks.Count: HabitsViewModel.HeatmapWeeks }), "Thẻ thiếu heatmap 12 tuần.");
        await SnapAsync(window, "habits-collection");

        var habitsPage = (window.CurrentPage as GoalsHubPage)?.EmbeddedHabitsPage as HabitsPage ?? window.CurrentPage as HabitsPage;
        if (habitsPage is not null)
        {
            // Kiểm tra lọc tìm kiếm & sắp xếp trên trang Thói quen rồi trả về mặc định.
            var beforeCount = habits.Items.Count;
            habits.SearchQuery = habits.Items[0].Name;
            Require(habits.Items.Count >= 1 && !habits.CanReorder, "Lọc tìm kiếm trang Thói quen không hoạt động.");
            habits.SearchQuery = string.Empty;
            Require(habits.Items.Count == beforeCount && habits.CanReorder, "Xóa tìm kiếm không khôi phục danh sách Thói quen.");

            // Empty filter state + Clear filters CTA
            habits.SearchQuery = "___no_match_phase_e___";
            await Task.Delay(200);
            var emptyPanel = habitsPage.FindName("EmptyPanel") as FrameworkElement
                             ?? throw new InvalidOperationException("Không tìm thấy EmptyPanel trên HabitsPage.");
            var emptyPrimaryCta = habitsPage.FindName("EmptyPrimaryCta") as Button
                                  ?? throw new InvalidOperationException("Không tìm thấy EmptyPrimaryCta trên HabitsPage.");
            Require(emptyPanel.Visibility == Visibility.Visible && emptyPrimaryCta.Visibility == Visibility.Visible,
                "Lọc không khớp trên HabitsPage không hiển thị EmptyPanel và CTA xóa bộ lọc.");
            InvokeButton(emptyPrimaryCta);
            await Task.Delay(250);
            Require(string.IsNullOrEmpty(habits.SearchQuery) && habits.Items.Count == beforeCount && emptyPanel.Visibility == Visibility.Collapsed,
                "Bấm CTA xóa bộ lọc trên HabitsPage không khôi phục danh sách thói quen.");

            // Matrix cell note persistence (add, verify, render indicator in HabitsMatrixView, then clear test note on empty log).
            var logsRepo = App.Host.Get<IDayLogRepository>();
            var noteHabit = habits.Items[0];
            var noteDay = habits.Today;
            await MatrixCellNoteFlyout.SaveNoteAsync(logsRepo, noteHabit.Id, noteDay, "Smoke matrix note");
            var savedNoteLog = await logsRepo.GetAsync(noteHabit.Id, noteDay);
            Require(savedNoteLog?.Note == "Smoke matrix note", "Matrix cell note không được lưu.");

            var emptyNoteDay = habits.Today.AddDays(-3);
            var existingEmptyDay = await logsRepo.GetAsync(noteHabit.Id, emptyNoteDay);
            if (existingEmptyDay is null)
            {
                await MatrixCellNoteFlyout.SaveNoteAsync(logsRepo, noteHabit.Id, emptyNoteDay, "Temp empty-day note");
                Require((await logsRepo.GetAsync(noteHabit.Id, emptyNoteDay))?.Note == "Temp empty-day note", "Không lưu được ghi chú cho ngày chưa có DayLog.");
                await MatrixCellNoteFlyout.SaveNoteAsync(logsRepo, noteHabit.Id, emptyNoteDay, null);
                Require(await logsRepo.GetAsync(noteHabit.Id, emptyNoteDay) is null, "Xóa ghi chú trên ngày rỗng không dọn bản ghi trống.");
            }

            await habitsPage.SetMatrixViewForSmokeAsync(true);
            await Task.Delay(400);
            Require(habitsPage.MatrixRowCountForSmoke > 1, "Bảng ma trận không dựng được hàng thói quen.");

            // Sticky-name Matrix check: horizontal ScrollViewer scrolls day cells while pinned habit name column stays fixed in X.
            var matrixView = FindAll<HabitGrid.WinUI.Pages.Habits.HabitsMatrixView>(window.Content).FirstOrDefault()
                             ?? throw new InvalidOperationException("Không tìm thấy HabitsMatrixView.");
            var matrixScroll = FindAll<ScrollViewer>(matrixView).FirstOrDefault(s => s.HorizontalScrollBarVisibility == ScrollBarVisibility.Auto)
                               ?? throw new InvalidOperationException("Không tìm thấy ScrollViewer cuộn ngang trong HabitsMatrixView.");
            var pinnedName = FindAll<TextBlock>(matrixView).FirstOrDefault(tb => tb.Text == noteHabit.Name)
                             ?? throw new InvalidOperationException("Không tìm thấy tên thói quen ghim trái trong HabitsMatrixView.");
            var pinnedXBefore = ElementRectIn(pinnedName, matrixView).Left;
            if (matrixScroll.ScrollableWidth > 0)
            {
                matrixScroll.ChangeView(0, null, null, disableAnimation: true);
                await Task.Delay(200);
                var pinnedXAfter = ElementRectIn(pinnedName, matrixView).Left;
                Require(Math.Abs(pinnedXAfter - pinnedXBefore) < 0.5,
                    $"Cột tên thói quen trong Matrix bị trôi khi cuộn ngang (before={pinnedXBefore:0.0}, after={pinnedXAfter:0.0}).");
                matrixScroll.ChangeView(matrixScroll.ScrollableWidth, null, null, disableAnimation: true);
                await Task.Delay(200);
            }

            await SnapAsync(window, "habits-matrix");
            await habitsPage.SetMatrixViewForSmokeAsync(false);
            await Task.Delay(200);
        }

        cards[0].Open();
        await Task.Delay(900);

        var page = (window.CurrentPage as GoalsHubPage)?.EmbeddedHabitsPage as HabitDetailPage
                   ?? window.CurrentPage as HabitDetailPage
                   ?? throw new InvalidOperationException("Bấm thẻ thói quen không mở trang chi tiết.");
        await page.Loaded2;
        await Task.Delay(300);

        var vm = page.ViewModel;
        Require(vm.Habit?.Id == cards[0].Item!.Id, "Trang chi tiết mở sai thói quen.");
        Require(vm.Heatmap is { Weeks.Count: HabitDetailViewModel.HeatmapWeeks }, "Chi tiết thiếu heatmap 52 tuần.");
        Require(FindAll<HeatmapGrid>(window.Content).Any(h => h.IsInteractive && h.Data is not null), "Heatmap chi tiết chưa được vẽ.");

        var day = vm.Today.AddDays(-1);

        if (day >= vm.Habit!.StartDate)
        {
            var ok = await vm.SaveDayAsync(day, Math.Max(1, vm.Habit.EffectiveTarget), false, "Ghi chú từ smoke test", 4);
            Require(ok, "Không lưu được ngày trong trang chi tiết: " + vm.ErrorMessage);
            page.Render();
            Require(vm.Journal.Any(j => j.Note == "Ghi chú từ smoke test"), "Nhật ký không hiện ghi chú vừa lưu.");
            await Task.Delay(300);
        }

        await SnapAsync(window, "habit-detail");
        logger.Info("SMOKE habit detail OK");
    }

    private static async Task SettingsJourneyAsync(MainWindow window, IAppLogger logger)
    {
        var theme = App.Host.Get<ThemeService>();
        var loc = App.Host.Get<ILocalizer>();
        var originalLanguage = loc.Language;

        await GoToAsync(window, PageKeys.Settings);
        var settingsPage = window.CurrentPage as SettingsPage ?? throw new InvalidOperationException("Trang Cài đặt không dựng được.");
        Require(settingsPage.StudioBentoCardCountForSmoke == 4, $"Settings Studio Bento grid phải có 4 thẻ (2x2), thấy {settingsPage.StudioBentoCardCountForSmoke}.");
        await Task.Delay(350);

        // 1. Settings TOC navigation (Appearance & Pro · Data & AI · Widgets & Focus · Backup & Privacy)
        var settingsScroll = settingsPage.FindName("Scroll") as ScrollViewer
                             ?? throw new InvalidOperationException("Không tìm thấy ScrollViewer trên SettingsPage.");
        var tocHost = settingsPage.FindName("TocHost") as Grid
                      ?? throw new InvalidOperationException("Không tìm thấy TocHost trên SettingsPage.");
        var tocButtons = FindAll<Button>(tocHost).ToList();
        Require(tocButtons.Count == 4, $"Settings TOC phải có 4 nút điều hướng mục, thấy {tocButtons.Count}.");
        var backupTocBtn = tocButtons.FirstOrDefault(b => Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(b) == "Backup & Privacy")
                           ?? throw new InvalidOperationException("Không thấy nút TOC 'Backup & Privacy'.");
        var appearanceTocBtn = tocButtons.FirstOrDefault(b => Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(b) == "Appearance & Pro")
                               ?? throw new InvalidOperationException("Không thấy nút TOC 'Appearance & Pro'.");
        InvokeButton(backupTocBtn);
        await Task.Delay(450);
        Require(settingsScroll.VerticalOffset > 100, $"Bấm TOC 'Backup & Privacy' không cuộn xuống (offset={settingsScroll.VerticalOffset:0.0}).");
        InvokeButton(appearanceTocBtn);
        await Task.Delay(450);
        Require(settingsScroll.VerticalOffset < 80, $"Bấm TOC 'Appearance & Pro' không cuộn về đầu (offset={settingsScroll.VerticalOffset:0.0}).");

        // 2. Live Theme Preview reacts immediately to Light/Dark switch
        Require(FindAll<TextBlock>(settingsPage).Any(t => t.Text == "LIVE PREVIEW")
                && FindAll<TextBlock>(settingsPage).Any(t => t.Text == "DARK"),
            "Live Theme Preview không hiển thị trạng thái DARK.");
        await window.SetThemeAsync(Themes.Obsidian, ThemeMode.Light);
        await Task.Delay(250);
        Require(FindAll<TextBlock>(settingsPage).Any(t => t.Text == "LIGHT"),
            "Live Theme Preview không cập nhật sang LIGHT khi đổi theme mode.");
        await window.SetThemeAsync(Themes.Obsidian, ThemeMode.Dark);
        await Task.Delay(250);
        Require(FindAll<TextBlock>(settingsPage).Any(t => t.Text == "DARK"),
            "Live Theme Preview không trở về DARK.");

        // 3. Restore Purchases inline feedback banner
        var restoreBtn = FindAll<Button>(settingsPage)
            .FirstOrDefault(b => Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(b) == Ui.T("plus.restore"))
            ?? throw new InvalidOperationException("Không tìm thấy nút Restore Purchases trên SettingsPage.");
        InvokeButton(restoreBtn);
        await Task.Delay(600);
        var restoreExpected1 = Ui.T("plus.msg.nothing");
        var restoreExpected2 = Ui.T("plus.msg.restored");
        var hasRestoreFeedback = FindAll<TextBlock>(settingsPage)
            .Any(t => t.Visibility == Visibility.Visible &&
                      (t.Text == restoreExpected1 || t.Text == restoreExpected2 || t.Text.Length > 0 && IsInsideVisibleStatusBanner(t)));
        Require(hasRestoreFeedback, "Bấm Restore Purchases không hiển thị StatusBanner phản hồi.");

        // 4. Data Bento 2x2 (wide >= 760 DIP) <-> 1-col (narrow < 760 DIP) responsive collapse
        var bentoGrid = FindAll<Grid>(settingsPage).FirstOrDefault(g => g.Name == "StudioV6BentoGrid")
                        ?? throw new InvalidOperationException("Không tìm thấy StudioV6BentoGrid.");
        var prevWidth = settingsPage.Width;
        var prevHAlign = settingsPage.HorizontalAlignment;
        var isNarrowSettings = settingsPage.ActualWidth > 0 && settingsPage.ActualWidth < 760;

        if (isNarrowSettings)
        {
            Require(bentoGrid.ColumnDefinitions.Count == 1 && bentoGrid.RowDefinitions.Count == 4,
                $"Data Bento ở màn hẹp ({settingsPage.ActualWidth:0} DIP < 760) phải là 1x4, thực tế {bentoGrid.ColumnDefinitions.Count}x{bentoGrid.RowDefinitions.Count}.");

            settingsPage.HorizontalAlignment = HorizontalAlignment.Left;
            settingsPage.Width = 900;
            settingsPage.UpdateLayout();
            await Task.Delay(250);
            Require(bentoGrid.ColumnDefinitions.Count == 2 && bentoGrid.RowDefinitions.Count == 2,
                $"Data Bento khi mở rộng lên 900 DIP phải là 2x2, thực tế {bentoGrid.ColumnDefinitions.Count}x{bentoGrid.RowDefinitions.Count}.");

            settingsPage.Width = prevWidth;
            settingsPage.HorizontalAlignment = prevHAlign;
            settingsPage.UpdateLayout();
            await Task.Delay(250);
            Require(bentoGrid.ColumnDefinitions.Count == 1 && bentoGrid.RowDefinitions.Count == 4,
                $"Khôi phục chiều rộng hẹp không trả Data Bento về 1x4, thực tế {bentoGrid.ColumnDefinitions.Count}x{bentoGrid.RowDefinitions.Count}.");
        }
        else
        {
            Require(bentoGrid.ColumnDefinitions.Count == 2 && bentoGrid.RowDefinitions.Count == 2,
                $"Data Bento ở màn rộng phải là 2x2, thực tế {bentoGrid.ColumnDefinitions.Count}x{bentoGrid.RowDefinitions.Count}.");

            settingsPage.HorizontalAlignment = HorizontalAlignment.Left;
            settingsPage.Width = 700;
            settingsPage.UpdateLayout();
            await Task.Delay(250);
            Require(bentoGrid.ColumnDefinitions.Count == 1 && bentoGrid.RowDefinitions.Count == 4,
                $"Data Bento ở chiều rộng hẹp (<760) phải gộp thành 1x4, thực tế {bentoGrid.ColumnDefinitions.Count}x{bentoGrid.RowDefinitions.Count}.");

            settingsPage.Width = prevWidth;
            settingsPage.HorizontalAlignment = prevHAlign;
            settingsPage.UpdateLayout();
            await Task.Delay(250);
            Require(bentoGrid.ColumnDefinitions.Count == 2 && bentoGrid.RowDefinitions.Count == 2,
                $"Khôi phục chiều rộng không trả Data Bento về 2x2, thực tế {bentoGrid.ColumnDefinitions.Count}x{bentoGrid.RowDefinitions.Count}.");
        }

        await SnapAsync(window, "v6-settings-bento");

        // Giảm chuyển động: áp dụng ngay và nhớ lựa chọn.
        await theme.SetReduceMotionAsync(true);
        Require(!theme.AnimationsEnabled, "Bật giảm chuyển động nhưng hiệu ứng vẫn chạy.");
        await theme.SetReduceMotionAsync(false);

        // Đổi ngôn ngữ lúc chạy: chữ đổi ngay, rồi trả về như cũ.
        var other = originalLanguage == "en" ? "vi" : "en";
        var before = Ui.T("settings.title");
        await window.SetLanguageAsync(other);
        await Task.Delay(500);
        Require(Ui.T("settings.title") != before, "Đổi ngôn ngữ nhưng chữ không đổi.");
        await SnapAsync(window, "settings-other-language");
        await window.SetLanguageAsync(originalLanguage);
        await Task.Delay(300);
        Require(Ui.T("settings.title") == before, "Không trả lại được ngôn ngữ ban đầu.");

        logger.Info("SMOKE settings OK");
    }

    /// <summary>Đợt 1: sao lưu, tạm nghỉ, cảm xúc, routine — chạy thật trên dữ liệu smoke rồi dọn lại.</summary>
    private static async Task BatchOneJourneyAsync(MainWindow window, IAppLogger logger)
    {
        // F5 Sao lưu: sao lưu ngay phải tạo file đọc lại được; sao lưu tự động chỉ một lần mỗi ngày.
        var backups = App.Host.Get<HabitGrid.Data.V3.BackupManager>();
        var file = await backups.BackupNowAsync();
        Require(File.Exists(file.Path) && file.SizeBytes > 100, "Sao lưu ngay không tạo được file.");
        var manifest = await HabitGrid.Data.V3.SnapshotBackupService.ReadManifestAsync(file.Path);
        Require(manifest.Habits > 0 && manifest.DayLogs > 0, "File sao lưu không chứa dữ liệu.");
        Require(await backups.RunIfDueAsync() is not null && await backups.RunIfDueAsync() is null, "Tự sao lưu phải chạy đúng một lần mỗi ngày.");

        // F3 Tạm nghỉ: đánh dấu rồi kết thúc sớm phải trả dữ liệu về như cũ.
        var vacation = App.Host.Get<VacationService>();
        var habits = (await App.Host.Get<IHabitRepository>().GetAllActiveAsync()).Where(h => h.Kind != HabitKind.Quit).ToList();
        Require(habits.Count >= 3, $"Cần ít nhất 3 thói quen để thử routine và tạm nghỉ, có {habits.Count}.");
        var paused = habits.Last();
        var today = App.Host.Get<IDayProvider>().GetToday();
        var logs = App.Host.Get<IDayLogRepository>();
        var before = await logs.GetAsync(paused.Id, today.AddDays(1));
        var (check, marked) = await vacation.StartAsync(today.AddDays(1), today.AddDays(2), [paused.Id]);
        Require(check.IsValid && marked > 0, $"Không bắt đầu được tạm nghỉ: {check.Error}");
        Require((await logs.GetAsync(paused.Id, today.AddDays(1)))?.Status == DayStatus.Frozen, "Ngày nghỉ không được đánh dấu.");
        Require(await vacation.EndAsync() == marked, "Kết thúc tạm nghỉ không gỡ hết ngày đã đánh dấu.");
        Require((await logs.GetAsync(paused.Id, today.AddDays(1)))?.Status == before?.Status, "Dữ liệu không trở về như cũ sau khi kết thúc tạm nghỉ.");

        // F1 Routine: tạo từ hai thói quen, dải routine hiện trên Hôm nay, "xong cả routine" hoàn thành mọi bước.
        var routines = App.Host.Get<RoutineService>();
        var members = habits.Where(h => h.RoutineId is null).Take(2).ToList();
        Require(members.Count == 2, "Không đủ hai thói quen để tạo routine.");
        var created = await routines.CreateAsync(new RoutineDraft("Sáng", HabitIcon.Emoji("🌅"), TimeOfDay.Morning, members.Select(m => m.Id).ToList()));
        Require(created.Succeeded, $"Không tạo được routine: {created.Error}");

        await GoToAsync(window, PageKeys.Today);
        await Task.Delay(500);
        Require((await routines.ProgressAsync()).Any(p => p.Routine.Id == created.Routine!.Id), "Routine chưa xuất hiện trong dịch vụ.");

        // P4 Hẹn giờ: đang Plus tặng nên dựng được bộ chạy cho hai bước; chạy hết giờ thì cả hai bước hoàn thành.
        var runner = await App.Host.Get<RoutineTimerService>().BuildRunnerAsync(created.Routine!.Id)
            ?? throw new InvalidOperationException("Không dựng được bộ chạy routine hẹn giờ.");
        Require(runner.Steps.Count == 2, "Bộ chạy routine phải có đúng hai bước chưa xong.");
        var t0 = DateTime.UtcNow;
        runner.Start(t0);
        Require(runner.Tick(t0.AddHours(1)).Count == 2 && runner.IsFinished, "Hết giờ phải hoàn thành cả hai bước.");

        // F4 Cảm xúc: chọn một mức, kiểm tra đã lưu, rồi bỏ chọn.
        var mood = FindAll<MoodBar>(window.Content).FirstOrDefault() ?? throw new InvalidOperationException("Không thấy thanh cảm xúc.");
        await mood.PickForTestAsync(4);
        Require((await App.Host.Get<DailyMoodService>().GetAsync(today))?.Mood == 4, "Cảm xúc không được lưu.");
        await SnapAsync(window, "today-routine-mood");
        await mood.PickForTestAsync(4);
        Require(await App.Host.Get<DailyMoodService>().GetAsync(today) is null, "Bỏ chọn cảm xúc không xóa dữ liệu.");

        var done = await routines.CompleteAllAsync(created.Routine!.Id);
        Require((await routines.ProgressAsync()).Single(p => p.Routine.Id == created.Routine.Id).IsComplete, "Xong cả routine nhưng chưa hoàn thành mọi bước.");
        await routines.DeleteAsync(created.Routine.Id);
        Require(!(await routines.ListAsync()).Any(), "Xóa routine không thành công.");
        logger.Info($"SMOKE batch1 OK (backup {file.SizeBytes} bytes, vacation {marked} days, routine steps done {done}, mood saved)");
    }

    /// <summary>F2: bắt đầu thử thách, kiểm tra tiến độ "Ngày 1/N"; rồi dọn để không ảnh hưởng các bước sau.</summary>
    private static async Task ChallengeJourneyAsync(MainWindow window, IAppLogger logger)
    {
        var service = App.Host.Get<ChallengeService>();
        var started = await service.StartAsync("read10", Ui.T("challenge.read10"), 30);
        Require(started.Succeeded, $"Không bắt đầu được thử thách: {started.Error}");

        var board = await service.RefreshAsync();
        Require(board.Items.Single().State == ChallengeState.Active && board.Items.Single().DayNumber == 1, "Thử thách mới phải ở ngày 1 và đang chạy.");

        // Dọn: xóa thói quen của thử thách để không lẫn vào các bước kiểm sau.
        await App.Host.Get<IHabitRepository>().SoftDeleteAsync(started.Challenge!.HabitId);
        Require((await service.RefreshAsync()).Items.Count == 0, "Xóa thói quen nhưng thử thách vẫn còn chạy.");
        logger.Info("SMOKE challenge OK");
    }

    /// <summary>F6: chọn ý định tuần (chạy mọi ngày) và dựng tổng kết tuần trước từ dữ liệu mẫu.</summary>
    private static async Task WeeklyJourneyAsync(MainWindow window, IAppLogger logger)
    {
        var service = App.Host.Get<WeeklyRecapService>();
        var repo = App.Host.Get<IHabitRepository>();
        var habits = (await repo.GetAllActiveAsync()).Where(h => h.Kind != HabitKind.Quit).ToList();
        Require(await service.SetIntentAsync(habits[0].Id), "Không chọn được ý định tuần.");
        Require((await service.GetAsync()).Intent?.HabitId == habits[0].Id, "Ý định tuần không được lưu.");

        var today = App.Host.Get<IDayProvider>().GetToday();
        var logsRepo = App.Host.Get<IDayLogRepository>();
        var logs = new List<DayLog>();
        foreach (var habit in habits)
        {
            logs.AddRange(await logsRepo.GetRangeAsync(habit.Id, today.AddDays(-28), today));
        }

        var monday = HabitGrid.Core.Domain.PeriodCalendar.StartOfWeek(today, DayOfWeek.Monday);
        var recap = HabitGrid.Core.Domain.Insights.WeeklyRecapBuilder.Build(habits, logs, monday);
        Require(recap.CheckIns > 0, "Dữ liệu mẫu không có check-in tuần trước để tổng kết.");

        await service.SetIntentAsync(null);
        logger.Info($"SMOKE weekly OK (rate {recap.Rate:P0}, checkins {recap.CheckIns}, tip {recap.Tip})");
    }

    /// <summary>P1: số liệu tháng này từ dữ liệu mẫu, rồi render từng slide thành PNG 1080×1920 (lưu vài ảnh để duyệt).</summary>
    private static async Task WrappedJourneyAsync(MainWindow window, IAppLogger logger)
    {
        var service = App.Host.Get<WrappedService>();
        var data = await service.BuildAsync(0);
        Require(!data.IsEmpty && data.TopHabit is not null, "Wrapped tháng này trống dù dữ liệu mẫu có check-in.");
        Require(WrappedSlides.CanView(5, service.IsPlus), "Đang Plus tặng mà không xem được đủ slide.");

        Directory.CreateDirectory(Shot.Directory);
        var sizes = new List<int>();

        foreach (var kind in WrappedSlides.All)
        {
            var png = await HabitGrid.WinUI.Moments.WrappedDialog.RenderSlidePngForTestAsync(FindAll<Panel>(window.Content).First(), kind, data, withPhoto: false);
            Require(png.Length > 8_000, $"Ảnh Wrapped slide {kind} quá nhỏ ({png.Length} byte).");
            sizes.Add(png.Length);

            if (kind is WrappedSlideKind.Total or WrappedSlideKind.TopHabit or WrappedSlideKind.GoldenHour)
            {
                await File.WriteAllBytesAsync(Path.Combine(Shot.Directory, $"{++_shotNo:00}-wrapped-{kind}.png"), png);
            }
        }

        // Mở trang Insights để chắc nút Wrapped có tên cho trình đọc màn hình (kiểm trợ năng chạy sau đó).
        await GoToAsync(window, PageKeys.Insights);
        logger.Info($"SMOKE wrapped OK (checkins {data.TotalCheckIns}, top {data.TopHabit!.Name}, perfect {data.PerfectDays}, png {string.Join('/', sizes)})");
    }

    private static async Task MomentsJourneyAsync(MainWindow window, IAppLogger logger)
    {
        var habit = App.Host.Get<HabitsViewModel>().Items.First();
        await window.RunCommandAsync(new PaletteCommand(PaletteKind.OpenHabit, habit.Name, habit.Id.ToString()));
        await Task.Delay(900);
        var page = window.CurrentPage as HabitDetailPage ?? throw new InvalidOperationException("Không mở được trang chi tiết để thêm ảnh.");

        // Ảnh JPEG thật (dải màu) tạo bằng bộ mã hóa của Windows.
        var jpeg = await MakeJpegAsync();
        Require(page.AddMomentForTest(jpeg) == MomentAddResult.Added, "Không thêm được ảnh khoảnh khắc.");
        Require(page.AddMomentForTest(jpeg) == MomentAddResult.Added, "Đang Plus tặng mà vẫn bị giới hạn 1 ảnh/ngày.");
        Require(page.AddMomentForTest(jpeg, 1) == MomentAddResult.Added && page.AddMomentForTest(jpeg, 2) == MomentAddResult.Added && page.AddMomentForTest(jpeg, 3) == MomentAddResult.Added, "Không thêm được ảnh các ngày trước.");
        Require(App.Host.Get<MomentService>().Store.ForHabit(habit.Id).Count == 5, "Kho ảnh không có đủ 5 ảnh.");
        await Task.Delay(600);
        await SnapAsync(window, "habit-moments");

        // Thẻ chia sẻ: mở hộp thoại, render PNG 1080×1920 như nút Lưu ảnh.
        var root = window.Content.XamlRoot;
        var showing = page.OpenShareForTestAsync();
        await Task.Delay(1500);
        var card = HabitGrid.WinUI.Moments.ShareCardDialog.CurrentCard ?? throw new InvalidOperationException("Thẻ chia sẻ không dựng được.");
        var png = await HabitGrid.WinUI.Moments.MomentCapture.RenderPngAsync(card, 1080, 1920);
        Require(png.Length > 10_000, $"Ảnh thẻ chia sẻ quá nhỏ ({png.Length} byte).");
        Directory.CreateDirectory(Shot.Directory);
        await File.WriteAllBytesAsync(Path.Combine(Shot.Directory, $"{++_shotNo:00}-share-card.png"), png);

        // P7: dải 4 ảnh (đang Plus tặng) phải dựng được và khác thẻ một ảnh.
        var select = HabitGrid.WinUI.Moments.ShareCardDialog.SelectLayoutForTest ?? throw new InvalidOperationException("Hộp thoại thẻ chia sẻ không cho chọn bố cục.");
        await select(HabitGrid.Core.Domain.Moments.ShareLayout.Strip4);
        await Task.Delay(1200);
        var stripCard = HabitGrid.WinUI.Moments.ShareCardDialog.CurrentCard ?? throw new InvalidOperationException("Dải 4 ảnh không dựng được.");
        var stripPng = await HabitGrid.WinUI.Moments.MomentCapture.RenderPngAsync(stripCard, 1080, 1920);
        Require(stripPng.Length > 10_000 && stripPng.Length != png.Length, "Dải 4 ảnh giống hệt thẻ một ảnh.");
        await File.WriteAllBytesAsync(Path.Combine(Shot.Directory, $"{++_shotNo:00}-share-strip.png"), stripPng);

        var dialog = VisualTreeHelper.GetOpenPopupsForXamlRoot(root).Select(p => p.Child).OfType<ContentDialog>().FirstOrDefault();

        // Ảnh cả hộp thoại (bố cục 2 cột) để duyệt giao diện.
        if (dialog?.Content is UIElement dialogContent)
        {
            await SnapElementAsync(dialogContent, "share-dialog");
        }

        dialog?.Hide();
        await showing;
        logger.Info($"SMOKE moments OK (5 photos, share card {png.Length} bytes, strip {stripPng.Length} bytes)");
    }

    private static async Task<byte[]> MakeJpegAsync()
    {
        const int size = 320;
        var pixels = new byte[size * size * 4];

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var i = (y * size + x) * 4;
                pixels[i] = (byte)(120 + x / 3);
                pixels[i + 1] = (byte)(60 + y / 4);
                pixels[i + 2] = (byte)(200 - x / 4);
                pixels[i + 3] = 255;
            }
        }

        using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
        var encoder = await Windows.Graphics.Imaging.BitmapEncoder.CreateAsync(Windows.Graphics.Imaging.BitmapEncoder.JpegEncoderId, stream);
        encoder.SetPixelData(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Ignore, size, size, 96, 96, pixels);
        await encoder.FlushAsync();
        var bytes = new byte[stream.Size];
        stream.Seek(0);
        await stream.ReadAsync(System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.AsBuffer(bytes), (uint)bytes.Length, Windows.Storage.Streams.InputStreamOptions.None);
        return bytes;
    }

    /// <summary>
    /// "Xóa toàn bộ dữ liệu" chạy đúng luồng thật (AppDataEraser) trên thư mục dữ liệu smoke: CSDL rỗng, ảnh/sao lưu/nhật ký được xóa,
    /// app ghi lại được ngay sau đó. Từ chối chạy nếu không phải thư mục dữ liệu riêng.
    /// </summary>
    private static async Task EraseJourneyAsync(IAppLogger logger)
    {
        Require(AppPaths.IsCustomDataDir, "Smoke xóa dữ liệu chỉ được chạy trên HABITGRID_DATA_DIR riêng.");

        var db = App.Host.Get<HabitGrid.Data.HabitGridDatabase>();
        var backups = App.Host.Get<HabitGrid.Data.V3.BackupManager>();
        var moments = Path.Combine(AppPaths.DataDir, "moments");
        Directory.CreateDirectory(moments);
        await File.WriteAllBytesAsync(Path.Combine(moments, "erase-me.jpg"), [0xFF, 0xD8, 0xFF, 0x00]);
        await backups.BackupNowAsync();
        Require(backups.List().Count > 0, "Chưa có bản sao lưu để kiểm tra việc xóa.");

        var habits = await App.Host.Get<IHabitRepository>().GetAllAsync();
        Require(habits.Count > 0, "Smoke chưa có thói quen nào để kiểm tra việc xóa.");

        await App.Host.Get<ISettingsStore>().SetAsync("smoke.before-erase", "1");
        var deleted = await AppDataEraser.EraseAsync(db, AppPaths.DataDir, backups.Directory, AppPaths.LogDir);
        Require(deleted >= 2, $"Chỉ xóa được {deleted} file (cần ít nhất ảnh và bản sao lưu).");
        Require(!File.Exists(Path.Combine(moments, "erase-me.jpg")), "Ảnh khoảnh khắc vẫn còn sau khi xóa.");
        Require(!File.Exists(Path.Combine(AppPaths.DataDir, "device-id")), "device-id vẫn còn sau khi xóa.");
        Require(!File.Exists(Path.Combine(AppPaths.DataDir, ".integrity.key")), ".integrity.key vẫn còn sau khi xóa.");
        Require(backups.List().Count == 0, "Bản sao lưu vẫn còn sau khi xóa.");
        Require((await App.Host.Get<IHabitRepository>().GetAllAsync()).Count == 0, "Thói quen vẫn còn trong CSDL sau khi xóa.");
        Require(await App.Host.Get<ISettingsStore>().GetAsync("smoke.before-erase") is null, "Cài đặt vẫn còn sau khi xóa.");

        // Ghi lại được ngay (cấu trúc CSDL còn nguyên).
        await App.Host.Get<ISettingsStore>().SetAsync("smoke.after-erase", "1");
        Require(await App.Host.Get<ISettingsStore>().GetAsync("smoke.after-erase") == "1", "Không ghi lại được sau khi xóa.");
        logger.Info($"SMOKE erase OK ({deleted} files removed, database empty)");
    }

    /// <summary>Bảng điều khiển Hôm nay: ẩn một khối, đưa khối khác lên đầu, bố cục được lưu và áp đúng thứ tự trên giao diện; đặt lại trả về mặc định.</summary>
    private static async Task PlannerHubJourneyAsync(MainWindow window, IAppLogger logger)
    {
        await GoToAsync(window, PageKeys.Planner);
        var hub = window.CurrentPage as PlannerHubPage ?? throw new InvalidOperationException("Không mở được PlannerHubPage.");
        await Task.Delay(500);

        await hub.ViewModel.AddBlockAsync("Deep Work Architecture", 9 * 60, 60, colorHex: "#10B981");
        await hub.ViewModel.AddBlockAsync("Design Overlap Sync", 9 * 60 + 30, 60, colorHex: "#38BDF8");
        await hub.ViewModel.AddBlockAsync("Evening Review & Walk", 17 * 60, 45, colorHex: "#0EA5E9");
        await hub.ViewModel.SaveMorningPlanAsync("Ship HabitGrid 6.0 Obsidian Bento Studio");
        await GoToAsync(window, PageKeys.Planner);
        await Task.Delay(500);

        Require(hub.ViewModel.Blocks.Count >= 3, "PlannerHub không lưu được time blocks.");

        // 1. Overlapping blocks placed in distinct non-overlapping horizontal lanes
        var blocksLayer = hub.FindName("TimelineBlocksLayer") as Canvas
                          ?? throw new InvalidOperationException("Không tìm thấy TimelineBlocksLayer.");
        var blockCards = blocksLayer.Children.OfType<Border>().ToList();
        Require(blockCards.Count >= 3, $"TimelineBlocksLayer phải dựng >= 3 khối, thấy {blockCards.Count}.");
        var leftPositions = blockCards.Select(Canvas.GetLeft).Distinct().ToList();
        Require(leftPositions.Count >= 2, "Hai time-block trùng giờ phải được xếp sang 2 cột song song khác nhau.");

        // 2. Empty-day state banner (switch to next day with 0 blocks, then back to Today)
        var nextDayBtn = hub.FindName("NextDayBtn") as Button ?? throw new InvalidOperationException("Không tìm thấy NextDayBtn.");
        var prevDayBtn = hub.FindName("PrevDayBtn") as Button ?? throw new InvalidOperationException("Không tìm thấy PrevDayBtn.");
        var emptyDayBanner = hub.FindName("EmptyDayBanner") as FrameworkElement ?? throw new InvalidOperationException("Không tìm thấy EmptyDayBanner.");
        InvokeButton(nextDayBtn);
        await Task.Delay(350);
        Require(emptyDayBanner.Visibility == Visibility.Visible, "Ngày trống trên Planner không hiển thị EmptyDayBanner.");
        InvokeButton(prevDayBtn);
        await Task.Delay(350);
        Require(emptyDayBanner.Visibility == Visibility.Collapsed, "Quay lại ngày có block nhưng EmptyDayBanner vẫn hiện.");

        // 3. Narrow drawer (< 960 DIP) open/close verification
        var root = window.Content as FrameworkElement ?? throw new InvalidOperationException("Cửa sổ chưa có nội dung.");
        if (root.ActualWidth < 960)
        {
            var toolsBtn = hub.FindName("ToolsToggleBtn") as Button ?? throw new InvalidOperationException("Không tìm thấy ToolsToggleBtn.");
            var drawerOverlay = hub.FindName("NarrowDrawerOverlay") as FrameworkElement ?? throw new InvalidOperationException("Không tìm thấy NarrowDrawerOverlay.");
            var closeDrawerBtn = hub.FindName("CloseDrawerBtn") as Button ?? throw new InvalidOperationException("Không tìm thấy CloseDrawerBtn.");
            Require(toolsBtn.Visibility == Visibility.Visible, "Ở màn hình hẹp (<960), ToolsToggleBtn phải hiển thị.");
            InvokeButton(toolsBtn);
            await Task.Delay(250);
            Require(drawerOverlay.Visibility == Visibility.Visible, "Bấm ToolsToggleBtn không mở NarrowDrawerOverlay.");
            InvokeButton(closeDrawerBtn);
            await Task.Delay(250);
            Require(drawerOverlay.Visibility == Visibility.Collapsed, "Bấm CloseDrawerBtn không đóng NarrowDrawerOverlay.");
        }

        await SnapAsync(window, "v6-planner-timeblock");

        // v6.0.0.3 Power-User Pack: DailyStandupService + DPAPI Secret Store + Webhook loopback bridge
        var standup = await App.Host.Get<DailyStandupService>().GenerateAsync(hub.ViewModel.SelectedDay);
        Require(standup.Succeeded && !standup.PaywallRequired && standup.Markdown.Contains("### Yesterday", StringComparison.Ordinal),
            "DailyStandupService không tạo được Markdown hợp lệ.");
        var standupUi = IntegrationsDialogs.BuildStandupContentForSmoke(standup);
        Require(standupUi is not null, "Không dựng được giao diện Standup.");

        var secretStore = App.Host.Get<EncryptedSettingsSecretStore>();
        await secretStore.SetGitHubPatAsync("ghp_smoke_test_token_12345");
        Require(await secretStore.GetGitHubPatAsync() == "ghp_smoke_test_token_12345", "DPAPI EncryptedSettingsSecretStore giải mã sai.");
        await secretStore.SetGitHubPatAsync(null);
        Require(await secretStore.GetGitHubPatAsync() is null, "Không xóa được secret khỏi DPAPI store.");

        var bridge = App.Host.Get<IWebhookHabitBridge>();
        var webhookToken = WebhookSnippetGenerator.GenerateToken();
        using var testWebhook = new LocalWebhookServer(bridge, webhookToken, port: 0);
        testWebhook.Start();
        using var http = new HttpClient();
        var healthJson = await http.GetStringAsync($"http://127.0.0.1:{testWebhook.ActualPort}/health");
        Require(healthJson.Contains("\"ok\":true", StringComparison.Ordinal), "LocalWebhookServer /health không phản hồi.");
        await testWebhook.StopAsync();

        logger.Info($"SMOKE planner hub OK ({hub.ViewModel.Blocks.Count} blocks, standup {standup.Markdown.Length} chars, webhook port {testWebhook.ActualPort})");
    }

    private static async Task GoalsHubJourneyAsync(MainWindow window, IAppLogger logger)
    {
        await GoToAsync(window, PageKeys.Goals);
        var hub = window.CurrentPage as GoalsHubPage ?? throw new InvalidOperationException("Không mở được GoalsHubPage.");
        await Task.Delay(500);

        var goal = await hub.ViewModel.CreateGoalAsync(
            "Master Deep Work & Fitness",
            HabitGrid.Core.Domain.Goals.GoalHorizon.Quarter,
            milestoneTitles: ["30 days consistent check-ins", "Complete 25h Flowmodoro"]);
        Require(goal is not null, "GoalsHub không tạo được mục tiêu.");

        // Verify overdue goal badge ("⚠ 3d overdue") renders on Goal Bento card, then clean up synthetic overdue goal.
        var today = App.Host.Get<IDayProvider>().GetToday();
        var overdueGoal = await hub.ViewModel.CreateGoalAsync(
            "Overdue Audit Milestone",
            HabitGrid.Core.Domain.Goals.GoalHorizon.Month,
            targetDate: today.AddDays(-3));
        Require(overdueGoal is not null, "GoalsHub không tạo được mục tiêu quá hạn.");

        await GoToAsync(window, PageKeys.Goals);
        await Task.Delay(500);
        var goalsGrid = hub.FindName("GoalsGrid") as Grid ?? throw new InvalidOperationException("Không tìm thấy GoalsGrid.");
        Require(FindAll<TextBlock>(goalsGrid).Any(t => t.Text.Contains("3d overdue", StringComparison.Ordinal)),
            "Goal quá hạn không hiển thị huy hiệu '3d overdue'.");
        await SnapAsync(window, "v6-goals-roadmap");

        await hub.ViewModel.DeleteGoalAsync(overdueGoal!.Id);
        await Task.Delay(250);

        // Protocols tab: Free/Pro feedback banner + Preview dialog + scroll offset preservation
        hub.SelectSubTab("protocols");
        await Task.Delay(500);
        var feedbackBanner = hub.FindName("ProtocolFeedbackBanner") as FrameworkElement
                             ?? throw new InvalidOperationException("Không tìm thấy ProtocolFeedbackBanner.");
        var feedbackText = hub.FindName("ProtocolFeedbackText") as TextBlock
                           ?? throw new InvalidOperationException("Không tìm thấy ProtocolFeedbackText.");
        Require(feedbackBanner.Visibility == Visibility.Visible && !string.IsNullOrWhiteSpace(feedbackText.Text),
            "Tab Protocols không hiển thị thông tin gói Free/Pro.");

        var protocolsView = hub.FindName("ProtocolsView") as ScrollViewer
                            ?? throw new InvalidOperationException("Không tìm thấy ProtocolsView ScrollViewer.");
        protocolsView.UpdateLayout();
        if (protocolsView.ScrollableHeight > 60)
        {
            var targetScroll = Math.Min(140.0, protocolsView.ScrollableHeight);
            protocolsView.ChangeView(null, targetScroll, null, disableAnimation: true);
            await Task.Delay(250);
        }
        var offsetBeforePreview = protocolsView.VerticalOffset;

        var previewBtn = FindAll<Button>(protocolsView)
            .FirstOrDefault(b => (b.Content as string) == "Preview")
            ?? throw new InvalidOperationException("Không tìm thấy nút Preview trên Protocol card.");
        var root = window.Content as FrameworkElement ?? throw new InvalidOperationException("Cửa sổ chưa có nội dung.");
        InvokeButton(previewBtn);
        await Task.Delay(500);
        var previewDlg = VisualTreeHelper.GetOpenPopupsForXamlRoot(root.XamlRoot)
                             .Select(p => p.Child)
                             .OfType<ContentDialog>()
                             .FirstOrDefault()
                         ?? throw new InvalidOperationException("Hộp thoại Protocol Preview không mở được.");
        Require(FindAll<TextBlock>(previewDlg).Any(t => t.Text == "LIFE GOAL"),
            "Protocol Preview thiếu mục LIFE GOAL.");
        CloseDialogs(root);
        await Task.Delay(350);
        Require(Math.Abs(protocolsView.VerticalOffset - offsetBeforePreview) <= 4.0,
            $"Đóng Protocol Preview làm trôi vị trí cuộn (before={offsetBeforePreview:0.0}, after={protocolsView.VerticalOffset:0.0}).");

        protocolsView.ChangeView(null, 0, null, disableAnimation: true);
        await Task.Delay(250);
        await SnapAsync(window, "v6-protocols");
        logger.Info($"SMOKE goals hub OK ({hub.ViewModel.ActiveGoalCount} goals, {hub.ViewModel.Protocols.Count} protocols)");
    }

    private static async Task DashboardJourneyAsync(MainWindow window, IAppLogger logger)
    {
        await GoToAsync(window, PageKeys.Today);
        var page = window.CurrentPage as TodayPage ?? throw new InvalidOperationException("Không mở được trang Hôm nay.");
        await Task.Delay(500);

        var store = App.Host.Get<HabitGrid.Core.Domain.ISettingsStore>();
        var custom = HabitGrid.Core.Domain.Dashboard.DashboardLayout.Default().WithVisible("mood", false).Move("hero", -5);
        await store.SetAsync(HabitGrid.Core.Domain.Dashboard.DashboardLayout.SettingKey, custom.Serialize());

        await GoToAsync(window, PageKeys.Habits);
        await GoToAsync(window, PageKeys.Today);
        page = window.CurrentPage as TodayPage ?? throw new InvalidOperationException("Không mở lại được trang Hôm nay.");
        await Task.Delay(500);

        Require(page.CurrentLayout.Serialize() == custom.Serialize(), "Bố cục Hôm nay không được nạp lại từ cài đặt.");
        Require(((Microsoft.UI.Xaml.FrameworkElement)page.FindName("BuddyCapsule")).Visibility == Microsoft.UI.Xaml.Visibility.Collapsed, "BuddyCapsule không ẩn khi tắt mood.");

        var content = page.BuildCustomizeContentForTest();
        var list = content.Children.OfType<Microsoft.UI.Xaml.Controls.ListView>().Single();
        Require(list.CanReorderItems && list.CanDragItems && list.AllowDrop, "Bảng tùy chỉnh chưa bật kéo-thả.");

        await store.RemoveAsync(HabitGrid.Core.Domain.Dashboard.DashboardLayout.SettingKey);
        await GoToAsync(window, PageKeys.Habits);
        await GoToAsync(window, PageKeys.Today);
        page = (TodayPage)window.CurrentPage!;
        await Task.Delay(400);
        Require(page.CurrentLayout.Serialize() == HabitGrid.Core.Domain.Dashboard.DashboardLayout.Default().Serialize(), "Xóa cài đặt không trả về bố cục mặc định.");
        logger.Info("SMOKE dashboard OK (bento layout persist & reset)");
    }

    /// <summary>
    /// Trang Focus: dựng được, đồng hồ lấy từ trạng thái phiên đã lưu (không bắt đầu phiên thật để không bật WidgetHost trong smoke),
    /// thống kê tính từ lịch sử, đổi chế độ ẩn/hiện ô nhập đúng.
    /// </summary>
    private static async Task FocusJourneyAsync(MainWindow window, IAppLogger logger)
    {
        // Một phiên đã ghi trong lịch sử để có thống kê.
        var focusRepo = App.Host.Get<HabitGrid.Core.Domain.IFocusRepository>();
        await focusRepo.AddAsync(new HabitGrid.Core.Domain.Focus.FocusRecord(Guid.NewGuid(), null, DateTime.UtcNow.AddMinutes(-40), DateTime.UtcNow.AddMinutes(-15), 25, HabitGrid.Core.Domain.Focus.FocusMode.Pomodoro));

        await GoToAsync(window, PageKeys.Focus);
        var page = window.CurrentPage as FocusPage ?? throw new InvalidOperationException("Không mở được trang Focus.");
        await page.Ready;
        await Task.Delay(300);
        Require(page.Model.Stats is { Sessions: >= 1, TotalMinutes: >= 25 }, "Trang Focus không tính thống kê từ lịch sử.");
        Require((await page.Model.DisplayAsync(DateTime.UtcNow)).Phase == HabitGrid.Core.Domain.Focus.FocusPhase.Idle, "Trang Focus báo đang chạy dù chưa có phiên.");
        Require(FindAll<TextBlock>(page).Any(t => t.Text is "Ready" or "Sẵn sàng"), "FocusPage thiếu status chip Ready/Sẵn sàng khi nghỉ.");

        var focusCols = page.FindName("ColumnsGrid") as Grid ?? throw new InvalidOperationException("Không tìm thấy ColumnsGrid trên FocusPage.");
        var isNarrowRoot = (window.Content as FrameworkElement)?.ActualWidth < 960;
        Require(isNarrowRoot ? focusCols.ColumnDefinitions.Count == 1 : focusCols.ColumnDefinitions.Count == 2,
            $"FocusPage ColumnsGrid không khớp viewport (narrow={isNarrowRoot}, cols={focusCols.ColumnDefinitions.Count}).");

        // Có trạng thái phiên đang chạy (do WidgetHost ghi): trang hiển thị đúng thời gian còn lại + Running/Paused chip.
        var timer = new HabitGrid.Core.Domain.Focus.FocusTimer(HabitGrid.Core.Domain.Focus.FocusMode.Pomodoro, TimeSpan.FromMinutes(25), TimeSpan.FromMinutes(5), null);
        timer.Start(DateTime.UtcNow.AddMinutes(-10));
        var store = App.Host.Get<ISettingsStore>();
        await store.SetAsync("focus.state", System.Text.Json.JsonSerializer.Serialize(timer.State));
        await page.RefreshAsync();
        var display = await page.Model.DisplayAsync(DateTime.UtcNow);
        Require(display.Phase == HabitGrid.Core.Domain.Focus.FocusPhase.Work && display.Remaining!.Value.TotalMinutes is > 14 and < 15.1, "Đồng hồ Focus hiển thị sai thời gian còn lại.");
        Require(FindAll<TextBlock>(page).Any(t => t.Text is "Running" or "Đang chạy"), "FocusPage thiếu status chip Running/Đang chạy.");
        await SnapAsync(window, "focus-running");

        timer.Toggle(DateTime.UtcNow);
        await store.SetAsync("focus.state", System.Text.Json.JsonSerializer.Serialize(timer.State));
        await page.RefreshAsync();
        Require(FindAll<TextBlock>(page).Any(t => t.Text is "Paused" or "Tạm dừng"), "FocusPage thiếu status chip Paused/Tạm dừng khi tạm ngưng.");

        await store.RemoveAsync("focus.state");
        await GoToAsync(window, PageKeys.Focus);
        await ((FocusPage)window.CurrentPage!).Ready;
        await Task.Delay(300);
        await SnapAsync(window, "focus");

        // v6.0.0.3 TinyStartDialog render + CBT engine verification
        var prompt = TinyStartEngine.GetPromptFor(ProcrastinationBlocker.Overwhelmed);
        Require(!string.IsNullOrWhiteSpace(prompt.ReframeMessage), "TinyStartEngine thiếu CBT prompt.");
        var tinyContent = TinyStartDialog.BuildContentForSmoke(null, "Smoke Tiny Start");
        Require(tinyContent is not null, "TinyStartDialog không dựng được nội dung.");
        var root = window.Content as FrameworkElement ?? throw new InvalidOperationException("Cửa sổ chưa có nội dung.");
        var tinyTask = TinyStartDialog.ShowAsync(root.XamlRoot, defaultTitle: "Smoke Tiny Start");
        await Task.Delay(500);
        var tinyDlg = VisualTreeHelper.GetOpenPopupsForXamlRoot(root.XamlRoot).Select(p => p.Child).OfType<ContentDialog>().FirstOrDefault()
                      ?? throw new InvalidOperationException("TinyStartDialog không mở được.");
        if (tinyDlg.Content is UIElement tinyUi)
        {
            await SnapElementAsync(tinyUi, "tiny-start-dialog");
        }
        tinyDlg.Hide();
        await tinyTask;

        logger.Info("SMOKE focus OK (stats, running state, idle, tiny-start)");
    }

    /// <summary>Nhật ký: gõ rồi lưu, đổi sang ngày khác không mất bài cũ, tìm thấy bài đã viết, rời trang cũng lưu phần đang gõ.</summary>
    private static async Task JournalJourneyAsync(MainWindow window, IAppLogger logger)
    {
        await GoToAsync(window, PageKeys.Journal);
        await Task.Delay(300);
        var page = (window.CurrentPage as PlannerHubPage)?.EmbeddedSubPage as JournalPage
                   ?? window.CurrentPage as JournalPage
                   ?? throw new InvalidOperationException("Không mở được trang Nhật ký.");
        await page.Ready;
        await Task.Delay(300);

        var model = page.Model;
        Require(page.Editor is not null, "Trang Nhật ký không có ô soạn thảo.");
        Require(page.Editor!.Background is SolidColorBrush editorBg && editorBg.Color.A == 255,
            "Trình soạn thảo Nhật ký phải dùng nền đặc (opaque, alpha=255) để dễ đọc.");
        var opaqueCardFound = false;
        for (DependencyObject? cur = VisualTreeHelper.GetParent(page.Editor); cur is not null; cur = VisualTreeHelper.GetParent(cur))
        {
            if (cur is Border { Background: SolidColorBrush cardBg } && cardBg.Color.A == 255 && cardBg.Color == Ui.ParseColor("#1D2A44"))
            {
                opaqueCardFound = true;
                break;
            }
        }
        Require(opaqueCardFound || !App.Host.Get<ThemeService>().Palette.IsDark,
            "Thẻ bao quanh Journal Editor ở chế độ tối phải dùng nền đặc #1D2A44.");
        page.Editor!.Text = "Một ngày để nhớ: đã chạy bộ và đọc sách.";
        await Task.Delay(150); // TextChanged của WinUI chạy bất đồng bộ
        await page.FlushAsync();
        Require(model.Current?.Text.StartsWith("Một ngày để nhớ", StringComparison.Ordinal) == true, "Nhật ký không được lưu.");

        // Sang ngày hôm qua, viết bài khác; bài hôm nay vẫn còn.
        await page.FlushAsync();
        await model.ShiftDayAsync(-1);
        await model.SaveAsync("Hôm qua hơi mệt.", 2);
        await model.LoadAsync(model.Today);
        Require(model.Current?.Text.Contains("chạy bộ", StringComparison.Ordinal) == true, "Bài hôm nay bị mất sau khi viết ngày khác.");

        await model.SearchAsync("mệt");
        Require(model.Entries.Count == 1 && model.Entries[0].Mood == 2, "Tìm kiếm nhật ký không ra đúng bài.");
        await model.SearchAsync(string.Empty);
        Require(model.Entries.Count == 2, "Danh sách gần đây thiếu bài.");

        // Gõ dở rồi rời trang: phần đang gõ phải được lưu.
        await GoToAsync(window, PageKeys.Journal);
        await Task.Delay(250);
        page = (JournalPage)((window.CurrentPage as PlannerHubPage)?.EmbeddedSubPage ?? window.CurrentPage!);
        await page.Ready;
        await Task.Delay(300);
        page.Editor!.Text = page.Editor.Text + " Gõ thêm dòng cuối.";
        await Task.Delay(150);
        await GoToAsync(window, PageKeys.Today);
        await Task.Delay(500);
        var saved = await App.Host.Get<HabitGrid.Core.Domain.Journal.IJournalRepository>().GetAsync(model.Today);
        Require(saved?.Text.EndsWith("Gõ thêm dòng cuối.", StringComparison.Ordinal) == true, "Rời trang không lưu phần đang gõ.");

        await GoToAsync(window, PageKeys.Journal);
        await Task.Delay(250);
        await ((JournalPage)((window.CurrentPage as PlannerHubPage)?.EmbeddedSubPage ?? window.CurrentPage!)).Ready;
        await Task.Delay(300);
        await SnapAsync(window, "journal");
        logger.Info("SMOKE journal OK (save, other day, search, leave-page flush)");
    }

    /// <summary>Lịch tháng: dựng được lưới, chọn một ngày quá khứ, check-in ngày đó và ô trên lưới đổi theo.</summary>
    private static async Task CalendarJourneyAsync(MainWindow window, IAppLogger logger)
    {
        await GoToAsync(window, PageKeys.Calendar);
        await Task.Delay(300);
        var page = (window.CurrentPage as PlannerHubPage)?.EmbeddedSubPage as CalendarPage
                   ?? window.CurrentPage as CalendarPage
                   ?? throw new InvalidOperationException("Không mở được trang Lịch.");
        await page.Ready;
        await Task.Delay(400);

        var model = page.Model;
        Require(model.Grid is { Weeks.Count: >= 4 }, "Lịch tháng không dựng được lưới.");
        Require(model.Grid!.ActiveDays > 0, "Lịch tháng trống dù đã có thói quen và lịch sử.");

        var past = model.Today.AddDays(-2);
        await model.SelectDayAsync(past);
        Require(model.SelectedDay == past, "Không chọn được ngày quá khứ.");

        // Thói quen của smoke vừa tạo hôm nay nên ngày quá khứ chưa có việc (trước ngày bắt đầu); sửa lại trên hôm nay.
        await model.SelectDayAsync(model.Today);
        Require(model.DayItems.Count > 0, "Hôm nay không có việc nào trên lịch.");

        var item = model.DayItems.First(i => !i.IsNumeric && !i.IsSkipped);
        var wasDone = item.IsDone;
        await model.ToggleAsync(item);
        Require(model.DayItems.First(i => i.Id == item.Id).IsDone != wasDone, "Check-in ngày quá khứ không đổi trạng thái.");
        await model.ToggleAsync(model.DayItems.First(i => i.Id == item.Id));
        Require(model.DayItems.First(i => i.Id == item.Id).IsDone == wasDone, "Bấm lại không trả về trạng thái cũ.");

        // Keyboard navigation Left / Right between days on Calendar grid
        await page.NavigateDayByKeyForSmokeAsync(Windows.System.VirtualKey.Left);
        await Task.Delay(250);
        Require(model.SelectedDay == model.Today.AddDays(-1),
            $"Phím Left trên Calendar không lùi ngày (selected={model.SelectedDay}, expected={model.Today.AddDays(-1)}).");
        await page.NavigateDayByKeyForSmokeAsync(Windows.System.VirtualKey.Right);
        await Task.Delay(250);
        Require(model.SelectedDay == model.Today,
            $"Phím Right trên Calendar không tiến lại Hôm nay (selected={model.SelectedDay}, expected={model.Today}).");

        // Narrow (< 960 DIP): Day Inspector toggleable sheet opens & closes cleanly
        if ((window.Content as FrameworkElement)?.ActualWidth < 960)
        {
            var inspectBtn = FindAll<Button>(page).FirstOrDefault(b =>
                Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(b) is "Open day inspector" or "Mở chi tiết ngày");
            Require(inspectBtn is not null, "Ở màn hình hẹp, CalendarPage thiếu nút mở Day Inspector.");
            InvokeButton(inspectBtn!);
            await Task.Delay(250);
            var closeInspectBtn = FindAll<Button>(page).FirstOrDefault(b =>
                Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(b) is "Close day inspector" or "Đóng chi tiết ngày");
            Require(closeInspectBtn is not null, "Day Inspector sheet ở màn hình hẹp thiếu nút đóng.");
            InvokeButton(closeInspectBtn!);
            await Task.Delay(200);
        }

        await GoToAsync(window, PageKeys.Calendar);
        await Task.Delay(250);
        await ((CalendarPage)((window.CurrentPage as PlannerHubPage)?.EmbeddedSubPage ?? window.CurrentPage!)).Ready;
        await Task.Delay(300);
        await SnapAsync(window, "calendar");
        logger.Info($"SMOKE calendar OK (active days {model.Grid.ActiveDays}, perfect {model.Grid.PerfectDays})");
    }

    private static async Task InsightsJourneyAsync(MainWindow window, IAppLogger logger)
    {
        await GoToAsync(window, PageKeys.Insights);
        var page = window.CurrentPage as InsightsPage ?? throw new InvalidOperationException("Không mở được trang Insights.");
        await page.Ready;
        await Task.Delay(400);

        var vm = page.ViewModel;
        Require(vm.ErrorMessage is null, "Insights báo lỗi: " + vm.ErrorMessage);
        Require(vm.Report is { IsEmpty: false, CheckIns: > 0 }, "Insights trống dù đã có check-in.");
        Require(vm.Insights.Count <= 3, "Insights hiện quá 3 gợi ý.");
        Require(vm.Insights.All(i => !InsightsPage.Describe(i).Contains('{')), "Có gợi ý còn tham số chưa thay.");
        await SnapAsync(window, "insights");

        // Đang Plus tặng: xem được toàn bộ lịch sử và xuất CSV.
        Require(await vm.SetRangeAsync(InsightsRange.All), "Plus mà không xem được toàn bộ lịch sử.");
        var csv = await vm.ExportCsvAsync();
        Require(csv is not null && csv.StartsWith("date,habit,kind", StringComparison.Ordinal), "Xuất CSV không đúng định dạng.");
        Require(vm.Advanced is { YearHeatmap.Weeks.Count: 52 }, "Plus mà Insights nâng cao trống.");
        Require(vm.Habits.Count >= 2 && vm.Compare(vm.Habits[0].Id, vm.Habits[1].Id) is not null, "So sánh hai thói quen không chạy.");
        await Task.Delay(250);

        // Anchor jump links + whole-year heatmap horizontal ScrollViewer check
        var insightsScroll = page.FindName("Scroll") as ScrollViewer
                             ?? throw new InvalidOperationException("Không tìm thấy ScrollViewer trên InsightsPage.");
        var jumpYearBtn = FindAll<Button>(page).FirstOrDefault(b =>
            Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(b) is "Jump to Year Heatmap" or "Jump to Lịch năm")
            ?? throw new InvalidOperationException("Không tìm thấy anchor jump 'Year Heatmap' trên InsightsPage.");
        var jumpOverviewBtn = FindAll<Button>(page).FirstOrDefault(b =>
            Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(b) is "Jump to Overview" or "Jump to Tổng quan")
            ?? throw new InvalidOperationException("Không tìm thấy anchor jump 'Overview' trên InsightsPage.");

        InvokeButton(jumpYearBtn);
        await Task.Delay(450);
        var yearOffset = insightsScroll.VerticalOffset;
        Require(yearOffset > 100, $"Anchor jump Year Heatmap không cuộn xuống (offset={yearOffset:0.0}).");

        var yearHeatmap = FindAll<HeatmapGrid>(page).FirstOrDefault(h => h.Data is { Weeks.Count: 52 })
                          ?? throw new InvalidOperationException("Không tìm thấy HeatmapGrid 52 tuần trên InsightsPage.");
        ScrollViewer? yearScroll = null;
        for (DependencyObject? cur = VisualTreeHelper.GetParent(yearHeatmap); cur is not null; cur = VisualTreeHelper.GetParent(cur))
        {
            if (cur is ScrollViewer sv && sv != insightsScroll)
            {
                yearScroll = sv;
                break;
            }
        }
        Require(yearScroll is not null && yearScroll.HorizontalScrollBarVisibility == ScrollBarVisibility.Auto,
            "Year Heatmap phải nằm trong ScrollViewer cuộn ngang độc lập.");

        InvokeButton(jumpOverviewBtn);
        await Task.Delay(450);
        var overviewOffset = insightsScroll.VerticalOffset;
        Require(overviewOffset < yearOffset - 200 && overviewOffset <= 180,
            $"Anchor jump Overview không cuộn về đầu (yearOffset={yearOffset:0.0}, overviewOffset={overviewOffset:0.0}).");
        page.ScrollToAdvancedForTest(toEnd: false);

        page.ScrollToAdvancedForTest(toEnd: true);
        await Task.Delay(400);
        await SnapAsync(window, "insights-advanced");
        page.ScrollToAdvancedForTest(toEnd: false);

        // P5: màu nhấn tùy chỉnh áp ngay khi đang Plus, bỏ khi đặt lại.
        var themeService = App.Host.Get<ThemeService>();
        themeService.AccentAllowed = true;
        Require(await themeService.SetAccentAsync("#22C55E", window.Content as FrameworkElement), "Không đặt được màu nhấn.");
        // P5 phông chữ: lựa chọn được ghi ra file và từ điển phông dựng ở lần mở sau lấy đúng phông (kèm chuỗi dự phòng CJK).
        FontResources.WriteChoice("serif");
        Require(FontResources.ReadChoice() == "serif" && ((Microsoft.UI.Xaml.Media.FontFamily)new FontResources()["DisplayFont"]).Source.StartsWith("Cambria", StringComparison.Ordinal), "Lựa chọn phông không được áp vào từ điển phông.");
        FontResources.WriteChoice(HabitGrid.Core.Domain.AppFonts.DefaultId);
        Require(FontResources.ReadChoice() == HabitGrid.Core.Domain.AppFonts.DefaultId, "Chọn phông mặc định không xóa lựa chọn cũ.");
        Require(!await themeService.SetAccentAsync("xyz", window.Content as FrameworkElement), "Mã màu sai mà vẫn được nhận.");
        var accentBrush = (Microsoft.UI.Xaml.Media.LinearGradientBrush)Application.Current.Resources["AccentGradientBrush"];
        Require(accentBrush.GradientStops[0].Color == Ui.ParseColor("#22C55E"), "Màu nhấn tùy chỉnh chưa được áp vào gradient.");
        await GoToAsync(window, PageKeys.Settings);
        await Task.Delay(300);
        await SnapAsync(window, "settings-accent");
        Require(await themeService.SetAccentAsync(null, window.Content as FrameworkElement), "Không đặt lại được màu nhấn.");
        Require(accentBrush.GradientStops[0].Color != Ui.ParseColor("#22C55E"), "Đặt lại màu nhấn chưa trả về màu theme.");
        await GoToAsync(window, PageKeys.Insights);
        logger.Info($"SMOKE insights OK (check-ins {vm.Report!.CheckIns}, tips {vm.Insights.Count}, csv {csv!.Length} bytes)");
    }

    /// <summary>
    /// Kiểm tra trợ năng tự động: mọi control tương tác đang hiện trên các trang chính phải có tên đọc được (Narrator đọc tên này).
    /// Bỏ qua phần bên trong khuôn mẫu của control hệ thống (thanh cuộn, nút xóa trong ô nhập…), vốn do WinUI đặt tên.
    /// </summary>
    private static async Task AccessibilityAuditAsync(MainWindow window, IAppLogger logger)
    {
        var problems = new List<string>();

        foreach (var key in new[] { PageKeys.Today, PageKeys.Calendar, PageKeys.Journal, PageKeys.Focus, PageKeys.Habits, PageKeys.Insights, PageKeys.Buddy, PageKeys.Settings })
        {
            await GoToAsync(window, key);
            await Task.Delay(700);

            if (window.CurrentPage is InsightsPage insights)
            {
                await insights.Ready;
            }
            else if (window.CurrentPage is BuddyPage buddy)
            {
                await buddy.Ready;
            }

            await Task.Delay(300);
            problems.AddRange(UnnamedControls(window.Content, key));
        }

        // Trang chi tiết thói quen.
        var first = App.Host.Get<HabitsViewModel>().Items.FirstOrDefault();

        if (first is not null)
        {
            await window.RunCommandAsync(new PaletteCommand(PaletteKind.OpenHabit, first.Name, first.Id.ToString()));
            await Task.Delay(900);
            problems.AddRange(UnnamedControls(window.Content, "detail"));
        }

        foreach (var problem in problems)
        {
            logger.Info("A11Y " + problem);
        }

        Require(problems.Count == 0, $"{problems.Count} control không có tên cho trình đọc màn hình (xem log A11Y).");
        logger.Info("SMOKE accessibility OK");
    }

    private static IEnumerable<string> UnnamedControls(DependencyObject? root, string page)
    {
        foreach (var element in FindAll<FrameworkElement>(root))
        {
            if (element is not (Microsoft.UI.Xaml.Controls.Primitives.ButtonBase or ToggleSwitch or TextBox or ComboBox or Slider or NumberBox or TimePicker or CalendarDatePicker or AutoSuggestBox or PasswordBox))
            {
                continue;
            }

            if (element is Microsoft.UI.Xaml.Controls.Primitives.RepeatButton || element.Visibility != Visibility.Visible || element.ActualWidth <= 0 || IsTemplatePart(element))
            {
                continue;
            }

            var peer = Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.FromElement(element)
                       ?? Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(element);
            var name = peer?.GetName();

            if (string.IsNullOrWhiteSpace(name))
            {
                yield return $"{page}: {element.GetType().Name} '{element.Name}' in {Describe(VisualTreeHelper.GetParent(element))}";
            }
        }
    }

    private static bool IsTemplatePart(DependencyObject element)
    {
        for (var parent = VisualTreeHelper.GetParent(element); parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is Microsoft.UI.Xaml.Controls.Primitives.ScrollBar or TextBox or NumberBox or ComboBox or TimePicker or CalendarDatePicker
                or AutoSuggestBox or Slider or ToggleSwitch or CalendarView or InfoBar or HabitGrid.WinUI.Controls.Studio.StudioToastControl or Expander)
            {
                return true;
            }

            if (parent is Page or ContentDialog)
            {
                return false;
            }
        }

        return false;
    }

    private static string Describe(DependencyObject? parent) => parent switch
    {
        null => "?",
        FrameworkElement { Name.Length: > 0 } named => $"{named.GetType().Name} '{named.Name}'",
        _ => parent.GetType().Name
    };

    /// <summary>
    /// Từ v3 người dùng mới ở gói Free (không tặng Plus; dùng thử nằm ở gói Store). Kiểm điều đó, rồi dựng trường hợp người đã bắt đầu
    /// thời gian tặng trước v3 (ngày bắt đầu đã lưu): họ vẫn giữ Plus tới hết số ngày. Các luồng sau cần Plus (phụ kiện, chủ đề…).
    /// </summary>
    private static async Task FreePlanThenLegacyPromoAsync(IAppLogger logger)
    {
        var plus = App.Host.Get<PlusService>();
        Require(plus.Status.Tier == HabitGrid.Core.Domain.Monetization.PlusTier.None, $"Người dùng mới phải ở gói Free, đang là {plus.Status.Tier}.");
        Require(plus.PromoDaysLeft == 0, $"Người dùng mới không được tặng Plus, đang còn {plus.PromoDaysLeft} ngày.");
        Require(App.Host.Get<IEntitlements>().MaxActiveHabits == HabitGrid.Core.Domain.FreeEntitlements.FreeMaxActiveHabits, "Gói Free phải giới hạn số thói quen.");

        await App.Host.Get<ISettingsStore>().SetAsync(PlusService.PromoStartedKey, DateTime.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        await plus.InitializeAsync();
        Require(plus.Status.Tier == HabitGrid.Core.Domain.Monetization.PlusTier.Promo && plus.PromoDaysLeft is 29 or 30, $"Người đã bắt đầu thời gian tặng phải còn Plus 30 ngày, đang là {plus.Status.Tier} / {plus.PromoDaysLeft}.");
        logger.Info("SMOKE plan OK (new user free, legacy promo kept)");
    }

    private static async Task PlusJourneyAsync(MainWindow window, IAppLogger logger)
    {
        var plus = App.Host.Get<PlusService>();
        Require(!plus.StoreAvailable, "Bản không đóng gói không được coi là có Microsoft Store.");
        // Người đã bắt đầu thời gian tặng trước v3 vẫn giữ Plus tới hết số ngày (FreePlanThenLegacyPromoAsync dựng trường hợp này).
        Require(plus.Status.Tier == HabitGrid.Core.Domain.Monetization.PlusTier.Promo, $"Người đang trong thời gian tặng phải còn Plus, đang là {plus.Status.Tier}.");
        Require(App.Host.Get<IEntitlements>().MaxActiveHabits == int.MaxValue, "Đang Plus tặng thì không giới hạn thói quen.");

        var root = window.Content.XamlRoot;
        var showing = HabitGrid.WinUI.Plus.PaywallDialog.ShowAsync(root, PaywallSource.Settings);
        await Task.Delay(1000);

        var dialog = VisualTreeHelper.GetOpenPopupsForXamlRoot(root).Select(p => p.Child).OfType<ContentDialog>().FirstOrDefault()
                     ?? throw new InvalidOperationException("Paywall không mở được.");
        var buyButtons = FindAll<Button>(dialog).Where(b => ((b.Content as TextBlock)?.Text ?? b.Content as string) == Ui.T("plus.buy")).ToList();
        Require(buyButtons.Count == 3, $"Paywall phải có 3 gói, thấy {buyButtons.Count}.");
        Require(buyButtons.All(b => !b.IsEnabled), "Không có Store mà nút Mua vẫn bấm được.");

        if (dialog.Content is UIElement dialogContent)
        {
            await SnapElementAsync(dialogContent, "paywall-dialog");
        }

        dialog.Hide();
        await showing;
        logger.Info($"SMOKE plus OK (legacy promo {plus.PromoDaysLeft} days left, no store, paywall builds, buy disabled)");
    }

    private static async Task ShortcutsJourneyAsync(MainWindow window, IAppLogger logger)
    {
        // Lệnh palette: chuyển trang.
        await window.RunCommandAsync(new PaletteCommand(PaletteKind.Page, "settings", PageKeys.Settings));
        await Task.Delay(500);
        Require(window.CurrentPage is SettingsPage, "Lệnh palette không mở được Cài đặt.");

        // Phím 1 trên trang Hôm nay: check dòng đầu tiên.
        await GoToAsync(window, PageKeys.Today);
        var today = App.Host.Get<TodayViewModel>();
        await today.LoadAsync();
        var first = today.Groups.SelectMany(g => g.Items).First();
        var wasDone = first.IsDone;
        var value = first.Value;
        await ((TodayPage)window.CurrentPage!).CheckRowAsync(0);
        await Task.Delay(400);
        var after = today.Groups.SelectMany(g => g.Items).First(i => i.Id == first.Id);
        Require(after.IsDone != wasDone || after.Value != value, "Phím 1 không check được dòng đầu tiên.");

        // Lệnh palette: check một thói quen theo tên.
        var target = today.Groups.SelectMany(g => g.Items).First(i => i.Kind == HabitKind.Boolean && i.Id != first.Id);
        var before = target.IsDone;
        await window.RunCommandAsync(new PaletteCommand(PaletteKind.CheckHabit, target.Name, target.Id.ToString()));
        await Task.Delay(400);
        Require(today.Groups.SelectMany(g => g.Items).First(i => i.Id == target.Id).IsDone != before, "Lệnh palette Check không đổi trạng thái thói quen.");

        // Lệnh palette: mở chi tiết thói quen.
        await window.RunCommandAsync(new PaletteCommand(PaletteKind.OpenHabit, target.Name, target.Id.ToString()));
        await Task.Delay(700);
        Require(window.CurrentPage is HabitDetailPage, "Lệnh palette không mở được trang chi tiết.");
        logger.Info("SMOKE shortcuts OK");
    }

    private static async Task BuddyJourneyAsync(MainWindow window, IAppLogger logger, Func<int> celebrations)
    {
        await GoToAsync(window, PageKeys.Buddy);
        await Task.Delay(300);
        var page = (window.CurrentPage as InsightsPage)?.EmbeddedBuddyPage as BuddyPage
                   ?? window.CurrentPage as BuddyPage
                   ?? throw new InvalidOperationException("Không mở được trang Buddy.");
        await page.Ready;
        await Task.Delay(500);

        var vm = page.ViewModel;
        Require(vm.ErrorMessage is null, "Trang Buddy báo lỗi: " + vm.ErrorMessage);
        Require(vm.Badges.Count == HabitGrid.Core.Domain.Gamification.AchievementCatalog.Default.Count, "Trang Buddy thiếu huy hiệu.");
        Require(vm.Level >= 1 && vm.TotalXp > 0, "Buddy không có XP dù đã check-in nhiều lần.");
        Require(vm.Badges.Any(b => b.Id == "first_checkin" && b.Unlocked), "Huy hiệu 'first_checkin' chưa mở dù đã check-in.");
        Require(vm.Badges.Where(b => b.Hidden).All(b => b.Group == "secret"), "Có huy hiệu thường bị ẩn.");
        Require(celebrations() >= 1, "Không có lần ăn mừng nào dù đã mở khóa huy hiệu sau lần tính đầu.");
        var hasMoodLabel = FindAll<TextBlock>(page).Any(t =>
            t.Text.Contains("Calm", StringComparison.Ordinal)
            || t.Text.Contains("Happy", StringComparison.Ordinal)
            || t.Text.Contains("Excited", StringComparison.Ordinal)
            || t.Text.Contains("Resting", StringComparison.Ordinal)
            || t.Text.Contains("Thư thái", StringComparison.Ordinal)
            || t.Text.Contains("Vui vẻ", StringComparison.Ordinal)
            || t.Text.Contains("Hào hứng", StringComparison.Ordinal)
            || t.Text.Contains("Đang nghỉ", StringComparison.Ordinal));
        Require(hasMoodLabel, "Trang Buddy thiếu nhãn trạng thái cảm xúc kèm emoji.");
        await SnapAsync(window, "buddy");

        // P6: đang Plus tặng nên đeo được món Plus (mũ chóp cao) và món mở bằng huy hiệu/cấp; chụp ảnh Buddy đã đeo đồ rồi tháo hết.
        Require(await page.ToggleAccessoryForTestAsync("tophat") == HabitGrid.Presentation.Services.EquipResult.Equipped, "Plus mà không đeo được món Plus.");
        Require(await page.ToggleAccessoryForTestAsync("tophat") == HabitGrid.Presentation.Services.EquipResult.Removed, "Không tháo được phụ kiện.");
        Require(await page.ToggleAccessoryForTestAsync("tophat") == HabitGrid.Presentation.Services.EquipResult.Equipped, "Không đeo lại được phụ kiện.");
        await page.ToggleAccessoryForTestAsync("shades");
        await page.ToggleAccessoryForTestAsync("ribbon");
        await Task.Delay(300);
        await SnapAsync(window, "buddy-accessories");
        await page.ToggleAccessoryForTestAsync("tophat");
        await page.ToggleAccessoryForTestAsync("shades");
        await page.ToggleAccessoryForTestAsync("ribbon");
        logger.Info($"SMOKE buddy OK (level {vm.Level}, xp {vm.TotalXp}, badges {vm.UnlockedCount}/{vm.TotalCount}, celebrations {celebrations()})");
    }

    /// <summary>Lùi ngày bắt đầu của các thói quen có/không và ghi lịch sử mẫu để ảnh chụp có heatmap thật.</summary>
    private static async Task SeedHistoryAsync()
    {
        var habitsRepo = App.Host.Get<IHabitRepository>();
        var logs = App.Host.Get<IDayLogRepository>();
        var today = App.Host.Get<IDayProvider>().GetToday();
        var seed = 7;

        foreach (var habit in (await habitsRepo.GetAllActiveAsync()).Where(h => h.Kind == HabitKind.Boolean).Take(3))
        {
            habit.StartDate = today.AddDays(-120);
            await habitsRepo.UpdateAsync(habit);

            for (var back = 1; back <= 110; back++)
            {
                seed = (seed * 1103515245 + 12345) & 0x7fffffff;

                if (seed % 100 < 68)
                {
                    var day = today.AddDays(-back);
                    await logs.UpsertAsync(DayLogRules.Normalize(habit, new DayLog { HabitId = habit.Id, Day = day, Value = 1 }));
                }
            }
        }

        await App.Host.Get<HabitsViewModel>().LoadAsync();
    }

    // ------------------------------------------------------------------ Phase B verification

    private sealed record PhaseBPersistenceSnapshot(
        int ActiveHabitCount,
        DateOnly Today,
        Guid LongViHabitId,
        DayStatus LongViStatus,
        Guid CountHabitId,
        int CountValue);

    private static async Task<PhaseBPersistenceSnapshot> PhaseBJourneyAsync(MainWindow window, IAppLogger logger)
    {
        const string longViName = "Đọc sách chuyên ngành kiến trúc hệ thống phân tán mỗi buổi tối";
        var habitsRepo = App.Host.Get<IHabitRepository>();
        var logsRepo = App.Host.Get<IDayLogRepository>();
        var todayVm = App.Host.Get<TodayViewModel>();
        var today = App.Host.Get<IDayProvider>().GetToday();

        var existing = await habitsRepo.GetAllActiveAsync();
        var longViHabit = existing.FirstOrDefault(h => h.Name == longViName);
        if (longViHabit is null)
        {
            longViHabit = new Habit
            {
                Name = longViName,
                Icon = HabitIcon.Emoji("📚"),
                ColorHue = "#10B981",
                Kind = HabitKind.Boolean,
                Target = new HabitTarget(1, null),
                Frequency = new HabitFrequency.Daily(),
                TimeOfDay = TimeOfDay.Evening,
                StartDate = today.AddDays(-7),
                SortKey = FractionalIndex.After(existing.LastOrDefault()?.SortKey)
            };
            await habitsRepo.InsertAsync(longViHabit);
        }

        existing = await habitsRepo.GetAllActiveAsync();
        var countHabit = existing.FirstOrDefault(h => h.Kind == HabitKind.Count && h.Target.Value == 5 && h.Target.Unit == "ly");
        if (countHabit is null)
        {
            countHabit = new Habit
            {
                Name = "Uống đủ nước tinh khiết",
                Icon = HabitIcon.Emoji("💧"),
                ColorHue = "#0EA5E9",
                Kind = HabitKind.Count,
                Target = new HabitTarget(5, "ly"),
                Frequency = new HabitFrequency.Daily(),
                TimeOfDay = TimeOfDay.Morning,
                StartDate = today.AddDays(-7),
                SortKey = FractionalIndex.After(existing.LastOrDefault()?.SortKey)
            };
            await habitsRepo.InsertAsync(countHabit);
        }

        existing = await habitsRepo.GetAllActiveAsync();
        var schedule = App.Host.Get<IScheduleCalculator>();
        if (!existing.Any(h => h.Kind == HabitKind.Duration && schedule.IsScheduled(h, today)))
        {
            var durHabit = new Habit
            {
                Name = "Thiền tập trung sâu",
                Icon = HabitIcon.Emoji("🧘"),
                ColorHue = "#8B5CF6",
                Kind = HabitKind.Duration,
                Target = new HabitTarget(15, "phút"),
                Frequency = new HabitFrequency.Daily(),
                TimeOfDay = TimeOfDay.Morning,
                StartDate = today.AddDays(-7),
                SortKey = FractionalIndex.After(existing.LastOrDefault()?.SortKey)
            };
            await habitsRepo.InsertAsync(durHabit);
        }

        existing = await habitsRepo.GetAllActiveAsync();
        if (existing.Count < 6)
        {
            var extra = new Habit
            {
                Name = "Ôn tập kiến trúc hệ thống phân tán",
                Icon = HabitIcon.Emoji("⚡"),
                ColorHue = "#F59E0B",
                Kind = HabitKind.Boolean,
                Target = new HabitTarget(1, null),
                Frequency = new HabitFrequency.Daily(),
                TimeOfDay = TimeOfDay.Afternoon,
                StartDate = today.AddDays(-7),
                SortKey = FractionalIndex.After(existing.LastOrDefault()?.SortKey)
            };
            await habitsRepo.InsertAsync(extra);
        }

        await GoToAsync(window, PageKeys.Today);
        await todayVm.SetViewModeAsync(TodayViewMode.Tile);
        todayVm.Filter = TodayFilter.All;
        await todayVm.LoadAsync();
        await Task.Delay(500);

        var page = window.CurrentPage as TodayPage ?? throw new InvalidOperationException("Không mở được TodayPage cho kiểm tra Phase B.");
        var root = window.Content as FrameworkElement ?? throw new InvalidOperationException("Cửa sổ chưa có nội dung.");
        var cards = FindCards(window.Content).Where(c => c.Item is not null).ToList();

        var longViCard = cards.FirstOrDefault(c => c.Item?.Id == longViHabit.Id)
                         ?? throw new InvalidOperationException("Không tìm thấy thẻ thói quen tên dài tiếng Việt.");
        var countCard = cards.FirstOrDefault(c => c.Item?.Id == countHabit.Id)
                        ?? throw new InvalidOperationException("Không tìm thấy thẻ thói quen đếm (Count).");
        var durationCard = cards.FirstOrDefault(c => c.Item?.Kind == HabitKind.Duration && c.Item.IsReadOnly == false)
                           ?? throw new InvalidOperationException("Không tìm thấy thẻ thói quen thời lượng (Duration).");

        // 1. Numeric +1 / -1 check-in on Count habit
        var plusBtn = FindAll<Button>(countCard).FirstOrDefault(b => (b.Content as string) == "+1" && b.Visibility == Visibility.Visible)
                      ?? throw new InvalidOperationException("Thẻ Count không hiện nút +1.");
        var minusBtn = FindAll<Button>(countCard).FirstOrDefault(b => (b.Content as string) == "−1" && b.Visibility == Visibility.Visible)
                       ?? throw new InvalidOperationException("Thẻ Count không hiện nút −1.");

        var countBefore = countCard.Item!.Value;
        InvokeButton(plusBtn);
        await Task.Delay(450);
        Require(countCard.Item.Value == countBefore + 1, $"Bấm +1 kỳ vọng {countBefore + 1}, thực tế {countCard.Item.Value}.");

        InvokeButton(minusBtn);
        await Task.Delay(450);
        Require(countCard.Item.Value == countBefore, $"Bấm −1 kỳ vọng {countBefore}, thực tế {countCard.Item.Value}.");

        // Leave +1 incremented so progress & persistence state are verified
        InvokeButton(plusBtn);
        await Task.Delay(450);
        var expectedCountVal = countCard.Item.Value;

        // 2. Boolean check-in on long Vietnamese title habit (ensure it ends Done)
        if (!longViCard.Item!.IsDone)
        {
            await longViCard.PerformClickAsync();
            await Task.Delay(500);
        }
        else
        {
            await longViCard.PerformClickAsync();
            await Task.Delay(400);
            Require(!longViCard.Item.IsDone, "Bấm thẻ Boolean đang xong không bỏ check.");
            await longViCard.PerformClickAsync();
            await Task.Delay(500);
        }
        Require(longViCard.Item.IsDone, "Thẻ Boolean tên dài tiếng Việt chưa chuyển sang Done.");

        // 3. Start Focus from Duration habit -> InAppFocusBar running, then stop cleanly
        var focusBtn = FindAll<Button>(durationCard)
                           .FirstOrDefault(b => b.Visibility == Visibility.Visible && (b.Content as string)?.Contains('▶') == true)
                       ?? throw new InvalidOperationException("Thẻ Duration không hiện nút ▶ Focus.");
        var focusBar = FindAll<InAppFocusBar>(root).FirstOrDefault()
                       ?? throw new InvalidOperationException("Không tìm thấy InAppFocusBar trên header.");
        InvokeButton(focusBtn);
        await Task.Delay(350);
        Require(focusBar.IsRunning, "Bấm ▶ Focus trên thẻ Duration nhưng InAppFocusBar không chạy.");
        await focusBar.StopAsync(saveIfElapsed: false);
        await Task.Delay(250);
        Require(!focusBar.IsRunning, "Dừng InAppFocusBar không về trạng thái nghỉ.");

        // 4. HabitEditorDialog initial NameBox focus + Esc/close focus restoration + screenshot
        var triggerBtn = page.FindName("ViewTileBtn") as Button
                         ?? throw new InvalidOperationException("Không tìm thấy ViewTileBtn để test trả focus.");
        triggerBtn.Focus(FocusState.Programmatic);
        await Task.Delay(200);
        Require(ReferenceEquals(Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(root.XamlRoot), triggerBtn),
            "Nút mở test không giữ focus trước khi mở HabitEditorDialog.");

        var editorTask = HabitEditorDialog.ShowAsync(root.XamlRoot);
        await Task.Delay(700);
        var editorView = FindEditorView(root) ?? throw new InvalidOperationException("Không mở được HabitEditorDialog.");
        var nameBox = editorView.FindName("NameBox") as TextBox ?? throw new InvalidOperationException("Không thấy NameBox trong HabitEditorView.");
        var focusedInEditor = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(root.XamlRoot) as DependencyObject;
        Require(IsSelfOrDescendant(focusedInEditor, nameBox),
            $"Mở HabitEditorDialog nhưng focus ban đầu không nằm ở NameBox (focused={focusedInEditor?.GetType().Name ?? "null"}).");

        await SnapElementAsync(editorView.FullContent, "phaseb-new-habit");

        var closeBtn = editorView.FindName("CloseButton") as Button
                       ?? throw new InvalidOperationException("Không thấy CloseButton trong HabitEditorView.");
        InvokeButton(closeBtn);
        await editorTask;
        await Task.Delay(300);

        var restoredFocus = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(root.XamlRoot);
        Require(ReferenceEquals(restoredFocus, triggerBtn),
            $"Đóng HabitEditorDialog không trả focus về nút gọi (restored={(restoredFocus as FrameworkElement)?.Name ?? restoredFocus?.GetType().Name ?? "null"}).");

        // 5. Capture Today Top + check narrow layout invariants if <= 840px wide
        todayVm.ClearUndo();
        var scroll = page.FindName("Scroll") as ScrollViewer ?? throw new InvalidOperationException("Không tìm thấy ScrollViewer trên TodayPage.");
        scroll.ChangeView(null, 0, null, disableAnimation: true);
        await Task.Delay(400);
        await SnapAsync(window, "phaseb-today-top");

        var rootWidth = root.ActualWidth;
        if (rootWidth <= 840)
        {
            var rightStack = page.FindName("RightContextStack") as FrameworkElement
                             ?? throw new InvalidOperationException("Không tìm thấy RightContextStack.");
            Require(Grid.GetRow(rightStack) == 1 && Grid.GetColumn(rightStack) == 0,
                $"Ở màn hình hẹp ({rootWidth:0}px), RightContextStack phải xếp xuống hàng dưới (row={Grid.GetRow(rightStack)}, col={Grid.GetColumn(rightStack)}).");

            // Zero +/- collision on Count card
            var minusRect = ElementRectIn(minusBtn, root);
            var plusRect = ElementRectIn(plusBtn, root);
            Require(!RectsOverlap(minusRect, plusRect), "Nút −1 và +1 bị chồng lấn ở màn hình hẹp.");

            // Zero filter vs view switcher collision
            var filterHost = page.FindName("FilterBarHost") as FrameworkElement;
            var viewSwitcher = page.FindName("ViewSwitcherBar") as FrameworkElement;
            if (filterHost is not null && viewSwitcher is not null)
            {
                Require(!RectsOverlap(ElementRectIn(filterHost, root), ElementRectIn(viewSwitcher, root)),
                    "FilterBarHost và ViewSwitcherBar bị chồng lấn ở màn hình hẹp.");
            }
        }

        // 6. Scroll TodayPage to true bottom (2-pass so ItemsRepeater settles) & verify FooterBand / BottomDock does not overlap ScrollViewer viewport or last content
        for (var pass = 0; pass < 2; pass++)
        {
            scroll.UpdateLayout();
            if (scroll.ScrollableHeight > 0)
            {
                scroll.ChangeView(null, scroll.ScrollableHeight, null, disableAnimation: true);
                await Task.Delay(450);
            }
        }

        var contentFrame = FindAll<Frame>(root).FirstOrDefault(f => f.Name == "ContentFrame")
                           ?? throw new InvalidOperationException("Không tìm thấy ContentFrame.");
        var footerBand = FindAll<FrameworkElement>(root).FirstOrDefault(e => e.Name == "FooterBand")
                         ?? throw new InvalidOperationException("Không tìm thấy FooterBand.");
        var bottomDock = FindAll<FloatingBottomDock>(root).FirstOrDefault()
                         ?? throw new InvalidOperationException("Không tìm thấy FloatingBottomDock.");

        var scrollRect = ElementRectIn(scroll, root);
        var frameRect = ElementRectIn(contentFrame, root);
        var footerRect = ElementRectIn(footerBand, root);
        var dockRect = ElementRectIn(bottomDock, root);

        Require(scroll.VerticalOffset >= scroll.ScrollableHeight - 1.5,
            $"ScrollViewer chưa cuộn tới đáy (offset={scroll.VerticalOffset:0.0}, scrollable={scroll.ScrollableHeight:0.0}).");
        Require(scrollRect.Bottom <= footerRect.Top + 0.5,
            $"ScrollViewer chạm/tràn xuống FooterBand (scrollBottom={scrollRect.Bottom:0.0}, footerTop={footerRect.Top:0.0}).");
        Require(frameRect.Bottom <= footerRect.Top + 0.5,
            $"ContentFrame chạm/tràn xuống FooterBand (frameBottom={frameRect.Bottom:0.0}, footerTop={footerRect.Top:0.0}).");
        Require(scrollRect.Bottom <= dockRect.Top + 0.5,
            $"ScrollViewer chạm/tràn xuống BottomDock (scrollBottom={scrollRect.Bottom:0.0}, dockTop={dockRect.Top:0.0}).");

        await SnapAsync(window, "phaseb-today-bottom");
        scroll.ChangeView(null, 0, null, disableAnimation: true);
        await Task.Delay(300);

        var finalHabits = await habitsRepo.GetAllActiveAsync();
        logger.Info($"SMOKE phaseB OK (width={rootWidth:0}, scrollable={scroll.ScrollableHeight:0.0}, scrollBottom={scrollRect.Bottom:0.0}, footerTop={footerRect.Top:0.0}, habits={finalHabits.Count})");

        return new PhaseBPersistenceSnapshot(
            finalHabits.Count,
            today,
            longViHabit.Id,
            DayStatus.Done,
            countHabit.Id,
            expectedCountVal);
    }

    private static async Task VerifyPhaseBPersistenceAfterReopenAsync(
        Microsoft.UI.Dispatching.DispatcherQueue queue,
        IAppLogger logger,
        PhaseBPersistenceSnapshot snapshot)
    {
        App.Host.Dispose();
        using var reopenedHost = await AppHost.CreateAsync(queue);
        var habitsRepo = reopenedHost.Get<IHabitRepository>();
        var logsRepo = reopenedHost.Get<IDayLogRepository>();

        var persistedHabits = await habitsRepo.GetAllActiveAsync();
        Require(persistedHabits.Count == snapshot.ActiveHabitCount,
            $"Sau khi mở lại AppHost: kỳ vọng {snapshot.ActiveHabitCount} thói quen, thực tế {persistedHabits.Count}.");

        var longVi = persistedHabits.FirstOrDefault(h => h.Id == snapshot.LongViHabitId)
                     ?? throw new InvalidOperationException("Mất thói quen tên dài tiếng Việt sau khi mở lại AppHost.");
        Require(longVi.Name == "Đọc sách chuyên ngành kiến trúc hệ thống phân tán mỗi buổi tối",
            "Tên dài tiếng Việt bị thay đổi sau khi mở lại AppHost.");

        var countHabit = persistedHabits.FirstOrDefault(h => h.Id == snapshot.CountHabitId)
                         ?? throw new InvalidOperationException("Mất thói quen Count sau khi mở lại AppHost.");
        Require(countHabit.Target.Value == 5 && countHabit.Target.Unit == "ly",
            "Target/Unit thói quen Count bị thay đổi sau khi mở lại AppHost.");

        var longViLog = await logsRepo.GetAsync(snapshot.LongViHabitId, snapshot.Today)
                        ?? throw new InvalidOperationException("Mất DayLog của thói quen Boolean sau khi mở lại AppHost.");
        Require(longViLog.Status == snapshot.LongViStatus,
            $"Trạng thái Done không được lưu bền vững (thực tế={longViLog.Status}).");

        var countLog = await logsRepo.GetAsync(snapshot.CountHabitId, snapshot.Today)
                       ?? throw new InvalidOperationException("Mất DayLog của thói quen Count sau khi mở lại AppHost.");
        Require(countLog.Value == snapshot.CountValue,
            $"Giá trị Count không được lưu bền vững (kỳ vọng={snapshot.CountValue}, thực tế={countLog.Value}).");

        logger.Info($"SMOKE persistence reopen OK (habits={persistedHabits.Count}, countVal={countLog.Value}, longViStatus={longViLog.Status})");
    }

    // ------------------------------------------------------------------ Phase E QA verification

    private static async Task PhaseEJourneyAsync(MainWindow window, IAppLogger logger)
    {
        var root = window.Content as FrameworkElement ?? throw new InvalidOperationException("Cửa sổ chưa có nội dung.");
        var focusRepo = App.Host.Get<HabitGrid.Core.Domain.IFocusRepository>();

        // 1. Focus flow: Start Focus from Today -> switch tab -> pause/resume -> complete/stop cleanly -> verify no duplicate focus sessions logged
        logger.Info("PhaseE step 1: Focus flow start");
        await GoToAsync(window, PageKeys.Today);
        await Task.Delay(350);
        logger.Info("PhaseE step 1a: Today loaded");
        var durationCard = FindCards(window.Content).FirstOrDefault(c => c.Item?.Kind == HabitKind.Duration && c.Item.IsReadOnly == false)
                           ?? throw new InvalidOperationException("Không tìm thấy thẻ Duration để kiểm tra Focus flow.");
        var focusStartBtn = FindAll<Button>(durationCard)
                                .FirstOrDefault(b => b.Visibility == Visibility.Visible && (b.Content as string)?.Contains('▶') == true)
                            ?? throw new InvalidOperationException("Thẻ Duration thiếu nút ▶ Focus.");
        var focusBar = FindAll<InAppFocusBar>(root).FirstOrDefault()
                       ?? throw new InvalidOperationException("Không tìm thấy InAppFocusBar.");

        var sessionsBefore = (await focusRepo.GetAllAsync()).Count;
        InvokeButton(focusStartBtn);
        await Task.Delay(300);
        Require(focusBar.IsRunning, "Bắt đầu Focus từ Today nhưng InAppFocusBar không chạy.");
        logger.Info("PhaseE step 1b: Focus started on InAppFocusBar");

        await GoToAsync(window, PageKeys.Focus);
        Require(focusBar.IsRunning, "Chuyển sang tab Focus làm mất trạng thái đang chạy của InAppFocusBar.");
        logger.Info("PhaseE step 1c: Switched to Focus");
        await GoToAsync(window, PageKeys.Planner);
        Require(focusBar.IsRunning, "Chuyển sang tab Planner làm mất trạng thái đang chạy của InAppFocusBar.");
        logger.Info("PhaseE step 1d: Switched to Planner");
        await GoToAsync(window, PageKeys.Today);
        Require(focusBar.IsRunning, "Quay lại Today làm mất trạng thái đang chạy của InAppFocusBar.");
        logger.Info("PhaseE step 1e: Returned to Today");

        // Pause -> Resume -> Stop cleanly
        focusBar.TogglePlayPause();
        await Task.Delay(200);
        Require(!focusBar.IsRunning, "Tạm dừng InAppFocusBar thất bại.");
        focusBar.TogglePlayPause();
        await Task.Delay(200);
        Require(focusBar.IsRunning, "Tiếp tục InAppFocusBar thất bại.");
        await focusBar.StopAsync(saveIfElapsed: true);
        await Task.Delay(250);
        Require(!focusBar.IsRunning, "Dừng InAppFocusBar không về trạng thái nghỉ.");
        logger.Info("PhaseE step 1f: Paused/Resumed/Stopped cleanly");

        var sessionsAfterStop = (await focusRepo.GetAllAsync()).Count;
        Require(sessionsAfterStop == sessionsBefore,
            $"Dừng phiên Focus < 1 phút không được ghi trùng phiên (before={sessionsBefore}, after={sessionsAfterStop}).");

        // Verify completing one real focus session logs exactly +1 record (no duplicates)
        var focusService = App.Host.Get<FocusService>();
        var completed = await focusService.CompleteAsync(new HabitGrid.Core.Domain.Focus.FocusResult(
            null, DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow, 5, HabitGrid.Core.Domain.Focus.FocusMode.Pomodoro, Completed: true));
        Require(completed is not null, "FocusService.CompleteAsync không ghi nhận phiên hợp lệ.");
        var sessionsAfterComplete = (await focusRepo.GetAllAsync()).Count;
        Require(sessionsAfterComplete == sessionsBefore + 1,
            $"Hoàn thành 1 phiên Focus phải ghi đúng 1 bản ghi (expected={sessionsBefore + 1}, actual={sessionsAfterComplete}).");

        // 2. Command Palette (CommandPaletteDialog) keyboard Up/Down/Esc + focus restoration back to trigger control
        logger.Info("PhaseE step 2: CommandPalette");
        var todayPage = window.CurrentPage as TodayPage ?? throw new InvalidOperationException("Không ở trên TodayPage để test CommandPalette.");
        var triggerControl = todayPage.FindName("ViewTileBtn") as Button
                             ?? throw new InvalidOperationException("Không tìm thấy ViewTileBtn làm trigger cho CommandPalette.");
        triggerControl.Focus(FocusState.Programmatic);
        await Task.Delay(200);
        Require(ReferenceEquals(Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(root.XamlRoot), triggerControl),
            "Trigger control không giữ focus trước khi mở CommandPalette.");

        var paletteCommands = new List<PaletteCommand>
        {
            new(PaletteKind.Page, Ui.T("nav.today"), PageKeys.Today, "🏠"),
            new(PaletteKind.Page, Ui.T("nav.planner"), PageKeys.Planner, "🗓"),
            new(PaletteKind.Action, Ui.T("cmd.new"), "new", "➕")
        };
        var paletteTask = CommandPaletteDialog.ShowAsync(root.XamlRoot, paletteCommands);
        await Task.Delay(450);
        Require(CommandPaletteDialog.SmokeKeyDriver is not null && CommandPaletteDialog.SmokeSelectedIndexGetter is not null,
            "CommandPaletteDialog không mở hoặc thiếu SmokeKeyDriver.");
        var focusedInPalette = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(root.XamlRoot);
        Require(focusedInPalette is TextBox,
            $"CommandPaletteDialog mở lên nhưng focus không nằm ở ô tìm kiếm (focused={focusedInPalette?.GetType().Name ?? "null"}).");

        CommandPaletteDialog.SmokeKeyDriver!(Windows.System.VirtualKey.Down);
        await Task.Delay(120);
        CommandPaletteDialog.SmokeKeyDriver!(Windows.System.VirtualKey.Down);
        await Task.Delay(120);
        CommandPaletteDialog.SmokeKeyDriver!(Windows.System.VirtualKey.Up);
        await Task.Delay(120);
        Require(CommandPaletteDialog.SmokeSelectedIndexGetter!() == 1,
            $"Điều hướng Up/Down trong CommandPalette sai vị trí (expected=1, actual={CommandPaletteDialog.SmokeSelectedIndexGetter!()}).");

        CommandPaletteDialog.SmokeKeyDriver!(Windows.System.VirtualKey.Escape);
        var paletteResult = await paletteTask;
        await Task.Delay(300);
        Require(paletteResult is null, "Nhấn Esc trong CommandPalette phải trả về null.");
        var restoredFromPalette = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(root.XamlRoot);
        Require(ReferenceEquals(restoredFromPalette, triggerControl),
            $"Đóng CommandPalette bằng Esc không trả focus về trigger control (restored={(restoredFromPalette as FrameworkElement)?.Name ?? restoredFromPalette?.GetType().Name ?? "null"}).");

        // 3. Zero bottom dock overlap across Today, Focus, Planner, Goals, Insights, Settings
        logger.Info("PhaseE step 3: Bottom dock overlap");
        var contentFrame = FindAll<Frame>(root).FirstOrDefault(f => f.Name == "ContentFrame")
                           ?? throw new InvalidOperationException("Không tìm thấy ContentFrame.");
        var footerBand = FindAll<FrameworkElement>(root).FirstOrDefault(e => e.Name == "FooterBand")
                         ?? throw new InvalidOperationException("Không tìm thấy FooterBand.");
        var bottomDock = FindAll<FloatingBottomDock>(root).FirstOrDefault()
                         ?? throw new InvalidOperationException("Không tìm thấy FloatingBottomDock.");

        foreach (var pageKey in new[] { PageKeys.Today, PageKeys.Focus, PageKeys.Planner, PageKeys.Goals, PageKeys.Insights, PageKeys.Settings })
        {
            await GoToAsync(window, pageKey);
            await Task.Delay(300);
            if (window.CurrentPage is FocusPage fp) await fp.Ready;
            else if (window.CurrentPage is InsightsPage ip) await ip.Ready;

            var scroll = FindAll<ScrollViewer>(window.CurrentPage)
                .FirstOrDefault(s => s.VerticalScrollBarVisibility == ScrollBarVisibility.Auto
                                     && s.ActualHeight > 0
                                     && IsEffectivelyVisible(s));
            if (scroll is not null)
            {
                scroll.UpdateLayout();
                if (scroll.ScrollableHeight > 0)
                {
                    scroll.ChangeView(null, scroll.ScrollableHeight, null, disableAnimation: true);
                    await Task.Delay(250);
                }
            }

            var frameRect = ElementRectIn(contentFrame, root);
            var footerRect = ElementRectIn(footerBand, root);
            var dockRect = ElementRectIn(bottomDock, root);
            Require(frameRect.Bottom <= footerRect.Top + 0.5 && frameRect.Bottom <= dockRect.Top + 0.5,
                $"Trang '{pageKey}' tràn xuống FooterBand/BottomDock (frameBottom={frameRect.Bottom:0.0}, footerTop={footerRect.Top:0.0}, dockTop={dockRect.Top:0.0}).");

            if (scroll is not null)
            {
                var scrollRect = ElementRectIn(scroll, root);
                Require(scrollRect.Bottom <= footerRect.Top + 0.5 && scrollRect.Bottom <= dockRect.Top + 0.5,
                    $"ScrollViewer trên trang '{pageKey}' chồng lấn BottomDock (scrollBottom={scrollRect.Bottom:0.0}, dockTop={dockRect.Top:0.0}).");
                scroll.ChangeView(null, 0, null, disableAnimation: true);
            }
        }

        logger.Info("SMOKE phaseE OK (focus flow + no duplicate logs, CommandPalette Up/Down/Esc focus restore, 6-page zero dock overlap)");
    }

    private static bool IsEffectivelyVisible(DependencyObject? element)
    {
        for (DependencyObject? cur = element; cur is not null; cur = VisualTreeHelper.GetParent(cur))
        {
            if (cur is UIElement ui && ui.Visibility != Visibility.Visible)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsInsideVisibleStatusBanner(DependencyObject element)
    {
        for (DependencyObject? cur = element; cur is not null; cur = VisualTreeHelper.GetParent(cur))
        {
            if (cur is Border b && b.Visibility == Visibility.Visible && b.CornerRadius.TopLeft >= 10)
            {
                return true;
            }
        }

        return false;
    }

    private static async Task RunTimedStepAsync(string name, Func<Task> action, List<(string Name, double Ms)> timings, IAppLogger logger)
    {
        var sw = Stopwatch.StartNew();
        await action();
        sw.Stop();
        var ms = sw.Elapsed.TotalMilliseconds;
        timings.Add((name, ms));
        logger.Info($"SMOKE timing [{name}] = {ms:0.0} ms");
    }

    private static async Task<T> RunTimedStepAsync<T>(string name, Func<Task<T>> action, List<(string Name, double Ms)> timings, IAppLogger logger)
    {
        var sw = Stopwatch.StartNew();
        var result = await action();
        sw.Stop();
        var ms = sw.Elapsed.TotalMilliseconds;
        timings.Add((name, ms));
        logger.Info($"SMOKE timing [{name}] = {ms:0.0} ms");
        return result;
    }

    private static void LogStepTimingSummary(List<(string Name, double Ms)> timings, IAppLogger logger)
    {
        if (timings.Count == 0)
        {
            return;
        }

        var ordered = timings.OrderBy(t => t.Ms).ToList();
        var p95Index = Math.Clamp((int)Math.Ceiling(ordered.Count * 0.95) - 1, 0, ordered.Count - 1);
        var p95 = ordered[p95Index];
        var max = ordered[^1];
        var total = ordered.Sum(t => t.Ms);
        logger.Info($"SMOKE timing summary: steps={ordered.Count}, p95={p95.Ms:0.0}ms ({p95.Name}), max={max.Ms:0.0}ms ({max.Name}), total={total:0.0}ms");
    }

    private static void InvokeButton(Button button)
    {
        var peer = new Microsoft.UI.Xaml.Automation.Peers.ButtonAutomationPeer(button);
        ((Microsoft.UI.Xaml.Automation.Provider.IInvokeProvider)peer).Invoke();
    }

    private static bool IsSelfOrDescendant(DependencyObject? node, DependencyObject ancestor)
    {
        for (var cur = node; cur is not null; cur = VisualTreeHelper.GetParent(cur))
        {
            if (ReferenceEquals(cur, ancestor))
            {
                return true;
            }
        }

        return false;
    }

    private static Windows.Foundation.Rect ElementRectIn(FrameworkElement element, UIElement relativeTo)
    {
        var pt = element.TransformToVisual(relativeTo).TransformPoint(new Windows.Foundation.Point(0, 0));
        return new Windows.Foundation.Rect(pt.X, pt.Y, element.ActualWidth, element.ActualHeight);
    }

    private static bool RectsOverlap(Windows.Foundation.Rect a, Windows.Foundation.Rect b) =>
        a.Left < b.Right - 0.5 && a.Right > b.Left + 0.5 && a.Top < b.Bottom - 0.5 && a.Bottom > b.Top + 0.5;

    // ------------------------------------------------------------------ tiện ích

    private static IEnumerable<T> FindAll<T>(DependencyObject? parent) where T : DependencyObject
    {
        if (parent is null)
        {
            yield break;
        }

        var count = VisualTreeHelper.GetChildrenCount(parent);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);

            if (child is T match)
            {
                yield return match;
            }

            foreach (var nested in FindAll<T>(child))
            {
                yield return nested;
            }
        }
    }

    private static async Task GoToAsync(MainWindow window, string key)
    {
        window.NavigateTo(key);
        await Task.Delay(700);
        Require(window.CurrentPageKey == key, $"Không chuyển được tới trang '{key}'.");
    }

    private static async Task SnapAsync(MainWindow window, string name)
    {
        if (window.Content is UIElement content)
        {
            await Shot.SaveAsync(content, $"{++_shotNo:00}-{name}");
        }
    }

    private static async Task SnapElementAsync(UIElement element, string name) =>
        await Shot.SaveAsync(element, $"{++_shotNo:00}-{name}");

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static HabitEditorView? FindEditorView(FrameworkElement root)
    {
        foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(root.XamlRoot))
        {
            if (popup.Child is ContentDialog { Content: HabitEditorView view })
            {
                return view;
            }
        }

        return null;
    }

    private static void CloseDialogs(FrameworkElement root)
    {
        foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(root.XamlRoot))
        {
            if (popup.Child is ContentDialog dialog)
            {
                dialog.Hide();
            }
        }
    }

    /// <summary>Mỗi thẻ trên màn hình phải khớp trạng thái ViewModel (bắt lỗi thẻ "mất kết nối" với dữ liệu).</summary>
    private static void AssertCardsMatchViewModel(MainWindow window, TodayViewModel today)
    {
        var cards = FindCards(window.Content).Where(c => c.Item is not null).ToList();
        Require(cards.Count >= today.Groups.Sum(g => g.Items.Count), "Số thẻ trên màn hình ít hơn ViewModel.");

        foreach (var card in cards)
        {
            var item = card.Item!;
            Require(
                card.IsShowingDone == item.IsDone,
                $"Thẻ '{item.Name}' hiển thị {(card.IsShowingDone ? "xong" : "chưa xong")} nhưng ViewModel là {(item.IsDone ? "xong" : "chưa xong")}.");

            if (item.Kind is HabitKind.Count or HabitKind.Duration && item.Value > 0)
            {
                var vmItem = today.Groups.SelectMany(g => g.Items).First(i => i.Id == item.Id);
                Require(
                    card.DisplayedSubText.Contains(item.Value.ToString()),
                    $"Thẻ '{item.Name}' không hiển thị giá trị {item.Value}. Thẻ: [{card.Diagnostics}]; cùng đối tượng với VM: {ReferenceEquals(vmItem, item)} (vmHash={vmItem.GetHashCode()} vmValue={vmItem.Value}).");
            }
        }
    }

    private static IEnumerable<HabitCard> FindCards(DependencyObject? parent)
    {
        if (parent is null)
        {
            yield break;
        }

        var count = VisualTreeHelper.GetChildrenCount(parent);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);

            if (child is HabitCard card)
            {
                yield return card;
            }

            foreach (var nested in FindCards(child))
            {
                yield return nested;
            }
        }
    }
}
