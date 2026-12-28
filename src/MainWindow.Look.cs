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

        void Look_Click(object sender, RoutedEventArgs e)
        {
            var m = new ContextMenu { PlacementTarget = LookBtn, Placement = PlacementMode.Bottom };
            AddChoice(m, "Dark theme", !AppTheme.Light, () => ChangeLook(false, AppTheme.Size));
            AddChoice(m, "Light theme", AppTheme.Light, () => ChangeLook(true, AppTheme.Size));
            AddLine(m);
            foreach (int size in AppTheme.Sizes)
            {
                int s = size;
                AddChoice(m, "Text size " + s + "%", AppTheme.Size == s, () => ChangeLook(AppTheme.Light, s));
            }
            OpenMenu(m);
        }

        static void AddChoice(ContextMenu m, string text, bool on, Action choose)
        {
            MenuItem i = AddItem(m, text, () => { choose(); return Task.FromResult(0); });
            i.IsCheckable = true;
            i.IsChecked = on;
        }

        void ChangeLook(bool light, int size)
        {
            if (light == AppTheme.Light && size == AppTheme.Size) return;
            bool colors = light != AppTheme.Light;
            HideLabels();
            AppTheme.Set(light, size);
            Settings.LightTheme = light;
            Settings.TextSize = size;
            AppTheme.Fit(this, SmallestWidth, SmallestHeight);
            if (!colors) return;
            Native.ColorTitleBar(this);
            LabelList.ItemsSource = null;
            bool was = updating;
            updating = true;
            Recolor(this);
            updating = was;
        }

        /// <param name="step">1 for the next larger size, -1 for the next smaller one, 0 for the normal size.</param>
        void StepTextSize(int step)
        {
            int at = Array.IndexOf(AppTheme.Sizes, AppTheme.Size) + step;
            int size = step == 0 ? 100 : AppTheme.Sizes[Math.Max(0, Math.Min(AppTheme.Sizes.Length - 1, at))];
            ChangeLook(AppTheme.Light, size);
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

    }
}
