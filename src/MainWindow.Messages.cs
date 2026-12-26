using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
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
        static readonly Brush[] Colors = { Palette.Brush("#3FAE6E"), Palette.Brush("#2BB6D6"), Palette.Brush("#E0555A") };

        public MessageKind Kind;
        public string Source;   // the operation that failed
        public string Title { get; set; }
        public string Details { get; set; }
        public DispatcherTimer Timer;

        public Brush Color { get { return Colors[(int)Kind]; } }
        public string Glyph { get { return Kind == MessageKind.Done ? "\uE73E" : Kind == MessageKind.Info ? "\uE946" : "\uE783"; } }
        public Visibility DetailsVis { get { return string.IsNullOrEmpty(Details) ? Visibility.Collapsed : Visibility.Visible; } }
        public Visibility OkVis { get { return Kind == MessageKind.Error ? Visibility.Visible : Visibility.Collapsed; } }

        /// <summary>The first line of an error becomes the title, without the "error:" git puts in front.</summary>
        public static Message Error(string text)
        {
            string[] lines = text.Replace("\r", "").Split('\n').Select(l => l.Replace("\t", "  ").TrimEnd()).Where(l => l != "" && l != "Aborting").ToArray();
            string title = lines.Length == 0 ? "The operation failed." : Regex.Replace(lines[0], "^(error|fatal): ", "");
            return new Message { Kind = MessageKind.Error, Title = char.ToUpper(title[0]) + title.Substring(1), Details = string.Join("\n", lines.Skip(1)) };
        }
    }

    // Messages: results go away by themselves, errors stay until they are closed
    public partial class MainWindow
    {
        const int MaxMessages = 4;

        readonly ObservableCollection<Message> messages = new ObservableCollection<Message>();
        bool onlyInfo;   // set by an operation that ended without doing anything, such as a cancelled push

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
            foreach (Message same in messages.Where(x => x.Kind == m.Kind && (x.Title == m.Title && x.Details == m.Details || x.Source != null && x.Source == m.Source)).ToList()) Dismiss(same);
            // Results make room first; an error only when there is nothing else left
            while (messages.Count >= MaxMessages) Dismiss(messages.FirstOrDefault(x => x.Kind != MessageKind.Error) ?? messages[0]);
            messages.Add(m);
            if (m.Kind == MessageKind.Error) return;
            m.Timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Min(10, 4 + m.Title.Length / 25)) };
            m.Timer.Tick += (s, e) =>
            {
                var box = MessageList.ItemContainerGenerator.ContainerFromItem(m) as UIElement;
                if (box == null || !box.IsMouseOver) Dismiss(m);
                else m.Timer.Interval = TimeSpan.FromSeconds(2);   // still being read
            };
            m.Timer.Start();
        }

        void Dismiss(Message m)
        {
            if (m.Timer != null) m.Timer.Stop();
            messages.Remove(m);
        }

        /// <summary>An error is out of date once the same operation has worked.</summary>
        void ForgetErrors(string source)
        {
            foreach (Message m in messages.Where(x => x.Kind == MessageKind.Error && x.Source == source).ToList()) Dismiss(m);
        }

        void MessageClose_Click(object sender, RoutedEventArgs e) { Dismiss((Message)((FrameworkElement)sender).DataContext); }
    }
}
