using System.Diagnostics;
using System.Globalization;
using HabitGrid.Core.Domain;
using HabitGrid.Platform.Ipc;
using HabitGrid.Presentation.Services;

namespace HabitGrid.WinUI;

/// <summary>
/// Kênh giao tiếp 2 chiều giữa HabitGrid.WinUI và HabitGrid.WidgetHost qua Named Pipe IPC (<see cref="HabitGridIpcChannel"/>):
/// - Chiều gửi: <c>AppPaths.DataDir</c> → WidgetHost (<10ms).
/// - Chiều nhận: <c>AppPaths.DataDir + "|winui"</c> ← WidgetHost (tự làm mới WinUI khi check-in từ Desktop Widget).
/// </summary>
public static class HostLink
{
    private const string ProcessName = "HabitGrid.WidgetHost";
    private const string ExeName = ProcessName + ".exe";

    /// <summary>Khớp <c>Alias</c> trong AppxManifest.WinUI.xml.</summary>
    public const string PackagedAlias = "habitgrid-widgets.exe";

    private static readonly object Gate = new();
    private static HabitGridIpcChannel? _hostClient;
    private static HabitGridIpcChannel? _winUiServer;

    private static HabitGridIpcChannel GetHostClient()
    {
        lock (Gate)
        {
            return _hostClient ??= new HabitGridIpcChannel(AppPaths.DataDir);
        }
    }

    /// <summary>Bắt đầu lắng nghe thông điệp IPC từ WidgetHost trên pipe <c>DataDir|winui</c>.</summary>
    public static void StartListening(Action<IpcMessage> onMessage)
    {
        ArgumentNullException.ThrowIfNull(onMessage);

        lock (Gate)
        {
            _winUiServer?.Dispose();
            _winUiServer = new HabitGridIpcChannel(AppPaths.DataDir + "|winui");
            _winUiServer.StartListening(onMessage);
        }
    }

    public static void StopListening()
    {
        lock (Gate)
        {
            _winUiServer?.Dispose();
            _winUiServer = null;
            _hostClient?.Dispose();
            _hostClient = null;
        }
    }

    public static Task<bool> NotifyDataChangedAsync(string? payload = null) =>
        GetHostClient().SendAsync(IpcMessageKinds.DataChanged, payload);

    public static Task<bool> NotifyFocusSyncAsync(string? payload = null) =>
        GetHostClient().SendAsync(IpcMessageKinds.FocusSync, payload);

    public static Task<bool> NotifyThemeOrLanguageChangedAsync(string? payload = null) =>
        GetHostClient().SendAsync(IpcMessageKinds.ThemeOrLanguageChanged, payload);

    public static Task<bool> NotifyDayStartChangedAsync(int dayStartHour) =>
        GetHostClient().SendAsync(IpcMessageKinds.DayStartChanged, dayStartHour.ToString(CultureInfo.InvariantCulture));

    public static Task<bool> NotifyDiscreetChangedAsync(bool enabled) =>
        GetHostClient().SendAsync(IpcMessageKinds.DiscreetChanged, enabled ? "1" : "0");

    public static Task<bool> NotifyReminderToastAsync(ReminderToastPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var json = System.Text.Json.JsonSerializer.Serialize(payload);
        return GetHostClient().SendAsync(IpcMessageKinds.ReminderToast, json);
    }

    public static Task<bool> SendShutdownForEraseAsync() =>
        GetHostClient().SendAsync(IpcMessageKinds.ShutdownForErase, null, TimeSpan.FromMilliseconds(400));

    public static async Task<bool> SendAsync(string command)
    {
        await App.Host.Get<ISettingsStore>().SetAsync(ReminderSettingsStore.HostCommandKey, command);
        var sent = await NotifyFocusSyncAsync(command);
        return sent || EnsureRunning();
    }

    public static Task<bool> StartFocusAsync(Guid? habitId, int? minutes = null, HabitGrid.Core.Domain.Focus.FocusMode? mode = null, int? breakMinutes = null) =>
        SendAsync(string.Join('|',
            "focus.start",
            habitId?.ToString() ?? string.Empty,
            minutes?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            mode?.ToString() ?? string.Empty,
            breakMinutes?.ToString(CultureInfo.InvariantCulture) ?? string.Empty));

    public static Task<bool> ToggleFocusAsync() => SendAsync("focus.toggle");

    public static Task<bool> StopFocusAsync() => SendAsync("focus.stop");

    /// <summary>True nếu tiến trình WidgetHost đang chạy cho thư mục dữ liệu hiện tại.</summary>
    public static bool IsRunning()
    {
        if (Mutex.TryOpenExisting(HabitGrid.Core.Services.WidgetHostInstance.MutexName(AppPaths.DataDir), out var mutex))
        {
            mutex.Dispose();
            return true;
        }

        var processes = Process.GetProcessesByName(ProcessName);
        try
        {
            return processes.Length > 0;
        }
        finally
        {
            foreach (var p in processes)
            {
                p.Dispose();
            }
        }
    }

    /// <summary>True nếu WidgetHost đang chạy hoặc vừa khởi động được.</summary>
    public static bool EnsureRunning()
    {
        if (IsRunning())
        {
            return true;
        }

        // Trong gói MSIX: mở qua AppExecutionAlias với UseShellExecute = true để giữ trọn Package Identity.
        var isPackaged = HabitGrid.Core.Services.PackageIdentity.IsPackaged;
        var path = isPackaged ? PackagedAlias : FindExecutable();

        if (path is null)
        {
            return false;
        }

        try
        {
            var start = new ProcessStartInfo(path)
            {
                UseShellExecute = isPackaged
            };

            // Smoke test / dữ liệu riêng (unpackaged): truyền cùng thư mục dữ liệu.
            if (!isPackaged && AppPaths.IsCustomDataDir)
            {
                start.Environment[AppPaths.DataDirVariable] = AppPaths.DataDir;
            }

            using var started = Process.Start(start);
            return true;
        }
        catch (Exception ex)
        {
            App.Host.Get<IAppLogger>().Error("Không khởi động được WidgetHost", ex);
            return false;
        }
    }

    /// <summary>Bản cài: cùng thư mục với app. Bản dev: tìm trong thư mục build của dự án WidgetHost.</summary>
    private static string? FindExecutable()
    {
        var beside = Path.Combine(AppContext.BaseDirectory, ExeName);

        if (File.Exists(beside))
        {
            return beside;
        }

        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var project = Path.Combine(dir.FullName, "HabitGrid.WidgetHost", "bin");

            if (Directory.Exists(project))
            {
                return Directory.EnumerateFiles(project, ExeName, SearchOption.AllDirectories)
                    .Select(f => new FileInfo(f))
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .FirstOrDefault()?.FullName;
            }
        }

        return null;
    }
}
