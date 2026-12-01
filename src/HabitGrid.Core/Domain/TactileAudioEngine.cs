using System.Text;

namespace HabitGrid.Core.Domain;

/// <summary>Hồ sơ gói âm thanh xúc giác (Tactile Soundpack).</summary>
public enum SoundPackProfile
{
    /// <summary>Thocky lubed mechanical switch (bàn phím cơ tactile/linear bôi trơn cao cấp).</summary>
    Mechanical = 0,

    /// <summary>Singing bowl &amp; meditation bell (chuông xoay Tây Tạng và chuông thiền thanh tịnh).</summary>
    Zen = 1,

    /// <summary>Futuristic HUD ping &amp; sci-fi chirp (âm thanh giao diện không gian tương lai).</summary>
    Cyber = 2
}

/// <summary>Loại tín hiệu âm thanh xúc giác trong ứng dụng.</summary>
public enum SoundCueKind
{
    /// <summary>Đánh dấu hoàn thành thói quen (Check-in).</summary>
    CheckIn = 0,

    /// <summary>Ăn mừng hoàn thành 100% ngày hoặc đạt mốc lớn (Celebrate/Fanfare).</summary>
    Celebrate = 1,

    /// <summary>Chạm nhẹ giao diện / nút bấm (UI Pop).</summary>
    Pop = 2,

    /// <summary>Tăng số bước / số đếm (Increment).</summary>
    Increment = 3
}

/// <summary>
/// Bộ tổng hợp âm thanh xúc giác chất lượng cao hoàn toàn bằng code (PCM 16-bit Mono, 44.1 kHz).
/// Không phụ thuộc file tài nguyên bên ngoài, không giật trễ, tối ưu bộ nhớ.
/// </summary>
public static class TactileAudioSynthesizer
{
    public const int DefaultSampleRate = 44100;

    /// <summary>Tổng hợp file WAV PCM hoàn chỉnh theo gói âm thanh và loại tín hiệu.</summary>
    public static byte[] SynthesizeWav(
        SoundPackProfile profile,
        SoundCueKind cue,
        double volume = 1.0,
        int sampleRate = DefaultSampleRate)
    {
        var clampedVolume = Math.Clamp(volume, 0.0, 1.0);
        if (clampedVolume <= 0.0001)
        {
            // Trả về file WAV im lặng siêu ngắn khi tắt tiếng (volume = 0).
            return EncodePcm16Wav(new short[sampleRate / 100], sampleRate);
        }

        var samples = cue switch
        {
            SoundCueKind.CheckIn => profile switch
            {
                SoundPackProfile.Mechanical => RenderMechanicalThock(sampleRate, clampedVolume),
                SoundPackProfile.Zen => RenderZenBowlTap(sampleRate, clampedVolume),
                SoundPackProfile.Cyber => RenderCyberPing(sampleRate, clampedVolume),
                _ => RenderMechanicalThock(sampleRate, clampedVolume)
            },
            SoundCueKind.Celebrate => profile switch
            {
                SoundPackProfile.Mechanical => RenderMechanicalCelebrate(sampleRate, clampedVolume),
                SoundPackProfile.Zen => RenderZenCelebrate(sampleRate, clampedVolume),
                SoundPackProfile.Cyber => RenderCyberCelebrate(sampleRate, clampedVolume),
                _ => RenderMechanicalCelebrate(sampleRate, clampedVolume)
            },
            SoundCueKind.Pop => RenderUniversalPop(sampleRate, clampedVolume),
            SoundCueKind.Increment => profile switch
            {
                SoundPackProfile.Mechanical => RenderMechanicalIncrement(sampleRate, clampedVolume),
                SoundPackProfile.Zen => RenderZenIncrement(sampleRate, clampedVolume),
                SoundPackProfile.Cyber => RenderCyberIncrement(sampleRate, clampedVolume),
                _ => RenderUniversalPop(sampleRate, clampedVolume)
            },
            _ => RenderUniversalPop(sampleRate, clampedVolume)
        };

        return EncodePcm16Wav(samples, sampleRate);
    }

    // ------------------------------------------------------------------ Mechanical Profile

