using System.Text;
using FluentAssertions;
using HabitGrid.Core.Domain;
using Xunit;

namespace HabitGrid.Core.Tests;

public class TactileAudioTests
{
    [Theory]
    [InlineData(SoundPackProfile.Mechanical, SoundCueKind.CheckIn)]
    [InlineData(SoundPackProfile.Mechanical, SoundCueKind.Celebrate)]
    [InlineData(SoundPackProfile.Mechanical, SoundCueKind.Pop)]
    [InlineData(SoundPackProfile.Mechanical, SoundCueKind.Increment)]
    [InlineData(SoundPackProfile.Zen, SoundCueKind.CheckIn)]
    [InlineData(SoundPackProfile.Zen, SoundCueKind.Celebrate)]
    [InlineData(SoundPackProfile.Zen, SoundCueKind.Pop)]
    [InlineData(SoundPackProfile.Zen, SoundCueKind.Increment)]
    [InlineData(SoundPackProfile.Cyber, SoundCueKind.CheckIn)]
    [InlineData(SoundPackProfile.Cyber, SoundCueKind.Celebrate)]
    [InlineData(SoundPackProfile.Cyber, SoundCueKind.Pop)]
    [InlineData(SoundPackProfile.Cyber, SoundCueKind.Increment)]
    public void SynthesizeWav_ShouldProduceValidRiffPcmWav(SoundPackProfile profile, SoundCueKind cue)
    {
        var wav = TactileAudioSynthesizer.SynthesizeWav(profile, cue, volume: 0.8);

        wav.Should().NotBeNull();
        wav.Length.Should().BeGreaterThan(44); // 44 bytes header + data

        // Kiểm tra RIFF header
        Encoding.ASCII.GetString(wav, 0, 4).Should().Be("RIFF");
        var fileSize = BitConverter.ToInt32(wav, 4);
        fileSize.Should().Be(wav.Length - 8);

        // Format
        Encoding.ASCII.GetString(wav, 8, 4).Should().Be("WAVE");
        Encoding.ASCII.GetString(wav, 12, 4).Should().Be("fmt ");
        var fmtSize = BitConverter.ToInt32(wav, 16);
        fmtSize.Should().Be(16);

        // Audio format: 1 (PCM)
        var audioFormat = BitConverter.ToInt16(wav, 20);
        audioFormat.Should().Be(1);

        // Channels: 1 (Mono)
        var channels = BitConverter.ToInt16(wav, 22);
        channels.Should().Be(1);

        // Sample rate: 44100
        var sampleRate = BitConverter.ToInt32(wav, 24);
        sampleRate.Should().Be(44100);

        // Byte rate: 44100 * 2 = 88200
        var byteRate = BitConverter.ToInt32(wav, 28);
        byteRate.Should().Be(88200);

        // Block align: 2
        var blockAlign = BitConverter.ToInt16(wav, 32);
        blockAlign.Should().Be(2);

        // Bits per sample: 16
        var bitsPerSample = BitConverter.ToInt16(wav, 34);
        bitsPerSample.Should().Be(16);

        // Data chunk
        Encoding.ASCII.GetString(wav, 36, 4).Should().Be("data");
        var dataSize = BitConverter.ToInt32(wav, 40);
        dataSize.Should().Be(wav.Length - 44);
    }

    [Fact]
    public void SynthesizeWav_VolumeScaling_ShouldAttenuateAmplitude()
    {
        var full = TactileAudioSynthesizer.SynthesizeWav(SoundPackProfile.Mechanical, SoundCueKind.CheckIn, volume: 1.0);
        var half = TactileAudioSynthesizer.SynthesizeWav(SoundPackProfile.Mechanical, SoundCueKind.CheckIn, volume: 0.5);

        // Đọc mẫu PCM
        var fullSamples = ReadSamples(full);
        var halfSamples = ReadSamples(half);

        fullSamples.Length.Should().Be(halfSamples.Length);

        // Tìm mẫu có biên độ lớn nhất
        var maxFull = fullSamples.Max(s => Math.Abs((int)s));
        var maxHalf = halfSamples.Max(s => Math.Abs((int)s));

        maxFull.Should().BeGreaterThan(0);
        maxHalf.Should().BeGreaterThan(0);
        maxHalf.Should().BeLessThan(maxFull);
        // Tỷ lệ gần 0.5
        ((double)maxHalf / maxFull).Should().BeApproximately(0.5, 0.05);
    }

    [Fact]
    public void SynthesizeWav_ZeroVolume_ShouldReturnSilentWav()
    {
        var silent = TactileAudioSynthesizer.SynthesizeWav(SoundPackProfile.Zen, SoundCueKind.CheckIn, volume: 0.0);
        silent.Should().NotBeNull();
        silent.Length.Should().BeGreaterThan(44);

        var samples = ReadSamples(silent);
        samples.All(s => s == 0).Should().BeTrue();
    }

