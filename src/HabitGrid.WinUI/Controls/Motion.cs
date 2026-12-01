using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace HabitGrid.WinUI.Controls;

/// <summary>
/// Hệ thống Motion dùng chung toàn app (Composition GPU 60fps — ưu tiên transform &amp; opacity, không bao giờ chặn thao tác):
/// - Micro-interactions: 150–250ms ease-out, hover nhấc -2px, press scale 0.97 + spring release.
/// - Page transition: 300–350ms fade + trượt lên 8px.
/// - Tôn trọng 3 chế độ Hiệu ứng (Đầy đủ / Giảm / Tắt) &amp; prefers-reduced-motion của Windows:
///   * Full: đầy đủ spring, lift, particles, confetti, stagger, slide, count-up.
///   * Reduced: tắt confetti, particles, stagger, slide &amp; hover lift — chỉ giữ fade ngắn 140ms.
///   * Off: tức thì 0ms, không animation.
/// </summary>
public static class Motion
{
    public const int MicroMs = 180;
    public const int PageMs = 320;
    public const int ReducedFadeMs = 140;
    public const float HoverLiftY = -2f;
    public const float PressScale = 0.97f;
    public const float PageSlideY = 8f;

    private const int EnterMilliseconds = 320;
    private const int StaggerMilliseconds = 45;
    private const float RiseDistance = 14f;

    public static MotionLevel Level => App.Host.Get<ThemeService>().EffectiveMotionLevel;

    public static bool Enabled => Level != MotionLevel.Off;

    public static bool IsFull => Level == MotionLevel.Full;

    private static CubicBezierEasingFunction Ease(Compositor compositor) =>
        compositor.CreateCubicBezierEasingFunction(new Vector2(0.16f, 1f), new Vector2(0.3f, 1f));

    /// <summary>Chuyển trang qua sidebar: nội dung mới fade-in + trượt lên 8px (320ms Full, 140ms fade-only Reduced).</summary>
    public static void PageTransition(UIElement element)
    {
        if (Level == MotionLevel.Off) return;
        if (Level == MotionLevel.Reduced)
        {
            FadeIn(element, ReducedFadeMs);
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        ElementCompositionPreview.SetIsTranslationEnabled(element, true);
        var dur = TimeSpan.FromMilliseconds(PageMs);

        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0f, 0f);
        fade.InsertKeyFrame(1f, 1f, Ease(compositor));
        fade.Duration = dur;

        var rise = compositor.CreateScalarKeyFrameAnimation();
        rise.InsertKeyFrame(0f, PageSlideY);
        rise.InsertKeyFrame(1f, 0f, Ease(compositor));
        rise.Duration = dur;

        visual.StartAnimation("Opacity", fade);
        visual.StartAnimation("Translation.Y", rise);
    }

    /// <summary>Đổi tháng / chuyển tab: trượt ngang nhẹ theo hướng mũi tên (Reduced chỉ giữ fade ngắn).</summary>
    public static void SlideHorizontal(UIElement element, float fromX, int durationMs = 260)
    {
        if (Level == MotionLevel.Off) return;
        if (Level == MotionLevel.Reduced)
        {
            FadeIn(element, ReducedFadeMs);
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        ElementCompositionPreview.SetIsTranslationEnabled(element, true);
        var dur = TimeSpan.FromMilliseconds(durationMs);

        var slide = compositor.CreateScalarKeyFrameAnimation();
        slide.InsertKeyFrame(0f, fromX);
        slide.InsertKeyFrame(1f, 0f, Ease(compositor));
        slide.Duration = dur;

        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0f, 0f);
        fade.InsertKeyFrame(1f, 1f, Ease(compositor));
        fade.Duration = dur;

        visual.StartAnimation("Translation.X", slide);
        visual.StartAnimation("Opacity", fade);
    }