    /// <summary>
    /// Âm Thock bàn phím cơ lubed switch:
    /// - Transient click lá đồng siêu ngắn (2 ms) tần số 2.8 kHz -> 1.4 kHz
    /// - Thùng cộng hưởng đáy phím sâu (165 Hz -> 115 Hz) kèm hài bậc 2, 3 và sub-bass
    /// - Ma sát mượt mà của thanh trượt POM bôi trơn
    /// </summary>
    private static short[] RenderMechanicalThock(int sampleRate, double volume)
    {
        const int durationMs = 70;
        var count = Math.Max(1, sampleRate * durationMs / 1000);
        var buffer = new short[count];
        var rng = new Random(42); // Seed cố định để âm thanh đồng nhất tuyệt đối

        double phaseBase = 0;
        double phaseClick = 0;

        for (var i = 0; i < count; i++)
        {
            var t = (double)i / sampleRate;
            var progress = (double)i / count;

            // 1. Click transient (lá switch gõ)
            var clickFreq = 2800.0 - 1400.0 * Math.Min(1.0, progress * 8.0);
            phaseClick += 2.0 * Math.PI * clickFreq / sampleRate;
            var clickEnvelope = Math.Exp(-t * 280.0) * (progress < 0.2 ? 1.0 : 0.0);
            var clickWave = Math.Sin(phaseClick) * 0.35 * clickEnvelope;

            // 2. Thock body (chân stem chạm đáy housing bôi trơn krytox)
            var baseFreq = 165.0 - 50.0 * Math.Pow(progress, 0.7);
            phaseBase += 2.0 * Math.PI * baseFreq / sampleRate;

            var bodyEnvelope = Math.Exp(-t * 38.0);
            var attack = Math.Min(1.0, t / 0.0015); // 1.5ms attack êm ái

            var f0 = Math.Sin(phaseBase);
            var f2 = Math.Sin(phaseBase * 2.0) * 0.45;
            var f3 = Math.Sin(phaseBase * 3.0) * 0.22;
            var sub = Math.Sin(phaseBase * 0.5) * 0.28;
            var bodyWave = (f0 + f2 + f3 + sub) * 0.65 * attack * bodyEnvelope;

            // 3. Ma sát trượt stem bôi trơn (filtered noise trong 8ms đầu)
            var friction = (rng.NextDouble() * 2.0 - 1.0) * 0.06 * Math.Exp(-t * 220.0);

            var mixed = (clickWave + bodyWave + friction) * volume;
            buffer[i] = (short)Math.Clamp(mixed * short.MaxValue, short.MinValue, short.MaxValue);
        }

        return buffer;
    }

    /// <summary>
    /// Ăn mừng Mechanical: 4 nhịp gõ phím nhanh dồn dập (cascade) dẫn vào cú Enter vang chord ấm áp.
    /// </summary>
    private static short[] RenderMechanicalCelebrate(int sampleRate, double volume)
    {
        const int totalMs = 450;
        var totalSamples = sampleRate * totalMs / 1000;
        var mix = new double[totalSamples];

        // 4 nhịp gõ staccato
        int[] keyOffsets = [0, 50, 100, 150];
        double[] keyFreqs = [140.0, 165.0, 195.0, 230.0];

        for (var k = 0; k < keyOffsets.Length; k++)
        {
            var start = sampleRate * keyOffsets[k] / 1000;
            var len = Math.Min(sampleRate * 60 / 1000, totalSamples - start);
            var f = keyFreqs[k];
            double ph = 0;

            for (var i = 0; i < len; i++)
            {
                var t = (double)i / sampleRate;
                ph += 2.0 * Math.PI * f / sampleRate;
                var env = Math.Exp(-t * 45.0);
                var wave = (Math.Sin(ph) + Math.Sin(ph * 2.0) * 0.4) * 0.35 * env;
                mix[start + i] += wave;
            }
        }

        // Cú chạm Enter chiến thắng kèm hợp âm cơ học (E4, G#4, B4, E5)
        var chordStart = sampleRate * 195 / 1000;
        var chordLen = totalSamples - chordStart;
        double[] chordNotes = [329.63, 415.30, 493.88, 659.25];

        for (var n = 0; n < chordNotes.Length; n++)
        {
            var f = chordNotes[n];
            double ph = 0;
            for (var i = 0; i < chordLen; i++)
            {
                var t = (double)i / sampleRate;
                ph += 2.0 * Math.PI * f / sampleRate;
                var attack = Math.Min(1.0, t / 0.003);
                var decay = Math.Exp(-t * 8.5);
                var wave = (Math.Sin(ph) * 0.8 + Math.Sin(ph * 2.0) * 0.2) * 0.22 * attack * decay;
                mix[chordStart + i] += wave;
            }
        }

        var buffer = new short[totalSamples];
        for (var i = 0; i < totalSamples; i++)
        {
            buffer[i] = (short)Math.Clamp(mix[i] * volume * short.MaxValue, short.MinValue, short.MaxValue);
        }

        return buffer;
    }