    [Fact]
    public void SynthesizeWav_MechanicalThock_HasCrispTransientAndDeepBody()
    {
        var wav = TactileAudioSynthesizer.SynthesizeWav(SoundPackProfile.Mechanical, SoundCueKind.CheckIn, volume: 1.0);
        var samples = ReadSamples(wav);

        // 70ms at 44.1kHz ≈ 3087 samples
        samples.Length.Should().BeInRange(2800, 3500);

        // Mẫu không rỗng và có giá trị hợp lệ
        samples.Length.Should().BeGreaterThan(0);

        // Nửa đầu có năng lượng cao hơn nửa sau (suy giảm tự nhiên)
        var firstHalfEnergy = samples.Take(samples.Length / 2).Select(s => (long)s * s).Sum();
        var secondHalfEnergy = samples.Skip(samples.Length / 2).Select(s => (long)s * s).Sum();
        firstHalfEnergy.Should().BeGreaterThan(secondHalfEnergy);
    }

    [Fact]
    public void SynthesizeWav_CelebrateFanfares_HaveSubstantialCelebratoryLength()
    {
        var mech = TactileAudioSynthesizer.SynthesizeWav(SoundPackProfile.Mechanical, SoundCueKind.Celebrate, 1.0);
        var zen = TactileAudioSynthesizer.SynthesizeWav(SoundPackProfile.Zen, SoundCueKind.Celebrate, 1.0);
        var cyber = TactileAudioSynthesizer.SynthesizeWav(SoundPackProfile.Cyber, SoundCueKind.Celebrate, 1.0);

        ReadSamples(mech).Length.Should().BeGreaterThan(15000); // > 340ms
        ReadSamples(zen).Length.Should().BeGreaterThan(40000); // > 900ms
        ReadSamples(cyber).Length.Should().BeGreaterThan(20000); // > 450ms
    }

    [Fact]
    public void SynthesizeWav_DistinctProfiles_ProduceDistinctWaveforms()
    {
        var mech = TactileAudioSynthesizer.SynthesizeWav(SoundPackProfile.Mechanical, SoundCueKind.CheckIn, 1.0);
        var zen = TactileAudioSynthesizer.SynthesizeWav(SoundPackProfile.Zen, SoundCueKind.CheckIn, 1.0);
        var cyber = TactileAudioSynthesizer.SynthesizeWav(SoundPackProfile.Cyber, SoundCueKind.CheckIn, 1.0);

        var mechSamples = ReadSamples(mech);
        var zenSamples = ReadSamples(zen);
        var cyberSamples = ReadSamples(cyber);

        // Zen kéo dài hơn đáng kể so với Mechanical và Cyber (ngân chuông xoay 320ms vs 70-80ms)
        zenSamples.Length.Should().BeGreaterThan(mechSamples.Length * 3);

        // Khác nhau về nội dung mẫu âm
        mech.SequenceEqual(zen).Should().BeFalse();
        mech.SequenceEqual(cyber).Should().BeFalse();
        zen.SequenceEqual(cyber).Should().BeFalse();
    }

    [Fact]
    public void SynthesizeWav_VolumeClamping_HandlesEdgeCases()
    {
        var neg = TactileAudioSynthesizer.SynthesizeWav(SoundPackProfile.Mechanical, SoundCueKind.CheckIn, -0.5);
        var silentSamples = ReadSamples(neg);
        silentSamples.All(s => s == 0).Should().BeTrue();

        var over = TactileAudioSynthesizer.SynthesizeWav(SoundPackProfile.Mechanical, SoundCueKind.CheckIn, 2.5);
        var overSamples = ReadSamples(over);
        var normal = TactileAudioSynthesizer.SynthesizeWav(SoundPackProfile.Mechanical, SoundCueKind.CheckIn, 1.0);
        var normalSamples = ReadSamples(normal);

        // Clamped at 1.0 nên mẫu giống nhau
        overSamples.SequenceEqual(normalSamples).Should().BeTrue();
    }

    [Fact]
    public void SynthesizeWav_Pop_HasSnappyFastDecay()
    {
        var pop = TactileAudioSynthesizer.SynthesizeWav(SoundPackProfile.Mechanical, SoundCueKind.Pop, 1.0);
        var samples = ReadSamples(pop);

        // 50ms at 44.1kHz ≈ 2205 samples
        samples.Length.Should().BeInRange(2000, 2500);

        // Nửa sau giảm biên độ đáng kể so với nửa đầu (giảm ít nhất 3 lần)
        var peakFirst = samples.Take(500).Max(s => Math.Abs((int)s));
        var peakLast = samples.Skip(1500).Max(s => Math.Abs((int)s));
        peakFirst.Should().BeGreaterThan(peakLast * 3);
    }

    private static short[] ReadSamples(byte[] wav)
    {
        var sampleCount = (wav.Length - 44) / 2;
        var samples = new short[sampleCount];
        for (var i = 0; i < sampleCount; i++)
        {
            samples[i] = BitConverter.ToInt16(wav, 44 + i * 2);
        }
        return samples;
    }
}
