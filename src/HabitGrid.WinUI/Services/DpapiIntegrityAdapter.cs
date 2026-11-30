using HabitGrid.Platform.Security;
using HabitGrid.Presentation.Services;

namespace HabitGrid.WinUI.Services;

/// <summary>Cầu nối <see cref="DpapiIntegrityStore"/> (tầng Platform) sang <see cref="IIntegritySigner"/> (tầng Presentation).</summary>
public sealed class DpapiIntegrityAdapter : IIntegritySigner
{
    private readonly DpapiIntegrityStore _store;

    public DpapiIntegrityAdapter(DpapiIntegrityStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    public string Sign(string purpose, string value) => _store.Sign(purpose, value);

    public bool Verify(string purpose, string value, string? signature) => _store.Verify(purpose, value, signature);

    public string HashPin(string pin) => DpapiIntegrityStore.HashPin(pin);

    public bool VerifyPin(string pin, string storedHash) => DpapiIntegrityStore.VerifyPin(pin, storedHash);
}
