using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Twigline
{
    /// <summary>The short animations of buttons, menus and messages. There are none if animations are turned off in Windows.</summary>
    public static class Motion
    {
        const double Small = 0.97;
        const int PopTime = 130, RiseTime = 350, LeaveTime = 250;

        /// <summary>Fades in the blue surface of a button that is under the mouse, and fades it out more slowly.</summary>
        public static readonly DependencyProperty LitProperty = DependencyProperty.RegisterAttached("Lit", typeof(bool), typeof(Motion),
            new PropertyMetadata(false, (d, e) => Fade((UIElement)d, (bool)e.NewValue ? 1 : 0, (bool)e.NewValue ? 80 : 160)));

        /// <summary>Makes a button a little smaller while it is pressed.</summary>
        public static readonly DependencyProperty PressedProperty = DependencyProperty.RegisterAttached("Pressed", typeof(bool), typeof(Motion),
            new PropertyMetadata(false, (d, e) => Press((UIElement)d, (bool)e.NewValue)));

        /// <summary>Lets the box of a menu grow a little each time it opens.</summary>
        public static readonly DependencyProperty PopsProperty = DependencyProperty.RegisterAttached("Pops", typeof(bool), typeof(Motion),
            new PropertyMetadata(false, (d, e) => ((FrameworkElement)d).Loaded += (s, a) => Pop((UIElement)s)));

        /// <summary>Whether things may move.</summary>
        public static bool On { get { return SystemParameters.ClientAreaAnimation; } }

        public static bool GetLit(DependencyObject d) { return (bool)d.GetValue(LitProperty); }
        public static void SetLit(DependencyObject d, bool on) { d.SetValue(LitProperty, on); }
        public static bool GetPressed(DependencyObject d) { return (bool)d.GetValue(PressedProperty); }
        public static void SetPressed(DependencyObject d, bool on) { d.SetValue(PressedProperty, on); }
        public static bool GetPops(DependencyObject d) { return (bool)d.GetValue(PopsProperty); }
        public static void SetPops(DependencyObject d, bool on) { d.SetValue(PopsProperty, on); }

        /// <summary>For a box that has just been opened.</summary>
        public static void Pop(UIElement box)
        {
            Go(box, UIElement.OpacityProperty, 0, 1, PopTime);
            Scale(box, Small, 1, PopTime);
        }

        /// <summary>For a new message: it comes up from below.</summary>
        public static void Rise(UIElement box)
        {
            if (box == null) return;
            Go(box, UIElement.OpacityProperty, 0, 1, RiseTime);
            Go(Shift(box), TranslateTransform.YProperty, 16, 0, RiseTime);
        }

        /// <summary>For a message that goes away. Returns after how many milliseconds it can be removed.</summary>
        public static int Leave(UIElement box)
        {
            if (box == null || !On) return 0;
            box.IsHitTestVisible = false;
            Fade(box, 0, LeaveTime);
            Go(Shift(box), TranslateTransform.YProperty, 0, 8, LeaveTime);
            return LeaveTime;
        }

        static void Press(UIElement button, bool down)
        {
            var now = button.RenderTransform as ScaleTransform;
            Scale(button, now == null ? 1 : now.ScaleX, down ? Small : 1, down ? 80 : 120);
        }

        static void Fade(UIElement e, double to, int ms) { Go(e, UIElement.OpacityProperty, e.Opacity, to, ms); }

        static TranslateTransform Shift(UIElement e)
        {
            var t = e.RenderTransform as TranslateTransform;
            if (t == null || t.IsFrozen) e.RenderTransform = t = new TranslateTransform();
            return t;
        }

        static void Scale(UIElement e, double from, double to, int ms)
        {
            var t = e.RenderTransform as ScaleTransform;
            if (t == null || t.IsFrozen) e.RenderTransform = t = new ScaleTransform();
            Go(t, ScaleTransform.ScaleXProperty, from, to, ms);
            Go(t, ScaleTransform.ScaleYProperty, from, to, ms);
        }

        /// <summary>The value itself changes at once and the animation only covers it, so nothing is left behind when it ends.</summary>
        static void Go(DependencyObject o, DependencyProperty p, double from, double to, int ms)
        {
            o.SetValue(p, to);
            ((IAnimatable)o).BeginAnimation(p, !On ? null : new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms))
            {
                EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            });
        }
    }
}
