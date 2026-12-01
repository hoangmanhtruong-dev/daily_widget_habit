using System.Globalization;
using System.Runtime.InteropServices;
using HabitGrid.Core.Domain;
using HabitGrid.Data;
using HabitGrid.Presentation.Services;

namespace HabitGrid.WinUI.Services;

/// <summary>Giao diện động cơ âm thanh xúc giác (Tactile Audio Engine) cho HabitGrid.</summary>
public interface IAudioFeedbackService
{
    /// <summary>Hồ sơ gói âm thanh đang kích hoạt (Mechanical, Zen, Cyber).</summary>
    SoundPackProfile SoundPack { get; set; }

    /// <summary>Âm lượng tổng thể (0.0 đến 1.0).</summary>
    double Volume { get; set; }

    /// <summary>Trạng thái tắt tiếng hoàn toàn.</summary>
    bool IsMuted { get; set; }

    /// <summary>Phát âm thanh khi đánh dấu thói quen (Check-In).</summary>
    void PlayCheckIn();

    /// <summary>Phát âm thanh ăn mừng hoàn thành 100% ngày (Celebrate/Fanfare).</summary>
    void PlayCelebrate();

    /// <summary>Phát âm thanh chạm nhẹ giao diện (UI Pop).</summary>
    void PlayPop();

    /// <summary>Phát âm thanh tăng số đếm (Increment).</summary>
    void PlayIncrement();

    /// <summary>Phát tín hiệu âm thanh theo loại.</summary>
    void Play(SoundCueKind cue);

    /// <summary>Hỗ trợ tương thích ngược với <see cref="SoundToneKind"/>.</summary>
    void Play(SoundToneKind kind);

    /// <summary>Nạp cài đặt từ SettingsStore nếu có.</summary>
    Task InitializeAsync();
}

/// <summary>
/// Động cơ âm thanh xúc giác hiệu năng cao cho HabitGrid WinUI 3:
/// - Độ trễ xấp xỉ 0ms với bộ đệm PCM WAV nạp sẵn trong bộ nhớ RAM qua Win32 PlaySound native.
/// - Không block UI thread nhờ bất đồng bộ ThreadPool.
/// - Hỗ trợ 3 bộ soundpack: Mechanical (Thock lubed switch), Zen (Singing bowl), Cyber (Futuristic ping).
/// - Tự động lưu/khôi phục cài đặt Volume và IsMuted qua <see cref="ISettingsStore"/>.
/// - An toàn tuyệt đối: không crash ứng dụng nếu máy không có thiết bị âm thanh hoặc chạy headless smoke test.
/// </summary>
public sealed class AudioFeedbackService : IAudioFeedbackService, IDisposable
{
    [DllImport("winmm.dll", EntryPoint = "PlaySoundW", SetLastError = true)]
    private static extern bool PlaySound(IntPtr ptrToSound, IntPtr hmod, uint fdwSound);

    private const uint SND_ASYNC = 0x0001;
    private const uint SND_NODEFAULT = 0x0002;
    private const uint SND_MEMORY = 0x0004;

    private readonly ISettingsStore? _settings;
    private readonly IAppLogger? _logger;
    private readonly object _syncRoot = new();
    private GCHandle _pinnedWav;

    private SoundPackProfile _soundPack = SoundPackProfile.Mechanical;
    private double _volume = 0.75;
    private bool _isMuted = false;
    private bool _isInitialized = false;

    // Cache byte array WAV trong RAM để phát tức thì 0ms
    private byte[]? _checkInWav;
    private byte[]? _celebrateWav;
    private byte[]? _popWav;
    private byte[]? _incrementWav;

    public AudioFeedbackService(ISettingsStore? settings = null, IAppLogger? logger = null)
    {
        _settings = settings;
        _logger = logger;

        if (_settings != null)
        {
            _ = Task.Run(InitializeAsync);
        }
        else
        {
            _ = Task.Run(RebuildSoundBuffers);
        }
    }

    public SoundPackProfile SoundPack
    {
        get => _soundPack;
        set
        {
            if (_soundPack == value) return;
            _soundPack = value;
            RebuildSoundBuffers();
            PersistSetting("v4.audio.soundpack", _soundPack.ToString().ToLowerInvariant());
        }
    }

    public double Volume
    {
        get => _volume;
        set
        {
            var clamped = Math.Clamp(value, 0.0, 1.0);
            if (Math.Abs(_volume - clamped) < 0.001) return;
            _volume = clamped;
            RebuildSoundBuffers();
            PersistSetting("v4.audio.volume", _volume.ToString("0.00", CultureInfo.InvariantCulture));
        }
    }

    public bool IsMuted
    {
        get => _isMuted;
        set
        {
            if (_isMuted == value) return;
            _isMuted = value;
            PersistSetting("v4.audio.muted", _isMuted ? "1" : "0");
            PersistSetting(SettingKeys.SoundEffects, _isMuted ? "0" : "1");
        }
    }

