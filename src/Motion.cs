using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MoreBetter
{
    // Short on purpose, and skipped when Windows has animations turned off.
    static class Motion
    {
        public static bool? Force;
        static readonly IEasingFunction Ease = new QuinticEase();

        public static bool Allowed { get { return Force ?? SystemParameters.ClientAreaAnimation; } }

        // Every animation ends on the plain value, so nothing stays blurred or offset.
        static AnimationTimeline Run(double from, double to, int ms, int delay)
        {
            var a = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, TimeSpan.Zero));
            if (delay > 0) a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, TimeSpan.FromMilliseconds(delay)));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(to, TimeSpan.FromMilliseconds(delay + ms), Ease));
            return a;
        }

        public static void Enter(UIElement x, double fromX, double fromY, int ms = 260, int delay = 0)
        {
            if (!Allowed) return;
            var move = new TranslateTransform();
            x.RenderTransform = move;
            x.BeginAnimation(UIElement.OpacityProperty, Run(0, (double)x.GetAnimationBaseValue(UIElement.OpacityProperty), ms, delay));
            if (fromX != 0) move.BeginAnimation(TranslateTransform.XProperty, Run(fromX, 0, ms, delay));
            if (fromY != 0) move.BeginAnimation(TranslateTransform.YProperty, Run(fromY, 0, ms, delay));
        }

        public static void Shift(UIElement x, double fromY)
        {
            if (!Allowed) return;
            var move = new TranslateTransform();
            x.RenderTransform = move;
            move.BeginAnimation(TranslateTransform.YProperty, Run(fromY, 0, 240, 0));
        }

        public static void Cascade(System.Windows.Controls.Panel list)
        {
            for (int i = 0; i < list.Children.Count; i++) Enter(list.Children[i], 0, 10, 240, Math.Min(i, 7) * 35);
        }

        public static void Pop(UIElement x)
        {
            if (!Allowed) return;
            var size = new ScaleTransform(1, 1);
            x.RenderTransformOrigin = new Point(.5, .5);
            x.RenderTransform = size;
            x.BeginAnimation(UIElement.OpacityProperty, Run(0, 1, 200, 0));
            size.BeginAnimation(ScaleTransform.ScaleXProperty, Run(.7, 1, 240, 0));
            size.BeginAnimation(ScaleTransform.ScaleYProperty, Run(.7, 1, 240, 0));
        }

        // The value stays at the end.
        public static void Glide(Animatable x, DependencyProperty property, double from, double to, int ms)
        {
            x.BeginAnimation(property, null);
            x.SetValue(property, to);
            if (Allowed) x.BeginAnimation(property, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase(), FillBehavior = FillBehavior.Stop });
        }

        // Starts from what is shown now, so it can be interrupted at any time.
        public static void Glide<T>(T x, DependencyProperty property, double to, int ms = 260) where T : DependencyObject, IAnimatable
        {
            double from = (double)x.GetValue(property);
            if (from == to && (double)x.GetAnimationBaseValue(property) == to) return;
            x.BeginAnimation(property, null);
            x.SetValue(property, to);
            if (Allowed && !double.IsNaN(from)) x.BeginAnimation(property, Run(from, to, ms, 0));
        }
    }

    public static class Look
    {
        public static readonly DependencyProperty IconProperty = DependencyProperty.RegisterAttached("Icon", typeof(Geometry), typeof(Look));
        public static Geometry GetIcon(DependencyObject x) { return (Geometry)x.GetValue(IconProperty); }
        public static void SetIcon(DependencyObject x, Geometry value) { x.SetValue(IconProperty, value); }
    }
}
