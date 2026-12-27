using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Twigline
{
    /// <summary>The menu for the theme and the size of the text.</summary>
    public partial class MainWindow
    {
        const double SmallestWidth = 1000, SmallestHeight = 520;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern short VkKeyScan(char c);

        void Look_Click(object sender, RoutedEventArgs e)
        {
            var m = new ContextMenu { PlacementTarget = LookBtn, Placement = PlacementMode.Bottom };
            AddChoice(m, "Dark theme", !Theme.Light, () => ChangeLook(false, Theme.Size));
            AddChoice(m, "Light theme", Theme.Light, () => ChangeLook(true, Theme.Size));
            AddLine(m);
            foreach (int size in Theme.Sizes)
            {
                int s = size;
                AddChoice(m, "Text size " + s + "%", Theme.Size == s, () => ChangeLook(Theme.Light, s));
            }
            m.IsOpen = true;
        }

        static void AddChoice(ContextMenu m, string text, bool on, Action choose)
        {
            MenuItem i = AddItem(m, text, () => { choose(); return Task.FromResult(0); });
            i.IsCheckable = true;
            i.IsChecked = on;
        }

        void ChangeLook(bool light, int size)
        {
            if (light == Theme.Light && size == Theme.Size) return;
            bool colors = light != Theme.Light;
            HideLabels();
            Theme.Set(light, size);
            Settings.LightTheme = light;
            Settings.TextSize = size;
            Theme.Fit(this, SmallestWidth, SmallestHeight);
            if (!colors) return;
            Native.ColorTitleBar(this);
            LabelList.ItemsSource = null;
            bool was = updating;
            updating = true;
            Recolor(this);
            updating = was;
        }

        /// <summary>Rebuilds the rows of all lists and draws everything again that takes its colors from code.</summary>
        static void Recolor(DependencyObject o)
        {
            var list = o as ItemsControl;
            if (list != null && list.ItemsSource != null)
            {
                ScrollViewer sv = FindScroll(list);
                double x = sv == null ? 0 : sv.HorizontalOffset, y = sv == null ? 0 : sv.VerticalOffset;
                list.Items.Refresh();
                if (sv == null) return;
                sv.ScrollToHorizontalOffset(x);
                sv.ScrollToVerticalOffset(y);
                return;
            }
            if (o is ImageCompare || o is ResultBack) ((UIElement)o).InvalidateVisual();
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) Recolor(VisualTreeHelper.GetChild(o, i));
        }

        /// <param name="step">1 for the next larger size, -1 for the next smaller one, 0 for the normal size.</param>
        void StepTextSize(int step)
        {
            int at = Array.IndexOf(Theme.Sizes, Theme.Size) + step;
            int size = step == 0 ? 100 : Theme.Sizes[Math.Max(0, Math.Min(Theme.Sizes.Length - 1, at))];
            ChangeLook(Theme.Light, size);
            StatusText.Text = "Text size " + size + "%";
        }

        /// <summary>Ctrl with plus, minus or zero. Plus and minus are on other keys in some keyboard layouts.</summary>
        bool SizeKey(Key key)
        {
            if ((Keyboard.Modifiers & ~ModifierKeys.Shift) != ModifierKeys.Control) return false;
            bool shift = Keyboard.Modifiers != ModifierKeys.Control;
            if (key == Key.Add || key == Key.OemPlus || Types(key, shift, '+')) StepTextSize(1);
            else if (key == Key.Subtract || key == Key.OemMinus || Types(key, shift, '-')) StepTextSize(-1);
            else if (!shift && (key == Key.D0 || key == Key.NumPad0)) StepTextSize(0);
            else return false;
            return true;
        }

        static bool Types(Key key, bool shift, char c)
        {
            short scan = VkKeyScan(c);
            return scan != -1 && (scan & 0xFF) == KeyInterop.VirtualKeyFromKey(key) && scan >> 8 == (shift ? 1 : 0);
        }

        /// <summary>Marks a button whose view or option is on.</summary>
        internal static void MarkOn(Button b, bool on)
        {
            if (on) b.SetResourceReference(BackgroundProperty, "Sel");
            else b.Background = Brushes.Transparent;
        }
    }
}
