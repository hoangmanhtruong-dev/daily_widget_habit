using FluentAssertions;
using HabitGrid.Core.Domain.Focus;
using Xunit;

namespace HabitGrid.Core.Tests.V6;

public class FlowmodoroAndBinauralTests
{
    private static readonly DateTime T0 = new(2026, 11, 29, 9, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(60, 180)]     // 1 min -> clamped to 3 min (180s)
    [InlineData(600, 180)]    // 10 min -> 120s -> clamped to 180s
    [InlineData(1500, 300)]   // 25 min -> 5 min (300s)
    [InlineData(3000, 600)]   // 50 min -> 10 min (600s)
    [InlineData(9000, 1800)]  // 150 min -> 30 min (1800s)
    [InlineData(18000, 1800)] // 300 min -> clamped to 30 min (1800s)
    public void RecommendedFlowBreakSeconds_ClampsBetween3And30Minutes(int elapsedSeconds, int expectedBreakSeconds) =>
        FocusTimer.RecommendedFlowBreakSeconds(elapsedSeconds).Should().Be(expectedBreakSeconds);

    [Fact]
    public void Flowmodoro_CountsUp_ThenEntersDynamicBreak_AndReturnsToIdle()
    {
        var habitId = Guid.NewGuid();
        var timer = new FocusTimer(FocusMode.Flowmodoro, TimeSpan.Zero, TimeSpan.Zero, habitId);

        timer.Start(T0);
        timer.Tick(T0.AddMinutes(50)).Should().BeNull("Flowmodoro never auto-stops work phase");
        timer.Remaining(T0.AddMinutes(50)).Should().BeNull("open-ended count-up has no remaining time");
        timer.Elapsed(T0.AddMinutes(50)).Should().Be(TimeSpan.FromMinutes(50));

        var result = timer.CompleteFlowWork(T0.AddMinutes(50));
        result.Should().NotBeNull();
        result!.Minutes.Should().Be(50);
        result.Mode.Should().Be(FocusMode.Flowmodoro);
        result.Completed.Should().BeTrue();
        result.HabitId.Should().Be(habitId);

        timer.Phase.Should().Be(FocusPhase.Break);
        timer.Remaining(T0.AddMinutes(50)).Should().Be(TimeSpan.FromMinutes(10));

        timer.Tick(T0.AddMinutes(55)).Should().BeNull();
        timer.Phase.Should().Be(FocusPhase.Break);

        timer.Tick(T0.AddMinutes(60).AddSeconds(1)).Should().BeNull();
        timer.Phase.Should().Be(FocusPhase.Idle);
    }

    [Theory]
    [InlineData(AmbientKind.CafeMurmur)]
    [InlineData(AmbientKind.NightCrickets)]
    [InlineData(AmbientKind.BinauralAlpha)]
    [InlineData(AmbientKind.BinauralBeta)]
    [InlineData(AmbientKind.BinauralTheta)]
    [InlineData(AmbientKind.BinauralGamma)]
    public void Generate_SupportsAllNewV6AmbientKinds_WithoutClipping(AmbientKind kind)
    {
        var samples = AmbientSynth.Generate(kind, seconds: 2);

        samples.Should().HaveCount(2 * AmbientSynth.SampleRate);
        samples.Max(s => Math.Abs((int)s)).Should().BeLessThan(short.MaxValue);
        samples.Count(s => s != 0).Should().BeGreaterThan(samples.Length / 2);
    }

    [Theory]
    [InlineData(AmbientKind.BinauralAlpha, 10.0)]
    [InlineData(AmbientKind.BinauralBeta, 18.0)]
    [InlineData(AmbientKind.BinauralTheta, 6.0)]
    [InlineData(AmbientKind.BinauralGamma, 40.0)]
    public void GenerateStereo_Binaural_HasExactCarrierOnLeft_AndCarrierPlusBeatOnRight(AmbientKind kind, double expectedBeatHz)
    {
        AmbientSynth.IsBinaural(kind).Should().BeTrue();
        AmbientSynth.IsPro(kind).Should().BeTrue();
        AmbientSynth.BeatFrequencyHz(kind).Should().Be(expectedBeatHz);

        const int seconds = 2;
        var stereo = AmbientSynth.GenerateStereo(kind, seconds: seconds);
        stereo.Should().HaveCount(seconds * AmbientSynth.SampleRate * 2);

        // Estimate frequency of Left and Right channels via zero-crossings (2 crossings per cycle).
        int leftCrossings = 0;
        int rightCrossings = 0;
        for (var frame = 1; frame < seconds * AmbientSynth.SampleRate; frame++)
        {
            var prevL = stereo[(frame - 1) * 2];
            var currL = stereo[frame * 2];
            if ((prevL < 0 && currL >= 0) || (prevL >= 0 && currL < 0))
            {
                leftCrossings++;
            }

            var prevR = stereo[((frame - 1) * 2) + 1];
            var currR = stereo[(frame * 2) + 1];
            if ((prevR < 0 && currR >= 0) || (prevR >= 0 && currR < 0))
            {
                rightCrossings++;
            }
        }

        var leftHz = leftCrossings / (2.0 * seconds);
        var rightHz = rightCrossings / (2.0 * seconds);

        leftHz.Should().BeApproximately(AmbientSynth.BinauralCarrierHz, 1.0);
        rightHz.Should().BeApproximately(AmbientSynth.BinauralCarrierHz + expectedBeatHz, 1.0);
    }

    [Fact]
    public void ToStereoWav_WritesValidTwoChannelPcmHeader()
    {
        var stereo = AmbientSynth.GenerateStereo(AmbientKind.BinauralAlpha, seconds: 1);
        var wav = AmbientSynth.ToStereoWav(stereo);

        var expectedDataBytes = stereo.Length * 2;
        wav.Should().HaveCount(44 + expectedDataBytes);
        System.Text.Encoding.ASCII.GetString(wav, 0, 4).Should().Be("RIFF");
        System.Text.Encoding.ASCII.GetString(wav, 8, 4).Should().Be("WAVE");
        BitConverter.ToInt16(wav, 22).Should().Be(2, "2 stereo channels");
        BitConverter.ToInt32(wav, 24).Should().Be(AmbientSynth.SampleRate);
        BitConverter.ToInt32(wav, 28).Should().Be(AmbientSynth.SampleRate * 4, "byte rate = SampleRate * 2ch * 2bytes");
        BitConverter.ToInt16(wav, 32).Should().Be(4, "block align = 4 bytes");
        BitConverter.ToInt16(wav, 34).Should().Be(16, "16-bit PCM");
        BitConverter.ToInt32(wav, 40).Should().Be(expectedDataBytes);
    }
}
