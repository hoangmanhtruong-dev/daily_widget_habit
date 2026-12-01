using System.Security.Cryptography;
using FluentAssertions;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Focus;
using HabitGrid.Core.Domain.Monetization;
using HabitGrid.Core.Domain.Planner;
using HabitGrid.Presentation.Services;

namespace HabitGrid.Presentation.Tests;

public sealed class PowerUserPresentationTests
{
    [Fact]
    public async Task DailyStandupService_FreeTier_IsGatedWithPaywallRequired()
    {
        using var f = new AppFixture();
        var blockRepo = new InMemoryTimeBlockRepository();

        var service = new DailyStandupService(
            f.Habits,
            f.Logs,
            blockRepo,
            f.Focus,
            f.Days,
            new FreeEntitlements());

        service.CanGenerate.Should().BeFalse();

        var result = await service.GenerateAsync();

        result.Succeeded.Should().BeFalse();
        result.PaywallRequired.Should().BeTrue();
        result.Markdown.Should().BeEmpty();
        result.Error.Should().Be("integrations.proDesc");
    }

    [Fact]
    public async Task DailyStandupService_ProTier_GeneratesCleanMarkdownAndStats()
    {
        using var f = new AppFixture();
        var blockRepo = new InMemoryTimeBlockRepository();
        var todoRepo = new InMemoryQuickTodoRepository();
        var ritualRepo = new InMemoryDailyRitualRepository();

        var today = AppFixture.Today;
        var yesterday = today.AddDays(-1);

        var runHabit = await f.AddAsync("Morning Run", startDaysAgo: 5);
        var readHabit = await f.AddAsync("Read 20 pages", startDaysAgo: 5);
        await f.LogAsync(runHabit, yesterday, 1);

        await blockRepo.UpsertAsync(new TimeBlockItem(
            Guid.CreateVersion7(),
            yesterday,
            540,
            60,
            "Refactor Auth",
            IsDone: true));

        await blockRepo.UpsertAsync(new TimeBlockItem(
            Guid.CreateVersion7(),
            today,
            540,
            90,
            "Ship Standup Service",
            IsDone: true));

        await blockRepo.UpsertAsync(new TimeBlockItem(
            Guid.CreateVersion7(),
            today,
            840,
            45,
            "Review PR #42",
            IsDone: false));

        await todoRepo.InsertAsync(new QuickTodo(Guid.CreateVersion7(), "Fix webhook docs", today, false, DateTime.UtcNow));
        await ritualRepo.UpsertAsync(new DailyRitualRecord(today, HighlightText: "Ship v6.0.0.3 Wave 1"));

        var endedLocal = today.ToDateTime(new TimeOnly(11, 0));
        await f.Focus.AddAsync(new FocusRecord(
            Guid.CreateVersion7(),
            runHabit.Id,
            endedLocal.AddMinutes(-50).ToUniversalTime(),
            endedLocal.ToUniversalTime(),
            50,
            FocusMode.Pomodoro));

        var service = new DailyStandupService(
            f.Habits,
            f.Logs,
            blockRepo,
            f.Focus,
            f.Days,
            new PlusEntitlements(),
            todoRepo,
            ritualRepo);

        service.CanGenerate.Should().BeTrue();

        var result = await service.GenerateAsync();

        result.Succeeded.Should().BeTrue();
        result.PaywallRequired.Should().BeFalse();
        result.Day.Should().Be(today);
        result.YesterdayCompletedCount.Should().Be(2);
        result.TodayPlannedCount.Should().Be(4);
        result.BlocksCompletedCount.Should().Be(1);
        result.FocusMinutes.Should().Be(50);

        result.Markdown.Should().Contain("**Daily Standup — 2026-10-22**");
        result.Markdown.Should().Contain("> **Highlight:** Ship v6.0.0.3 Wave 1");
        result.Markdown.Should().Contain("### Yesterday");
        result.Markdown.Should().Contain("- Morning Run");
        result.Markdown.Should().Contain("- Refactor Auth");
        result.Markdown.Should().Contain("### Today");
        result.Markdown.Should().Contain("- Read 20 pages");
        result.Markdown.Should().Contain("- 14:00 Review PR #42 (45m)");
        result.Markdown.Should().Contain("- Fix webhook docs");
        result.Markdown.Should().Contain("### Deep Work");
        result.Markdown.Should().Contain("- **Focus:** 50 min");
        result.Markdown.Should().Contain("- Ship Standup Service (90m)");
    }

