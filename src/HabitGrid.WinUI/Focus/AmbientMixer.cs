using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices.WindowsRuntime;
using HabitGrid.Core.Domain;
using HabitGrid.Core.Domain.Focus;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage.Streams;

namespace HabitGrid.WinUI.Focus;

/// <summary>5 lớp âm thanh nền Fluent Glass Studio v5.0 có thể trộn đồng thời.</summary>
public enum StudioAmbientLayer
{
    Rain,
    Campfire,
    Stream,
    NightWind,
    BrownNoise
}

/// <summary>
/// Bàn trộn âm thanh nền đa kênh v5.0: hỗ trợ đồng thời các kênh cổ điển (<see cref="AmbientKind"/>)
/// và 5 lớp Studio (<see cref="StudioAmbientLayer"/>: Rain, Campfire, Stream, NightWind, BrownNoise)
/// tổng hợp bằng DSP nhẹ không tốn dung lượng file âm thanh.
/// </summary>
public sealed class AmbientMixer
{
    public const string SettingKey = "focus.ambient";
    public const string StudioSettingKey = "focus.ambient.studio";
    public const string AutoPlaySettingKey = "focus.ambient.autoplay";

    private static readonly Lazy<AmbientMixer> LazyInstance = new(() => new AmbientMixer());

    private readonly Dictionary<AmbientKind, double> _volumes = Enum.GetValues<AmbientKind>().ToDictionary(k => k, _ => 0.0);
    private readonly Dictionary<AmbientKind, MediaPlayer> _players = [];
    private readonly Dictionary<AmbientKind, InMemoryRandomAccessStream> _streams = [];
    private readonly Dictionary<AmbientKind, double[]> _envelopes = [];

    private readonly Dictionary<StudioAmbientLayer, double> _studioVolumes = Enum.GetValues<StudioAmbientLayer>().ToDictionary(k => k, _ => 0.0);
    private readonly Dictionary<StudioAmbientLayer, MediaPlayer> _studioPlayers = [];
    private readonly Dictionary<StudioAmbientLayer, InMemoryRandomAccessStream> _studioStreams = [];

    private readonly Stopwatch _clock = new();
    private bool _loaded;
    private bool _autoPlayWithFocus = true;

    public static AmbientMixer Instance => LazyInstance.Value;

    public bool IsPlaying { get; private set; }

    public bool AutoPlayWithFocus => _autoPlayWithFocus;

    public bool HasActiveChannel => _volumes.Values.Any(v => v > 0.01) || _studioVolumes.Values.Any(v => v > 0.01);

    public int ActiveLayerCount => _studioVolumes.Values.Count(v => v > 0.01);

    public string ActivePresetId
    {
        get
        {
            if (!HasActiveChannel) return "silent";
            if (_volumes[AmbientKind.Rain] >= 0.5 && _volumes[AmbientKind.Waves] <= 0.05) return "rain";
            if (_volumes[AmbientKind.Brown] >= 0.5 && _volumes[AmbientKind.Pink] >= 0.2) return "cafe";
            if (_volumes[AmbientKind.Waves] >= 0.5) return "ocean";
            return "custom";
        }
    }

    public event EventHandler? Changed;

    public double VolumeOf(AmbientKind kind) => _volumes[kind];

    public double StudioVolumeOf(StudioAmbientLayer layer) => _studioVolumes[layer];

    /// <summary>Đọc âm lượng đã lưu (lần đầu); mặc định bật nhẹ tiếng mưa để bấm Phát là nghe ngay.</summary>
    public async Task LoadAsync(ISettingsStore settings)
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        var rawAuto = await settings.GetAsync(AutoPlaySettingKey);
        _autoPlayWithFocus = !string.Equals(rawAuto, "0", StringComparison.Ordinal);

