using System.Security.Cryptography;
using System.Text;
using HabitGrid.Core.Domain;

namespace HabitGrid.Presentation.Services;

/// <summary>
/// Platform-agnostic secret protection abstraction for Presentation layer.
/// WinUI/Platform binds Windows DPAPI (<c>ProtectedData</c>); unit tests can use <see cref="NullSecretProtector"/>.
/// </summary>
public interface ISecretProtector
{
    string Protect(string purpose, string plaintext);

    string? Unprotect(string purpose, string protectedValue);
}

/// <summary>
/// Default reversible fallback protector for unit tests or non-DPAPI environments.
/// Never stores real secrets when DPAPI is plugged in by WinUI/Platform.
/// </summary>
public sealed class NullSecretProtector : ISecretProtector
{
    private const string Prefix = "unprotected:";

    public static readonly NullSecretProtector Instance = new();

    public string Protect(string purpose, string plaintext)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        ArgumentNullException.ThrowIfNull(plaintext);

        return Prefix + Convert.ToBase64String(Encoding.UTF8.GetBytes(plaintext));
    }

    public string? Unprotect(string purpose, string protectedValue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);

        if (string.IsNullOrWhiteSpace(protectedValue) || !protectedValue.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            var bytes = Convert.FromBase64String(protectedValue[Prefix.Length..]);
            return Encoding.UTF8.GetString(bytes);
        }
        catch (FormatException)
        {
            return null;
        }
    }
}

/// <summary>
/// Stores and retrieves sensitive integration credentials (<see cref="SettingKeys.GitHubPatProtected"/> and
/// <see cref="SettingKeys.LinearApiKeyProtected"/>) in <see cref="ISettingsStore"/> using <see cref="ISecretProtector"/>
/// and optional <see cref="IIntegritySigner"/> verification.
/// </summary>
public sealed class EncryptedSettingsSecretStore
{
    private const string SignatureSuffix = ".sig";

    private readonly ISettingsStore _settings;
    private readonly ISecretProtector _protector;
    private readonly IIntegritySigner? _signer;

    public EncryptedSettingsSecretStore(
        ISettingsStore settings,
        ISecretProtector? protector = null,
        IIntegritySigner? signer = null)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _protector = protector ?? NullSecretProtector.Instance;
        _signer = signer;
    }

    public Task<string?> GetGitHubPatAsync(CancellationToken ct = default) =>
        GetSecretAsync(SettingKeys.GitHubPatProtected, ct);

    public Task SetGitHubPatAsync(string? token, CancellationToken ct = default) =>
        SetSecretAsync(SettingKeys.GitHubPatProtected, token, ct);

    public Task<string?> GetLinearApiKeyAsync(CancellationToken ct = default) =>
        GetSecretAsync(SettingKeys.LinearApiKeyProtected, ct);

    public Task SetLinearApiKeyAsync(string? apiKey, CancellationToken ct = default) =>
        SetSecretAsync(SettingKeys.LinearApiKeyProtected, apiKey, ct);

    public async Task<bool> HasSecretAsync(string settingKey, CancellationToken ct = default)
    {
        var value = await GetSecretAsync(settingKey, ct);
        return !string.IsNullOrWhiteSpace(value);
    }

    public async Task<string?> GetSecretAsync(string settingKey, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingKey);

        var protectedValue = await _settings.GetAsync(settingKey, ct);
        if (string.IsNullOrWhiteSpace(protectedValue))
        {
            return null;
        }

        if (_signer is not null)
        {
            var sig = await _settings.GetAsync(SignatureKey(settingKey), ct);
            if (!_signer.Verify(SignPurpose(settingKey), protectedValue, sig))
            {
                return null;
            }
        }

        try
        {
            var plaintext = _protector.Unprotect(settingKey, protectedValue);
            return string.IsNullOrWhiteSpace(plaintext) ? null : plaintext;
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    public async Task SetSecretAsync(string settingKey, string? plaintext, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingKey);

        if (string.IsNullOrWhiteSpace(plaintext))
        {
            await _settings.RemoveAsync(settingKey, ct);
            await _settings.RemoveAsync(SignatureKey(settingKey), ct);
            return;
        }

        var trimmed = plaintext.Trim();
        var protectedValue = _protector.Protect(settingKey, trimmed);
        await _settings.SetAsync(settingKey, protectedValue, ct);

        if (_signer is not null)
        {
            var sig = _signer.Sign(SignPurpose(settingKey), protectedValue);
            await _settings.SetAsync(SignatureKey(settingKey), sig, ct);
        }
    }

    private static string SignatureKey(string settingKey) => settingKey + SignatureSuffix;

    private static string SignPurpose(string settingKey) => $"secret:{settingKey}";
}
