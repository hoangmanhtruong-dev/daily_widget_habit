using System.Globalization;
using System.Net.Sockets;
using HabitGrid.Core.Domain;
using HabitGrid.Platform.Webhook;
using HabitGrid.Presentation.Services;

namespace HabitGrid.WinUI.Services;

/// <summary>
/// Manages the lifecycle of <see cref="LocalWebhookServer"/> inside the WinUI app host:
/// starts on loopback when <see cref="SettingKeys.LocalWebhookEnabled"/> is "1", rotates tokens,
/// and disposes cleanly on window close.
/// </summary>
public sealed class LocalWebhookService : IDisposable
{
    private readonly IWebhookHabitBridge _bridge;
    private readonly ISettingsStore _settings;
    private readonly IAppLogger _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private LocalWebhookServer? _server;
    private int _configuredPort = LocalWebhookServer.DefaultPort;
    private bool _disposed;

    public LocalWebhookService(IWebhookHabitBridge bridge, ISettingsStore settings, IAppLogger logger)
    {
        _bridge = bridge ?? throw new ArgumentNullException(nameof(bridge));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public bool IsRunning => _server?.IsRunning ?? false;

    public int Port => _server is { IsRunning: true, ActualPort: > 0 } ? _server.ActualPort : _configuredPort;

    public async Task<string> EnsureTokenAsync(CancellationToken ct = default)
    {
        var existing = await _settings.GetAsync(SettingKeys.LocalWebhookToken, ct);
        if (!string.IsNullOrWhiteSpace(existing))
        {
            return existing.Trim();
        }

        var generated = WebhookSnippetGenerator.GenerateToken();
        await _settings.SetAsync(SettingKeys.LocalWebhookToken, generated, ct);
        return generated;
    }

    public async Task<int> GetConfiguredPortAsync(CancellationToken ct = default)
    {
        var raw = await _settings.GetAsync(SettingKeys.LocalWebhookPort, ct);
        if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var port) && port is >= 1 and <= 65535)
        {
            _configuredPort = port;
            return port;
        }

        _configuredPort = LocalWebhookServer.DefaultPort;
        return _configuredPort;
    }

    public async Task StartIfEnabledAsync(CancellationToken ct = default)
    {
        if (await _settings.GetAsync(SettingKeys.LocalWebhookEnabled, ct) == "1")
        {
            await StartAsync(ct);
        }
        else
        {
            await GetConfiguredPortAsync(ct);
        }
    }

    public async Task<bool> StartAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_disposed)
            {
                return false;
            }

            if (_server is { IsRunning: true })
            {
                var currentToken = await EnsureTokenAsync(ct);
                _server.UpdateToken(currentToken);
                return true;
            }

            var token = await EnsureTokenAsync(ct);
            var port = await GetConfiguredPortAsync(ct);

            var server = new LocalWebhookServer(_bridge, token, port);
            try
            {
                server.Start();
            }
            catch (SocketException ex)
            {
                _logger.Error($"LocalWebhookServer failed to bind loopback port {port}", ex);
                server.Dispose();
                return false;
            }

            _server = server;
            _logger.Info($"LocalWebhookServer listening on http://127.0.0.1:{server.ActualPort}");
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task StopAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_server is { } server)
            {
                _server = null;
                await server.StopAsync();
                server.Dispose();
                _logger.Info("LocalWebhookServer stopped");
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> SetEnabledAsync(bool enabled, CancellationToken ct = default)
    {
        await _settings.SetAsync(SettingKeys.LocalWebhookEnabled, enabled ? "1" : "0", ct);
        if (enabled)
        {
            var started = await StartAsync(ct);
            if (!started)
            {
                await _settings.SetAsync(SettingKeys.LocalWebhookEnabled, "0", ct);
            }

            return started;
        }

        await StopAsync();
        return true;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_server is { } server)
        {
            _server = null;
            try
            {
                server.Dispose();
            }
            catch (Exception ex)
            {
                _logger.Error("LocalWebhookServer dispose failed", ex);
            }
        }

        _gate.Dispose();
    }
}
