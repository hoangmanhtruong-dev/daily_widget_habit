using HabitGrid.Data;
using HabitGrid.Data.V3;

namespace HabitGrid.WinUI;

/// <summary>
/// Xóa toàn bộ dữ liệu người dùng trên máy: gửi lệnh đóng tạm WidgetHost qua IPC để nhả khóa file,
/// dọn sạch CSDL + VACUUM + wal_checkpoint(TRUNCATE), xóa moments/, backups/, logs/, device-id,
/// .integrity.key, .plus.dat và file habitgrid.db cũ nếu có.
/// </summary>
public static class AppDataEraser
{
    private static readonly string[] LooseFiles =
    [
        "device-id",
        ".integrity.key",
        ".plus.dat",
        "habitgrid.db",
        "habitgrid.db-wal",
        "habitgrid.db-shm"
    ];

    /// <summary>Trả về số file đã xóa. File đang bị giữ (ví dụ nhật ký của lần chạy này) được bỏ qua, không làm hỏng cả quá trình.</summary>
    public static async Task<int> EraseAsync(HabitGridDatabase database, string dataDir, string backupsDir, string logDir, CancellationToken ct = default)
    {
        // Yêu cầu WidgetHost đóng tạm để nhả khóa SQLite & file trước khi dọn.
        try
        {
            if (await HostLink.SendShutdownForEraseAsync())
            {
                await Task.Delay(180, ct);
            }
        }
        catch
        {
            // Không chặn quá trình xóa nếu WidgetHost chưa chạy.
        }

        await DataEraser.EraseAllAsync(database, ct);

        var deleted = 0;

        foreach (var folder in new[] { Path.Combine(dataDir, "moments"), backupsDir, logDir })
        {
            deleted += DeleteFolderContents(folder);
        }

        foreach (var fileName in LooseFiles)
        {
            deleted += TryDeleteFile(Path.Combine(dataDir, fileName));
        }

        return deleted;
    }

    private static int DeleteFolderContents(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return 0;
        }

        var deleted = 0;

        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            deleted += TryDeleteFile(file);
        }

        return deleted;
    }

    private static int TryDeleteFile(string path)
    {
        if (!File.Exists(path))
        {
            return 0;
        }

        try
        {
            File.Delete(path);
            return 1;
        }
        catch (IOException)
        {
            return 0;
        }
        catch (UnauthorizedAccessException)
        {
            return 0;
        }
    }
}