    private static short[] RenderMechanicalIncrement(int sampleRate, double volume)
    {
        const int durationMs = 50;
        var count = sampleRate * durationMs / 1000;
        var buffer = new short[count];
        double phase = 0;

        for (var i = 0; i < count; i++)
        {
            var t = (double)i / sampleRate;
            var f = 240.0 - 60.0 * ((double)i / count);
            phase += 2.0 * Math.PI * f / sampleRate;
            var env = Math.Exp(-t * 50.0);
            var wave = (Math.Sin(phase) + Math.Sin(phase * 2.0) * 0.35) * 0.65 * env * volume;
            buffer[i] = (short)Math.Clamp(wave * short.MaxValue, short.MinValue, short.MaxValue);
        }

        return buffer;
    }

    // ------------------------------------------------------------------ Zen Profile

    /// <summary>
    /// Gõ chuông xoay Tây Tạng (Singing bowl / Meditation bell):
    /// - Âm chủ D5 (587.33 Hz) thanh tịnh
    /// - Hài âm chuông kim loại phi hài hòa (2.76x và 5.40x)
    /// - Độ ngân rung (shimmer/beating 3.5 Hz) êm dịu, giảm stress
    /// </summary>
    private static short[] RenderZenBowlTap(int sampleRate, double volume)
    {
        const int durationMs = 320;
        var count = sampleRate * durationMs / 1000;
        var buffer = new short[count];

        const double f0 = 587.33; // D5
        const double f1 = f0 * 2.76; // Hài chuông 1
        const double f2 = f0 * 5.40; // Hài chuông 2

        double ph0 = 0, ph1 = 0, ph2 = 0;

        for (var i = 0; i < count; i++)
        {
            var t = (double)i / sampleRate;
            ph0 += 2.0 * Math.PI * f0 / sampleRate;
            ph1 += 2.0 * Math.PI * f1 / sampleRate;
            ph2 += 2.0 * Math.PI * f2 / sampleRate;

            var attack = Math.Min(1.0, t / 0.0035); // 3.5ms attack không tiếng click nhọn
            var shimmer = 1.0 + 0.12 * Math.Sin(2.0 * Math.PI * 3.5 * t);

            var w0 = Math.Sin(ph0) * 0.62 * Math.Exp(-t * 6.2);
            var w1 = Math.Sin(ph1) * 0.28 * Math.Exp(-t * 11.5);
            var w2 = Math.Sin(ph2) * 0.10 * Math.Exp(-t * 22.0);

            var wave = (w0 + w1 + w2) * shimmer * attack * volume;
            buffer[i] = (short)Math.Clamp(wave * short.MaxValue, short.MinValue, short.MaxValue);
        }

        return buffer;
    }

