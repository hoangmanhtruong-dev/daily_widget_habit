namespace HabitGrid.WinUI;

/// <summary>Đánh dấu trang hỗ trợ dịch lại giao diện tức thì khi đổi ngôn ngữ trong <see cref="MainWindow.SetLanguageAsync"/>.</summary>
public interface ILocalizablePage
{
    void RefreshLanguage();
}
