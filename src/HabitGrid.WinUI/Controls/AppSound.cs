using HabitGrid.Core.Domain;
using HabitGrid.WinUI.Services;

namespace HabitGrid.WinUI.Controls;

/// <summary>Cầu nối phát âm thanh phản hồi xúc giác cho UI (<see cref="AudioFeedbackService"/>).</summary>
public static class AppSound
{
    public static Task PlayAsync(SoundToneKind kind)
    {
        try
        {
            var audio = App.Host?.Get<AudioFeedbackService>();
            if (audio != null)
            {
                audio.Play(kind);
                return Task.CompletedTask;
            }
        }
        catch
        {
            // Máy không có thiết bị âm thanh hoặc chạy smoke headless: bỏ qua an toàn.
        }

        return Task.CompletedTask;
    }
}
