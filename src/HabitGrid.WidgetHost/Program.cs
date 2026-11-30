using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Text;
using System.Windows;
using CommunityToolkit.WinUI.Notifications;
using HabitGrid.Core.Repositories;
using HabitGrid.Core.Settings;
using HabitGrid.Data.V3;

namespace HabitGrid.WidgetHost;

/// <summary>Cài đặt v1 chỉ dùng cho menu khay (chế độ sắp xếp); giữ trong bộ nhớ.</summary>
internal sealed class MemorySettings : ISettingsRepository
{
    private readonly Dictionary<string, string> _values = [];

    public Task<string?> GetAsync(string key) => Task.FromResult(_values.GetValueOrDefault(key));

    public Task<T> GetAsync<T>(string key, T defaultValue) =>
        Task.FromResult(_values.TryGetValue(key, out var raw) ? (T)Convert.ChangeType(raw, typeof(T), System.Globalization.CultureInfo.InvariantCulture) : defaultValue);

    public Task SetAsync<T>(string key, T value)
    {
        _values[key] = Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
        return Task.CompletedTask;
    }
}

public static class Program
{
    private const string DataDirVariable = "HABITGRID_DATA_DIR";

    [STAThread]
    public static int Main(string[] args)
    {
        var packageCheck = args.Contains("--package-check", StringComparer.OrdinalIgnoreCase);
        var explorerTest = args.Contains("--selftest-explorer", StringComparer.OrdinalIgnoreCase);
        var selfTest = explorerTest || args.Contains("--selftest", StringComparer.OrdinalIgnoreCase);
        if (args.Any(a => a.StartsWith("--shots=", StringComparison.OrdinalIgnoreCase)))
        {
            // Dựng ảnh cho Store: chọn ngôn ngữ giao diện widget theo --lang (mặc định en).
            var langArg = args.FirstOrDefault(a => a.StartsWith("--lang=", StringComparison.OrdinalIgnoreCase));
            HostText.SetLanguage(langArg is null ? "en" : langArg["--lang=".Length..]);
            HostText.LockedForShots = true;
        }

        var customDir = Environment.GetEnvironmentVariable(DataDirVariable);
        if ((selfTest || packageCheck) && string.IsNullOrWhiteSpace(customDir))
        {
            Console.Error.WriteLine($"Chế độ kiểm thử bắt buộc đặt {DataDirVariable}.");
            return 3;
        }

        var dataDir = string.IsNullOrWhiteSpace(customDir)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HabitGrid")
            : Path.GetFullPath(customDir);
        var dbPath = Path.Combine(dataDir, HabitGridV3.FileName);
        if (packageCheck)
        {
            return PackageCheck(dbPath);
        }

        HostLog.Initialize(dataDir);
        var mode = selfTest ? "selftest" : args.Length == 0 ? "normal" : string.Join(' ', args);
        HostLog.Info($"Start ({mode}), version {typeof(Program).Assembly.GetName().Version}, data {dataDir}");
        RegisterGlobalErrorHandlers();

        // Một WidgetHost cho mỗi thư mục dữ liệu.
        using var mutex = new Mutex(true, HabitGrid.Core.Services.WidgetHostInstance.MutexName(dataDir), out var isFirst);

        if (!isFirst)
        {
            HostLog.Info("Another WidgetHost already owns this data folder; exiting.");
            return 0;
        }

        // Chưa có CSDL v3 (app chính chưa chạy lần nào): không tự tạo, thoát im lặng.
        if (!File.Exists(dbPath))
        {
            HostLog.Info("No database yet; exiting.");
            return selfTest ? 3 : 0;
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var exitReason = "unknown";

        void ShutdownFor(string reason)
        {
            exitReason = reason;
            app.Shutdown();
        }

        app.DispatcherUnhandledException += (_, e) =>
        {
            // Giống app chính: ghi log và giữ widget sống thay vì tắt im lặng.
            HostLog.Error("DispatcherUnhandledException", e.Exception);
            e.Handled = true;
        };
        app.SessionEnding += (_, e) =>
        {
            exitReason = $"session ending ({e.ReasonSessionEnding})";
            HostLog.Info($"Session ending: {e.ReasonSessionEnding}");
        };
        app.Exit += (_, e) => HostLog.Info($"Exit: {exitReason} (code {e.ApplicationExitCode})");
        var database = HabitGridV3.Open(dbPath);
        var settings = new AppSettings(new MemorySettings());
        var controller = new WidgetController(database)
        {
            EditMode = () => settings.EditMode,
            OpenMainApp = OpenMainApp,
            ShutdownRequested = () => app.Dispatcher.Invoke(() => ShutdownFor("ipc erase")),
            DataDir = dataDir,
            DefaultPin = selfTest ? HabitGrid.Core.Domain.Widgets.PinChoice.Desktop : HabitGrid.Core.Domain.Widgets.PinChoices.Default,
            DefaultLayout = selfTest ? HabitGrid.Core.Domain.Widgets.WidgetLayoutMode.Separate : HabitGrid.Core.Domain.Widgets.WidgetLayoutMode.Hub
        };
        var started = false;
        var pendingToasts = new List<ToastArguments>();

        // Nút trên toast: Windows gọi vào tiến trình đang chạy, hoặc khởi động WidgetHost chỉ để xử lý (khi đó làm sau khi sẵn sàng).
        ToastNotificationManagerCompat.OnActivated += e =>
        {
            var parsed = ToastArguments.Parse(e.Argument);
            app.Dispatcher.InvokeAsync(async () =>
            {
                if (started)
                {
                    await controller.HandleToastAsync(parsed);
                }
                else
                {
                    pendingToasts.Add(parsed);
                }
            });
        };
        var exitCode = 0;

        app.Startup += async (_, _) =>
        {
            try
            {
                await controller.StartAsync();
                started = true;

                foreach (var pending in pendingToasts)
                {
                    await controller.HandleToastAsync(pending);
                }

                pendingToasts.Clear();

                var shotsArg = args.FirstOrDefault(a => a.StartsWith("--shots=", StringComparison.OrdinalIgnoreCase));

                if (shotsArg is not null)
                {
                    exitCode = await ShotMaker.RunAsync(controller, shotsArg["--shots=".Length..].Trim('"'), HostText.IsVietnamese ? "vi" : "en");
                    ShutdownFor($"shots done ({exitCode})");
                    return;
                }

                if (selfTest)
                {
                    exitCode = explorerTest
                        ? await SelfTest.RunExplorerRestartAsync(controller, dbPath)
                        : await SelfTest.RunAsync(controller, dbPath);
                    ShutdownFor($"selftest done ({exitCode})");
                    return;
                }

                HostLog.Info("Widgets started");

                var tray = new HabitGrid.Platform.Desktop.SystemTrayManager(
                    () => settings.EditMode,
                    edit =>
                    {
                        settings.EditMode = edit;
                        controller.ApplyEditMode(edit);
                    },
                    OpenMainApp,
                    OpenMainApp,
                    controller.ToggleVisibility,
                    () => ShutdownFor("tray exit"),
                    () => controller.IsDiscreet,
                    () => _ = app.Dispatcher.InvokeAsync(controller.ToggleDiscreetModeAsync));
                app.Exit += (_, _) => tray.Dispose();

                Microsoft.Win32.SystemEvents.PowerModeChanged += (_, e) =>
                {
                    if (e.Mode == Microsoft.Win32.PowerModes.Suspend)
                    {
                        HostLog.Info("Power: suspend");
                        app.Dispatcher.InvokeAsync(controller.OnSuspendAsync);
                    }
                    else if (e.Mode == Microsoft.Win32.PowerModes.Resume)
                    {
                        HostLog.Info("Power: resume");
                        app.Dispatcher.InvokeAsync(controller.OnResumeAsync);
                    }
                };

                // Đổi giờ hệ thống / múi giờ: tính lại ngày logic và lịch nhắc (SPEC-V2-09 §4).
                Microsoft.Win32.SystemEvents.TimeChanged += (_, _) =>
                {
                    System.Globalization.CultureInfo.CurrentCulture.ClearCachedData();
                    TimeZoneInfo.ClearCachedData();
                    app.Dispatcher.InvokeAsync(controller.RefreshAsync);
                };
            }
            catch (Exception ex)
            {
                HostLog.Error("Startup failed", ex);
                exitCode = 2;
                ShutdownFor("startup failed");
            }
        };

        app.Run();
        controller.Dispose();
        database.Dispose();
        return exitCode;
    }

    private static void RegisterGlobalErrorHandlers()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            HostLog.Error($"AppDomain.UnhandledException (terminating={e.IsTerminating})", e.ExceptionObject as Exception);

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            HostLog.Error("UnobservedTaskException", e.Exception);
            e.SetObserved();
        };

