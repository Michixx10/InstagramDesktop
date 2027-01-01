using System.Numerics;
using InstagramDesktop.App.Views;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Media.Playback;
using Windows.UI.ViewManagement;

namespace InstagramDesktop.App.Controls;

/// <summary>
/// The app's shared motion. It runs on the compositor, so it stays smooth while the UI thread is busy.
/// With "Animation effects" off in Windows, movement is dropped and only short fades remain.
/// </summary>
internal static class Motion
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(200);
    private static readonly UISettings WindowsSettings = new();
    private static readonly Compositor Compositor = CompositionTarget.GetCompositorForCurrentThread();
    private static readonly CompositionEasingFunction EaseOut =
        Compositor.CreateCubicBezierEasingFunction(new Vector2(0.23f, 1), new Vector2(0.32f, 1));

    private static readonly CompositionEasingFunction Ease =
        Compositor.CreateCubicBezierEasingFunction(new Vector2(0.25f, 0.1f), new Vector2(0.25f, 1));

    private static readonly CompositionEasingFunction EaseInOut =
        Compositor.CreateCubicBezierEasingFunction(new Vector2(0.42f, 0), new Vector2(0.58f, 1));

    public static bool CanMove => WindowsSettings.AnimationsEnabled;

    /// <summary>Fades an element in while it slides to its place.</summary>
    public static void Enter(UIElement element, Vector3 from, TimeSpan delay = default)
    {
        element.StartAnimation(Fade(from: 0, to: 1, Short, EaseOut, delay));
        if (CanMove)
        {
            var slide = Compositor.CreateVector3KeyFrameAnimation();
            slide.Target = "Translation";
            slide.Duration = Short;
            slide.DelayTime = delay;
            slide.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
            slide.InsertKeyFrame(0, from);
            slide.InsertKeyFrame(1, Vector3.Zero, EaseOut);
            element.StartAnimation(slide);
        }
    }

    /// <summary>Fades from the current opacity, so it can be reversed halfway.</summary>
    public static void FadeTo(UIElement element, float opacity) =>
        element.StartAnimation(Fade(from: null, opacity, Short, EaseOut));

    public static void FadeIn(UIElement element) =>
        element.StartAnimation(Fade(from: 0, to: 1, Short, EaseOut));

    /// <summary>
    /// Melts the still picture of a video into the video, once that has a picture of its own. Before, it is black,
    /// and Windows mixes a see-through video with black too. So a copy of the still picture fades away above it.
    /// </summary>
    /// <param name="screen">Lies above the still picture, in the same panel.</param>
    public static async Task MeltIntoVideoAsync(Image still, MediaPlayerElement screen, MediaPlayer player)
    {
        screen.Opacity = 0;
        screen.Visibility = Visibility.Visible;
        screen.SetMediaPlayer(player);

        // The player tells about its position only a few times a second.
        while (screen.MediaPlayer == player && player.PlaybackSession.Position == TimeSpan.Zero)
        {
            await Task.Delay(15);
        }

        if (screen.MediaPlayer != player || screen.Parent is not Panel panel)
        {
            return;
        }

        var cover = new Image
        {
            Source = still.Source,
            Stretch = still.Stretch,
            HorizontalAlignment = still.HorizontalAlignment,
            VerticalAlignment = still.VerticalAlignment,
            IsHitTestVisible = false,
        };
        panel.Children.Insert(panel.Children.IndexOf(screen) + 1, cover);

        // Two frames, so the copy is there before the video.
        await Task.Delay(35);
        screen.Opacity = 1;
        FadeOut(cover, () => panel.Children.Remove(cover));
    }

    /// <summary>Fades an element whenever it appears or disappears.</summary>
    public static void FadeWithVisibility(UIElement element)
    {
        ElementCompositionPreview.SetImplicitShowAnimation(element, Fade(from: 0, to: 1, Short, EaseOut));
        ElementCompositionPreview.SetImplicitHideAnimation(element, Fade(from: null, to: 0, Short, EaseOut));
    }

    /// <summary>
    /// Fades a page away once another one takes its place. Windows keeps a page on screen for as long as anything on it fades,
    /// so without its own fade it would stay in full until its slowest part is gone.
    /// </summary>
    public static void FadeWhenReplaced(UIElement page) =>
        ElementCompositionPreview.SetImplicitHideAnimation(page, Fade(from: null, to: 0, TimeSpan.FromMilliseconds(100), EaseOut));

    /// <summary>Slides from the current place, so a quick second press continues smoothly.</summary>
    public static void SlideTo(UIElement element, float x, bool animate = true, float? from = null) =>
        Slide(element, new Vector3(x, 0, 0), animate, from is { } start ? new Vector3(start, 0, 0) : null);

    /// <summary>Moves something on at an even speed, for what never stops.</summary>
    /// <param name="from">Or null to go on from the current place.</param>
    public static void FlowTo(UIElement element, float? from, float to, TimeSpan time)
    {
        var flow = Compositor.CreateVector3KeyFrameAnimation();
        flow.Target = "Translation";
        flow.Duration = CanMove ? time : TimeSpan.FromMilliseconds(1);
        if (from is { } start)
        {
            flow.InsertKeyFrame(0, new Vector3(start, 0, 0));
        }

        flow.InsertKeyFrame(1, new Vector3(to, 0, 0), Compositor.CreateLinearEasingFunction());
        element.StartAnimation(flow);
    }

    public static void SlideVertically(UIElement element, float y, bool animate = true, float? from = null) =>
        Slide(element, new Vector3(0, y, 0), animate, from is { } start ? new Vector3(0, start, 0) : null);

    /// <summary>
    /// Slides what decides where the mouse finds something, such as the shape that cuts a panel off.
    /// Unlike the compositor's own animations, a storyboard moves that too.
    /// </summary>
    public static void SlideTo(double x, bool animate, params ReadOnlySpan<TranslateTransform> parts)
    {
        var story = new Storyboard();
        foreach (var part in parts)
        {
            var slide = new DoubleAnimationUsingKeyFrames();
            slide.KeyFrames.Add(new SplineDoubleKeyFrame
            {
                KeyTime = TimeSpan.FromMilliseconds(animate && CanMove ? 300 : 0),
                KeySpline = new KeySpline { ControlPoint1 = new(0.23, 1), ControlPoint2 = new(0.32, 1) },
                Value = x,
            });
            Storyboard.SetTarget(slide, part);
            Storyboard.SetTargetProperty(slide, "X");
            story.Children.Add(slide);
        }

        story.Begin();
    }

    /// <summary>Gives an element round corners that stay round while <see cref="WidenTo"/> changes its width.</summary>
    public static RectangleClip Round(FrameworkElement element)
    {
        var shape = Compositor.CreateRectangleClip(0, 0, (float)element.Width, (float)element.Height);
        ElementCompositionPreview.GetElementVisual(element).Clip = shape;
        return shape;
    }

    public static void Round(RectangleClip shape, double radius) =>
        shape.TopLeftRadius = shape.TopRightRadius = shape.BottomLeftRadius = shape.BottomRightRadius = new Vector2((float)radius);

    public static void WidenTo(float width, bool animate, params ReadOnlySpan<RectangleClip> shapes)
    {
        var widen = Compositor.CreateScalarKeyFrameAnimation();
        widen.Duration = TimeSpan.FromMilliseconds(animate && CanMove ? 300 : 1);
        widen.InsertKeyFrame(1, width, EaseOut);
        foreach (var shape in shapes)
        {
            shape.StartAnimation("Right", widen);
        }
    }

    /// <summary>Springs to a place. A new place on the way keeps the speed, so it follows a quick mouse without a stop.</summary>
    public static void GlideTo(UIElement element, Vector3 place, bool animate)
    {
        if (!animate || !CanMove)
        {
            Slide(element, place, animate: false, from: place);
            return;
        }

        var spring = Compositor.CreateSpringVector3Animation();
        spring.Target = "Translation";
        spring.DampingRatio = 0.85f;
        spring.Period = TimeSpan.FromMilliseconds(30);
        spring.FinalValue = place;
        element.StartAnimation(spring);
    }

    /// <summary>A slower, even fade for covering a change to the whole window.</summary>
    public static void FadeOut(UIElement element, Action completed, int milliseconds = 300)
    {
        var batch = Compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        batch.Completed += (_, _) => completed();
        element.StartAnimation(Fade(from: null, 0, TimeSpan.FromMilliseconds(milliseconds), Ease));
        batch.End();
    }

    /// <summary>
    /// Lets one see-through picture take the place of others. It comes as much as they go, because
    /// the opacity of a parent counts for each picture alone, so one below another always shines through.
    /// </summary>
    public static void Melt(IEnumerable<UIElement> older, UIElement next, Action completed)
    {
        var time = TimeSpan.FromMilliseconds(1200);
        var batch = Compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        batch.Completed += (_, _) => completed();
        foreach (var old in older)
        {
            old.StartAnimation(Fade(from: null, 0, time, EaseInOut));
        }

        next.StartAnimation(Fade(from: 0, 1, time, EaseInOut));
        batch.End();
    }

    /// <summary>Springs to a scale. Interrupting it keeps its speed, so quick hovers and clicks stay smooth.</summary>
    public static void ScaleTo(UIElement element, float scale, float? from = null) => ScaleTo(element, new Vector3(scale), from);

    public static void ScaleTo(UIElement element, Vector3 scale, float? from = null)
    {
        if (!CanMove)
        {
            return;
        }

        element.CenterPoint = new Vector3(element.ActualSize / 2, 0);
        var spring = Compositor.CreateSpringVector3Animation();
        spring.Target = "Scale";
        spring.DampingRatio = 0.6f;
        spring.Period = TimeSpan.FromMilliseconds(50);
        spring.FinalValue = scale;
        if (from is { } start)
        {
            spring.InitialValue = new Vector3(start);
        }

        element.StartAnimation(spring);
    }

    /// <summary>
    /// Lets a card grow and fade in with the shade behind it, and go the same way. Windows' own motion for it fades within
    /// 80 ms, which looks like a jump.
    /// </summary>
    public static void Soften(ContentDialog card)
    {
        // The card lies outside of the page, so it does not grow with it by itself.
        var size = Zoomed.Factor;
        card.Loaded += (_, _) =>
        {
            var body = Show.Child<FrameworkElement>(card, "BackgroundElement")!;
            body.MaxWidth = Math.Min(body.MaxWidth, card.XamlRoot.Size.Width / size);
            body.MaxHeight = Math.Min(body.MaxHeight, card.XamlRoot.Size.Height / size);
            (body.RenderTransform as ScaleTransform)?.ScaleX = size;
            (body.RenderTransform as ScaleTransform)?.ScaleY = size;
            VisualStateManager.GetVisualStateGroups((FrameworkElement)VisualTreeHelper.GetChild(card, 0)).FirstOrDefault(group => group.Name == "DialogShowingStates")?.Transitions.Clear();
            Turn(isIn: true);
        };
        card.Closing += async (_, args) =>
        {
            // Something else can still keep it open, and only the last word counts.
            if (!args.Cancel)
            {
                var wait = args.GetDeferral();
                var gone = new TaskCompletionSource();
                var batch = Compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
                batch.Completed += (_, _) => gone.SetResult();
                Turn(isIn: false);
                batch.End();
                await gone.Task;
                wait.Complete();
            }
        };

        void Turn(bool isIn)
        {
            var time = TimeSpan.FromMilliseconds(isIn ? 250 : 180);
            foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(card.XamlRoot))
            {
                // Windows takes the shade out of the card and shows it on its own.
                var part = popup.Child == card ? Show.Child<FrameworkElement>(card, "BackgroundElement") : popup.Child as FrameworkElement;
                if (part?.Name is "BackgroundElement" or "SmokeLayerBackground")
                {
                    // Otherwise Windows' own motion follows after this one, and holds back the answer.
                    popup.ChildTransitions = null;
                    part.StartAnimation(Fade(isIn ? 0 : null, isIn ? 1 : 0, time, EaseOut));

                    // Windows' own motion scales the card with this, and allows no other way beside it.
                    if (CanMove && part.RenderTransform is ScaleTransform scale)
                    {
                        var story = new Storyboard();
                        foreach (var side in new[] { "ScaleX", "ScaleY" })
                        {
                            var grow = new DoubleAnimation { From = isIn ? 0.94 * size : null, To = (isIn ? 1 : 0.96) * size, Duration = time, EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut } };
                            Storyboard.SetTarget(grow, scale);
                            Storyboard.SetTargetProperty(grow, side);
                            story.Children.Add(grow);
                        }

                        story.Begin();
                    }
                }
            }
        }
    }

    /// <summary>Pops an element up for a moment.</summary>
    public static void Flash(UIElement element)
    {
        var fade = Compositor.CreateScalarKeyFrameAnimation();
        fade.Target = "Opacity";
        fade.Duration = TimeSpan.FromMilliseconds(900);
        fade.InsertKeyFrame(0, 0);
        fade.InsertKeyFrame(0.15f, 1, EaseOut);
        fade.InsertKeyFrame(0.7f, 1);
        fade.InsertKeyFrame(1, 0, Ease);
        element.StartAnimation(fade);
        ScaleTo(element, 1, from: 0.7f);
    }

    /// <summary>Shows an element for two seconds, to point out what stands in front of it.</summary>
    public static void PointOut(UIElement element)
    {
        var fade = Compositor.CreateScalarKeyFrameAnimation();
        fade.Target = "Opacity";
        fade.Duration = TimeSpan.FromMilliseconds(2400);
        fade.InsertKeyFrame(0, 0);
        fade.InsertKeyFrame(0.1f, 0.3f, EaseOut);
        fade.InsertKeyFrame(0.6f, 0.3f);
        fade.InsertKeyFrame(1, 0, Ease);
        element.StartAnimation(fade);
    }

    /// <summary>Lets dots light up one after the other, for as long as they are on screen.</summary>
    public static void Pulse(params ReadOnlySpan<UIElement> dots)
    {
        var time = TimeSpan.FromMilliseconds(1200);
        for (var i = 0; i < dots.Length; i++)
        {
            var pulse = Compositor.CreateScalarKeyFrameAnimation();
            pulse.Target = "Opacity";
            pulse.Duration = time;
            pulse.DelayTime = i * time / 6;
            pulse.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
            pulse.IterationBehavior = AnimationIterationBehavior.Forever;
            pulse.InsertKeyFrame(0, 0.3f);
            pulse.InsertKeyFrame(0.3f, 1, EaseInOut);
            pulse.InsertKeyFrame(0.7f, 0.3f, EaseInOut);
            pulse.InsertKeyFrame(1, 0.3f);
            dots[i].StartAnimation(pulse);
        }
    }

    /// <summary>Spins around the element's CenterPoint until <see cref="StopSpin"/>.</summary>
    public static void Spin(UIElement element)
    {
        if (!CanMove)
        {
            return;
        }

        var spin = Compositor.CreateScalarKeyFrameAnimation();
        spin.Target = "Rotation";
        spin.Duration = TimeSpan.FromSeconds(1.2);
        spin.IterationBehavior = AnimationIterationBehavior.Forever;
        spin.InsertKeyFrame(0, 0);
        spin.InsertKeyFrame(1, 360, Compositor.CreateLinearEasingFunction());
        element.StartAnimation(spin);
    }

    /// <summary>Finishes the current turn of <see cref="Spin"/> and rests.</summary>
    public static void StopSpin(UIElement element)
    {
        var settle = Compositor.CreateScalarKeyFrameAnimation();
        settle.Target = "Rotation";
        settle.Duration = TimeSpan.FromMilliseconds(500);
        settle.InsertKeyFrame(1, 360, EaseOut);
        element.StartAnimation(settle);
    }

    private static void Slide(UIElement element, Vector3 to, bool animate, Vector3? from)
    {
        var slide = Compositor.CreateVector3KeyFrameAnimation();
        slide.Target = "Translation";
        slide.Duration = TimeSpan.FromMilliseconds(animate && CanMove ? 300 : 1);
        if (from is { } start)
        {
            slide.InsertKeyFrame(0, start);
        }

        slide.InsertKeyFrame(1, to, EaseOut);
        element.StartAnimation(slide);
    }

    private static ScalarKeyFrameAnimation Fade(
        float? from, float to, TimeSpan duration, CompositionEasingFunction easing, TimeSpan delay = default)
    {
        var fade = Compositor.CreateScalarKeyFrameAnimation();
        fade.Target = "Opacity";
        fade.Duration = duration;
        fade.DelayTime = delay;
        fade.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
        if (from is { } start)
        {
            fade.InsertKeyFrame(0, start);
        }

        fade.InsertKeyFrame(1, to, easing);
        return fade;
    }
}
