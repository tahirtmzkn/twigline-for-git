using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Twigline
{
    /// <summary>For the button under the mouse, which is filled with blue: makes the signs and texts in it white, whatever their own color is. Menus and tooltips of the button keep their colors.</summary>
    public static class LitButton
    {
        static readonly string[] Colors = { "Dim", "Accent", "RemovedText" };

        public static readonly AttachedProperty<bool> OnProperty = AvaloniaProperty.RegisterAttached<Button, bool>("On", typeof(LitButton));

        public static bool GetOn(Button b) { return b.GetValue(OnProperty); }
        public static void SetOn(Button b, bool on) { b.SetValue(OnProperty, on); }

        static LitButton()
        {
            OnProperty.Changed.AddClassHandler<Button>((b, e) =>
            {
                var content = b.Content as Control;
                Paint(b, "OnColor", (bool)e.NewValue);
                if (content == null) return;
                foreach (string c in Colors) Paint(content, c, (bool)e.NewValue);
            });
        }

        static void Paint(Control on, string color, bool white)
        {
            if (white) on.Resources[color] = Brushes.White; else on.Resources.Remove(color);
        }
    }
}
