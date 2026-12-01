namespace HabitGrid.Core.Domain.Focus;

/// <summary>Các kênh âm thanh nền và sóng não Binaural của bàn trộn trang Focus.</summary>
public enum AmbientKind
{
    White,
    Pink,
    Brown,
    Rain,
    Waves,
    CafeMurmur,
    NightCrickets,
    BinauralAlpha,
    BinauralBeta,
    BinauralTheta,
    BinauralGamma
}

/// <summary>
/// Tạo âm thanh nền bằng code (không dùng file có bản quyền): tiếng ồn trắng/hồng/nâu, mưa (tiếng hồng + hạt mưa lách tách),
/// sóng (tiếng nâu dâng hạ theo chu kỳ), quán cà phê, đêm dế kêu và 4 kênh sóng não Binaural Beats stereo
/// (<c>Alpha 10Hz</c>, <c>Beta 18Hz</c>, <c>Theta 6Hz</c>, <c>Gamma 40Hz</c>).
/// Mỗi đoạn được nối mép bằng crossfade (hoặc chu kỳ nguyên) nên phát lặp liên tục không nghe thấy chỗ nối.
/// Hàm thuần, có hạt giống cố định: cùng tham số luôn ra cùng kết quả (kiểm thử được).
/// </summary>
public static class AmbientSynth
{
    public const int SampleRate = 44100;

    /// <summary>Độ dài một vòng lặp (giây). Chu kỳ sóng chia hết độ dài này để chỗ nối liền mạch.</summary>
    public const int LoopSeconds = 16;

    /// <summary>Tần số sóng mang bên tai trái cho các kênh Binaural Beats (Hz).</summary>
    public const double BinauralCarrierHz = 200.0;

    private const double WavePeriodSeconds = 8;
    private const int FadeSamples = SampleRate / 2;

    /// <summary>True nếu kênh là sóng não Binaural Beats (cần phát stereo hai tai để tạo nhịp phách).</summary>
    public static bool IsBinaural(AmbientKind kind) => kind is
        AmbientKind.BinauralAlpha or
        AmbientKind.BinauralBeta or
        AmbientKind.BinauralTheta or
        AmbientKind.BinauralGamma;

    /// <summary>Tần số nhịp phách (Hz) của kênh Binaural, hoặc null nếu là âm thanh nền thường.</summary>
    public static double? BeatFrequencyHz(AmbientKind kind) => kind switch
    {
        AmbientKind.BinauralAlpha => 10.0,
        AmbientKind.BinauralBeta => 18.0,
        AmbientKind.BinauralTheta => 6.0,
        AmbientKind.BinauralGamma => 40.0,
        _ => null
    };

    /// <summary>True nếu kênh yêu cầu gói PRO (hiện tại là 4 kênh Binaural Beats).</summary>
    public static bool IsPro(AmbientKind kind) => IsBinaural(kind);

    /// <summary>Mẫu âm thanh 16-bit mono cho một vòng lặp của kênh <paramref name="kind"/>.</summary>
    public static short[] Generate(AmbientKind kind, int seconds = LoopSeconds, int seed = 7)
    {
        var length = seconds * SampleRate;
        if (BeatFrequencyHz(kind) is { } beatHz)
        {
            var mono = new short[length];
            var peak = Level(kind) * short.MaxValue;
            var rightHz = BinauralCarrierHz + beatHz;
            for (var i = 0; i < length; i++)
            {
                var t = (double)i / SampleRate;
                var mixed = 0.5 * (Math.Sin(2.0 * Math.PI * BinauralCarrierHz * t) + Math.Sin(2.0 * Math.PI * rightHz * t));
                mono[i] = (short)Math.Round(mixed * peak);
            }

            return mono;
        }

        var raw = Raw(kind, length + FadeSamples, new Random(seed + (int)kind));
        var loop = new double[length];

        // Nối mép equal-power cosine: năng lượng ở điểm nối 16s luôn đồng đều, không hụt hoặc cạch.
        for (var i = 0; i < length; i++)
        {
            if (i < FadeSamples)
            {
                var angle = ((double)i / FadeSamples) * (Math.PI * 0.5);
                var fadeIn = Math.Sin(angle);
                var fadeOut = Math.Cos(angle);
                loop[i] = (raw[i] * fadeIn) + (raw[length + i] * fadeOut);
            }
            else
            {
                loop[i] = raw[i];
            }
        }

        Normalize(loop, Level(kind));
        return loop.Select(v => (short)Math.Clamp(Math.Round(v * short.MaxValue), short.MinValue, short.MaxValue)).ToArray();
    }

