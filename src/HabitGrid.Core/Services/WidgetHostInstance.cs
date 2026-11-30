using System.Security.Cryptography;
using System.Text;

namespace HabitGrid.Core.Services;

/// <summary>
/// Một WidgetHost cho mỗi thư mục dữ liệu: WidgetHost giữ mutex này suốt đời tiến trình, app chính dùng nó để biết
/// host của CHÍNH thư mục dữ liệu mình có đang chạy không (tên tiến trình không đủ: bản cài và bản thử có thể chạy cùng lúc).
/// </summary>
public static class WidgetHostInstance
{
    public static string MutexName(string dataDir) =>
        "HabitGrid.WidgetHost." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(dataDir)))[..12];

    /// <summary>True nếu đang có WidgetHost giữ mutex của <paramref name="dataDir"/>.</summary>
    public static bool IsRunning(string dataDir)
    {
        if (Mutex.TryOpenExisting(MutexName(dataDir), out var existing))
        {
            existing.Dispose();
            return true;
        }

        return false;
    }
}
