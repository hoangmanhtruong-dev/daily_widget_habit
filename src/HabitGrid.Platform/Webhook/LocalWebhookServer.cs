using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace HabitGrid.Platform.Webhook;

/// <summary>Summary of an active habit exposed by <see cref="LocalWebhookServer"/>.</summary>
public sealed record WebhookHabitSummary(string Id, string Name, bool DoneToday);

/// <summary>Outcome status returned by <see cref="IWebhookHabitBridge.CheckInAsync"/>.</summary>
public enum WebhookCheckInStatus
{
    Success = 0,
    Unauthorized = 1,
    FreeLimitExceeded = 2,
    NotFound = 3,
    BadRequest = 4
}

/// <summary>Result returned from a webhook check-in dispatch.</summary>
public sealed record WebhookCheckInResult(
    WebhookCheckInStatus Status,
    string? HabitId = null,
    string? Name = null,
    bool DoneToday = false,
    string? ErrorMessage = null)
{
    public static WebhookCheckInResult Ok(string habitId, string name, bool doneToday = true) =>
        new(WebhookCheckInStatus.Success, habitId, name, doneToday);

    public static WebhookCheckInResult Unauthorized(string message = "Unauthorized.") =>
        new(WebhookCheckInStatus.Unauthorized, ErrorMessage: message);

    public static WebhookCheckInResult FreeLimitExceeded(string message = "HabitGrid Pro is required to trigger more than 1 pinned habit via webhook.") =>
        new(WebhookCheckInStatus.FreeLimitExceeded, ErrorMessage: message);

    public static WebhookCheckInResult NotFound(string message = "Habit not found.") =>
        new(WebhookCheckInStatus.NotFound, ErrorMessage: message);

    public static WebhookCheckInResult BadRequest(string message = "Invalid check-in request.") =>
        new(WebhookCheckInStatus.BadRequest, ErrorMessage: message);
}

/// <summary>
/// Bridge implemented by the app host (WinUI + SQLite) to serve habits and perform UI-dispatched check-ins
/// for <see cref="LocalWebhookServer"/>.
/// </summary>
public interface IWebhookHabitBridge
{
    Task<IReadOnlyList<WebhookHabitSummary>> GetActiveHabitsAsync(CancellationToken ct = default);
    Task<WebhookCheckInResult> CheckInAsync(string habitIdOrName, string token, CancellationToken ct = default);
}

/// <summary>
/// Localhost-only (<see cref="IPAddress.Loopback"/>) HTTP webhook listener for Stream Deck, Raycast,
/// AutoHotkey, and terminal curl triggers. Uses <see cref="TcpListener"/> so no Windows URL ACLs or admin rights are required.
/// </summary>
public sealed class LocalWebhookServer : IDisposable, IAsyncDisposable
{
    public const int DefaultPort = 47890;

    private const int MaxHeaderBytes = 16 * 1024;
    private const int MaxBodyBytes = 64 * 1024;
    private static readonly TimeSpan ConnectionTimeout = TimeSpan.FromSeconds(5);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly IWebhookHabitBridge _bridge;
    private readonly object _lifecycleGate = new();

    private string _authToken;
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _acceptLoopTask;
    private bool _disposed;