    [Fact]
    public async Task EncryptedSettingsSecretStore_RoundTripsProtectsAndClearsTokens()
    {
        using var f = new AppFixture();
        var protector = new PrefixXorTestProtector();
        var signer = new HmacLikeTestSigner();
        var store = new EncryptedSettingsSecretStore(f.Settings, protector, signer);

        await store.SetGitHubPatAsync("  ghp_secret_12345  ");
        await store.SetLinearApiKeyAsync("lin_api_abcde");

        var rawGh = await f.Settings.GetAsync(SettingKeys.GitHubPatProtected);
        var rawLin = await f.Settings.GetAsync(SettingKeys.LinearApiKeyProtected);
        rawGh.Should().NotBeNullOrWhiteSpace().And.NotContain("ghp_secret_12345");
        rawLin.Should().NotBeNullOrWhiteSpace().And.NotContain("lin_api_abcde");

        (await store.GetGitHubPatAsync()).Should().Be("ghp_secret_12345");
        (await store.GetLinearApiKeyAsync()).Should().Be("lin_api_abcde");
        (await store.HasSecretAsync(SettingKeys.GitHubPatProtected)).Should().BeTrue();

        // Tamper with stored payload -> signer verification fails closed
        await f.Settings.SetAsync(SettingKeys.GitHubPatProtected, rawGh + "tampered");
        (await store.GetGitHubPatAsync()).Should().BeNull();

        // Clearing removes both encrypted payload and signature
        await store.SetLinearApiKeyAsync("   ");
        (await store.GetLinearApiKeyAsync()).Should().BeNull();
        (await f.Settings.GetAsync(SettingKeys.LinearApiKeyProtected)).Should().BeNull();
        (await f.Settings.GetAsync(SettingKeys.LinearApiKeyProtected + ".sig")).Should().BeNull();
    }

    [Fact]
    public async Task EncryptedSettingsSecretStore_FailsClosedOnCorruptedProtectorPayload()
    {
        using var f = new AppFixture();
        var store = new EncryptedSettingsSecretStore(f.Settings, new ThrowingProtector());

        await f.Settings.SetAsync(SettingKeys.GitHubPatProtected, "corrupted-blob");

        (await store.GetGitHubPatAsync()).Should().BeNull();
    }

    [Fact]
    public void NullSecretProtector_RoundTripsAndRejectsInvalidPayloads()
    {
        var protector = NullSecretProtector.Instance;
        var encoded = protector.Protect(SettingKeys.GitHubPatProtected, "tok_xyz");

        encoded.Should().StartWith("unprotected:");
        protector.Unprotect(SettingKeys.GitHubPatProtected, encoded).Should().Be("tok_xyz");
        protector.Unprotect(SettingKeys.GitHubPatProtected, "bad-prefix").Should().BeNull();
        protector.Unprotect(SettingKeys.GitHubPatProtected, "unprotected:%%%").Should().BeNull();
    }

    [Fact]
    public void V6003PowerUserI18nKeys_ExistAcrossAllFourLanguages()
    {
        string[] keys =
        [
            "tinystart.title",
            "tinystart.subtitle",
            "tinystart.cta",
            "tinystart.stepPlaceholder",
            "tinystart.start2m",
            "tinystart.blocker.overwhelmed",
            "tinystart.blocker.tired",
            "tinystart.blocker.unclear",
            "tinystart.blocker.perfectionism",
            "tinystart.blocker.distracted",
            "matrix.note.add",
            "matrix.note.edit",
            "matrix.note.placeholder",
            "matrix.note.save",
            "matrix.note.clear",
            "integrations.title",
            "integrations.pull",
            "integrations.standup",
            "integrations.github",
            "integrations.linear",
            "integrations.tokenHint",
            "integrations.scheduleBtn",
            "integrations.top3Btn",
            "integrations.proDesc",
            "integrations.copyStandup",
            "integrations.copied",
            "webhook.title",
            "webhook.desc",
            "webhook.enable",
            "webhook.port",
            "webhook.copyCurl",
            "webhook.freeBadge",
            "webhook.proDesc",
            "webhook.running",
            "webhook.stopped"
        ];

        var localizer = new Localizer();
        foreach (var lang in new[] { "vi", "en", "ja", "ko" })
        {
            localizer.SetLanguage(lang);
            foreach (var key in keys)
            {
                var value = localizer[key];
                value.Should().NotBeNullOrWhiteSpace($"key '{key}' in '{lang}' must have a translation");
                value.Should().NotBe($"[{key}]", $"key '{key}' must exist in '{lang}'");
            }
        }
    }