        var raw = await settings.GetAsync(SettingKey);
        if (raw is null)
        {
            _volumes[AmbientKind.Rain] = 0.65;
            _volumes[AmbientKind.Brown] = 0.20;
        }
        else
        {
            foreach (var part in raw.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var pair = part.Split('=');
                if (pair.Length == 2 && Enum.TryParse<AmbientKind>(pair[0], out var kind) && double.TryParse(pair[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var volume))
                {
                    _volumes[kind] = Math.Clamp(volume, 0, 1);
                }
            }
        }

        var rawStudio = await settings.GetAsync(StudioSettingKey);
        if (rawStudio is null)
        {
            _studioVolumes[StudioAmbientLayer.Rain] = _volumes[AmbientKind.Rain];
            _studioVolumes[StudioAmbientLayer.BrownNoise] = _volumes[AmbientKind.Brown];
        }
        else
        {
            foreach (var part in rawStudio.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var pair = part.Split('=');
                if (pair.Length == 2 && Enum.TryParse<StudioAmbientLayer>(pair[0], out var layer) && double.TryParse(pair[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var volume))
                {
                    _studioVolumes[layer] = Math.Clamp(volume, 0, 1);
                }
            }
        }
    }

    public async Task SetAutoPlayAsync(bool enabled, ISettingsStore settings)
    {
        _autoPlayWithFocus = enabled;
        await settings.SetAsync(AutoPlaySettingKey, enabled ? "1" : "0");
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Đặt âm lượng cho một kênh Studio (hỗ trợ trộn đồng thời 5 lớp: Rain, Campfire, Stream, NightWind, BrownNoise).</summary>
    public async Task SetStudioVolumeAsync(StudioAmbientLayer layer, double volume, ISettingsStore settings, bool allowMultiLayer = true)
    {
        var clamped = Math.Clamp(volume, 0, 1);
        if (!allowMultiLayer && clamped > 0.01)
        {
            foreach (var other in Enum.GetValues<StudioAmbientLayer>())
            {
                if (other != layer)
                {
                    _studioVolumes[other] = 0;
                    if (_studioPlayers.TryGetValue(other, out var p))
                    {
                        p.Pause();
                    }
                }
            }
        }

        _studioVolumes[layer] = clamped;

        if (layer == StudioAmbientLayer.Rain) _volumes[AmbientKind.Rain] = clamped;
        if (layer == StudioAmbientLayer.BrownNoise) _volumes[AmbientKind.Brown] = clamped;

        if (IsPlaying)
        {
            await ApplyStudioAsync(layer);
        }

        await settings.SetAsync(StudioSettingKey, string.Join(';', _studioVolumes.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Key}={p.Value:0.##}"))));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Áp dụng nhanh 1 trong 4 preset âm thanh tập trung (rain / cafe / ocean / silent).</summary>
    public async Task ApplyPresetAsync(string presetId, ISettingsStore settings)
    {
        foreach (var k in Enum.GetValues<AmbientKind>())
        {
            _volumes[k] = 0.0;
        }
        foreach (var s in Enum.GetValues<StudioAmbientLayer>())
        {
            _studioVolumes[s] = 0.0;
        }

        switch (presetId)
        {
            case "rain":
                _volumes[AmbientKind.Rain] = 0.70;
                _volumes[AmbientKind.Brown] = 0.25;
                _studioVolumes[StudioAmbientLayer.Rain] = 0.70;
                _studioVolumes[StudioAmbientLayer.BrownNoise] = 0.25;
                break;
            case "cafe":
                _volumes[AmbientKind.Brown] = 0.65;
                _volumes[AmbientKind.Pink] = 0.30;
                _volumes[AmbientKind.Rain] = 0.15;
                _studioVolumes[StudioAmbientLayer.Campfire] = 0.45;
                _studioVolumes[StudioAmbientLayer.BrownNoise] = 0.45;
                break;
            case "ocean":
                _volumes[AmbientKind.Waves] = 0.75;
                _volumes[AmbientKind.Pink] = 0.20;
                _studioVolumes[StudioAmbientLayer.Stream] = 0.65;
                _studioVolumes[StudioAmbientLayer.NightWind] = 0.25;
                break;
            case "silent":
                Pause();
                break;
        }

        await settings.SetAsync(SettingKey, string.Join(';', _volumes.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Key}={p.Value:0.##}"))));
        await settings.SetAsync(StudioSettingKey, string.Join(';', _studioVolumes.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Key}={p.Value:0.##}"))));

        if (presetId != "silent")
        {
            await PlayAsync();
        }
        else
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public async Task SetVolumeAsync(AmbientKind kind, double volume, ISettingsStore settings)
    {
        _volumes[kind] = Math.Clamp(volume, 0, 1);

        if (IsPlaying)
        {
            await ApplyAsync(kind);
        }

        await settings.SetAsync(SettingKey, string.Join(';', _volumes.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Key}={p.Value:0.##}"))));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task PlayAsync()
    {
        IsPlaying = true;
        _clock.Start();

        foreach (var kind in _volumes.Keys)
        {
            await ApplyAsync(kind);
        }

        foreach (var layer in _studioVolumes.Keys)
        {
            if (layer is StudioAmbientLayer.Campfire or StudioAmbientLayer.Stream or StudioAmbientLayer.NightWind)
            {
                await ApplyStudioAsync(layer);
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Pause()
    {
        IsPlaying = false;
        _clock.Stop();

        foreach (var player in _players.Values)
        {
            player.Pause();
        }

        foreach (var player in _studioPlayers.Values)
        {
            player.Pause();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public double LevelAt(double offset)
    {
        if (!IsPlaying)
        {
            return 0;
        }

        var loopSeconds = (double)AmbientSynth.LoopSeconds;
        var seconds = ((_clock.Elapsed.TotalSeconds + offset) % loopSeconds + loopSeconds) % loopSeconds;
        var level = 0.0;

        foreach (var (kind, volume) in _volumes)
        {
            if (volume > 0 && _envelopes.TryGetValue(kind, out var envelope) && envelope.Length > 0)
            {
                var index = Math.Clamp((int)(seconds / loopSeconds * envelope.Length), 0, envelope.Length - 1);
                level += envelope[index] * volume;
            }
        }

        return Math.Clamp(level * 2.2, 0, 1);
    }

    private async Task ApplyAsync(AmbientKind kind)
    {
        var volume = _volumes[kind];

        if (volume <= 0)
        {
            if (_players.TryGetValue(kind, out var idle))
            {
                idle.Pause();
            }

            return;
        }

        var player = await PlayerAsync(kind);
        player.Volume = volume;

        if (IsPlaying)
        {
            player.Play();
        }
    }

    private async Task ApplyStudioAsync(StudioAmbientLayer layer)
    {
        if (layer == StudioAmbientLayer.Rain)
        {
            await ApplyAsync(AmbientKind.Rain);
            return;
        }

        if (layer == StudioAmbientLayer.BrownNoise)
        {
            await ApplyAsync(AmbientKind.Brown);
            return;
        }

        var volume = _studioVolumes[layer];
        if (volume <= 0)
        {
            if (_studioPlayers.TryGetValue(layer, out var idle))
            {
                idle.Pause();
            }

            return;
        }

        var player = await StudioPlayerAsync(layer);
        player.Volume = volume;
        if (IsPlaying)
        {
            player.Play();
        }
    }

    private async Task<MediaPlayer> PlayerAsync(AmbientKind kind)
    {
        if (_players.TryGetValue(kind, out var existing))
        {
            return existing;
        }

        var (wav, envelope) = await Task.Run(() =>
        {
            if (AmbientSynth.IsBinaural(kind))
            {
                var stereo = AmbientSynth.GenerateStereo(kind);
                var monoPreview = new short[stereo.Length / 2];
                for (var i = 0; i < monoPreview.Length; i++)
                {
                    monoPreview[i] = stereo[i * 2];
                }

                return (AmbientSynth.ToStereoWav(stereo), AmbientSynth.Envelope(monoPreview));
            }

            var samples = AmbientSynth.Generate(kind);
            return (AmbientSynth.ToWav(samples), AmbientSynth.Envelope(samples));
        });

        var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(wav.AsBuffer());
        stream.Seek(0);

        var player = new MediaPlayer
        {
            Source = MediaSource.CreateFromStream(stream, "audio/wav"),
            IsLoopingEnabled = true,
            AudioCategory = MediaPlayerAudioCategory.Other
        };

        player.CommandManager.IsEnabled = false;
        _streams[kind] = stream;
        _players[kind] = player;
        _envelopes[kind] = envelope;
        return player;
    }

    private async Task<MediaPlayer> StudioPlayerAsync(StudioAmbientLayer layer)
    {
        if (_studioPlayers.TryGetValue(layer, out var existing))
        {
            return existing;
        }

        var wav = await Task.Run(() =>
        {
            var samples = SynthesizeStudioLayer(layer);
            return AmbientSynth.ToWav(samples);
        });

        var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(wav.AsBuffer());
        stream.Seek(0);

        var player = new MediaPlayer
        {
            Source = MediaSource.CreateFromStream(stream, "audio/wav"),
            IsLoopingEnabled = true,
            AudioCategory = MediaPlayerAudioCategory.Other
        };

        player.CommandManager.IsEnabled = false;
        _studioStreams[layer] = stream;
        _studioPlayers[layer] = player;
        return player;
    }

    /// <summary>Tổng hợp DSP chuẩn 44.1kHz cho các kênh Studio (Campfire, Stream, NightWind) có crossfade cosine mượt.</summary>
    private static short[] SynthesizeStudioLayer(StudioAmbientLayer layer)
    {
        const int sr = AmbientSynth.SampleRate;
        const int seconds = 8;
        const int fade = sr / 2;
        var length = seconds * sr;
        var raw = new double[length + fade];
        var rng = new Random(101 + (int)layer * 37);

        double lp1 = 0, lp2 = 0;
        for (var i = 0; i < raw.Length; i++)
        {
            var white = rng.NextDouble() * 2 - 1;
            var t = i / (double)sr;

            switch (layer)
            {
                case StudioAmbientLayer.Campfire:
                    // Tiếng lửa ấm tần số thấp 44.1kHz; hạt tách gỗ thêm có attack mượt bên dưới (không spike 1-sample).
                    lp1 = lp1 * 0.982 + white * 0.018;
                    lp2 = lp2 * 0.96 + lp1 * 0.04;
                    raw[i] = lp2 * 2.1;
                    break;

                case StudioAmbientLayer.Stream:
                    // Tiếng suối róc rách mượt với biên độ dao động chậm.
                    lp1 = lp1 * 0.91 + white * 0.09;
                    lp2 = lp2 * 0.97 + lp1 * 0.03;
                    var mod = 0.65 + 0.35 * Math.Sin(2 * Math.PI * t / 4.0);
                    raw[i] = (lp1 - lp2 * 0.55) * mod * 1.35;
                    break;

                case StudioAmbientLayer.NightWind:
                    // Tiếng gió đêm êm dịu qua bộ lọc thông thấp 44.1kHz + điều biến chậm.
                    lp1 = lp1 * 0.986 + white * 0.014;
                    var gust = 0.5 + 0.5 * Math.Sin(2 * Math.PI * t / 8.0);
                    raw[i] = lp1 * (0.6 + 0.8 * gust) * 2.3;
                    break;
            }
        }

        if (layer == StudioAmbientLayer.Campfire)
        {
            var pops = Math.Max(4, raw.Length / 5200);
            const int attackSamples = 44;
            for (var p = 0; p < pops; p++)
            {
                var start = rng.Next(raw.Length);
                var decay = 220 + rng.Next(360);
                var amp = 0.08 + rng.NextDouble() * 0.14;
                double popLp = 0;
                for (var k = 0; k < decay * 4 && start + k < raw.Length; k++)
                {
                    var attack = k < attackSamples ? Math.Sin((k / (double)attackSamples) * (Math.PI * 0.5)) : 1.0;
                    popLp = 0.78 * popLp + 0.22 * (rng.NextDouble() * 2 - 1);
                    raw[start + k] += amp * attack * Math.Exp(-(double)k / decay) * popLp;
                }
            }
        }

        var loop = new short[length];
        for (var i = 0; i < length; i++)
        {
            double sample;
            if (i < fade)
            {
                var angle = (i / (double)fade) * (Math.PI * 0.5);
                sample = (raw[i] * Math.Sin(angle)) + (raw[length + i] * Math.Cos(angle));
            }
            else
            {
                sample = raw[i];
            }
            loop[i] = (short)Math.Clamp(Math.Round(sample * short.MaxValue * 0.42), short.MinValue, short.MaxValue);
        }

        return loop;
    }
}
