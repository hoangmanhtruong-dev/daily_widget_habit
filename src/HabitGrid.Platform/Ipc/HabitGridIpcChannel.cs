using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace HabitGrid.Platform.Ipc;

/// <summary>Các loại thông điệp IPC chuẩn giữa HabitGrid.WinUI và HabitGrid.WidgetHost.</summary>
public static class IpcMessageKinds
{
    public const string DataChanged = "DataChanged";
    public const string FocusSync = "FocusSync";
    public const string ThemeOrLanguageChanged = "ThemeOrLanguageChanged";
    public const string DayStartChanged = "DayStartChanged";
    public const string DiscreetChanged = "DiscreetChanged";
    public const string ReminderToast = "ReminderToast";
    public const string ShutdownForErase = "ShutdownForErase";
}

/// <summary>Dữ liệu thông báo góc dưới-phải đồng bộ giao diện Graphite Teal qua IPC.</summary>
public sealed record ReminderToastPayload(
    string Title,
    string Body,
    string? ActionIdsCsv = null,
    string? Day = null,
    string? Kind = null,
    bool CanPlusOne = false,
    bool CanSkip = false,
    bool IsStreakRescue = false);

/// <summary>Gói tin JSON truyền qua Local Named Pipe IPC.</summary>
public sealed record IpcMessage(string Kind, string? Payload, DateTime SentAtUtc);

/// <summary>
/// Kênh IPC Local Named Pipe bất đồng bộ giữa App chính và WidgetHost.
/// Chỉ cho phép đúng <see cref="WindowsIdentity.GetCurrent()"/> (CurrentUser SID) kết nối.
/// </summary>
public sealed class HabitGridIpcChannel : IDisposable, IAsyncDisposable
{
    public const int MaxMessageBytes = 64 * 1024;
    public static readonly TimeSpan DefaultSendTimeout = TimeSpan.FromMilliseconds(250);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly object _gate = new();
    private CancellationTokenSource? _listenerCts;
    private Task? _listenerTask;
    private bool _disposed;