    /// <summary>
    /// Ăn mừng Zen: Chuỗi 5 chuông xoay ngũ cung (D4, A4, D5, F#5, A5) ngân vang đồng vọng 1.1s.
    /// </summary>
    private static short[] RenderZenCelebrate(int sampleRate, double volume)
    {
        const int totalMs = 1100;
        var totalSamples = sampleRate * totalMs / 1000;
        var mix = new double[totalSamples];

        int[] offsets = [0, 80, 160, 240, 320];
        double[] notes = [293.66, 440.00, 587.33, 739.99, 880.00];

        for (var n = 0; n < notes.Length; n++)
        {
            var start = sampleRate * offsets[n] / 1000;
            var len = totalSamples - start;
            var f = notes[n];
            var fOvertone = f * 2.76;
            double ph = 0;
            double phOver = 0;

            for (var i = 0; i < len; i++)
            {
                var t = (double)i / sampleRate;
                ph += 2.0 * Math.PI * f / sampleRate;
                phOver += 2.0 * Math.PI * fOvertone / sampleRate;

                var attack = Math.Min(1.0, t / 0.004);
                var decay = Math.Exp(-t * 3.0);
                var shimmer = 1.0 + 0.08 * Math.Sin(2.0 * Math.PI * 3.0 * t);

                var w = (Math.Sin(ph) * 0.75 + Math.Sin(phOver) * 0.25) * 0.22 * attack * decay * shimmer;
                mix[start + i] += w;
            }
        }

        var buffer = new short[totalSamples];
        for (var i = 0; i < totalSamples; i++)
        {
            buffer[i] = (short)Math.Clamp(mix[i] * volume * short.MaxValue, short.MinValue, short.MaxValue);
        }

        return buffer;
    }

    private static short[] RenderZenIncrement(int sampleRate, double volume)
    {
        const int durationMs = 140;
        var count = sampleRate * durationMs / 1000;
        var buffer = new short[count];
        const double f0 = 880.00; // A5
        const double f1 = f0 * 2.76;
        double ph0 = 0, ph1 = 0;

        for (var i = 0; i < count; i++)
        {
            var t = (double)i / sampleRate;
            ph0 += 2.0 * Math.PI * f0 / sampleRate;
            ph1 += 2.0 * Math.PI * f1 / sampleRate;

            var attack = Math.Min(1.0, t / 0.002);
            var wave = (Math.Sin(ph0) * 0.75 + Math.Sin(ph1) * 0.25) * attack * Math.Exp(-t * 14.0) * 0.7 * volume;
            buffer[i] = (short)Math.Clamp(wave * short.MaxValue, short.MinValue, short.MaxValue);
        }

        return buffer;
    }

    // ------------------------------------------------------------------ Cyber Profile

    /// <summary>
    /// Ping tương lai (Cyber HUD Confirmation):
    /// - Quét tần số sắc gọn 2200 Hz -> 1100 Hz trong 15ms đầu rồi khóa tại 1320 Hz
    /// - FM synthesis nhẹ (carrier 1320 Hz, modulator 2640 Hz, index 0.35) tạo ánh kim loại
    /// - Bắt đầu sắc bén, kết thúc dứt khoát
    /// </summary>
    private static short[] RenderCyberPing(int sampleRate, double volume)
    {
        const int durationMs = 80;
        var count = sampleRate * durationMs / 1000;
        var buffer = new short[count];
        double phaseCarrier = 0;
        double phaseMod = 0;

        for (var i = 0; i < count; i++)
        {
            var t = (double)i / sampleRate;
            var progress = (double)i / count;

            var carrierFreq = progress < 0.2
                ? 2200.0 - (2200.0 - 1320.0) * (progress / 0.2)
                : 1320.0;

            var modFreq = carrierFreq * 2.0;
            phaseMod += 2.0 * Math.PI * modFreq / sampleRate;
            var fmModulation = Math.Sin(phaseMod) * 0.35;

            phaseCarrier += 2.0 * Math.PI * (carrierFreq + fmModulation * 400.0) / sampleRate;

            var attack = Math.Min(1.0, t / 0.001);
            var decay = Math.Exp(-t * 36.0);
            var wave = Math.Sin(phaseCarrier) * 0.85 * attack * decay * volume;

            buffer[i] = (short)Math.Clamp(wave * short.MaxValue, short.MinValue, short.MaxValue);
        }

        return buffer;
    }

