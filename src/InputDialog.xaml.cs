using System;
using System.Windows;

namespace Twigline
{
    public partial class InputDialog : Window
    {
        public InputDialog(Window owner, string title, string info, string labelA, string labelB, string ok)
        {
            InitializeComponent();
            Owner = owner;
            Title = title;
            Info.Text = info;
            LabelA.Text = labelA;
            LabelB.Text = labelB ?? "";
            if (labelB == null) { LabelB.Visibility = BoxB.Visibility = Visibility.Collapsed; BRequired = false; }
            OkBtn.Content = ok;
            Native.ColorTitleBar(this);
            Width = Width * AppTheme.Size / 100;
            Loaded += (s, e) => { if (labelB != null && A != "" && B == "") BoxB.Focus(); else BoxA.Focus(); };
        }

        /// <summary>A yes/cancel question without input fields.</summary>
        public static bool Confirm(Window owner, string title, string question, string ok, bool danger = false)
        {
            bool ignored;
            return Confirm(owner, title, question, ok, danger, null, out ignored);
        }

        /// <param name="check">Text of a check box below the question, or null.</param>
        public static bool Confirm(Window owner, string title, string question, string ok, bool danger, string check, out bool isChecked)
        {
            var d = new InputDialog(owner, title, question, "", "", ok);
            d.LabelA.Visibility = d.BoxA.Visibility = d.LabelB.Visibility = d.BoxB.Visibility = Visibility.Collapsed;
            d.confirm = true;
            if (check != null) d.ShowCheck(check, false);
            if (danger)
            {
                d.OkBtn.Background = Palette.Brush("#B03A42");
                d.OkBtn.IsDefault = false;
                d.Loaded += (s, e) => d.CancelBtn.Focus();
            }
            bool yes = d.ShowDialog() == true;
            isChecked = d.Checked;
            return yes;
        }

        bool confirm;

        public string A { get { return BoxA.Text.Trim(); } set { BoxA.Text = value; } }
        public string B { get { return BoxB.Text.Trim(); } set { BoxB.Text = value; } }
        public bool BRequired = true;

        /// <summary>Validates the first field; returns an error text or null.</summary>
        public Func<string, string> Validate;

        /// <summary>Adds a button that picks a folder for the second field.</summary>
        public void ShowBrowse() { BrowseBtn.Visibility = Visibility.Visible; }

        void Browse_Click(object sender, RoutedEventArgs e)
        {
            string p = Native.PickFolder(this, LabelB.Text);
            if (p != null) B = p;
        }

        public void ShowCheck(string text, bool value)
        {
            Check.Content = text;
            Check.IsChecked = value;
            Check.Visibility = Visibility.Visible;
        }

        public bool Checked { get { return Check.IsChecked == true; } }

        void Ok_Click(object sender, RoutedEventArgs e)
        {
            if (confirm) { DialogResult = true; return; }
            if (A == "") { BoxA.Focus(); return; }
            string error = Validate == null ? null : Validate(A);
            if (error != null)
            {
                ErrorLine.Text = error;
                ErrorLine.Visibility = Visibility.Visible;
                BoxA.Focus();
                return;
            }
            if (BRequired && B == "") { BoxB.Focus(); return; }
            DialogResult = true;
        }
    }
}