    public HabitGridIpcChannel(string dataDir)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDir);
        PipeName = ComputePipeName(dataDir);
    }

    public string PipeName { get; }

    public bool IsListening => _listenerTask is { IsCompleted: false };

    public event EventHandler<IpcMessage>? MessageReceived;

    /// <summary>Tính tên Named Pipe ổn định <c>HabitGrid.Ipc.&lt;sha256_12_of_dataDir&gt;</c>.</summary>
    public static string ComputePipeName(string dataDir)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDir);
        var normalized = Path.GetFullPath(dataDir).TrimEnd('\\', '/').ToLowerInvariant();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        var hex12 = Convert.ToHexString(hash).ToLowerInvariant()[..12];
        return $"HabitGrid.Ipc.{hex12}";
    }

    /// <summary>Bắt đầu lắng nghe kết nối đến trên Named Pipe (an toàn khi gọi lại).</summary>
    public void StartListening(Action<IpcMessage>? onMessage = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (onMessage is not null)
        {
            MessageReceived += (_, msg) => onMessage(msg);
        }

        lock (_gate)
        {
            if (_listenerCts is not null)
            {
                return;
            }

            _listenerCts = new CancellationTokenSource();
            var ct = _listenerCts.Token;
            _listenerTask = Task.Run(() => AcceptLoopAsync(ct), CancellationToken.None);
        }
    }

    /// <summary>Gửi thông điệp dạng fire-and-forget tới peer đang lắng nghe; không bao giờ ném ngoại lệ khi peer tắt.</summary>
    public Task<bool> SendAsync(
        string kind,
        string? payload = null,
        TimeSpan? timeout = null,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        return SendAsync(new IpcMessage(kind, payload, DateTime.UtcNow), timeout, ct);
    }

    /// <summary>Gửi <see cref="IpcMessage"/> dạng JSON tới peer; trả về <c>false</c> nếu peer chưa chạy hoặc quá thời gian.</summary>
    public async Task<bool> SendAsync(
        IpcMessage message,
        TimeSpan? timeout = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (_disposed)
        {
            return false;
        }

        var effectiveTimeout = timeout ?? DefaultSendTimeout;
        var timeoutMs = Math.Clamp((int)effectiveTimeout.TotalMilliseconds, 10, 10_000);

        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(message, JsonOptions);
            if (bytes.Length > MaxMessageBytes)
            {
                return false;
            }

            await using var client = new NamedPipeClientStream(
                ".",
                PipeName,
                PipeDirection.Out,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            linkedCts.CancelAfter(timeoutMs);

            await client.ConnectAsync(timeoutMs, linkedCts.Token).ConfigureAwait(false);
            await client.WriteAsync(bytes, linkedCts.Token).ConfigureAwait(false);
            await client.FlushAsync(linkedCts.Token).ConfigureAwait(false);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        var security = CreateCurrentUserPipeSecurity();

        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream? server = null;
            try
            {
                server = NamedPipeServerStreamAcl.Create(
                    PipeName,
                    PipeDirection.In,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous,
                    inBufferSize: 4096,
                    outBufferSize: 0,
                    pipeSecurity: security);

                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);

                // Tách việc đọc sang task nền để vòng lặp tạo ngay pipe instance kế tiếp -> không lỡ gói tin burst.
                var connected = server;
                server = null;
                _ = Task.Run(() => HandleClientAsync(connected, ct), CancellationToken.None);
            }
            catch (OperationCanceledException)
            {
                server?.Dispose();
                break;
            }
            catch
            {
                server?.Dispose();
                try
                {
                    await Task.Delay(50, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    private async Task HandleClientAsync(NamedPipeServerStream server, CancellationToken ct)
    {
        await using (server)
        {
            try
            {
                using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                readCts.CancelAfter(TimeSpan.FromSeconds(2));

                using var ms = new MemoryStream();
                var buffer = new byte[4096];
                while (true)
                {
                    var read = await server.ReadAsync(buffer, readCts.Token).ConfigureAwait(false);
                    if (read == 0)
                    {
                        break;
                    }

                    if (ms.Length + read > MaxMessageBytes)
                    {
                        return;
                    }

                    ms.Write(buffer, 0, read);
                }

                if (ms.Length == 0)
                {
                    return;
                }

                var message = JsonSerializer.Deserialize<IpcMessage>(ms.GetBuffer().AsSpan(0, (int)ms.Length), JsonOptions);
                if (message is null || string.IsNullOrWhiteSpace(message.Kind))
                {
                    return;
                }

                var handler = MessageReceived;
                if (handler is not null)
                {
                    foreach (var d in handler.GetInvocationList())
                    {
                        try
                        {
                            ((EventHandler<IpcMessage>)d).Invoke(this, message);
                        }
                        catch
                        {
                            // Không để lỗi từ subscriber làm sập kênh lắng nghe IPC.
                        }
                    }
                }
            }
            catch
            {
                // Bỏ qua kết nối bị ngắt đột ngột hoặc payload lỗi định dạng.
            }
        }
    }

    private static PipeSecurity CreateCurrentUserPipeSecurity()
    {
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);

        using var identity = WindowsIdentity.GetCurrent();
        var userSid = identity.User
            ?? throw new InvalidOperationException("Unable to determine current Windows user SID for Named Pipe ACL.");

        security.AddAccessRule(new PipeAccessRule(
            userSid,
            PipeAccessRights.FullControl,
            AccessControlType.Allow));

        return security;
    }

    public void Dispose()
    {
        CancellationTokenSource? cts;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            cts = _listenerCts;
            _listenerCts = null;
        }

        if (cts is not null)
        {
            try { cts.Cancel(); } catch { /* ignored */ }
            cts.Dispose();
        }
    }

    public async ValueTask DisposeAsync()
    {
        Task? listener;
        lock (_gate)
        {
            listener = _listenerTask;
        }

        Dispose();

        if (listener is not null)
        {
            try
            {
                await listener.WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
            }
            catch
            {
                // ignored
            }
        }
    }
}
