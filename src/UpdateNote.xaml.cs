using System;
using System.Windows;
using System.Windows.Threading;

namespace Twigline
{
    /// <summary>A small notification in the corner of the screen that tells about a new version after the main window was closed. It goes away by itself.</summary>
    public partial class UpdateNote : Window
    {
        const int Seconds = 8;

        readonly string page;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Seconds) };

        public UpdateNote(string version)
        {
            InitializeComponent();
            page = Updates.PageOf(version);
            Message m = Message.Update(version);
            Head.Text = m.Title;
            Info.Text = m.Details;
            GetBtn.Content = m.ActionText;
            Loaded += (s, e) => Place();
            Closed += (s, e) => timer.Stop();
            timer.Tick += (s, e) =>
            {
                FrameworkElement box = Card;
                if (box.IsMouseOver) timer.Interval = TimeSpan.FromSeconds(2);
                else Close();
            };
            timer.Start();
        }

        void Get_Click(object sender, RoutedEventArgs e)
        {
            if (Native.OpenLink(page)) Close();
            else Info.Text = page;
        }

        void Close_Click(object sender, RoutedEventArgs e) { Close(); }
    }
}
