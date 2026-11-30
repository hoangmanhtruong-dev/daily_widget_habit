using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace HabitGrid.WinUI.Controls;

/// <summary>Trạng thái biểu cảm của linh vật Cyber-Mochi pixel-art.</summary>
public enum MochiMood
{
    Idle,
    Happy,
    Sleep,
    Jump
}

/// <summary>
/// Control hiển thị sprite pixel-art Cyber-Mochi sắc nét (PNG 256x256 phóng nguyên từ lưới 32x32, nền trong suốt)
/// với hoạt ảnh luân phiên 2 khung hình qua <see cref="DispatcherTimer"/> (tự dừng khi Unloaded, an toàn cho smoke test).
/// </summary>
public sealed class MochiSpriteView : UserControl
{
    public static readonly DependencyProperty MoodProperty = DependencyProperty.Register(
        nameof(Mood),
        typeof(MochiMood),
        typeof(MochiSpriteView),
        new PropertyMetadata(MochiMood.Idle, OnMoodChanged));

    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
        nameof(Size),
        typeof(double),
        typeof(MochiSpriteView),
        new PropertyMetadata(96d, OnSizeChanged));

    public static readonly DependencyProperty IsAnimatedProperty = DependencyProperty.Register(
        nameof(IsAnimated),
        typeof(bool),
        typeof(MochiSpriteView),
        new PropertyMetadata(true, OnIsAnimatedChanged));

    private readonly Image _image;
    private readonly DispatcherTimer _timer = new();
    private readonly Dictionary<(MochiMood Mood, int Frame), BitmapImage> _frameCache = new();
    private int _frameIndex;
    private bool _isLoaded;

    public MochiSpriteView()
    {
        IsTabStop = false;
        UseLayoutRounding = true;

        _image = new Image
        {
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            UseLayoutRounding = true
        };

        Content = _image;
        ApplySize(Size);
        UpdateInterval();
        ApplyFrame();

        _timer.Tick += OnTimerTick;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public MochiSpriteView(MochiMood mood, double size = 96d) : this()
    {
        Mood = mood;
        Size = size;
    }

    /// <summary>Biểu cảm hiện tại của Mochi (Idle, Happy, Sleep, Jump).</summary>
    public MochiMood Mood
    {
        get => (MochiMood)GetValue(MoodProperty);
        set => SetValue(MoodProperty, value);
    }

    /// <summary>Kích thước vuông hiển thị (px), ví dụ 64 cho Today rail hoặc 128 cho trang Buddy.</summary>
    public double Size
    {
        get => (double)GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    /// <summary>Bật/tắt hoạt ảnh đổi khung hình (khi tắt luôn hiển thị khung 1).</summary>
    public bool IsAnimated
    {
        get => (bool)GetValue(IsAnimatedProperty);
        set => SetValue(IsAnimatedProperty, value);
    }

    private static void OnMoodChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (MochiSpriteView)d;
        view._frameIndex = 0;
        view.UpdateInterval();
        view.ApplyFrame();
    }

    private static void OnSizeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((MochiSpriteView)d).ApplySize((double)e.NewValue);
    }

    private static void OnIsAnimatedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (MochiSpriteView)d;
        if (!(bool)e.NewValue)
        {
            view._timer.Stop();
            view._frameIndex = 0;
            view.ApplyFrame();
        }
        else if (view._isLoaded)
        {
            view.StartTimerIfAllowed();
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _isLoaded = true;
        ApplyFrame();
        StartTimerIfAllowed();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _isLoaded = false;
        _timer.Stop();
    }

    private void OnTimerTick(object? sender, object e)
    {
        _frameIndex = _frameIndex == 0 ? 1 : 0;
        ApplyFrame();
    }

    private void StartTimerIfAllowed()
    {
        if (!IsAnimated || !_isLoaded)
        {
            return;
        }

        UpdateInterval();
        if (!_timer.IsEnabled)
        {
            _timer.Start();
        }
    }

    private void ApplySize(double size)
    {
        var clamped = double.IsFinite(size) && size > 0 ? size : 96d;
        Width = clamped;
        Height = clamped;
        _image.Width = clamped;
        _image.Height = clamped;
    }

    private void UpdateInterval()
    {
        _timer.Interval = Mood switch
        {
            MochiMood.Jump => TimeSpan.FromMilliseconds(320),
            MochiMood.Happy => TimeSpan.FromMilliseconds(440),
            MochiMood.Sleep => TimeSpan.FromMilliseconds(820),
            _ => TimeSpan.FromMilliseconds(620)
        };
    }

    private void ApplyFrame()
    {
        var key = (Mood, _frameIndex);
        if (!_frameCache.TryGetValue(key, out var bitmap))
        {
            var fileName = GetSpriteFileName(Mood, _frameIndex);
            bitmap = new BitmapImage(ResolveAssetUri(fileName));
            _frameCache[key] = bitmap;
        }

        _image.Source = bitmap;
    }

    private static string GetSpriteFileName(MochiMood mood, int frameIndex)
    {
        var prefix = mood switch
        {
            MochiMood.Happy => "mochi_happy",
            MochiMood.Sleep => "mochi_sleep",
            MochiMood.Jump => "mochi_jump",
            _ => "mochi_idle"
        };

        return $"{prefix}_{frameIndex + 1}.png";
    }

    private static Uri ResolveAssetUri(string fileName)
    {
        var diskPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Mochi", fileName);
        return File.Exists(diskPath)
            ? new Uri(diskPath, UriKind.Absolute)
            : new Uri($"ms-appx:///Assets/Mochi/{fileName}", UriKind.Absolute);
    }
}
