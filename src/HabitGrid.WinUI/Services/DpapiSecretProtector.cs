using System.Security.Cryptography;
using System.Text;
using HabitGrid.Presentation.Services;

namespace HabitGrid.WinUI.Services;

/// <summary>
/// Windows DPAPI (<see cref="ProtectedData"/>) implementation of <see cref="ISecretProtector"/>
/// scoped to <see cref="DataProtectionScope.CurrentUser"/> and bound to the setting purpose.
/// </summary>
public sealed class DpapiSecretProtector : ISecretProtector
{
    private const string EntropyPrefix = "HabitGrid.Secret.v1:";

    public string Protect(string purpose, string plaintext)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        ArgumentNullException.ThrowIfNull(plaintext);

        var plainBytes = Encoding.UTF8.GetBytes(plaintext);
        var entropy = Encoding.UTF8.GetBytes(EntropyPrefix + purpose);
        var cipherBytes = ProtectedData.Protect(plainBytes, entropy, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(cipherBytes);
    }

    public string? Unprotect(string purpose, string protectedValue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);

        if (string.IsNullOrWhiteSpace(protectedValue))
        {
            return null;
        }

        try
        {
            var cipherBytes = Convert.FromBase64String(protectedValue.Trim());
            var entropy = Encoding.UTF8.GetBytes(EntropyPrefix + purpose);
            var plainBytes = ProtectedData.Unprotect(cipherBytes, entropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plainBytes);
        }
        catch (CryptographicException)
        {
            return null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
