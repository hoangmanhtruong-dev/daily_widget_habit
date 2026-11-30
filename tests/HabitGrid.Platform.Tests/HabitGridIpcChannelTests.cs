using System.Diagnostics;
using FluentAssertions;
using HabitGrid.Platform.Ipc;

namespace HabitGrid.Platform.Tests;

public sealed class HabitGridIpcChannelTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hg-ipc-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void ComputePipeName_IsDeterministicAndNormalized()
    {
        var a = HabitGridIpcChannel.ComputePipeName(_dir);
        var b = HabitGridIpcChannel.ComputePipeName(_dir + Path.DirectorySeparatorChar);

        a.Should().Be(b);
        a.Should().StartWith("HabitGrid.Ipc.");
        a.Length.Should().Be("HabitGrid.Ipc.".Length + 12);
    }

    [Fact]
    public async Task SendAsync_WithoutListener_ReturnsFalseAndDoesNotThrow()
    {
        await using var client = new HabitGridIpcChannel(_dir);
        var ok = await client.SendAsync(IpcMessageKinds.DataChanged, "habit:1", TimeSpan.FromMilliseconds(50));

        ok.Should().BeFalse();
    }

    [Fact]
    public async Task ListenerAndSender_RoundTripsTypedMessageFast()
    {
        await using var server = new HabitGridIpcChannel(_dir);
        var tcs = new TaskCompletionSource<IpcMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        server.MessageReceived += (_, msg) => tcs.TrySetResult(msg);
        server.StartListening();

        // Give the accept loop a moment to open the pipe.
        await Task.Delay(30);

        await using var client = new HabitGridIpcChannel(_dir);
        var sw = Stopwatch.StartNew();
        var sent = await client.SendAsync(IpcMessageKinds.FocusSync, "{\"running\":true}", TimeSpan.FromSeconds(1));
        var received = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(2));
        sw.Stop();

        sent.Should().BeTrue();
        received.Kind.Should().Be(IpcMessageKinds.FocusSync);
        received.Payload.Should().Be("{\"running\":true}");
        sw.ElapsedMilliseconds.Should().BeLessThan(1000);
    }

    [Fact]
    public async Task Listener_HandlesMultipleBurstMessages_AndRecoversAfterRestart()
    {
        var received = new List<IpcMessage>();
        var allFirstBatch = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        await using (var server1 = new HabitGridIpcChannel(_dir))
        {
            server1.MessageReceived += (_, msg) =>
            {
                lock (received)
                {
                    received.Add(msg);
                    if (received.Count == 3)
                    {
                        allFirstBatch.TrySetResult();
                    }
                }
            };
            server1.StartListening();
            await Task.Delay(30);

            await using var client = new HabitGridIpcChannel(_dir);
            (await client.SendAsync(IpcMessageKinds.DataChanged, "1")).Should().BeTrue();
            (await client.SendAsync(IpcMessageKinds.DayStartChanged, "4")).Should().BeTrue();
            (await client.SendAsync(IpcMessageKinds.DiscreetChanged, "true")).Should().BeTrue();

            await allFirstBatch.Task.WaitAsync(TimeSpan.FromSeconds(2));
        }

        received.Select(m => m.Kind).Should().BeEquivalentTo(
            [IpcMessageKinds.DataChanged, IpcMessageKinds.DayStartChanged, IpcMessageKinds.DiscreetChanged]);

        // Start a fresh listener on the same pipe after the first one disposed.
        var restarted = new TaskCompletionSource<IpcMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server2 = new HabitGridIpcChannel(_dir);
        server2.MessageReceived += (_, msg) => restarted.TrySetResult(msg);
        server2.StartListening();
        await Task.Delay(30);

        await using var client2 = new HabitGridIpcChannel(_dir);
        (await client2.SendAsync(IpcMessageKinds.ShutdownForErase)).Should().BeTrue();
        var msg2 = await restarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        msg2.Kind.Should().Be(IpcMessageKinds.ShutdownForErase);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }
}