    public LocalWebhookServer(IWebhookHabitBridge bridge, string authToken, int port = DefaultPort)
    {
        _bridge = bridge ?? throw new ArgumentNullException(nameof(bridge));
        ArgumentException.ThrowIfNullOrWhiteSpace(authToken);
        if (port is < 0 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port), port, "Port must be between 0 and 65535.");
        }

        _authToken = authToken.Trim();
        Port = port;
    }

    public int Port { get; }

    public int ActualPort { get; private set; }

    public bool IsRunning => _listener is not null && _cts is { IsCancellationRequested: false };

    /// <summary>Rotates the active Bearer token without restarting the listener.</summary>
    public void UpdateToken(string authToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(authToken);
        Volatile.Write(ref _authToken, authToken.Trim());
    }

    /// <summary>Starts listening synchronously on <see cref="IPAddress.Loopback"/> and sets <see cref="ActualPort"/>.</summary>
    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        lock (_lifecycleGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_listener is not null)
            {
                return;
            }

            var listener = new TcpListener(IPAddress.Loopback, Port);
            listener.Start();

            ActualPort = ((IPEndPoint)listener.LocalEndpoint).Port;
            var cts = new CancellationTokenSource();

            _listener = listener;
            _cts = cts;
            _acceptLoopTask = Task.Run(() => AcceptLoopAsync(listener, cts.Token), CancellationToken.None);
        }
    }

    /// <summary>Stops the loopback listener and waits briefly for active connections to drain.</summary>
    public async Task StopAsync()
    {
        TcpListener? listener;
        CancellationTokenSource? cts;
        Task? acceptTask;

        lock (_lifecycleGate)
        {
            listener = _listener;
            cts = _cts;
            acceptTask = _acceptLoopTask;

            _listener = null;
            _cts = null;
            _acceptLoopTask = null;
        }

        if (cts is not null)
        {
            try { await cts.CancelAsync().ConfigureAwait(false); } catch { /* ignored */ }
        }

        if (listener is not null)
        {
            try { listener.Stop(); } catch { /* ignored */ }
        }

        if (acceptTask is not null)
        {
            try
            {
                await acceptTask.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            catch
            {
                // Ignore shutdown timeouts or cancellations.
            }
        }

        cts?.Dispose();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopAsync().GetAwaiter().GetResult();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await StopAsync().ConfigureAwait(false);
    }

    private async Task AcceptLoopAsync(TcpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException)
            {
                if (ct.IsCancellationRequested)
                {
                    break;
                }

                continue;
            }

            _ = Task.Run(() => HandleClientAsync(client, ct), CancellationToken.None);
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken serverCt)
    {
        using (client)
        {
            using var connCts = CancellationTokenSource.CreateLinkedTokenSource(serverCt);
            connCts.CancelAfter(ConnectionTimeout);
            var ct = connCts.Token;

            try
            {
                using var stream = client.GetStream();
                var request = await ReadHttpRequestAsync(stream, ct).ConfigureAwait(false);
                if (request is null)
                {
                    await WriteJsonResponseAsync(stream, 400, "Bad Request", new { ok = false, error = "Malformed HTTP request." }, ct).ConfigureAwait(false);
                    return;
                }

                await DispatchAsync(stream, request, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Connection timed out or server stopped.
            }
            catch (IOException)
            {
                // Client disconnected early.
            }
            catch (SocketException)
            {
                // Socket reset.
            }
            catch (Exception)
            {
                // Keep listener alive on unexpected handler failure.
            }
        }
    }

    private async Task DispatchAsync(NetworkStream stream, ParsedHttpRequest request, CancellationToken ct)
    {
        var method = request.Method.ToUpperInvariant();
        var path = NormalizePath(request.Path);

        if (string.Equals(path, "/health", StringComparison.OrdinalIgnoreCase))
        {
            if (method != "GET")
            {
                await WriteJsonResponseAsync(stream, 405, "Method Not Allowed", new { ok = false, error = "Method not allowed." }, ct).ConfigureAwait(false);
                return;
            }

            await WriteJsonResponseAsync(stream, 200, "OK", new { ok = true, app = "HabitGrid" }, ct).ConfigureAwait(false);
            return;
        }

        // All routes except /health require a valid token.
        var expectedToken = Volatile.Read(ref _authToken);
        var providedToken = ExtractToken(request);
        if (!FixedTimeTokenEquals(expectedToken, providedToken))
        {
            await WriteJsonResponseAsync(
                stream,
                401,
                "Unauthorized",
                new { ok = false, error = "Unauthorized. Provide a valid Bearer token or ?token= parameter." },
                ct,
                extraHeaders: "WWW-Authenticate: Bearer realm=\"HabitGrid\"\r\n").ConfigureAwait(false);
            return;
        }

        if (string.Equals(path, "/habits", StringComparison.OrdinalIgnoreCase))
        {
            if (method != "GET")
            {
                await WriteJsonResponseAsync(stream, 405, "Method Not Allowed", new { ok = false, error = "Method not allowed." }, ct).ConfigureAwait(false);
                return;
            }

            var habits = await _bridge.GetActiveHabitsAsync(ct).ConfigureAwait(false);
            await WriteJsonResponseAsync(stream, 200, "OK", habits, ct).ConfigureAwait(false);
            return;
        }

        if (IsCheckInRoute(path, out var pathHabitId))
        {
            if (method != "POST")
            {
                await WriteJsonResponseAsync(stream, 405, "Method Not Allowed", new { ok = false, error = "Method not allowed. Use POST." }, ct).ConfigureAwait(false);
                return;
            }

            var target = !string.IsNullOrWhiteSpace(pathHabitId)
                ? pathHabitId
                : GetQueryParam(request.QueryParams, "name")
                  ?? GetQueryParam(request.QueryParams, "habitId")
                  ?? GetQueryParam(request.QueryParams, "id");

            if (string.IsNullOrWhiteSpace(target))
            {
                await WriteJsonResponseAsync(stream, 400, "Bad Request", new { ok = false, error = "Missing habitId path segment or ?name= parameter." }, ct).ConfigureAwait(false);
                return;
            }

            var result = await _bridge.CheckInAsync(target.Trim(), providedToken!, ct).ConfigureAwait(false);
            await WriteCheckInResultAsync(stream, result, ct).ConfigureAwait(false);
            return;
        }

        await WriteJsonResponseAsync(stream, 404, "Not Found", new { ok = false, error = "Endpoint not found." }, ct).ConfigureAwait(false);
    }

    private static async Task WriteCheckInResultAsync(NetworkStream stream, WebhookCheckInResult result, CancellationToken ct)
    {
        switch (result.Status)
        {
            case WebhookCheckInStatus.Success:
                await WriteJsonResponseAsync(
                    stream,
                    200,
                    "OK",
                    new
                    {
                        ok = true,
                        habitId = result.HabitId,
                        name = result.Name,
                        doneToday = result.DoneToday
                    },
                    ct).ConfigureAwait(false);
                break;

            case WebhookCheckInStatus.Unauthorized:
                await WriteJsonResponseAsync(
                    stream,
                    401,
                    "Unauthorized",
                    new { ok = false, error = result.ErrorMessage ?? "Unauthorized." },
                    ct,
                    extraHeaders: "WWW-Authenticate: Bearer realm=\"HabitGrid\"\r\n").ConfigureAwait(false);
                break;

            case WebhookCheckInStatus.FreeLimitExceeded:
                await WriteJsonResponseAsync(
                    stream,
                    403,
                    "Forbidden",
                    new { ok = false, error = result.ErrorMessage ?? "HabitGrid Pro required for multiple habits." },
                    ct).ConfigureAwait(false);
                break;

            case WebhookCheckInStatus.NotFound:
                await WriteJsonResponseAsync(
                    stream,
                    404,
                    "Not Found",
                    new { ok = false, error = result.ErrorMessage ?? "Habit not found." },
                    ct).ConfigureAwait(false);
                break;

            default:
                await WriteJsonResponseAsync(
                    stream,
                    400,
                    "Bad Request",
                    new { ok = false, error = result.ErrorMessage ?? "Invalid check-in request." },
                    ct).ConfigureAwait(false);
                break;
        }
    }

    private static bool IsCheckInRoute(string normalizedPath, out string? habitIdSegment)
    {
        habitIdSegment = null;
        if (string.Equals(normalizedPath, "/checkin", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        const string prefix = "/checkin/";
        if (normalizedPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            var rawSegment = normalizedPath[prefix.Length..];
            if (!rawSegment.Contains('/', StringComparison.Ordinal))
            {
                habitIdSegment = Uri.UnescapeDataString(rawSegment);
                return true;
            }
        }

        return false;
    }

    private static string NormalizePath(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return "/";
        }

        return path.Length > 1 ? path.TrimEnd('/') : path;
    }

    private static string? ExtractToken(ParsedHttpRequest request)
    {
        if (request.Headers.TryGetValue("Authorization", out var authHeader))
        {
            const string bearerPrefix = "Bearer ";
            if (authHeader.StartsWith(bearerPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return authHeader[bearerPrefix.Length..].Trim();
            }

            // Explicit non-Bearer Authorization header should not fall back to query token.
            return null;
        }

        return GetQueryParam(request.QueryParams, "token");
    }

    private static string? GetQueryParam(IReadOnlyDictionary<string, string> queryParams, string key) =>
        queryParams.TryGetValue(key, out var value) ? value : null;

    private static bool FixedTimeTokenEquals(string? expected, string? provided)
    {
        if (string.IsNullOrWhiteSpace(expected) || string.IsNullOrWhiteSpace(provided))
        {
            return false;
        }

        var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(expected));
        var providedHash = SHA256.HashData(Encoding.UTF8.GetBytes(provided));
        return CryptographicOperations.FixedTimeEquals(expectedHash, providedHash);
    }

    private static async Task<ParsedHttpRequest?> ReadHttpRequestAsync(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[4096];
        using var headerMs = new MemoryStream();
        int headerEndOffset = -1;
        int delimiterLength = 0;

        while (headerMs.Length < MaxHeaderBytes)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, MaxHeaderBytes - (int)headerMs.Length)), ct)
                .ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            headerMs.Write(buffer, 0, read);
            headerEndOffset = FindHeaderTerminator(headerMs.GetBuffer(), (int)headerMs.Length, out delimiterLength);
            if (headerEndOffset >= 0)
            {
                break;
            }
        }

        if (headerEndOffset < 0)
        {
            return null;
        }

        var allBytes = headerMs.GetBuffer();
        var headerText = Encoding.ASCII.GetString(allBytes, 0, headerEndOffset);
        var lines = headerText.Split(["\r\n", "\n"], StringSplitOptions.None);
        if (lines.Length == 0 || string.IsNullOrWhiteSpace(lines[0]))
        {
            return null;
        }

        var requestLineParts = lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (requestLineParts.Length < 2)
        {
            return null;
        }

        var method = requestLineParts[0].Trim();
        var target = requestLineParts[1].Trim();

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i < lines.Length; i++)
        {
            var line = lines[i];
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var colon = line.IndexOf(':');
            if (colon <= 0)
            {
                continue;
            }

            var name = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim();
            headers[name] = value;
        }

        if (headers.TryGetValue("Content-Length", out var contentLengthRaw) &&
            int.TryParse(contentLengthRaw, out var contentLength) &&
            contentLength > 0)
        {
            if (contentLength > MaxBodyBytes)
            {
                return null;
            }

            var alreadyReadBody = (int)headerMs.Length - (headerEndOffset + delimiterLength);
            var remaining = contentLength - alreadyReadBody;
            while (remaining > 0)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, remaining)), ct).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                remaining -= read;
            }
        }

        SplitPathAndQuery(target, out var path, out var queryParams);
        return new ParsedHttpRequest(method, path, queryParams, headers);
    }

    private static int FindHeaderTerminator(byte[] buffer, int length, out int delimiterLength)
    {
        var span = buffer.AsSpan(0, length);
        for (int i = 0; i <= span.Length - 4; i++)
        {
            if (span[i] == '\r' && span[i + 1] == '\n' && span[i + 2] == '\r' && span[i + 3] == '\n')
            {
                delimiterLength = 4;
                return i;
            }
        }

        for (int i = 0; i <= span.Length - 2; i++)
        {
            if (span[i] == '\n' && span[i + 1] == '\n')
            {
                delimiterLength = 2;
                return i;
            }
        }

        delimiterLength = 0;
        return -1;
    }

    private static void SplitPathAndQuery(
        string requestTarget,
        out string path,
        out Dictionary<string, string> queryParams)
    {
        queryParams = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var cleaned = requestTarget;
        if (Uri.TryCreate(requestTarget, UriKind.Absolute, out var absUri))
        {
            cleaned = absUri.PathAndQuery;
        }

        var qIdx = cleaned.IndexOf('?');
        if (qIdx < 0)
        {
            path = cleaned;
            return;
        }

        path = cleaned[..qIdx];
        var query = cleaned[(qIdx + 1)..];
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eqIdx = pair.IndexOf('=');
            if (eqIdx < 0)
            {
                var k = DecodeQueryComponent(pair);
                if (!string.IsNullOrEmpty(k))
                {
                    queryParams[k] = string.Empty;
                }
                continue;
            }

            var key = DecodeQueryComponent(pair[..eqIdx]);
            var val = DecodeQueryComponent(pair[(eqIdx + 1)..]);
            if (!string.IsNullOrEmpty(key))
            {
                queryParams[key] = val;
            }
        }
    }

    private static string DecodeQueryComponent(string raw) =>
        Uri.UnescapeDataString(raw.Replace('+', ' '));

    private static async Task WriteJsonResponseAsync(
        NetworkStream stream,
        int statusCode,
        string reasonPhrase,
        object payload,
        CancellationToken ct,
        string? extraHeaders = null)
    {
        var jsonBytes = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions);
        var headerBuilder = new StringBuilder()
            .Append("HTTP/1.1 ").Append(statusCode).Append(' ').Append(reasonPhrase).Append("\r\n")
            .Append("Content-Type: application/json; charset=utf-8\r\n")
            .Append("Content-Length: ").Append(jsonBytes.Length).Append("\r\n")
            .Append("Connection: close\r\n")
            .Append("Cache-Control: no-store\r\n")
            .Append("X-Content-Type-Options: nosniff\r\n");

        if (!string.IsNullOrEmpty(extraHeaders))
        {
            headerBuilder.Append(extraHeaders);
        }

        headerBuilder.Append("\r\n");
        var headerBytes = Encoding.ASCII.GetBytes(headerBuilder.ToString());

        await stream.WriteAsync(headerBytes, ct).ConfigureAwait(false);
        await stream.WriteAsync(jsonBytes, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    private sealed record ParsedHttpRequest(
        string Method,
        string Path,
        IReadOnlyDictionary<string, string> QueryParams,
        IReadOnlyDictionary<string, string> Headers);
}