    /// <summary>Fade-in nhanh cho panel chi tiết ngày / cross-fade.</summary>
    public static void FadeIn(UIElement element, int durationMs = 180)
    {
        if (Level == MotionLevel.Off) return;
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var fade = visual.Compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0f, 0f);
        fade.InsertKeyFrame(1f, 1f, Ease(visual.Compositor));
        fade.Duration = TimeSpan.FromMilliseconds(Level == MotionLevel.Reduced ? ReducedFadeMs : durationMs);
        visual.StartAnimation("Opacity", fade);
    }

    /// <summary>Hiện lần lượt theo đường chéo (stagger 15ms/ô trên lịch; tắt khi Reduced/Off).</summary>
    public static void StaggerFade(UIElement element, int delayMs, int durationMs = 200)
    {
        if (!IsFull) return;
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0f, 0f);
        fade.InsertKeyFrame(1f, 1f, Ease(compositor));
        fade.Duration = TimeSpan.FromMilliseconds(durationMs);
        fade.DelayTime = TimeSpan.FromMilliseconds(Math.Min(delayMs, 260));
        fade.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
        visual.StartAnimation("Opacity", fade);
    }

    /// <summary>Phần tử hiện dần và nổi lên; <paramref name="index"/> tạo độ trễ stagger.</summary>
    public static void Enter(UIElement element, int index = 0)
    {
        if (Level == MotionLevel.Off) return;
        if (Level == MotionLevel.Reduced)
        {
            FadeIn(element, ReducedFadeMs);
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        ElementCompositionPreview.SetIsTranslationEnabled(element, true);
        var delay = TimeSpan.FromMilliseconds(Math.Min(index, 12) * StaggerMilliseconds);
        var duration = TimeSpan.FromMilliseconds(EnterMilliseconds);

        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0f, 0f);
        fade.InsertKeyFrame(1f, 1f, Ease(compositor));
        fade.Duration = duration;
        fade.DelayTime = delay;
        fade.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;

        var rise = compositor.CreateScalarKeyFrameAnimation();
        rise.InsertKeyFrame(0f, RiseDistance);
        rise.InsertKeyFrame(1f, 0f, Ease(compositor));
        rise.Duration = duration;
        rise.DelayTime = delay;
        rise.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;

        visual.StartAnimation("Opacity", fade);
        visual.StartAnimation("Translation.Y", rise);
    }

    public static void EnterChildren(Panel panel)
    {
        var index = 0;
        foreach (var child in panel.Children)
        {
            if (child.Visibility == Visibility.Visible)
            {
                Enter(child, index++);
            }
        }
    }

    /// <summary>Hover nhấc nhẹ (-2px) + scale tinh tế; nhấn scale 0.97 rồi bật spring khi thả (Full only).</summary>
    public static void Interactive(FrameworkElement element, float hoverScale = 1.018f, float pressScale = PressScale)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        ElementCompositionPreview.SetIsTranslationEnabled(element, true);

        void Center() => visual.CenterPoint = new Vector3((float)element.ActualWidth / 2f, (float)element.ActualHeight / 2f, 0);
        element.SizeChanged += (_, _) => Center();

        void Animate(float scale, float liftY, int ms)
        {
            if (!IsFull) return;
            var compositor = visual.Compositor;
            var sAnim = compositor.CreateVector3KeyFrameAnimation();
            sAnim.InsertKeyFrame(1f, new Vector3(scale, scale, 1f), Ease(compositor));
            sAnim.Duration = TimeSpan.FromMilliseconds(ms);
            visual.StartAnimation("Scale", sAnim);

            var yAnim = compositor.CreateScalarKeyFrameAnimation();
            yAnim.InsertKeyFrame(1f, liftY, Ease(compositor));
            yAnim.Duration = TimeSpan.FromMilliseconds(ms);
            visual.StartAnimation("Translation.Y", yAnim);
        }

        element.PointerEntered += (_, _) => Animate(hoverScale, HoverLiftY, MicroMs);
        element.PointerExited += (_, _) => Animate(1f, 0f, 200);
        element.PointerPressed += (_, _) => Animate(pressScale, 0f, 90);
        element.PointerReleased += (_, _) => Animate(hoverScale, HoverLiftY, 150);
        element.PointerCanceled += (_, _) => Animate(1f, 0f, 160);
        element.PointerCaptureLost += (_, _) => Animate(1f, 0f, 160);
    }

    public static void AttachGlassHover(FrameworkElement element, float hoverScale = 1.016f)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        element.SizeChanged += (_, _) =>
            visual.CenterPoint = new Vector3((float)element.ActualWidth / 2f, (float)element.ActualHeight / 2f, 0f);

        var spring = compositor.CreateSpringVector3Animation();
        spring.Target = "Scale";
        spring.DampingRatio = 0.65f;
        spring.Period = TimeSpan.FromMilliseconds(45);

        var implicitAnims = compositor.CreateImplicitAnimationCollection();
        implicitAnims["Scale"] = spring;
        visual.ImplicitAnimations = implicitAnims;

        element.PointerEntered += (_, _) => { if (IsFull) visual.Scale = new Vector3(hoverScale, hoverScale, 1f); };
        element.PointerExited += (_, _) => visual.Scale = Vector3.One;
        element.PointerCanceled += (_, _) => visual.Scale = Vector3.One;
        element.PointerCaptureLost += (_, _) => visual.Scale = Vector3.One;
    }

    /// <summary>Hiệu ứng lò xo nhanh khi check-in, tăng số hoặc chạm Mochi.</summary>
    public static void SpringPop(FrameworkElement element, float fromScale = 0.92f)
    {
        if (!IsFull) return;
        var visual = ElementCompositionPreview.GetElementVisual(element);
        visual.CenterPoint = new Vector3((float)Math.Max(element.ActualWidth, 1) / 2f, (float)Math.Max(element.ActualHeight, 1) / 2f, 0f);

        var spring = visual.Compositor.CreateSpringVector3Animation();
        spring.InitialValue = new Vector3(fromScale, fromScale, 1f);
        spring.FinalValue = Vector3.One;
        spring.DampingRatio = 0.45f;
        spring.Period = TimeSpan.FromMilliseconds(48);
        visual.StartAnimation("Scale", spring);
    }

    /// <summary>Đếm số chạy mượt (count-up) cho XP, %, streak mà không chặn UI.</summary>
    public static void CountUp(TextBlock target, int from, int to, Func<int, string> format, int durationMs = 340)
    {
        if (!IsFull || from == to || target.DispatcherQueue is null)
        {
            target.Text = format(to);
            return;
        }

        const int steps = 14;
        var step = 0;
        var timer = target.DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(Math.Max(16, durationMs / steps));
        timer.Tick += (_, _) =>
        {
            step++;
            if (step >= steps)
            {
                timer.Stop();
                target.Text = format(to);
                return;
            }

            var t = 1.0 - Math.Pow(1.0 - (step / (double)steps), 3); // ease-out cubic
            var value = (int)Math.Round(from + (to - from) * t);
            target.Text = format(value);
        };
        timer.Start();
    }

    /// <summary>Bung 8 hạt sáng nhỏ từ nút check-in (Full mode only).</summary>
    public static void SparkBurst(Panel host, Windows.Foundation.Point origin, Windows.UI.Color color)
    {
        if (!IsFull) return;
        const int count = 8;
        for (var i = 0; i < count; i++)
        {
            var angle = (Math.PI * 2.0 / count) * i;
            var dx = (float)(Math.Cos(angle) * 26);
            var dy = (float)(Math.Sin(angle) * 26);

            var dot = new Ellipse
            {
                Width = 5,
                Height = 5,
                Fill = new SolidColorBrush(color),
                IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(Math.Max(0, origin.X - 2.5), Math.Max(0, origin.Y - 2.5), 0, 0)
            };
            host.Children.Add(dot);

            var visual = ElementCompositionPreview.GetElementVisual(dot);
            var compositor = visual.Compositor;
            ElementCompositionPreview.SetIsTranslationEnabled(dot, true);
            var dur = TimeSpan.FromMilliseconds(320);

            var move = compositor.CreateVector3KeyFrameAnimation();
            move.InsertKeyFrame(0f, Vector3.Zero);
            move.InsertKeyFrame(1f, new Vector3(dx, dy, 0f), Ease(compositor));
            move.Duration = dur;

            var fade = compositor.CreateScalarKeyFrameAnimation();
            fade.InsertKeyFrame(0f, 1f);
            fade.InsertKeyFrame(1f, 0f, Ease(compositor));
            fade.Duration = dur;

            var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
            visual.StartAnimation("Translation", move);
            visual.StartAnimation("Opacity", fade);
            batch.End();
            batch.Completed += (_, _) => dot.DispatcherQueue.TryEnqueue(() => host.Children.Remove(dot));
        }
    }

    /// <summary>Gợn sóng nhẹ từ điểm chạm khi check-in.</summary>
    public static void Ripple(Panel host, Windows.Foundation.Point origin, Windows.UI.Color color)
    {
        if (!IsFull) return;

        var ring = new Ellipse
        {
            Width = 28,
            Height = 28,
            Stroke = new SolidColorBrush(color),
            StrokeThickness = 2.5,
            IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(Math.Max(0, origin.X - 14), Math.Max(0, origin.Y - 14), 0, 0)
        };
        host.Children.Add(ring);

        var visual = ElementCompositionPreview.GetElementVisual(ring);
        var compositor = visual.Compositor;
        visual.CenterPoint = new Vector3(14f, 14f, 0f);

        var scale = compositor.CreateVector3KeyFrameAnimation();
        scale.InsertKeyFrame(0f, new Vector3(0.5f, 0.5f, 1f));
        scale.InsertKeyFrame(1f, new Vector3(4.2f, 4.2f, 1f), Ease(compositor));
        scale.Duration = TimeSpan.FromMilliseconds(360);

        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0f, 0.75f);
        fade.InsertKeyFrame(1f, 0f, Ease(compositor));
        fade.Duration = TimeSpan.FromMilliseconds(360);

        var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        visual.StartAnimation("Scale", scale);
        visual.StartAnimation("Opacity", fade);
        batch.End();
        batch.Completed += (_, _) => ring.DispatcherQueue.TryEnqueue(() => host.Children.Remove(ring));
    }
}
