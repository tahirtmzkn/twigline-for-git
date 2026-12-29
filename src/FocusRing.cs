using System.Windows;
using System.Windows.Input;

namespace Twigline
{
    /// <summary>Tells which button the user has reached with Tab or the arrow keys. Only that one gets a blue frame; a click with the mouse leaves none.</summary>
    public static class FocusRing
    {
        public static readonly DependencyProperty OnProperty = DependencyProperty.RegisterAttached("On", typeof(bool), typeof(FocusRing), new PropertyMetadata(false));

        static DependencyObject current;
        static bool byKeys;

        public static bool GetOn(DependencyObject d) { return (bool)d.GetValue(OnProperty); }
        public static void SetOn(DependencyObject d, bool on) { d.SetValue(OnProperty, on); }

        static FocusRing()
        {
            EventManager.RegisterClassHandler(typeof(Window), Keyboard.PreviewKeyDownEvent, new KeyEventHandler((s, e) => byKeys = Moves(e.Key)), true);
            EventManager.RegisterClassHandler(typeof(Window), Mouse.PreviewMouseDownEvent, new MouseButtonEventHandler((s, e) => { byKeys = false; Show(null); }), true);
            EventManager.RegisterClassHandler(typeof(Window), Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((s, e) => Show(byKeys ? e.NewFocus as DependencyObject : null)), true);
        }

        /// <summary>Has to be called before the first window is shown.</summary>
        public static void Watch() { }

        static bool Moves(Key k) { return k == Key.Tab || k == Key.Left || k == Key.Right || k == Key.Up || k == Key.Down; }

        static void Show(DependencyObject d)
        {
            if (d == current) return;
            if (current != null) SetOn(current, false);
            current = d;
            if (d != null) SetOn(d, true);
        }
    }
}