    private sealed class PrefixXorTestProtector : ISecretProtector
    {
        public string Protect(string purpose, string plaintext)
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(plaintext);
            for (var i = 0; i < bytes.Length; i++)
            {
                bytes[i] ^= 0x5A;
            }

            return $"dpapi-mock:{purpose}:{Convert.ToBase64String(bytes)}";
        }

        public string? Unprotect(string purpose, string protectedValue)
        {
            var prefix = $"dpapi-mock:{purpose}:";
            if (!protectedValue.StartsWith(prefix, StringComparison.Ordinal))
            {
                return null;
            }

            var bytes = Convert.FromBase64String(protectedValue[prefix.Length..]);
            for (var i = 0; i < bytes.Length; i++)
            {
                bytes[i] ^= 0x5A;
            }

            return System.Text.Encoding.UTF8.GetString(bytes);
        }
    }

    private sealed class ThrowingProtector : ISecretProtector
    {
        public string Protect(string purpose, string plaintext) => plaintext;

        public string? Unprotect(string purpose, string protectedValue) =>
            throw new CryptographicException("Simulated DPAPI failure");
    }

    private sealed class HmacLikeTestSigner : IIntegritySigner
    {
        public string Sign(string purpose, string value) => $"{purpose}::{value.Length}::{value.GetHashCode(StringComparison.Ordinal)}";

        public bool Verify(string purpose, string value, string? signature) =>
            string.Equals(Sign(purpose, value), signature, StringComparison.Ordinal);

        public string HashPin(string pin) => pin;

        public bool VerifyPin(string pin, string storedHash) => pin == storedHash;
    }

    private sealed class InMemoryTimeBlockRepository : ITimeBlockRepository
    {
        private readonly Dictionary<Guid, TimeBlockItem> _blocks = [];

        public Task<IReadOnlyList<TimeBlockItem>> GetForDayAsync(DateOnly day, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TimeBlockItem>>(
                _blocks.Values.Where(b => b.Day == day).OrderBy(b => b.StartMinute).ToList());

        public Task<IReadOnlyList<TimeBlockItem>> GetRangeAsync(DateOnly from, DateOnly to, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TimeBlockItem>>(
                _blocks.Values.Where(b => b.Day >= from && b.Day <= to).ToList());

        public Task UpsertAsync(TimeBlockItem block, CancellationToken ct = default)
        {
            _blocks[block.Id] = block;
            return Task.CompletedTask;
        }

        public Task SetDoneAsync(Guid id, bool isDone, int actualSeconds, CancellationToken ct = default)
        {
            if (_blocks.TryGetValue(id, out var existing))
            {
                _blocks[id] = existing with { IsDone = isDone, ActualSeconds = actualSeconds };
            }

            return Task.CompletedTask;
        }

        public Task DeleteAsync(Guid id, CancellationToken ct = default)
        {
            _blocks.Remove(id);
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryQuickTodoRepository : IQuickTodoRepository
    {
        private readonly Dictionary<Guid, QuickTodo> _todos = [];

        public Task<IReadOnlyList<QuickTodo>> GetForDayAsync(DateOnly day, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<QuickTodo>>(_todos.Values.Where(t => t.Day == day).ToList());

        public Task InsertAsync(QuickTodo todo, CancellationToken ct = default)
        {
            _todos[todo.Id] = todo;
            return Task.CompletedTask;
        }

        public Task SetDoneAsync(Guid id, bool isDone, DateTime? completedAt, CancellationToken ct = default)
        {
            if (_todos.TryGetValue(id, out var existing))
            {
                _todos[id] = existing with { IsDone = isDone, CompletedAt = completedAt };
            }

            return Task.CompletedTask;
        }

        public Task DeleteAsync(Guid id, CancellationToken ct = default)
        {
            _todos.Remove(id);
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryDailyRitualRepository : IDailyRitualRepository
    {
        private readonly Dictionary<DateOnly, DailyRitualRecord> _rituals = [];

        public Task<DailyRitualRecord?> GetAsync(DateOnly day, CancellationToken ct = default) =>
            Task.FromResult(_rituals.TryGetValue(day, out var r) ? r : null);

        public Task<IReadOnlyList<DailyRitualRecord>> GetRangeAsync(DateOnly from, DateOnly to, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<DailyRitualRecord>>(_rituals.Values.ToList());

        public Task UpsertAsync(DailyRitualRecord record, CancellationToken ct = default)
        {
            _rituals[record.Day] = record;
            return Task.CompletedTask;
        }
    }
}
