namespace HabitGrid.Presentation.Services;

/// <summary>
/// Giao diện ký toàn vẹn và băm mã PIN ở tầng Presentation (độc lập nền tảng).
/// WinUI và WidgetHost nối với <c>DpapiIntegrityStore</c> của tầng Platform; unit test dùng <see cref="NullIntegritySigner"/>.
/// </summary>
public interface IIntegritySigner
{
    string Sign(string purpose, string value);

    bool Verify(string purpose, string value, string? signature);

    string HashPin(string pin);

    bool VerifyPin(string pin, string storedHash);
}

/// <summary>Hiện thực mặc định cho unit test hoặc môi trường không cần DPAPI.</summary>
public sealed class NullIntegritySigner : IIntegritySigner
{
    public static readonly NullIntegritySigner Instance = new();

    public string Sign(string purpose, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        ArgumentNullException.ThrowIfNull(value);
        return string.Empty;
    }

    public bool Verify(string purpose, string value, string? signature) => true;

    public string HashPin(string pin)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pin);
        return $"null:{pin}";
    }

    public bool VerifyPin(string pin, string storedHash) =>
        !string.IsNullOrWhiteSpace(pin)
        && !string.IsNullOrWhiteSpace(storedHash)
        && string.Equals(storedHash, $"null:{pin}", StringComparison.Ordinal);
}