        AppDomain.CurrentDomain.ProcessExit += (_, _) => HostLog.Info($"Process exit (code {Environment.ExitCode})");
    }

    /// <summary>
    /// CI kiểm tra gói MSIX đã cài: tiến trình này phải có danh tính gói và thấy CHÍNH CSDL mà app chính vừa tạo
    /// (app chính chạy <c>--package-check</c> trước để gieo hai thói quen mẫu). 0 = đạt, 2 = hỏng, 3 = không thấy CSDL.
    /// </summary>
    private static int PackageCheck(string path)
    {
        try
        {
            if (!HabitGrid.Core.Services.PackageIdentity.IsPackaged)
            {
                Console.Error.WriteLine("Không có danh tính gói.");
                return 2;
            }

            if (!File.Exists(path))
            {
                return 3;
            }

            using var database = HabitGridV3.Open(path);
            var habits = new HabitGrid.Data.V3.HabitRepository(database, new HabitGrid.Core.Domain.HlcClock("pkgcheck"), null).GetAllActiveAsync().GetAwaiter().GetResult();
            var found = habits.Count(h => h.Name.StartsWith("PKG-CHECK", StringComparison.Ordinal));
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(path)!, "widgethost-package-check.txt"), $"package={HabitGrid.Core.Services.PackageIdentity.FullName}\nhabits={found}\n");
            return found >= 2 ? 0 : 2;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 2;
        }
    }

    [System.Runtime.InteropServices.ComImport]
    [System.Runtime.InteropServices.Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D")]
    [System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationActivationManager
    {
        IntPtr ActivateApplication(
            [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string appUserModelId,
            [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string? arguments,
            uint options,
            out uint processId);
    }

    private static void OpenMainApp()
    {
        // Khi đóng gói MSIX: kích hoạt trực tiếp qua COM ApplicationActivationManager đúng AUMID "!App" (đưa cửa sổ lên foreground,
        // giữ chuẩn Taskbar/Package Identity; không gọi thẳng EXE trong WindowsApps để tránh lệch AUMID của tiến trình Widgets).
        if (HabitGrid.Core.Services.PackageIdentity.IsPackaged)
        {
            _ = Task.Run(() =>
            {
                if (HabitGrid.Core.Services.PackageIdentity.FamilyName is { Length: > 0 } family)
                {
                    try
                    {
                        var clsid = new Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C");
                        var type = Type.GetTypeFromCLSID(clsid);
                        if (type is not null)
                        {
                            var manager = (IApplicationActivationManager)Activator.CreateInstance(type)!;
                            manager.ActivateApplication($"{family}!App", null, 0, out _);
                            return;
                        }
                    }
                    catch (Exception ex)
                    {
                        HostLog.Error("COM ActivateApplication failed, falling back to habitgrid.exe", ex);
                    }
                }

                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("habitgrid.exe")
                    {
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    HostLog.Error("Failed to launch packaged AppExecutionAlias habitgrid.exe", ex);
                }
            });

            return;
        }

        foreach (var candidate in new[]
        {
            Path.Combine(AppContext.BaseDirectory, "HabitGrid.WinUI.exe"),
            Path.Combine(AppContext.BaseDirectory, "..", "HabitGrid.WinUI", "HabitGrid.WinUI.exe")
        })
        {
            if (File.Exists(candidate))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(candidate) { UseShellExecute = true });
                return;
            }
        }
    }
}
