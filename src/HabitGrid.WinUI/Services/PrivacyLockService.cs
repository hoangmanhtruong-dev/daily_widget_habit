using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Monetization;
using HabitGrid.Presentation.Services;
using Windows.Security.Credentials.UI;

namespace HabitGrid.WinUI.Services;

public sealed record PinVerifyResult(bool Succeeded, TimeSpan CooldownRemaining, int FailedAttempts);

/// <summary>
/// Quản lý khóa riêng tư (Free: mã PIN PBKDF2-SHA256 kèm cooldown chống dò; Pro: mở khóa sinh trắc học Windows Hello)
/// và chế độ Kín đáo (Discreet Mode) đồng bộ tức thì sang WidgetHost qua Named Pipe IPC.
/// </summary>
public sealed class PrivacyLockService
{
    private readonly ISettingsStore _settings;
    private readonly IIntegritySigner _signer;
    private readonly IEntitlements _entitlements;
    private readonly IAppLogger? _logger;

    private int _failedAttempts;
    private DateTime _cooldownUntilUtc = DateTime.MinValue;

    public PrivacyLockService(
        ISettingsStore settings,
        IIntegritySigner signer,
        IEntitlements entitlements,
        IAppLogger? logger = null)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _signer = signer ?? throw new ArgumentNullException(nameof(signer));
        _entitlements = entitlements ?? throw new ArgumentNullException(nameof(entitlements));
        _logger = logger;
    }

    public bool IsLockEnabled { get; private set; }

    public bool IsWindowsHelloEnabled { get; private set; }

    public bool IsUnlocked { get; private set; }

    public bool IsDiscreetMode { get; private set; }

    public bool CanUseWindowsHello => _entitlements is LiveEntitlements live
        ? live.IsPlus
        : _entitlements.MaxActiveHabits == int.MaxValue;

    public bool RequiresUnlock => IsLockEnabled && !IsUnlocked;

    public TimeSpan CooldownRemaining
    {
        get
        {
            var rem = _cooldownUntilUtc - DateTime.UtcNow;
            return rem > TimeSpan.Zero ? rem : TimeSpan.Zero;
        }
    }

    public event EventHandler? StateChanged;

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        var lockRaw = await _settings.GetAsync(SettingKeys.PrivacyLockEnabled, ct);
        var pinHash = await _settings.GetAsync(SettingKeys.PrivacyPinHash, ct);
        var helloRaw = await _settings.GetAsync(SettingKeys.PrivacyWindowsHello, ct);
        var discreetRaw = await _settings.GetAsync(SettingKeys.DiscreetMode, ct);

        IsLockEnabled = lockRaw == "1" && !string.IsNullOrWhiteSpace(pinHash);
        IsWindowsHelloEnabled = IsLockEnabled && helloRaw == "1";
        IsUnlocked = !IsLockEnabled;
        IsDiscreetMode = discreetRaw == "1";
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task<bool> SetPinAsync(string pin, bool enableWindowsHello = false, CancellationToken ct = default)
    {
        var normalized = (pin ?? string.Empty).Trim();
        if (normalized.Length < 4 || normalized.Length > 6 || !normalized.All(char.IsDigit))
        {
            return false;
        }

        var hash = _signer.HashPin(normalized);
        await _settings.SetAsync(SettingKeys.PrivacyPinHash, hash, ct);
        await _settings.SetAsync(SettingKeys.PrivacyLockEnabled, "1", ct);
        await _settings.SetAsync(SettingKeys.PrivacyWindowsHello, (enableWindowsHello && CanUseWindowsHello) ? "1" : "0", ct);

        IsLockEnabled = true;
        IsWindowsHelloEnabled = enableWindowsHello && CanUseWindowsHello;
        IsUnlocked = true;
        _failedAttempts = 0;
        _cooldownUntilUtc = DateTime.MinValue;
        StateChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public async Task SetWindowsHelloAsync(bool enabled, CancellationToken ct = default)
    {
        var value = enabled && CanUseWindowsHello && IsLockEnabled;
        await _settings.SetAsync(SettingKeys.PrivacyWindowsHello, value ? "1" : "0", ct);
        IsWindowsHelloEnabled = value;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task DisableLockAsync(CancellationToken ct = default)
    {
        await _settings.SetAsync(SettingKeys.PrivacyLockEnabled, "0", ct);
        await _settings.SetAsync(SettingKeys.PrivacyWindowsHello, "0", ct);
        await _settings.SetAsync(SettingKeys.PrivacyPinHash, string.Empty, ct);

        IsLockEnabled = false;
        IsWindowsHelloEnabled = false;
        IsUnlocked = true;
        _failedAttempts = 0;
        _cooldownUntilUtc = DateTime.MinValue;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Lock()
    {
        if (!IsLockEnabled)
        {
            return;
        }

        IsUnlocked = false;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task<PinVerifyResult> VerifyPinAsync(string pin, CancellationToken ct = default)
    {
        if (!IsLockEnabled)
        {
            IsUnlocked = true;
            return new PinVerifyResult(true, TimeSpan.Zero, 0);
        }

        var cooldown = CooldownRemaining;
        if (cooldown > TimeSpan.Zero)
        {
            return new PinVerifyResult(false, cooldown, _failedAttempts);
        }

        var storedHash = await _settings.GetAsync(SettingKeys.PrivacyPinHash, ct);
        if (string.IsNullOrWhiteSpace(storedHash))
        {
            IsUnlocked = true;
            return new PinVerifyResult(true, TimeSpan.Zero, 0);
        }

        var ok = _signer.VerifyPin((pin ?? string.Empty).Trim(), storedHash);
        if (ok)
        {
            _failedAttempts = 0;
            _cooldownUntilUtc = DateTime.MinValue;
            IsUnlocked = true;
            StateChanged?.Invoke(this, EventArgs.Empty);
            return new PinVerifyResult(true, TimeSpan.Zero, 0);
        }

        _failedAttempts++;
        var penalty = _failedAttempts switch
        {
            >= 10 => TimeSpan.FromMinutes(5),
            >= 7 => TimeSpan.FromMinutes(2),
            >= 4 => TimeSpan.FromSeconds(30),
            _ => TimeSpan.Zero
        };

        if (penalty > TimeSpan.Zero)
        {
            _cooldownUntilUtc = DateTime.UtcNow.Add(penalty);
        }

        return new PinVerifyResult(false, penalty, _failedAttempts);
    }

    public async Task<bool> IsWindowsHelloAvailableAsync()
    {
        if (!CanUseWindowsHello)
        {
            return false;
        }

        try
        {
            var availability = await UserConsentVerifier.CheckAvailabilityAsync();
            return availability == UserConsentVerifierAvailability.Available;
        }
        catch (Exception ex)
        {
            _logger?.Error("Windows Hello availability check failed", ex);
            return false;
        }
    }

    public async Task<bool> UnlockWithWindowsHelloAsync(string promptMessage)
    {
        if (!IsLockEnabled)
        {
            IsUnlocked = true;
            return true;
        }

        if (!CanUseWindowsHello || !IsWindowsHelloEnabled)
        {
            return false;
        }

        try
        {
            var availability = await UserConsentVerifier.CheckAvailabilityAsync();
            if (availability != UserConsentVerifierAvailability.Available)
            {
                return false;
            }

            var result = await UserConsentVerifier.RequestVerificationAsync(promptMessage);
            if (result == UserConsentVerificationResult.Verified)
            {
                _failedAttempts = 0;
                _cooldownUntilUtc = DateTime.MinValue;
                IsUnlocked = true;
                StateChanged?.Invoke(this, EventArgs.Empty);
                return true;
            }
        }
        catch (Exception ex)
        {
            _logger?.Error("Windows Hello verification failed", ex);
        }

        return false;
    }

    public async Task SetDiscreetModeAsync(bool enabled, bool notifyPeer = true, CancellationToken ct = default)
    {
        if (IsDiscreetMode == enabled && notifyPeer)
        {
            return;
        }

        IsDiscreetMode = enabled;
        await _settings.SetAsync(SettingKeys.DiscreetMode, enabled ? "1" : "0", ct);
        StateChanged?.Invoke(this, EventArgs.Empty);

        if (notifyPeer)
        {
            _ = HostLink.NotifyDiscreetChangedAsync(enabled);
        }
    }

    public Task ToggleDiscreetModeAsync(CancellationToken ct = default) =>
        SetDiscreetModeAsync(!IsDiscreetMode, notifyPeer: true, ct);

    /// <summary>Che tên thói quen khi Discreet Mode đang bật (mọi thói quen nhạy cảm hoặc toàn cục).</summary>
    public string FormatHabitName(string name, bool isHabitDiscreet)
    {
        if (!IsDiscreetMode || string.IsNullOrWhiteSpace(name))
        {
            return name;
        }

        if (!isHabitDiscreet)
        {
            // Khi Discreet Mode bật toàn cục: che nhẹ nếu người dùng không đánh dấu cụ thể, hoặc che mạnh với thói quen nhạy cảm.
            return name;
        }

        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', parts.Select(p => p.Length <= 1 ? "•" : p[0] + "•••"));
    }

    /// <summary>Che tên ở mức chặt hơn khi cần ẩn trên Widget/Header.</summary>
    public string MaskIfDiscreet(string name, bool isHabitDiscreet)
    {
        if (!IsDiscreetMode && !isHabitDiscreet)
        {
            return name;
        }

        if (!IsDiscreetMode)
        {
            return name;
        }

        var parts = (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? "•••" : string.Join(' ', parts.Select(p => p.Length <= 1 ? "•" : p[0] + "•••"));
    }
}
