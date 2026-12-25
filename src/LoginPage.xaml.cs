using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Twigline
{
    public partial class LoginPage : UserControl
    {
        ProfileStore store;
        Profile editing;       // null: new profile
        public event Action<Profile> SignedIn;

        public LoginPage() { InitializeComponent(); }

        public void Open(ProfileStore s)
        {
            store = s;
            Remember.IsChecked = store.RememberedId != "";
            Visibility = Visibility.Visible;
            if (store.Items.Count == 0) ShowForm(null); else ShowPicker();
        }

        void ShowPicker()
        {
            Subtitle.Text = "Choose the Git profile to work with.";
            Profiles.ItemsSource = store.Items.ToList();
            EditPanel.Visibility = Visibility.Collapsed;
            PickPanel.Visibility = Visibility.Visible;
        }

        void ShowForm(Profile p)
        {
            editing = p;
            Subtitle.Text = p != null ? "Edit profile" : store.Items.Count == 0
                ? "Create your Git profile to get started. Your commits will carry this name and email." : "New profile";
            NameBox.Text = p == null ? "" : p.Name;
            EmailBox.Text = p == null ? "" : p.Email;
            UserBox.Text = p == null ? "" : p.Username;
            KeyBox.Text = p == null ? "" : p.SshKey;
            FormError.Visibility = Visibility.Collapsed;
            FormCancel.Visibility = store.Items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            PickPanel.Visibility = Visibility.Collapsed;
            EditPanel.Visibility = Visibility.Visible;
            Dispatcher.BeginInvoke(new Action(() => NameBox.Focus()));
        }

        static Profile Of(object sender) { return (Profile)((FrameworkElement)sender).DataContext; }

        void SignIn_Click(object sender, RoutedEventArgs e)
        {
            Profile p = Of(sender);
            store.RememberedId = Remember.IsChecked == true ? p.Id : "";
            store.Save();
            SignedIn(p);
        }

        void New_Click(object sender, RoutedEventArgs e) { ShowForm(null); }
        void Edit_Click(object sender, RoutedEventArgs e) { ShowForm(Of(sender)); }
        void FormCancel_Click(object sender, RoutedEventArgs e) { ShowPicker(); }

        void Delete_Click(object sender, RoutedEventArgs e)
        {
            Profile p = Of(sender);
            if (!InputDialog.Confirm(Window.GetWindow(this), "Delete profile",
                "Delete the profile \"" + p.Name + "\" from Twigline? Repositories and commits are not affected.", "Delete")) return;
            store.Items.Remove(p);
            if (store.RememberedId == p.Id) store.RememberedId = "";
            store.Save();
            Open(store);
        }

        void Browse_Click(object sender, RoutedEventArgs e)
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = "Select an SSH private key", Filter = "All files|*.*" };
            string ssh = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
            if (Directory.Exists(ssh)) d.InitialDirectory = ssh;
            if (d.ShowDialog(Window.GetWindow(this)) == true) KeyBox.Text = d.FileName;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Enter && e.OriginalSource is TextBox) { Save_Click(null, null); e.Handled = true; }
            base.OnKeyDown(e);
        }

        static string Clean(TextBox b) { return b.Text.Replace('\t', ' ').Trim(); }

        void Save_Click(object sender, RoutedEventArgs e)
        {
            string name = Clean(NameBox), mail = Clean(EmailBox), user = Clean(UserBox).TrimStart('@'), key = Clean(KeyBox).Trim('"');
            string err = name == "" ? "Enter a name."
                : mail.IndexOf('@') < 1 || mail.EndsWith("@") || mail.Any(c => char.IsWhiteSpace(c) || c == '<' || c == '>') ? "Enter a valid email address."
                : key.EndsWith(".pub", StringComparison.OrdinalIgnoreCase) ? "Select the private key, not the .pub file."
                : key != "" && !File.Exists(key) ? "SSH key file not found." : null;
            if (err != null)
            {
                FormError.Text = err;
                FormError.Visibility = Visibility.Visible;
                return;
            }
            Profile p = editing ?? new Profile();
            p.Name = name; p.Email = mail; p.Username = user; p.SshKey = key;
            if (editing == null) store.Items.Add(p);
            store.Save();
            ShowPicker();
        }
    }
}
