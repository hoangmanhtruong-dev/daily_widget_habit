using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HabitGrid.Core.Domain;

namespace HabitGrid.Data.V3;

/// <summary>
/// Mã hóa và giải mã gói sao lưu <c>.hgbackup</c> bằng AES-256-GCM với khóa dẫn xuất PBKDF2-SHA256
/// (210.000 vòng lặp, salt 16 byte, nonce 12 byte, tag 16 byte, magic header <c>"HGENC1"</c>).
/// </summary>
public static class BackupCrypto
{
    public const int Iterations = 210_000;
    public const int SaltSize = 16;
    public const int NonceSize = 12;
    public const int TagSize = 16;
    public const int KeySize = 32;
    public const long MaxEncryptedFileBytes = 128L * 1024 * 1024;

    private static readonly byte[] MagicHeader = "HGENC1"u8.ToArray();
    public static int HeaderSize => MagicHeader.Length + SaltSize + NonceSize + TagSize;

    public static bool IsEncrypted(ReadOnlySpan<byte> data) =>
        data.Length >= MagicHeader.Length && data[..MagicHeader.Length].SequenceEqual(MagicHeader);

    public static bool IsEncryptedFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!File.Exists(path))
        {
            return false;
        }

        Span<byte> header = stackalloc byte[6];
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var read = fs.Read(header);
        return read == header.Length && IsEncrypted(header);
    }

    public static byte[] Encrypt(ReadOnlySpan<byte> plaintext, string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(password);

        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var key = DeriveKey(password, salt);

        try
        {
            var output = new byte[HeaderSize + plaintext.Length];
            MagicHeader.CopyTo(output, 0);
            salt.CopyTo(output, MagicHeader.Length);
            nonce.CopyTo(output, MagicHeader.Length + SaltSize);

            var tagSpan = output.AsSpan(MagicHeader.Length + SaltSize + NonceSize, TagSize);
            var cipherSpan = output.AsSpan(HeaderSize, plaintext.Length);

            using var aes = new AesGcm(key, TagSize);
            aes.Encrypt(nonce, plaintext, cipherSpan, tagSpan, associatedData: MagicHeader);
            return output;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    public static byte[] Decrypt(ReadOnlySpan<byte> encrypted, string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(password);

        if (encrypted.Length < HeaderSize || !IsEncrypted(encrypted))
        {
            throw new InvalidDataException("Not a valid HGENC1 encrypted backup.");
        }

        var salt = encrypted.Slice(MagicHeader.Length, SaltSize);
        var nonce = encrypted.Slice(MagicHeader.Length + SaltSize, NonceSize);
        var tag = encrypted.Slice(MagicHeader.Length + SaltSize + NonceSize, TagSize);
        var ciphertext = encrypted[HeaderSize..];

        var key = DeriveKey(password, salt);
        try
        {
            var plaintext = new byte[ciphertext.Length];
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(nonce, ciphertext, tag, plaintext, associatedData: MagicHeader);
            return plaintext;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    public static async Task EncryptFileAsync(
        string inputPath,
        string outputPath,
        string password,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);

        var plaintext = await File.ReadAllBytesAsync(inputPath, ct).ConfigureAwait(false);
        var encrypted = Encrypt(plaintext, password);

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
        var temp = outputPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temp, encrypted, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            File.Move(temp, outputPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                try { File.Delete(temp); } catch { /* ignored */ }
            }
        }
    }

    public static async Task DecryptFileAsync(
        string inputPath,
        string outputPath,
        string password,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);

        var info = new FileInfo(inputPath);
        if (!info.Exists)
        {
            throw new FileNotFoundException("Encrypted backup file not found.", inputPath);
        }

        if (info.Length > MaxEncryptedFileBytes)
        {
            throw new InvalidDataException($"Encrypted backup exceeds maximum allowed size of {MaxEncryptedFileBytes} bytes.");
        }

        var encrypted = await File.ReadAllBytesAsync(inputPath, ct).ConfigureAwait(false);
        var plaintext = Decrypt(encrypted, password);

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
        var temp = outputPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temp, plaintext, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            File.Move(temp, outputPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                try { File.Delete(temp); } catch { /* ignored */ }
            }
        }
    }

    private static byte[] DeriveKey(string password, ReadOnlySpan<byte> salt) =>
        Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            salt,
            Iterations,
            HashAlgorithmName.SHA256,
            KeySize);
}

