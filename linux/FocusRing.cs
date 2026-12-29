using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Twigline
{
    /// <summary>Tells which button the user has reached with Tab or the arrow keys. Only that one gets a blue frame; a click with the mouse leaves none.</summary>
    public static class FocusRing
    {
        static StyledElement current;
        static bool byKeys;

        static FocusRing()
        {
            InputElement.KeyDownEvent.AddClassHandler<TopLevel>((s, e) => byKeys = Moves(e.Key), RoutingStrategies.Tunnel, true);
            InputElement.PointerPressedEvent.AddClassHandler<TopLevel>((s, e) => { byKeys = false; Show(null); }, RoutingStrategies.Tunnel, true);
            InputElement.GotFocusEvent.AddClassHandler<TopLevel>((s, e) => Show(byKeys ? e.Source as StyledElement : null), RoutingStrategies.Bubble, true);
        }

        /// <summary>Has to be called before the first window is shown.</summary>
        public static void Watch() { }

        static bool Moves(Key k) { return k == Key.Tab || k == Key.Left || k == Key.Right || k == Key.Up || k == Key.Down; }

        static void Show(StyledElement d)
        {
            if (d == current) return;
            if (current != null) current.Classes.Remove("ring");
            current = d;
            if (d != null) d.Classes.Add("ring");
        }
    }
}
