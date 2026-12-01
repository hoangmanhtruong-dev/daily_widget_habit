using System.Security.Cryptography;
using System.Text;

namespace HabitGrid.Platform.Security;

/// <summary>
/// Quản lý khóa bí mật 32-byte được bảo vệ bởi Windows DPAPI (<see cref="DataProtectionScope.CurrentUser"/>)
/// để ký toàn vẹn HMAC-SHA256 (quyền Pro, ví Xu) và băm mã PIN bằng PBKDF2-SHA256.
/// </summary>
public sealed class DpapiIntegrityStore
{
    public const string DefaultKeyFileName = ".integrity.key";
    public const int KeySizeBytes = 32;
    public const int PinSaltSizeBytes = 16;
    public const int PinHashSizeBytes = 32;
    public const int PinIterations = 210_000;

    private const string SignaturePrefix = "v1:";
    private const string PinScheme = "pbkdf2-sha256";
    private static readonly byte[] DpapiEntropy = Encoding.UTF8.GetBytes("HabitGrid.DpapiIntegrityStore.v1");

    private readonly object _gate = new();
    private byte[]? _cachedKey;

    public DpapiIntegrityStore(string dataDir)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDir);
        DataDir = Path.GetFullPath(dataDir);
        KeyFilePath = Path.Combine(DataDir, DefaultKeyFileName);
    }

    public string DataDir { get; }

    public string KeyFilePath { get; }

    /// <summary>Ký giá trị gắn với mục đích <paramref name="purpose"/> bằng HMAC-SHA256.</summary>
    public string Sign(string purpose, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        ArgumentNullException.ThrowIfNull(value);

        var key = GetOrCreateKey();
        var data = BuildPayload(purpose, value);
        var mac = HMACSHA256.HashData(key, data);
        return SignaturePrefix + Convert.ToBase64String(mac);
    }

    /// <summary>Kiểm tra chữ ký HMAC-SHA256 bằng so sánh thời gian hằng (<see cref="CryptographicOperations.FixedTimeEquals"/>).</summary>
    public bool Verify(string purpose, string value, string? signature)
    {
        if (string.IsNullOrWhiteSpace(purpose) || value is null || string.IsNullOrWhiteSpace(signature))
        {
            return false;
        }

        if (!signature.StartsWith(SignaturePrefix, StringComparison.Ordinal))
        {
            return false;
        }

        byte[] providedMac;
        try
        {
            providedMac = Convert.FromBase64String(signature[SignaturePrefix.Length..]);
        }
        catch (FormatException)
        {
            return false;
        }

        if (providedMac.Length != 32)
        {
            return false;
        }

        byte[] key;
        try
        {
            key = GetOrCreateKey();
        }
        catch
        {
            return false;
        }

        var expectedMac = HMACSHA256.HashData(key, BuildPayload(purpose, value));
        return CryptographicOperations.FixedTimeEquals(expectedMac, providedMac);
    }

    /// <summary>Băm mã PIN bằng PBKDF2-SHA256 (210.000 vòng lặp, salt ngẫu nhiên 16 byte).</summary>
    public static string HashPin(string pin)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pin);

        var salt = RandomNumberGenerator.GetBytes(PinSaltSizeBytes);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(pin),
            salt,
            PinIterations,
            HashAlgorithmName.SHA256,
            PinHashSizeBytes);

        return $"{PinScheme}${PinIterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    /// <summary>Xác minh mã PIN với chuỗi băm đã lưu bằng so sánh thời gian hằng.</summary>
    public static bool VerifyPin(string pin, string storedHash)
    {
        if (string.IsNullOrWhiteSpace(pin) || string.IsNullOrWhiteSpace(storedHash))
        {
            return false;
        }

        var parts = storedHash.Split('$');
        if (parts.Length != 4 || !string.Equals(parts[0], PinScheme, StringComparison.Ordinal))
        {
            return false;
        }

        if (!int.TryParse(parts[1], out var iterations) || iterations < 100_000 || iterations > 5_000_000)
        {
            return false;
        }

        byte[] salt;
        byte[] expectedHash;
        try
        {
            salt = Convert.FromBase64String(parts[2]);
            expectedHash = Convert.FromBase64String(parts[3]);
        }
        catch (FormatException)
        {
            return false;
        }

        if (salt.Length < 8 || expectedHash.Length != PinHashSizeBytes)
        {
            return false;
        }

        var actualHash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(pin),
            salt,
            iterations,
            HashAlgorithmName.SHA256,
            expectedHash.Length);

        try
        {
            return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(actualHash);
        }
    }

    private byte[] GetOrCreateKey()
    {
        if (_cachedKey is not null)
        {
            return _cachedKey;
        }

        lock (_gate)
        {
            if (_cachedKey is not null)
            {
                return _cachedKey;
            }

            if (File.Exists(KeyFilePath))
            {
                var protectedBytes = File.ReadAllBytes(KeyFilePath);
                var unprotected = ProtectedData.Unprotect(protectedBytes, DpapiEntropy, DataProtectionScope.CurrentUser);
                if (unprotected.Length != KeySizeBytes)
                {
                    throw new CryptographicException("Integrity key file has invalid length.");
                }

                _cachedKey = unprotected;
                return _cachedKey;
            }

            Directory.CreateDirectory(DataDir);
            var key = RandomNumberGenerator.GetBytes(KeySizeBytes);
            var blob = ProtectedData.Protect(key, DpapiEntropy, DataProtectionScope.CurrentUser);

            var tempPath = KeyFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(tempPath, blob);
                try
                {
                    File.Move(tempPath, KeyFilePath, overwrite: false);
                }
                catch (IOException) when (File.Exists(KeyFilePath))
                {
                    // Một tiến trình khác (ví dụ WidgetHost) vừa tạo xong file khóa đồng thời -> đọc lại file đó.
                    var existing = ProtectedData.Unprotect(File.ReadAllBytes(KeyFilePath), DpapiEntropy, DataProtectionScope.CurrentUser);
                    CryptographicOperations.ZeroMemory(key);
                    key = existing;
                }
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    try { File.Delete(tempPath); } catch { /* ignored */ }
                }
            }

            _cachedKey = key;
            return _cachedKey;
        }
    }

    private static byte[] BuildPayload(string purpose, string value) =>
        Encoding.UTF8.GetBytes($"{purpose}\0{value}");
}