    /// <summary>
    /// Mẫu âm thanh 16-bit stereo xen kẽ <c>[L0, R0, L1, R1, ...]</c>.
    /// Với kênh Binaural: tai trái phát sóng mang 200Hz, tai phải phát <c>200 + beatHz</c> để não cảm nhận nhịp phách.
    /// Với kênh âm thanh nền thường: sao chép đều ra hai kênh L/R.
    /// </summary>
    public static short[] GenerateStereo(AmbientKind kind, int seconds = LoopSeconds, int seed = 7)
    {
        var frames = seconds * SampleRate;
        var stereo = new short[frames * 2];

        if (BeatFrequencyHz(kind) is { } beatHz)
        {
            var peak = Level(kind) * short.MaxValue;
            var leftHz = BinauralCarrierHz;
            var rightHz = BinauralCarrierHz + beatHz;

            for (var i = 0; i < frames; i++)
            {
                var t = (double)i / SampleRate;
                stereo[i * 2] = (short)Math.Round(Math.Sin(2.0 * Math.PI * leftHz * t) * peak);
                stereo[(i * 2) + 1] = (short)Math.Round(Math.Sin(2.0 * Math.PI * rightHz * t) * peak);
            }

            return stereo;
        }

        var mono = Generate(kind, seconds, seed);
        for (var i = 0; i < frames; i++)
        {
            var sample = mono[i];
            stereo[i * 2] = sample;
            stereo[(i * 2) + 1] = sample;
        }

        return stereo;
    }

    /// <summary>Đường bao âm lượng (RMS, 0..1) theo từng khúc <paramref name="pointsPerSecond"/> lần mỗi giây, để vẽ sóng âm.</summary>
    public static double[] Envelope(short[] samples, int pointsPerSecond = 20)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var block = Math.Max(1, SampleRate / pointsPerSecond);
        var points = new double[Math.Max(1, samples.Length / block)];

        for (var p = 0; p < points.Length; p++)
        {
            double sum = 0;

            for (var i = p * block; i < (p + 1) * block && i < samples.Length; i++)
            {
                var v = samples[i] / (double)short.MaxValue;
                sum += v * v;
            }

            points[p] = Math.Sqrt(sum / block);
        }

