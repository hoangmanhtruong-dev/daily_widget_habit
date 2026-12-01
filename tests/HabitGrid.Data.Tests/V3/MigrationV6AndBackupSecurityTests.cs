using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Focus;
using HabitGrid.Core.Domain.Phases;
using HabitGrid.Core.Domain.Substeps;
using HabitGrid.Data.Migrations;
using HabitGrid.Data.V3;

namespace HabitGrid.Data.Tests.V3;

[Collection("SyncOutbox")]
public sealed class MigrationV6AndBackupSecurityTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hg-v6-sec-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task MigrationV5ToV6_PreservesData_AddsV6Schema_MigratesLegacyFocus_AndClearsOutbox()
    {
        using var db = HabitGridDatabase.CreateInMemory();

        // 1. Apply only up to v5.
        new MigrationRunner(db, [new MigrationV3Schema(), new MigrationV4Journal(), new MigrationV5V4Features()])
            .ApplyMigrations();

        var seedClock = new HlcClock("dev");
        var hlc1 = seedClock.Now().ToString();
        var hlc2 = seedClock.Now().ToString();
        var hlc3 = seedClock.Now().ToString();

        var habitId = Guid.NewGuid();
        var legacyFocusId = Guid.NewGuid();
        await using (var conn = await db.OpenConnectionAsync())
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $$"""
                INSERT INTO habits (id, name, icon, color_hue, kind, target_value, frequency_json, time_of_day, start_date, sort_key, created_at, updated_at, hlc)
                VALUES ('{{habitId:D}}', 'Đọc sách', 'emoji:📚', '#10B981', 0, 1, '{"type":"daily"}', 0, '2026-01-01', 'V', '2026-01-01T00:00:00Z', '2026-01-01T00:00:00Z', '{{hlc1}}');

                INSERT INTO day_logs (habit_id, day, value, status, updated_at, hlc)
                VALUES ('{{habitId:D}}', '2026-01-02', 1, 1, '2026-01-02T00:00:00Z', '{{hlc2}}');

                INSERT INTO quick_todos (id, title, day, is_done, created_at)
                VALUES ('{{Guid.NewGuid():D}}', 'Việc cũ', '2026-01-02', 0, '2026-01-02T00:00:00Z');

                INSERT INTO xp_events (id, kind, amount, occurred_at, habit_id, hlc)
                VALUES ('{{legacyFocusId:D}}', 'focus', 25, '2026-01-02T10:25:00Z', '{{habitId:D}}', '{{hlc3}}');

                INSERT INTO sync_outbox (entity, entity_id, op, payload_json, hlc, created_at)
                VALUES ('habit', '{{habitId:D}}', 'upsert', '{}', '{{hlc1}}', '2026-01-01T00:00:00Z');
                """;
            cmd.ExecuteNonQuery();
        }

        // 2. Run full v6 migration twice to verify idempotency.
        HabitGridV3.Migrate(db);
        HabitGridV3.Migrate(db);

        var clock = new HlcClock("dev");
        var habits = new HabitRepository(db, clock);
        var logs = new DayLogRepository(db, clock);
        var todos = new QuickTodoRepository(db, clock);
        var focus = new FocusRepository(db, clock);

        var loadedHabit = await habits.GetByIdAsync(habitId);
        loadedHabit.Should().NotBeNull();
        loadedHabit!.Name.Should().Be("Đọc sách");
        loadedHabit.Substeps.Should().BeEmpty();
        loadedHabit.Phases.Should().BeEmpty();
        loadedHabit.IsDiscreet.Should().BeFalse();

        var loadedLog = await logs.GetAsync(habitId, new DateOnly(2026, 1, 2));
        loadedLog.Should().NotBeNull();
        loadedLog!.NegativeValue.Should().Be(0);
        loadedLog.CompletedSubstepIds.Should().BeNull();

        var loadedTodo = (await todos.GetForDayAsync(new DateOnly(2026, 1, 2))).Should().ContainSingle().Subject;
        loadedTodo.Rollover.Should().BeTrue();

        var loadedFocus = (await focus.GetAllAsync()).Should().ContainSingle().Subject;
        loadedFocus.Id.Should().Be(legacyFocusId);
        loadedFocus.Minutes.Should().Be(25);

        await using (var conn = await db.OpenConnectionAsync())
        {
            using var outboxCmd = conn.CreateCommand();
            outboxCmd.CommandText = "SELECT COUNT(*) FROM sync_outbox;";
            Convert.ToInt64(outboxCmd.ExecuteScalar()).Should().Be(0, "Migration v6 phải dọn sạch sync_outbox tồn đọng");

            using var idxCmd = conn.CreateCommand();
            idxCmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='index' AND name='idx_day_logs_habit_day';";
            Convert.ToInt64(idxCmd.ExecuteScalar()).Should().Be(1);
        }
    }

    [Fact]
    public async Task SyncOutbox_IsDisabledByDefault_PreventingWriteBloat()
    {
        RepositoryBase.EnableSyncOutbox.Should().BeFalse();
        using var f = new V3Fixture();
        var habit = V3Fixture.NewHabit("Local-first");
        await f.Habits.InsertAsync(habit);
        await f.DayLogs.UpsertAsync(new DayLog { HabitId = habit.Id, Day = new DateOnly(2026, 3, 1), Value = 1, Status = DayStatus.Done });

        f.OutboxCount.Should().Be(0);
    }

    [Fact]
    public void BoundedReadStream_RejectsStreamExceedingCap_EvenWhenExactLengthUnknown()
    {
        var payload = new byte[1024];
        using var inner = new MemoryStream(payload);
        using var bounded = new BoundedReadStream(inner, maxBytes: 512);

        var act = () =>
        {
            using var dest = new MemoryStream();
            bounded.CopyTo(dest);
        };

        act.Should().Throw<InvalidDataException>().WithMessage("*512*");
    }

    [Fact]
    public async Task SnapshotBackup_RejectsSpoofedHeaderZipBomb_AndTooManyEntries()
    {
        Directory.CreateDirectory(_dir);
        using var f = new V3Fixture();
        var service = new SnapshotBackupService(f.Database, f.Clock, f.Bus);

        // 1. Archive with > 8 entries must be rejected.
        var tooManyPath = Path.Combine(_dir, "many.hgbackup");
        using (var fs = File.Create(tooManyPath))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            for (var i = 0; i < 10; i++)
            {
                var e = zip.CreateEntry($"e{i}.json");
                using var w = new StreamWriter(e.Open());
                w.Write("{}");
            }
        }

        await FluentActions.Awaiting(() => service.RestoreAsync(tooManyPath))
            .Should().ThrowAsync<UnsupportedBackupException>();

        // 2. Real Zip Bomb: > 64 MB of compressible zeroes whose ZIP header uncompressed size is spoofed to 64 bytes.
        var bombPath = Path.Combine(_dir, "bomb.hgbackup");
        using (var fs = File.Create(bombPath))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            var m = zip.CreateEntry("manifest.json");
            using (var w = new StreamWriter(m.Open(), new UTF8Encoding(false)))
            {
                w.Write("{\"schemaVersion\":6,\"createdAtUtc\":\"2026-05-01T00:00:00Z\",\"app\":\"HabitGrid\",\"habits\":0,\"dayLogs\":0}");
            }

            var d = zip.CreateEntry("data.json", CompressionLevel.SmallestSize);
            using (var s = d.Open())
            {
                var chunk = new byte[1024 * 1024];
                Array.Fill(chunk, (byte)' ');
                // Write 65 MB of spaces (compresses to ~65 KB on disk!).
                for (var i = 0; i < 65; i++)
                {
                    s.Write(chunk);
                }
            }
        }

        // Spoof the uncompressed size in the ZIP central directory / local header for data.json to 64 bytes
        // to prove SnapshotBackupService does NOT rely on ZipArchiveEntry.Length.
        SpoofZipUncompressedSize(bombPath, "data.json", fakeSize: 64);

        await FluentActions.Awaiting(() => service.RestoreAsync(bombPath))
            .Should().ThrowAsync<UnsupportedBackupException>();
    }

    [Fact]
    public async Task BackupCrypto_Aes256Gcm_EncryptDecrypt_WrongPasswordFails_RightPasswordRoundTrips()
    {
        Directory.CreateDirectory(_dir);
        using var source = new V3Fixture();
        var h = V3Fixture.NewHabit("Encrypted Habit", "V");
        await source.Habits.InsertAsync(h);
        await source.DayLogs.UpsertAsync(new DayLog { HabitId = h.Id, Day = new DateOnly(2026, 6, 1), Value = 1, Status = DayStatus.Done });

        var encPath = Path.Combine(_dir, "secret.hgbackup");
        var sourceService = new SnapshotBackupService(source.Database, source.Clock, source.Bus);
        await sourceService.ExportEncryptedAsync(encPath, "StrongPass!2026");

        BackupCrypto.IsEncryptedFile(encPath).Should().BeTrue();

        using var target = new V3Fixture();
        var targetService = new SnapshotBackupService(target.Database, target.Clock, target.Bus);

        await FluentActions.Awaiting(() => targetService.RestoreEncryptedAsync(encPath, "WrongPass"))
            .Should().ThrowAsync<CryptographicException>();

        var manifest = await targetService.RestoreEncryptedAsync(encPath, "StrongPass!2026");
        manifest.SchemaVersion.Should().Be(MigrationV7ObsidianStudio.SchemaVersion);
        (await target.Habits.GetAllAsync()).Should().ContainSingle().Which.Name.Should().Be("Encrypted Habit");
    }

    [Fact]
    public async Task BackupV6_RoundTrips_FocusSessions_Achievements_XpEvents_Substeps_Phases_DualLogs_AndRollover()
    {
        Directory.CreateDirectory(_dir);
        using var source = new V3Fixture();

        var step1 = new HabitSubstep(Guid.NewGuid(), "Mở sách", 0);
        var step2 = new HabitSubstep(Guid.NewGuid(), "Đọc 10 trang", 1);
        var habit = new Habit
        {
            Name = "Học tập Dual",
            Kind = HabitKind.Dual,
            Target = new HabitTarget(2, "lần"),
            SortKey = "V",
            StartDate = new DateOnly(2026, 1, 1),
            IsDiscreet = true,
            Substeps = [step1, step2],
            Phases = [new HabitPhase(1, "Khởi động", 1, "lần", 7), new HabitPhase(2, "Tăng tốc", 2, "lần", 14)]
        };
        await source.Habits.InsertAsync(habit);

        var day = new DateOnly(2026, 6, 10);
        await source.DayLogs.UpsertAsync(new DayLog
        {
            HabitId = habit.Id,
            Day = day,
            Value = 0,
            NegativeValue = 2,
            CompletedSubstepIds = [step1.Id],
            Status = DayStatus.None,
            Note = "Dual negative test"
        });

        var todos = new QuickTodoRepository(source.Database, source.Clock, source.Bus);
        var todo = new QuickTodo(Guid.NewGuid(), "Không dời sang mai", day, false, DateTime.UtcNow, null, Rollover: false);
        await todos.InsertAsync(todo);

        var focusRepo = new FocusRepository(source.Database, source.Clock, source.Bus);
        var focusRec = new FocusRecord(Guid.NewGuid(), habit.Id, new DateTime(2026, 6, 10, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 6, 10, 9, 25, 0, DateTimeKind.Utc), 25, FocusMode.Pomodoro);
        await focusRepo.AddAsync(focusRec);

        var achRepo = new AchievementRepository(source.Database, source.Clock, source.Bus);
        await achRepo.UnlockAsync("first_streak_7", new DateTime(2026, 6, 10, 10, 0, 0, DateTimeKind.Utc));

        var xpId = Guid.NewGuid();
        source.Execute($"INSERT INTO xp_events (id, kind, amount, occurred_at, habit_id, hlc) VALUES ('{xpId:D}', 'checkin', 20, '2026-06-10T10:05:00.0000000Z', '{habit.Id:D}', '1000-0-test');");

        var path = Path.Combine(_dir, "v6-full.hgbackup");
        var manifest = await new SnapshotBackupService(source.Database, source.Clock, source.Bus).ExportAsync(path);
        manifest.SchemaVersion.Should().Be(MigrationV7ObsidianStudio.SchemaVersion);

        using var target = new V3Fixture();
        await new SnapshotBackupService(target.Database, target.Clock, target.Bus).RestoreAsync(path);

        var restoredHabit = (await target.Habits.GetAllAsync()).Should().ContainSingle().Subject;
        restoredHabit.IsDiscreet.Should().BeTrue();
        restoredHabit.Substeps.Should().BeEquivalentTo([step1, step2]);
        restoredHabit.Phases.Should().HaveCount(2);

        var restoredLog = (await target.DayLogs.GetAsync(habit.Id, day))!;
        restoredLog.Value.Should().Be(0);
        restoredLog.NegativeValue.Should().Be(2);
        restoredLog.CompletedSubstepIds.Should().Equal(step1.Id);

        var restoredTodo = (await new QuickTodoRepository(target.Database, target.Clock, target.Bus).GetForDayAsync(day)).Should().ContainSingle().Subject;
        restoredTodo.Rollover.Should().BeFalse();

        var restoredFocus = (await new FocusRepository(target.Database, target.Clock, target.Bus).GetAllAsync()).Should().ContainSingle().Subject;
        restoredFocus.Id.Should().Be(focusRec.Id);
        restoredFocus.Minutes.Should().Be(25);

        var restoredAch = (await new AchievementRepository(target.Database, target.Clock, target.Bus).GetAllAsync()).Should().ContainSingle().Subject;
        restoredAch.Id.Should().Be("first_streak_7");

        target.Scalar("SELECT COUNT(*) FROM xp_events;").Should().Be(1);
    }

    [Fact]
    public async Task DataExportService_ExportsUtf8BomCsvWithEscapingAndFormulaSafety_AndValidJson()
    {
        Directory.CreateDirectory(_dir);
        var habit = V3Fixture.NewHabit("Đọc \"sách\", mỗi ngày");
        var logs = new[]
        {
            new DayLog
            {
                HabitId = habit.Id,
                Day = new DateOnly(2026, 6, 1),
                Value = 1,
                NegativeValue = 0,
                Status = DayStatus.Done,
                Mood = 5,
                Note = "=HYPERLINK(\"http://evil\")"
            }
        };

        var csvPath = Path.Combine(_dir, "export.csv");
        await DataExportService.ExportCsvAsync(csvPath, [habit], logs);

        var rawBytes = await File.ReadAllBytesAsync(csvPath);
        rawBytes.Take(3).Should().Equal(0xEF, 0xBB, 0xBF);

        var csvText = await File.ReadAllTextAsync(csvPath, Encoding.UTF8);
        csvText.Should().Contain("\"Đọc \"\"sách\"\", mỗi ngày\"");
        csvText.Should().Contain("\"'=HYPERLINK(\"\"http://evil\"\")\"");

        var jsonPath = Path.Combine(_dir, "export.json");
        await DataExportService.ExportJsonAsync(jsonPath, [habit], logs);
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(jsonPath));
        doc.RootElement.GetProperty("app").GetString().Should().Be("HabitGrid");
        doc.RootElement.GetProperty("habits").GetArrayLength().Should().Be(1);
        doc.RootElement.GetProperty("dayLogs").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task DayLogRepository_GetRangeForHabitsAsync_FiltersByDateRangeAndIncludesEmptyHabits()
    {
        using var f = new V3Fixture();
        var a = V3Fixture.NewHabit("A", "V");
        var b = V3Fixture.NewHabit("B", "W");
        await f.Habits.InsertAsync(a);
        await f.Habits.InsertAsync(b);

        var start = new DateOnly(2026, 5, 1);
        for (var i = 0; i < 10; i++)
        {
            await f.DayLogs.UpsertAsync(new DayLog { HabitId = a.Id, Day = start.AddDays(i), Value = 1, Status = DayStatus.Done });
        }

        var map = await f.DayLogs.GetRangeForHabitsAsync([a.Id, b.Id], start.AddDays(2), start.AddDays(5));
        map.Keys.Should().BeEquivalentTo([a.Id, b.Id]);
        map[a.Id].Select(l => l.Day).Should().Equal(start.AddDays(2), start.AddDays(3), start.AddDays(4), start.AddDays(5));
        map[b.Id].Should().BeEmpty();
    }

    private static void SpoofZipUncompressedSize(string zipPath, string entryName, uint fakeSize)
    {
        var bytes = File.ReadAllBytes(zipPath);
        var nameBytes = Encoding.UTF8.GetBytes(entryName);

        // Patch both Local File Header (PK\x03\x04, uncompressed size at offset +22)
        // and Central Directory Header (PK\x01\x02, uncompressed size at offset +24).
        for (var i = 0; i < bytes.Length - 46; i++)
        {
            if (bytes[i] == 0x50 && bytes[i + 1] == 0x4B && bytes[i + 2] == 0x03 && bytes[i + 3] == 0x04)
            {
                var nameLen = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(i + 26, 2));
                if (nameLen == nameBytes.Length && bytes.AsSpan(i + 30, nameLen).SequenceEqual(nameBytes))
                {
                    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i + 22, 4), fakeSize);
                }
            }
            else if (bytes[i] == 0x50 && bytes[i + 1] == 0x4B && bytes[i + 2] == 0x01 && bytes[i + 3] == 0x02)
            {
                var nameLen = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(i + 28, 2));
                if (nameLen == nameBytes.Length && bytes.AsSpan(i + 46, nameLen).SequenceEqual(nameBytes))
                {
                    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i + 24, 4), fakeSize);
                }
            }
        }

        File.WriteAllBytes(zipPath, bytes);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }
}
