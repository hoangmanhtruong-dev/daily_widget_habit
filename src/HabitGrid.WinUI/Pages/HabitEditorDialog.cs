using HabitGrid.Core.Domain;
using HabitGrid.Presentation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace HabitGrid.WinUI.Pages;

/// <summary>Hộp thoại tạo/sửa thói quen phong cách Graphite Teal Liquid Glass Sheet.</summary>
public static class HabitEditorDialog
{
    public static HabitEditorView CreateView(Habit? existing = null)
    {
        var editor = App.Host.Get<HabitEditorViewModel>();

        if (existing is not null)
        {
            editor.LoadFrom(existing);
        }

        return new HabitEditorView(editor);
    }

    /// <summary>Trả về thói quen đã lưu, hoặc null nếu người dùng hủy. Khôi phục focus về control gọi sau khi đóng.</summary>
    public static async Task<Habit?> ShowAsync(XamlRoot xamlRoot, Habit? existing = null)
    {
        var callerFocused = FocusManager.GetFocusedElement(xamlRoot) as Control;
        var view = CreateView(existing);

        var dialog = new ContentDialog
        {
            XamlRoot = xamlRoot,
            Content = view,
            Padding = new Thickness(0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(22)
        };
        dialog.Resources["ContentDialogPadding"] = new Thickness(0);
        dialog.Resources["ContentDialogMaxWidth"] = 620.0;
        dialog.Resources["ContentDialogMinWidth"] = 520.0;
        dialog.Resources["ContentDialogBorderWidth"] = new Thickness(0);
        dialog.Resources["SmokeFillColor"] = Windows.UI.Color.FromArgb(128, 11, 23, 34);
        dialog.Resources["ContentDialogSmokeLayerBackground"] = new SolidColorBrush(Windows.UI.Color.FromArgb(128, 11, 23, 34));

        view.SaveRequested += async (_, _) =>
        {
            if (await view.TrySaveAsync() || view.HitLimit)
            {
                dialog.Hide();
            }
        };
        view.CancelRequested += (_, _) => dialog.Hide();
        dialog.Opened += (_, _) => view.FocusNameInput();

        try
        {
            await dialog.ShowAsync();

            // Paywall chỉ mở vì người dùng vừa bấm Lưu và chạm giới hạn (02-UX-SCREENS §12).
            if (view.Saved is null && view.HitLimit && await Plus.PaywallDialog.ShowAsync(xamlRoot, HabitGrid.Presentation.ViewModels.PaywallSource.HabitLimit))
            {
                await view.TrySaveAsync();
            }
        }
        finally
        {
            if (callerFocused is { IsLoaded: true } && callerFocused.XamlRoot == xamlRoot)
            {
                callerFocused.DispatcherQueue?.TryEnqueue(() => callerFocused.Focus(FocusState.Programmatic));
            }
        }

        return view.Saved;
    }
}