        return points;
    }

    /// <summary>Đóng gói mẫu 16-bit mono thành file WAV (PCM) trong bộ nhớ.</summary>
    public static byte[] ToWav(short[] samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var dataBytes = samples.Length * 2;
        using var stream = new MemoryStream(44 + dataBytes);
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + dataBytes);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(SampleRate);
        writer.Write(SampleRate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(dataBytes);

        foreach (var sample in samples)
        {
            writer.Write(sample);
        }

        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>Đóng gói mẫu 16-bit stereo xen kẽ <c>[L0, R0, ...]</c> thành file WAV (PCM 2 kênh) trong bộ nhớ.</summary>
    public static byte[] ToStereoWav(short[] interleavedSamples)
    {
        ArgumentNullException.ThrowIfNull(interleavedSamples);
        var dataBytes = interleavedSamples.Length * 2;
        using var stream = new MemoryStream(44 + dataBytes);
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + dataBytes);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write((short)1);               // PCM
        writer.Write((short)2);               // Stereo (2 channels)
        writer.Write(SampleRate);
        writer.Write(SampleRate * 4);         // ByteRate = SampleRate * Channels * BitsPerSample / 8
        writer.Write((short)4);               // BlockAlign = Channels * BitsPerSample / 8
        writer.Write((short)16);              // BitsPerSample
        writer.Write("data"u8);
        writer.Write(dataBytes);

        foreach (var sample in interleavedSamples)
        {
            writer.Write(sample);
        }

        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>Đỉnh âm lượng của từng kênh (để các kênh to nhỏ tương đương khi trộn).</summary>
    private static double Level(AmbientKind kind) => kind switch
    {
        AmbientKind.White => 0.24,
        AmbientKind.Pink => 0.36,
        AmbientKind.Brown => 0.52,
        AmbientKind.Rain => 0.44,
        AmbientKind.CafeMurmur => 0.42,
        AmbientKind.NightCrickets => 0.34,
        AmbientKind.BinauralAlpha or AmbientKind.BinauralBeta or AmbientKind.BinauralTheta or AmbientKind.BinauralGamma => 0.24,
        _ => 0.52
    };

    private static double[] Raw(AmbientKind kind, int count, Random random) => kind switch
    {
        AmbientKind.White => White(count, random),
        AmbientKind.Pink => Pink(count, random),
        AmbientKind.Brown => Brown(count, random),
        AmbientKind.Rain => Rain(count, random),
        AmbientKind.CafeMurmur => CafeMurmur(count, random),
        AmbientKind.NightCrickets => NightCrickets(count, random),
        _ => Waves(count, random)
    };

    private static double[] White(int count, Random random)
    {
        var data = new double[count];

        for (var i = 0; i < count; i++)
        {
            data[i] = (random.NextDouble() * 2) - 1;
        }

        return data;
    }

    /// <summary>Tiếng ồn hồng (bộ lọc của Paul Kellet): năng lượng giảm 3 dB mỗi quãng tám, êm hơn tiếng trắng.</summary>
    private static double[] Pink(int count, Random random)
    {
        var data = new double[count];
        double b0 = 0, b1 = 0, b2 = 0, b3 = 0, b4 = 0, b5 = 0, b6 = 0;

        for (var i = 0; i < count; i++)
        {
            var white = (random.NextDouble() * 2) - 1;
            b0 = (0.99886 * b0) + (white * 0.0555179);
            b1 = (0.99332 * b1) + (white * 0.0750759);
            b2 = (0.96900 * b2) + (white * 0.1538520);
            b3 = (0.86650 * b3) + (white * 0.3104856);
            b4 = (0.55000 * b4) + (white * 0.5329522);
            b5 = (-0.7616 * b5) - (white * 0.0168980);
            data[i] = b0 + b1 + b2 + b3 + b4 + b5 + b6 + (white * 0.5362);
            b6 = white * 0.115926;
        }

        return data;
    }

    /// <summary>Tiếng ồn nâu: tích phân mượt chuẩn 44.1kHz kèm DC-blocker cực nhẹ tránh lệch âm.</summary>
    private static double[] Brown(int count, Random random)
    {
        var data = new double[count];
        double last = 0;
        double lp = 0;

        for (var i = 0; i < count; i++)
        {
            var white = (random.NextDouble() * 2) - 1;
            last = (last + (0.012 * white)) / 1.012;
            lp = (0.92 * lp) + (0.08 * last);
            data[i] = lp;
        }

        return data;
    }

    /// <summary>Mưa rào tự nhiên: nền hồng lọc thông thấp 2 tầng êm ái + giọt mưa có attack mượt (loại bỏ hoàn toàn xung rè lẹt xẹt).</summary>
    private static double[] Rain(int count, Random random)
    {
        var pink = Pink(count, random);
        var data = new double[count];
        double lp1 = 0, lp2 = 0;

        for (var i = 0; i < count; i++)
        {
            lp1 = (0.82 * lp1) + (0.18 * pink[i]);
            lp2 = (0.88 * lp2) + (0.12 * lp1);
            data[i] = lp2 * 0.65;
        }

        var drops = Math.Max(1, count / 2800);
        const int attackSamples = 32;

        for (var d = 0; d < drops; d++)
        {
            var start = random.Next(count);
            var strength = 0.05 + (random.NextDouble() * 0.10);
            var decay = 180 + random.Next(420);
            var len = decay * 4;
            double dropLp = 0;

            for (var k = 0; k < len && start + k < count; k++)
            {
                var attack = k < attackSamples ? Math.Sin((k / (double)attackSamples) * (Math.PI * 0.5)) : 1.0;
                var env = attack * Math.Exp(-(double)k / decay);
                dropLp = (0.76 * dropLp) + (0.24 * ((random.NextDouble() * 2) - 1));
                data[start + k] += strength * env * dropLp;
            }
        }

        return data;
    }

    /// <summary>Sóng: tiếng nâu được nâng lên hạ xuống theo chu kỳ 8 giây như sóng vỗ (chu kỳ chia hết vòng lặp nên nối liền).</summary>
    private static double[] Waves(int count, Random random)
    {
        var data = Brown(count, random);

        for (var i = 0; i < count; i++)
        {
            var phase = 2 * Math.PI * i / (WavePeriodSeconds * SampleRate);
            var swell = 0.25 + (0.75 * Math.Pow((1 - Math.Cos(phase)) / 2, 1.6));
            data[i] *= swell;
        }

        return data;
    }

    /// <summary>Quán cà phê: nền tiếng rì rầm ấm áp (tiếng hồng lọc thông thấp theo nhịp trò chuyện) kèm vài tiếng chạm ly nhẹ.</summary>
    private static double[] CafeMurmur(int count, Random random)
    {
        var pink = Pink(count, random);
        var data = new double[count];
        double lp = 0;

        for (var i = 0; i < count; i++)
        {
            lp = (0.91 * lp) + (0.09 * pink[i]);
            var chatterSwell = 0.65 + (0.35 * Math.Sin(2.0 * Math.PI * i / (3.2 * SampleRate)) * Math.Cos(2.0 * Math.PI * i / (1.3 * SampleRate)));
            data[i] = lp * chatterSwell;
        }

        var clinks = Math.Max(2, count / (SampleRate * 2));
        const int attackSamples = 88;
        for (var c = 0; c < clinks; c++)
        {
            var start = random.Next(count);
            var freq = 1200.0 + (random.NextDouble() * 750.0);
            var decay = 440 + random.Next(520);
            var amp = 0.08 + (random.NextDouble() * 0.10);

            for (var k = 0; k < decay * 4 && start + k < count; k++)
            {
                var attack = k < attackSamples ? Math.Sin((k / (double)attackSamples) * (Math.PI * 0.5)) : 1.0;
                data[start + k] += amp * attack * Math.Exp(-(double)k / decay) * Math.Sin(2.0 * Math.PI * freq * k / SampleRate);
            }
        }

        return data;
    }

    /// <summary>Đêm dế kêu: nền đêm tĩnh lặng kèm nhịp tiếng dế ~4.2kHz rung đều theo từng cụm ngắn.</summary>
    private static double[] NightCrickets(int count, Random random)
    {
        var data = Brown(count, random);
        for (var i = 0; i < count; i++)
        {
            data[i] *= 0.25;
        }

        const double carrierHz = 4100.0;
        const double pulseHz = 26.0;
        const double chirpCycleSeconds = 1.6;

        for (var i = 0; i < count; i++)
        {
            var t = (double)i / SampleRate;
            var cyclePos = (t % chirpCycleSeconds) / chirpCycleSeconds;
            if (cyclePos < 0.32)
            {
                var window = Math.Sin(Math.PI * (cyclePos / 0.32));
                var pulse = 0.5 * (1.0 + Math.Sin(2.0 * Math.PI * pulseHz * t));
                data[i] += 0.18 * window * pulse * Math.Sin(2.0 * Math.PI * carrierHz * t);
            }
        }

        return data;
    }

    private static void Normalize(double[] data, double peak)
    {
        var max = data.Length == 0 ? 0 : data.Max(Math.Abs);

        if (max <= 0)
        {
            return;
        }

        var scale = peak / max;

        for (var i = 0; i < data.Length; i++)
        {
            data[i] *= scale;
        }
    }
}