/// <summary>
/// Xuất dữ liệu mở miễn phí ra CSV (UTF-8 BOM, RFC 4180, chống CSV Formula Injection) và JSON sạch.
/// </summary>
public static class DataExportService
{
    private static readonly JsonSerializerOptions PrettyJsonOptions = new(DomainJson.Options)
    {
        WriteIndented = true
    };

    public sealed record OpenExportDocument(
        DateTime ExportedAtUtc,
        string App,
        IReadOnlyList<Habit> Habits,
        IReadOnlyList<DayLog> DayLogs);

    public static string ExportToCsv(IReadOnlyList<Habit> habits, IReadOnlyList<DayLog> logs)
    {
        ArgumentNullException.ThrowIfNull(habits);
        ArgumentNullException.ThrowIfNull(logs);

        var habitsById = habits.ToDictionary(h => h.Id);
        var sb = new StringBuilder();
        sb.AppendLine("Day,HabitId,HabitName,Kind,Status,Value,NegativeValue,Target,Unit,Mood,Note,CheckedAtUtc");

        foreach (var log in logs.OrderBy(l => l.Day).ThenBy(l => l.HabitId))
        {
            habitsById.TryGetValue(log.HabitId, out var habit);
            sb.Append(log.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(',');
            sb.Append(log.HabitId.ToString("D")).Append(',');
            sb.Append(EscapeCsvCell(habit?.Name ?? string.Empty)).Append(',');
            sb.Append(EscapeCsvCell(habit?.Kind.ToString() ?? string.Empty)).Append(',');
            sb.Append(EscapeCsvCell(log.Status.ToString())).Append(',');
            sb.Append(log.Value.ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append(log.NegativeValue.ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append((habit?.Target.Value ?? 0).ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append(EscapeCsvCell(habit?.Target.Unit ?? string.Empty)).Append(',');
            sb.Append(log.Mood?.ToString(CultureInfo.InvariantCulture) ?? string.Empty).Append(',');
            sb.Append(EscapeCsvCell(log.Note ?? string.Empty)).Append(',');
            sb.Append(log.CheckedAt?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture) ?? string.Empty);
            sb.AppendLine();
        }

        return sb.ToString();
    }

    public static async Task ExportCsvAsync(
        string path,
        IReadOnlyList<Habit> habits,
        IReadOnlyList<DayLog> logs,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var csv = ExportToCsv(habits, logs);

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var utf8Bom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        await File.WriteAllTextAsync(path, csv, utf8Bom, ct).ConfigureAwait(false);
    }

    public static string ExportToJson(IReadOnlyList<Habit> habits, IReadOnlyList<DayLog> logs)
    {
        ArgumentNullException.ThrowIfNull(habits);
        ArgumentNullException.ThrowIfNull(logs);

        var doc = new OpenExportDocument(DateTime.UtcNow, "HabitGrid", habits, logs);
        return JsonSerializer.Serialize(doc, PrettyJsonOptions);
    }

    public static async Task ExportJsonAsync(
        string path,
        IReadOnlyList<Habit> habits,
        IReadOnlyList<DayLog> logs,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var json = ExportToJson(habits, logs);

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        await File.WriteAllTextAsync(path, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), ct).ConfigureAwait(false);
    }

    /// <summary>Thoát chuỗi theo chuẩn RFC 4180 và vô hiệu hóa CSV Formula Injection (<c>= + - @ \t \r</c>).</summary>
    public static string EscapeCsvCell(string? raw)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return string.Empty;
        }

        var value = raw;
        var first = value[0];
        if (first is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            value = "'" + value;
        }

        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        return value;
    }
}
