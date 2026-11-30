using System.IO;

namespace HabitGrid.WidgetHost;

/// <summary>
/// Nhật ký vòng đời WidgetHost (logs/widgethost-yyyyMMdd.log, giữ 7 ngày): khởi động, lý do thoát, lỗi chưa bắt.
/// Widget chết im lặng thì người dùng chỉ thấy widget đứng hình, nên mọi đường thoát phải để lại dấu vết. Không bao giờ ném lỗi.
/// </summary>
internal static class HostLog
{
    private static readonly object Gate = new();
    private static string? _directory;

    public static void Initialize(string dataDir)
    {
        try
        {
            _directory = Path.Combine(dataDir, "logs");
            Directory.CreateDirectory(_directory);

            foreach (var old in Directory.GetFiles(_directory, "widgethost-*.log")
                         .OrderByDescending(f => f, StringComparer.Ordinal)
                         .Skip(7))
            {
                File.Delete(old);
            }
        }
        catch
        {
            // Log không được làm hỏng tiến trình.
        }
    }

    public static void Info(string message) => Write("INFO", message);

    public static void Error(string message, Exception? exception = null) =>
        Write("ERROR", exception is null ? message : $"{message}{Environment.NewLine}{exception}");

    private static void Write(string level, string message)
    {
        if (_directory is null)
        {
            return;
        }

        try
        {
            lock (Gate)
            {
                File.AppendAllText(
                    Path.Combine(_directory, $"widgethost-{DateTime.Now:yyyyMMdd}.log"),
                    $"{DateTime.Now:HH:mm:ss.fff} [{level}] [pid {Environment.ProcessId}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // nuốt lỗi ghi log
        }
    }
}