    /// <summary>
    /// Ăn mừng Cyber: Neon Synth Fanfare arpeggio 5 nốt tăng tốc (D5 -> F#6) rực rỡ phong cách cyberpunk.
    /// </summary>
    private static short[] RenderCyberCelebrate(int sampleRate, double volume)
    {
        const int totalMs = 550;
        var totalSamples = sampleRate * totalMs / 1000;
        var mix = new double[totalSamples];

        int[] offsets = [0, 50, 100, 150, 200];
        double[] notes = [587.33, 739.99, 880.00, 1174.66, 1479.98];

        for (var n = 0; n < notes.Length; n++)
        {
            var start = sampleRate * offsets[n] / 1000;
            var len = totalSamples - start;
            var f = notes[n];
            double ph = 0;

            for (var i = 0; i < len; i++)
            {
                var t = (double)i / sampleRate;
                ph += 2.0 * Math.PI * f / sampleRate;

                var attack = Math.Min(1.0, t / 0.0012);
                var decay = n == notes.Length - 1
                    ? Math.Exp(-t * 5.5) // Nốt cuối ngân dài hơn
                    : Math.Exp(-t * 18.0);

                // Âm sắc cyber: sine + harmonic 2 + harmonic 3
                var wave = (Math.Sin(ph) * 0.7 + Math.Sin(ph * 2.0) * 0.2 + Math.Sin(ph * 3.0) * 0.1) *
                           0.24 * attack * decay;
                mix[start + i] += wave;
            }
        }

        var buffer = new short[totalSamples];
        for (var i = 0; i < totalSamples; i++)
        {
            buffer[i] = (short)Math.Clamp(mix[i] * volume * short.MaxValue, short.MinValue, short.MaxValue);
        }

        return buffer;
    }

    private static short[] RenderCyberIncrement(int sampleRate, double volume)
    {
        const int durationMs = 55;
        var count = sampleRate * durationMs / 1000;
        var buffer = new short[count];
        double phase = 0;

        for (var i = 0; i < count; i++)
        {
            var t = (double)i / sampleRate;
            var f = 1050.0 + 400.0 * ((double)i / count);
            phase += 2.0 * Math.PI * f / sampleRate;
            var env = Math.Exp(-t * 45.0);
            var wave = Math.Sin(phase) * 0.7 * env * volume;
            buffer[i] = (short)Math.Clamp(wave * short.MaxValue, short.MinValue, short.MaxValue);
        }

        return buffer;
    }

    // ------------------------------------------------------------------ Universal UI Pop

    /// <summary>Âm Pop tròn trịa, nảy và êm ái cho thao tác UI tap / toggle.</summary>
    private static short[] RenderUniversalPop(int sampleRate, double volume)
    {
        const int durationMs = 50;
        var count = sampleRate * durationMs / 1000;
        var buffer = new short[count];
        double phase = 0;

        for (var i = 0; i < count; i++)
        {
            var t = (double)i / sampleRate;
            var progress = (double)i / count;
            var f = 860.0 - 500.0 * Math.Pow(progress, 0.8);
            phase += 2.0 * Math.PI * f / sampleRate;

            var attack = Math.Min(1.0, t / 0.001);
            var decay = Math.Exp(-t * 65.0);
            var wave = Math.Sin(phase) * 0.75 * attack * decay * volume;

            buffer[i] = (short)Math.Clamp(wave * short.MaxValue, short.MinValue, short.MaxValue);
        }

        return buffer;
    }

    // ------------------------------------------------------------------ RIFF WAVE Encoder

    /// <summary>Đóng gói mẫu PCM 16-bit Mono thành file WAV chuẩn RIFF.</summary>
    public static byte[] EncodePcm16Wav(short[] samples, int sampleRate)
    {
        var dataBytes = samples.Length * sizeof(short);
        using var ms = new MemoryStream(44 + dataBytes);
        using var bw = new BinaryWriter(ms, Encoding.ASCII, leaveOpen: true);

        // RIFF Header
        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + dataBytes);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));

        // Format chunk ("fmt ")
        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16); // Subchunk1Size (16 for PCM)
        bw.Write((short)1); // AudioFormat: 1 = PCM
        bw.Write((short)1); // NumChannels: 1 = Mono
        bw.Write(sampleRate); // SampleRate
        bw.Write(sampleRate * 2); // ByteRate (SampleRate * NumChannels * BitsPerSample/8)
        bw.Write((short)2); // BlockAlign (NumChannels * BitsPerSample/8)
        bw.Write((short)16); // BitsPerSample: 16

        // Data chunk ("data")
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(dataBytes);

        // PCM Samples
        for (var i = 0; i < samples.Length; i++)
        {
            bw.Write(samples[i]);
        }

        bw.Flush();
        return ms.ToArray();
    }
}
