using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Twigline
{
    public enum MessageKind { Done, Info, Error }

    /// <summary>A message box in the lower left corner of the window.</summary>
    public class Message
    {
        static readonly Themed<SolidColorBrush>[] Colors = { Palette.Brush("#3FAE6E", "#2A8250"), Palette.Brush("#2BB6D6", "#1088A8"), Palette.Brush("#E0555A", "#C4303A") };

        public MessageKind Kind;
        public string Source;
        /// <summary>The new version of Twigline this message is about, else null.</summary>
        public string Version;
        public string Title { get; set; }
        public string Details { get; set; }
        public string ActionText { get; set; }
        public Func<Task> Action;
        public DispatcherTimer Timer;
        /// <summary>The message is fading out and no longer counts.</summary>
        public bool Leaving;

        public Brush Color { get { return ColorOf(Kind); } }
        public string Glyph { get { return GlyphOf(Kind); } }
        public Visibility DetailsVis { get { return string.IsNullOrEmpty(Details) ? Visibility.Collapsed : Visibility.Visible; } }
        public Visibility ActionVis { get { return ActionText == null ? Visibility.Collapsed : Visibility.Visible; } }
        public string ActionTip { get { return Version != null ? Updates.PageOf(Version) : "Puts all changes aside, including new files. Bring them back with Pop."; } }
        public Visibility OkVis { get { return Kind == MessageKind.Error ? Visibility.Visible : Visibility.Collapsed; } }

        public static Brush ColorOf(MessageKind kind) { return Colors[(int)kind]; }
        public static string GlyphOf(MessageKind kind) { return kind == MessageKind.Done ? "\uE73E" : kind == MessageKind.Info ? "\uE946" : "\uE783"; }

        /// <summary>Tells about a new version, with a button that opens its page.</summary>
        public static Message Update(string version)
        {
            return new Message { Kind = MessageKind.Info, Version = version, Title = "Twigline " + version + " is available", Details = "You are using " + Updates.Own + ".", ActionText = "Get " + version };
        }

        /// <summary>Lines of git that say nothing about the reason.</summary>
        static readonly Regex Noise = new Regex(@"^(\s*|Aborting|Rebasing \(\d+/\d+\)|Merge with strategy \w+ failed\.|Updating [0-9a-f]+\.\.[0-9a-f]+)$");

        /// <summary>The first line of an error becomes the title, without the "error:" git puts in front. Fetched branches and hints before the error are left out.</summary>
        public static Message Error(string text)
        {
            string[] raw = text.Replace("\r\n", "\n").Split('\r', '\n').SkipWhile(l => Noise.IsMatch(l)).DefaultIfEmpty("").ToArray();
            if (Regex.IsMatch(raw[0], "^(From|hint:) ")) raw = raw.SkipWhile(l => !Regex.IsMatch(l, "^(error|fatal): ")).DefaultIfEmpty(text).ToArray();
            string[] lines = raw.Where(l => !Noise.IsMatch(l)).Select(l => Regex.Replace(l, "^(error|fatal): ", "").Replace("\t", "  ").TrimEnd()).ToArray();
            string title = lines.Length == 0 ? "The operation failed." : lines[0];
            return new Message { Kind = MessageKind.Error, Title = char.ToUpper(title[0]) + title.Substring(1), Details = string.Join("\n", lines.Skip(1)) };
        }
    }

    /// <summary>Messages: results go away by themselves, errors stay until they are closed.</summary>
    public partial class MainWindow
    {
        const int MaxMessages = 4;

        readonly ObservableCollection<Message> messages = new ObservableCollection<Message>();
        bool onlyInfo;

        void ShowError(string text, string source = null)
        {
            Message m = Message.Error(text);
            m.Source = source;
            Show(m);
        }

        /// <summary>Shows a message for a few seconds; the status bar keeps it.</summary>
        void Tell(string text, MessageKind kind = MessageKind.Info)
        {
            StatusText.Text = text;
            Show(new Message { Kind = kind, Title = text });
        }

        void Show(Message m)
        {
            foreach (Message same in messages.Where(x => x.Kind == m.Kind && (x.Title == m.Title && x.Details == m.Details || x.Source != null && x.Source == m.Source)).ToList()) Remove(same);
            while (messages.Count >= MaxMessages) Remove(messages.FirstOrDefault(x => x.Kind != MessageKind.Error) ?? messages[0]);
            messages.Add(m);
            RiseMessage(m);
            Keep(m);
            if (m.Kind == MessageKind.Error) return;
            m.Timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(m.Version != null ? 20 : Math.Min(10, 4 + m.Title.Length / 25)) };
            m.Timer.Tick += (s, e) =>
            {
                FrameworkElement box = BoxOf(MessageList, m);
                if (box == null || !box.IsMouseOver) Dismiss(m);
                else m.Timer.Interval = TimeSpan.FromSeconds(2);
            };
            m.Timer.Start();
        }

        void RiseMessage(Message m)
        {
            MessageList.UpdateLayout();
            Motion.Rise(BoxOf(MessageList, m));
        }

        /// <summary>Lets a message fade out before it is removed.</summary>
        void Dismiss(Message m)
        {
            if (m.Leaving) return;
            m.Leaving = true;
            int wait = Motion.Leave(BoxOf(MessageList, m));
            if (wait == 0) { Remove(m); return; }
            if (m.Timer != null) m.Timer.Stop();
            m.Timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(wait) };
            m.Timer.Tick += (s, e) => Remove(m);
            m.Timer.Start();
        }

        void Remove(Message m)
        {
            if (m.Timer != null) m.Timer.Stop();
            messages.Remove(m);
        }

        /// <summary>An error is out of date once the same operation has worked.</summary>
        void ForgetErrors(string source)
        {
            foreach (Message m in messages.Where(x => x.Kind == MessageKind.Error && x.Source == source).ToList()) Dismiss(m);
        }

        /// <summary>Adds a button to the error of an operation that uncommitted changes got in the way of.</summary>
        void OfferStash(string source, string button, Func<Task> retry)
        {
            if (snap == null || snap.Status.Head == null || snap.Status.Op != RepoOp.None) return;
            Message m = messages.LastOrDefault(x => !x.Leaving && x.Kind == MessageKind.Error && x.Source == source
                && Regex.IsMatch(x.Title, "would be overwritten by|You have unstaged changes|index contains uncommitted changes"));
            if (m == null) return;
            m.ActionText = button;
            m.Action = retry;
            int at = messages.IndexOf(m);
            messages.RemoveAt(at);
            messages.Insert(at, m);
            RiseMessage(m);
        }

        /// <summary>After a move to another commit, branch or repository the offered solutions no longer fit.</summary>
        void DropOffers()
        {
            foreach (Message m in messages.Where(x => x.Action != null).ToList()) Dismiss(m);
        }

        async void MessageAction_Click(object sender, RoutedEventArgs e)
        {
            var m = (Message)((FrameworkElement)sender).DataContext;
            if (m.Leaving) return;
            if (m.Version != null) { Dismiss(m); OpenVersion(m.Version); return; }
            if (busy) return;
            Dismiss(m);
            await m.Action();
        }

        void MessageClose_Click(object sender, RoutedEventArgs e) { Dismiss((Message)((FrameworkElement)sender).DataContext); }
    }
}