/// <summary>Generates CSPRNG webhook tokens and ready-to-paste curl / Stream Deck snippets.</summary>
public static class WebhookSnippetGenerator
{
    /// <summary>Generates a 32-character CSPRNG lowercase hex token (128 bits of entropy).</summary>
    public static string GenerateToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(16);
        return Convert.ToHexStringLower(bytes);
    }

    /// <summary>Builds a ready-to-paste curl POST snippet for checking in a habit via localhost webhook.</summary>
    public static string BuildCurlSnippet(int port, string token, Guid? habitId = null)
    {
        ValidatePortAndToken(port, token);

        var trimmedToken = token.Trim();
        var endpoint = habitId.HasValue
            ? $"http://127.0.0.1:{port}/checkin/{habitId.Value:D}"
            : $"http://127.0.0.1:{port}/checkin?name=Deep%20Work";

        return $"curl -X POST \"{endpoint}\" -H \"Authorization: Bearer {trimmedToken}\"";
    }

    /// <summary>Builds a single-URL webhook endpoint with query token for Stream Deck or Raycast HTTP triggers.</summary>
    public static string BuildStreamDeckUrl(int port, string token, Guid? habitId = null, string? habitName = null)
    {
        ValidatePortAndToken(port, token);

        var escapedToken = Uri.EscapeDataString(token.Trim());
        if (habitId.HasValue)
        {
            return $"http://127.0.0.1:{port}/checkin/{habitId.Value:D}?token={escapedToken}";
        }

        var name = string.IsNullOrWhiteSpace(habitName) ? "Deep Work" : habitName.Trim();
        return $"http://127.0.0.1:{port}/checkin?name={Uri.EscapeDataString(name)}&token={escapedToken}";
    }

    private static void ValidatePortAndToken(int port, string token)
    {
        if (port is < 1 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port), port, "Port must be between 1 and 65535.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(token);
    }
}