    public async Task InitializeAsync()
    {
        if (_settings == null || _isInitialized) return;

        try
        {
            var rawMuted = await _settings.GetAsync("v4.audio.muted");
            var rawEffects = await _settings.GetAsync(SettingKeys.SoundEffects);
            var isMuted = string.Equals(rawMuted, "1", StringComparison.Ordinal) ||
                          string.Equals(rawEffects, "0", StringComparison.Ordinal) ||
                          string.Equals(rawEffects, "false", StringComparison.OrdinalIgnoreCase);

            var rawVolume = await _settings.GetAsync("v4.audio.volume");
            var volume = double.TryParse(rawVolume, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedVol)
                ? Math.Clamp(parsedVol, 0.0, 1.0)
                : 0.75;

            var rawPack = await _settings.GetAsync("v4.audio.soundpack");
            var pack = rawPack?.ToLowerInvariant() switch
            {
                "zen" => SoundPackProfile.Zen,
                "cyber" => SoundPackProfile.Cyber,
                _ => SoundPackProfile.Mechanical
            };

            lock (_syncRoot)
            {
                _isMuted = isMuted;
                _volume = volume;
                _soundPack = pack;
                RebuildSoundBuffersCore();
                _isInitialized = true;
            }
        }
        catch (Exception ex)
        {
            _logger?.Error("Không thể nạp cài đặt âm thanh", ex);
        }
    }

    public void PlayCheckIn() => Play(SoundCueKind.CheckIn);

    public void PlayCelebrate() => Play(SoundCueKind.Celebrate);

    public void PlayPop() => Play(SoundCueKind.Pop);

    public void PlayIncrement() => Play(SoundCueKind.Increment);

    public Task PlayCheckInAsync()
    {
        PlayCheckIn();
        return Task.CompletedTask;
    }

    public Task PlayCelebrateAsync()
    {
        PlayCelebrate();
        return Task.CompletedTask;
    }

    public Task PlayPopAsync()
    {
        PlayPop();
        return Task.CompletedTask;
    }

    public Task PlayIncrementAsync()
    {
        PlayIncrement();
        return Task.CompletedTask;
    }

    public void Play(SoundCueKind cue)
    {
        if (_isMuted || _volume <= 0.001)
        {
            return;
        }

        byte[]? wav;
        lock (_syncRoot)
        {
            if (_checkInWav == null)
            {
                RebuildSoundBuffersCore();
            }

            wav = cue switch
            {
                SoundCueKind.CheckIn => _checkInWav,
                SoundCueKind.Celebrate => _celebrateWav,
                SoundCueKind.Pop => _popWav,
                SoundCueKind.Increment => _incrementWav,
                _ => _checkInWav
            };
        }

        if (wav == null || wav.Length == 0) return;

        // Bắn vào ThreadPool để UI thread trả về trong 0ms tuyệt đối, giữ pin WAV cho tới lần phát tiếp theo.
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                lock (_syncRoot)
                {
                    PlaySound(IntPtr.Zero, IntPtr.Zero, 0);
                    if (_pinnedWav.IsAllocated)
                    {
                        _pinnedWav.Free();
                    }

                    _pinnedWav = GCHandle.Alloc(wav, GCHandleType.Pinned);
                    PlaySound(_pinnedWav.AddrOfPinnedObject(), IntPtr.Zero, SND_ASYNC | SND_MEMORY | SND_NODEFAULT);
                }
            }
            catch (Exception ex)
            {
                // Môi trường headless hoặc không có audio device
                _logger?.Error("Lỗi phát âm thanh xúc giác", ex);
            }
        });
    }

    public void Play(SoundToneKind kind)
    {
        switch (kind)
        {
            case SoundToneKind.PerfectDayChime:
                PlayCelebrate();
                break;
            case SoundToneKind.Increment:
                PlayIncrement();
                break;
            case SoundToneKind.CheckInPop:
            default:
                PlayCheckIn();
                break;
        }
    }

    private void RebuildSoundBuffers()
    {
        lock (_syncRoot)
        {
            RebuildSoundBuffersCore();
        }
    }

    private void RebuildSoundBuffersCore()
    {
        try
        {
            _checkInWav = TactileAudioSynthesizer.SynthesizeWav(_soundPack, SoundCueKind.CheckIn, _volume);
            _celebrateWav = TactileAudioSynthesizer.SynthesizeWav(_soundPack, SoundCueKind.Celebrate, _volume);
            _popWav = TactileAudioSynthesizer.SynthesizeWav(_soundPack, SoundCueKind.Pop, _volume);
            _incrementWav = TactileAudioSynthesizer.SynthesizeWav(_soundPack, SoundCueKind.Increment, _volume);
        }
        catch (Exception ex)
        {
            _logger?.Error("Lỗi tổng hợp âm thanh xúc giác", ex);
        }
    }

    private void PersistSetting(string key, string value)
    {
        if (_settings == null) return;
        Task.Run(async () =>
        {
            try
            {
                await _settings.SetAsync(key, value);
            }
            catch (Exception ex)
            {
                _logger?.Error($"Không thể lưu cài đặt {key}", ex);
            }
        });
    }

    public void Dispose()
    {
        lock (_syncRoot)
        {
            try { PlaySound(IntPtr.Zero, IntPtr.Zero, 0); } catch { }
            if (_pinnedWav.IsAllocated)
            {
                _pinnedWav.Free();
            }
            _checkInWav = null;
            _celebrateWav = null;
            _popWav = null;
            _incrementWav = null;
        }
    }
}
