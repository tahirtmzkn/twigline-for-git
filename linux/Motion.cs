using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media.Transformation;

namespace Twigline
{
    /// <summary>The short animations of buttons, menus and messages. There are none if animations are turned off in the settings of Ubuntu.</summary>
    public static class Motion
    {
        const string Small = "scale(0.97)", Whole = "scale(1)";
        const int PopTime = 130, RiseTime = 350, LeaveTime = 250;

        /// <summary>Fades in the blue surface of a button that is under the mouse, and fades it out more slowly.</summary>
        public static readonly AttachedProperty<bool> LitProperty = AvaloniaProperty.RegisterAttached<Control, bool>("Lit", typeof(Motion));

        /// <summary>Makes a button a little smaller while it is pressed.</summary>
        public static readonly AttachedProperty<bool> PressedProperty = AvaloniaProperty.RegisterAttached<Control, bool>("Pressed", typeof(Motion));

        /// <summary>Lets the box of a menu grow a little each time it opens.</summary>
        public static readonly AttachedProperty<bool> PopsProperty = AvaloniaProperty.RegisterAttached<Control, bool>("Pops", typeof(Motion));

        /// <summary>Whether things may move.</summary>
        public static bool On = true;

        public static bool GetLit(Control c) { return c.GetValue(LitProperty); }
        public static void SetLit(Control c, bool on) { c.SetValue(LitProperty, on); }
        public static bool GetPressed(Control c) { return c.GetValue(PressedProperty); }
        public static void SetPressed(Control c, bool on) { c.SetValue(PressedProperty, on); }
        public static bool GetPops(Control c) { return c.GetValue(PopsProperty); }
        public static void SetPops(Control c, bool on) { c.SetValue(PopsProperty, on); }

        static Motion()
        {
            LitProperty.Changed.AddClassHandler<Control>((c, e) =>
            {
                bool on = (bool)e.NewValue;
                Over(c, on ? 80 : 160);
                c.Opacity = on ? 1 : 0;
            });
            PressedProperty.Changed.AddClassHandler<Control>((c, e) =>
            {
                bool down = (bool)e.NewValue;
                Over(c, down ? 80 : 120);
                c.RenderTransform = TransformOperations.Parse(down ? Small : Whole);
            });
            PopsProperty.Changed.AddClassHandler<Control>((c, e) => c.AttachedToVisualTree += (s, a) => Pop(c));
        }

        /// <summary>Asks the desktop whether animations are wanted. Without an answer they are on.</summary>
        public static void AskDesktop()
        {
            if (!OperatingSystem.IsLinux()) return;
            Task.Run(() =>
            {
                try
                {
                    using (Process p = Process.Start(new ProcessStartInfo("gsettings", "get org.gnome.desktop.interface enable-animations") { RedirectStandardOutput = true, RedirectStandardError = true }))
                        if (p.StandardOutput.ReadToEnd().Trim() == "false") On = false;
                }
                catch (Win32Exception) { }
            });
        }

        /// <summary>For a box that has just been opened.</summary>
        public static void Pop(Control box) { Enter(box, Small, Whole, PopTime); }

        /// <summary>For a new message: it comes up from below.</summary>
        public static void Rise(Control box)
        {
            if (box != null) Enter(box, "translateY(16px)", "translateY(0px)", RiseTime);
        }

        /// <summary>For a message that goes away. Returns after how many milliseconds it can be removed.</summary>
        public static int Leave(Control box)
        {
            if (box == null || !On) return 0;
            box.IsHitTestVisible = false;
            Over(box, LeaveTime);
            box.Opacity = 0;
            box.RenderTransform = TransformOperations.Parse("translateY(8px)");
            return LeaveTime;
        }

        static void Enter(Control box, string from, string to, int ms)
        {
            if (!On) return;
            box.Transitions = null;
            box.Opacity = 0;
            box.RenderTransform = TransformOperations.Parse(from);
            Over(box, ms);
            box.Opacity = 1;
            box.RenderTransform = TransformOperations.Parse(to);
        }

        /// <summary>Sets how long the next changes of the opacity and the transform take.</summary>
        static void Over(Control c, int ms)
        {
            if (!On) { c.Transitions = null; return; }
            var time = TimeSpan.FromMilliseconds(ms);
            if (c.Transitions == null)
                c.Transitions = new Transitions
                {
                    new DoubleTransition { Property = Visual.OpacityProperty, Easing = new QuinticEaseOut() },
                    new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Easing = new QuinticEaseOut() }
                };
            foreach (TransitionBase t in c.Transitions) t.Duration = time;
        }
    }
}
