global using Brush = Avalonia.Media.Brush;
global using Button = Avalonia.Controls.Button;
global using ButtonBase = Avalonia.Controls.Button;
global using CheckBox = Avalonia.Controls.CheckBox;
global using Color = Avalonia.Media.Color;
global using ColumnDefinition = Avalonia.Controls.ColumnDefinition;
global using ContextMenu = Avalonia.Controls.ContextMenu;
global using DependencyObject = Avalonia.AvaloniaObject;
global using DispatcherPriority = Avalonia.Threading.DispatcherPriority;
global using DispatcherTimer = Avalonia.Threading.DispatcherTimer;
global using DragCompletedEventArgs = Avalonia.Input.VectorEventArgs;
global using DragDeltaEventArgs = Avalonia.Input.VectorEventArgs;
global using FontWeight = Avalonia.Media.FontWeight;
global using FrameworkElement = Avalonia.Controls.Control;
global using Geometry = Avalonia.Media.Geometry;
global using Grid = Avalonia.Controls.Grid;
global using GridLength = Avalonia.Controls.GridLength;
global using GridUnitType = Avalonia.Controls.GridUnitType;
global using HorizontalAlignment = Avalonia.Layout.HorizontalAlignment;
global using IInputElement = Avalonia.Input.IInputElement;
global using ImageSource = Avalonia.Media.IImage;
global using ItemsControl = Avalonia.Controls.ItemsControl;
global using Key = Avalonia.Input.Key;
global using KeyEventArgs = Avalonia.Input.KeyEventArgs;
global using MenuItem = Avalonia.Controls.MenuItem;
global using ModifierKeys = Avalonia.Input.KeyModifiers;
global using MouseButton = Avalonia.Input.MouseButton;
global using MouseButtonEventArgs = Avalonia.Input.PointerEventArgs;
global using MouseEventArgs = Avalonia.Input.PointerEventArgs;
global using MouseWheelEventArgs = Avalonia.Input.PointerWheelEventArgs;
global using Panel = Avalonia.Controls.Panel;
global using PlacementMode = Avalonia.Controls.PlacementMode;
global using Point = Avalonia.Point;
global using Rect = Avalonia.Rect;
global using RoutedEventArgs = Avalonia.Interactivity.RoutedEventArgs;
global using Run = Avalonia.Controls.Documents.Run;
global using ScrollBar = Avalonia.Controls.Primitives.ScrollBar;
global using SelectionChangedEventArgs = Avalonia.Controls.SelectionChangedEventArgs;
global using SelectionMode = Avalonia.Controls.SelectionMode;
global using Separator = Avalonia.Controls.Separator;
global using Size = Avalonia.Size;
global using SolidColorBrush = Avalonia.Media.SolidColorBrush;
global using TextBlock = Avalonia.Controls.TextBlock;
global using TextBoxBase = Avalonia.Controls.TextBox;
global using TextDecorationCollection = Avalonia.Media.TextDecorationCollection;
global using TextDecorations = Avalonia.Media.TextDecorations;
global using Thickness = Avalonia.Thickness;
global using Thumb = Avalonia.Controls.Primitives.Thumb;
global using UIElement = Avalonia.Controls.Control;
global using Visual = Avalonia.Visual;

using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;

/// <summary>The members that the shared files use from WPF, on top of the controls of Avalonia.</summary>
static class Compat
{
    extension(Visual v)
    {
        public System.Windows.Visibility Visibility
        {
            get { return v.IsVisible ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed; }
            set { v.IsVisible = value == System.Windows.Visibility.Visible; }
        }

        public double ActualWidth { get { return v.Bounds.Width; } }
        public double ActualHeight { get { return v.Bounds.Height; } }
    }

    extension(Avalonia.Controls.Control c)
    {
        public object ToolTip { get { return Avalonia.Controls.ToolTip.GetTip(c); } set { Avalonia.Controls.ToolTip.SetTip(c, value); } }
        public bool IsMouseOver { get { return c.IsPointerOver; } }
        public bool IsKeyboardFocused { get { return c.IsFocused; } }

        public Point TranslatePoint(Point p, Visual to) { return Avalonia.VisualExtensions.TranslatePoint(c, p, to) ?? new Point(); }

        public void CaptureMouse() { if (System.Windows.Input.Mouse.Pointer != null) System.Windows.Input.Mouse.Pointer.Capture(c); }

        public void ReleaseMouseCapture()
        {
            IPointer p = System.Windows.Input.Mouse.Pointer;
            if (p != null && p.Captured == c) p.Capture(null);
        }
    }

    extension(Panel p)
    {
        public Controls InternalChildren { get { return p.Children; } }
        public static void SetZIndex(Avalonia.Controls.Control c, int z) { c.ZIndex = z; }
    }

    extension(PlacementMode)
    {
        public static PlacementMode MousePoint { get { return PlacementMode.Pointer; } }
    }

    extension(MenuItem i)
    {
        public bool IsCheckable
        {
            get { return i.ToggleType == MenuItemToggleType.CheckBox; }
            set { i.ToggleType = value ? MenuItemToggleType.CheckBox : MenuItemToggleType.None; }
        }
    }

    extension(RoutedEventArgs e)
    {
        public object OriginalSource { get { return e.Source; } }
    }

    extension(PointerEventArgs e)
    {
        public int ClickCount { get { return e is PointerPressedEventArgs ? ((PointerPressedEventArgs)e).ClickCount : 1; } }
        public MouseButton ChangedButton { get { return e.Properties.PointerUpdateKind.GetMouseButton(); } }

        public System.Windows.Input.MouseButtonState LeftButton
        {
            get { return e.Properties.IsLeftButtonPressed ? System.Windows.Input.MouseButtonState.Pressed : System.Windows.Input.MouseButtonState.Released; }
        }
    }

    extension(KeyEventArgs e)
    {
        public Key SystemKey { get { return e.Key; } }
    }

    extension(VectorEventArgs e)
    {
        public double HorizontalChange { get { return e.Vector.X; } }
        public double VerticalChange { get { return e.Vector.Y; } }
    }

    extension(Dispatcher d)
    {
        public void BeginInvoke(Action action) { d.Post(action); }
        public void BeginInvoke(DispatcherPriority priority, Action action) { d.Post(action, priority); }
    }

    extension(IClipboard c)
    {
        public void SetDataObject(string text, bool copy) { Task done = c.SetTextAsync(text); }
    }

    extension(SolidColorBrush b)
    {
        /// <summary>Avalonia has no frozen brushes; nothing has to be done.</summary>
        public void Freeze() { }
    }
}

namespace System.Windows
{
    public enum Visibility { Visible, Hidden, Collapsed }

    public delegate void RoutedEventHandler(object sender, RoutedEventArgs e);

    /// <summary>For bindings of IsVisible to a property of this type.</summary>
    public static class Vis
    {
        public static readonly IValueConverter Shown = new FuncValueConverter<Visibility, bool>(v => v == Visibility.Visible);
    }

    public static class FontWeights
    {
        public static FontWeight Normal { get { return FontWeight.Normal; } }
        public static FontWeight SemiBold { get { return FontWeight.SemiBold; } }
        public static FontWeight Bold { get { return FontWeight.Bold; } }
    }

    public static class SystemParameters
    {
        public const double MinimumHorizontalDragDistance = 4;

        /// <summary>The free part of the screen the newest window is on.</summary>
        public static Rect WorkArea
        {
            get
            {
                Avalonia.Platform.Screen s = Window.Newest == null ? null : Window.Newest.Screens.ScreenFromWindow(Window.Newest) ?? Window.Newest.Screens.Primary;
                return s == null ? new Rect(0, 0, 1920, 1040) : new Rect(s.WorkingArea.X, s.WorkingArea.Y, s.WorkingArea.Width / s.Scaling, s.WorkingArea.Height / s.Scaling);
            }
        }
    }

    /// <summary>Waits for a task while the windows stay alive, like the dialogs of WPF do.</summary>
    static class Waiting
    {
        public static T For<T>(Task<T> t)
        {
            if (!t.IsCompleted)
            {
                var frame = new DispatcherFrame();
                t.ContinueWith(x => Dispatcher.UIThread.Post(() => frame.Continue = false), TaskScheduler.Default);
                Dispatcher.UIThread.PushFrame(frame);
            }
            return t.GetAwaiter().GetResult();
        }
    }

    /// <summary>A window whose ShowDialog waits until it is closed.</summary>
    public class Window : Avalonia.Controls.Window
    {
        bool? result;

        static Window() { Input.Keyboard.Watch(); }

        public Window()
        {
            Newest = this;
            AddHandler(KeyDownEvent, (s, e) => OnPreviewKeyDown(e), Avalonia.Interactivity.RoutingStrategies.Tunnel);
            AddHandler(Button.ClickEvent, (s, e) => { if (e.Source is Button && ((Button)e.Source).IsCancel) DialogResult = false; }, Avalonia.Interactivity.RoutingStrategies.Bubble, true);
        }

        /// <summary>The window that was opened last and is not closed.</summary>
        internal static Window Newest { get; private set; }

        protected override Type StyleKeyOverride { get { return typeof(Avalonia.Controls.Window); } }

        public new Window Owner { get; set; }

        public bool? DialogResult
        {
            get { return result; }
            set { result = value; Close(); }
        }

        public static Window GetWindow(Visual v) { return (Window)TopLevel.GetTopLevel(v); }

        public bool? ShowDialog()
        {
            Waiting.For(ShowDialog<bool?>(Owner));
            return result == true;
        }

        protected virtual void OnPreviewKeyDown(KeyEventArgs e) { }

        protected override void OnClosed(EventArgs e)
        {
            if (Newest == this) Newest = Owner;
            base.OnClosed(e);
        }
    }
}

namespace System.Windows.Automation
{
    public static class AutomationProperties
    {
        public static void SetName(Avalonia.Controls.Control c, string name) { Avalonia.Automation.AutomationProperties.SetName(c, name); }
    }
}

namespace System.Windows.Threading { }

namespace System.Windows.Documents { }

namespace System.Windows.Controls.Primitives { }

namespace System.Windows.Media
{
    public static class ColorConverter
    {
        public static object ConvertFromString(string hex) { return Color.Parse(hex); }
    }

    public static class Brushes
    {
        public static readonly SolidColorBrush Transparent = new SolidColorBrush(Avalonia.Media.Colors.Transparent);
        public static readonly SolidColorBrush White = new SolidColorBrush(Avalonia.Media.Colors.White);
    }

    public static class VisualTreeHelper
    {
        public static DependencyObject GetParent(DependencyObject o) { return o is Visual ? ((Visual)o).GetVisualParent() : null; }
    }
}

namespace System.Windows.Input
{
    public enum MouseButtonState { Released, Pressed }

    /// <summary>The state of the mouse at the last event of any window.</summary>
    public static class Mouse
    {
        static PointerEventArgs last;

        internal static IPointer Pointer { get { return last == null ? null : last.Pointer; } }
        /// <summary>Where the mouse is on the screen; null if it has left the windows.</summary>
        internal static Avalonia.PixelPoint? OnScreen { get; private set; }

        public static MouseButtonState LeftButton { get { return last != null && last.Properties.IsLeftButtonPressed ? MouseButtonState.Pressed : MouseButtonState.Released; } }
        public static Point GetPosition(Visual v) { return last == null ? new Point() : last.GetPosition(v); }

        internal static void Remember(TopLevel w, PointerEventArgs e)
        {
            last = e;
            OnScreen = Avalonia.VisualExtensions.PointToScreen(w, e.GetPosition(w));
        }

        /// <summary>A popup that opens under the mouse also makes it leave the window behind, so only leaving the popup counts.</summary>
        internal static void Leave(TopLevel w) { if (!(w is Avalonia.Controls.Window)) OnScreen = null; }
    }

    /// <summary>The state of the keyboard at the last event of any window.</summary>
    public static class Keyboard
    {
        public static ModifierKeys Modifiers { get; private set; }
        /// <summary>The character of the key that was pressed last.</summary>
        internal static string Symbol { get; private set; }

        public static IInputElement FocusedElement { get { return Window.Newest == null ? null : Window.Newest.FocusManager.GetFocusedElement(); } }

        internal static void Watch()
        {
            const Avalonia.Interactivity.RoutingStrategies tunnel = Avalonia.Interactivity.RoutingStrategies.Tunnel;
            InputElement.KeyDownEvent.AddClassHandler<TopLevel>((w, e) => { Modifiers = e.KeyModifiers; Symbol = e.KeySymbol; }, tunnel, true);
            InputElement.KeyUpEvent.AddClassHandler<TopLevel>((w, e) => Modifiers = e.KeyModifiers, tunnel, true);
            InputElement.PointerPressedEvent.AddClassHandler<TopLevel>((w, e) => See(w, e), tunnel, true);
            InputElement.PointerMovedEvent.AddClassHandler<TopLevel>((w, e) => See(w, e), tunnel, true);
            InputElement.PointerReleasedEvent.AddClassHandler<TopLevel>((w, e) => See(w, e), tunnel, true);
            InputElement.PointerWheelChangedEvent.AddClassHandler<TopLevel>((w, e) => See(w, e), tunnel, true);
            InputElement.PointerExitedEvent.AddClassHandler<TopLevel>((w, e) => Mouse.Leave(w), Avalonia.Interactivity.RoutingStrategies.Direct, true);
        }

        static void See(TopLevel w, PointerEventArgs e)
        {
            Modifiers = e.KeyModifiers;
            Mouse.Remember(w, e);
        }
    }
}

namespace Microsoft.Win32
{
    /// <summary>Asks for a file with the dialog of the desktop.</summary>
    public class OpenFileDialog
    {
        public string Title { get; set; }
        public string Filter { get; set; }
        public string InitialDirectory { get; set; }
        public string FileName { get; private set; }

        public bool? ShowDialog(System.Windows.Window owner)
        {
            FileName = System.Windows.Waiting.For(PickAsync(owner));
            return FileName != null;
        }

        async Task<string> PickAsync(System.Windows.Window owner)
        {
            var o = new Avalonia.Platform.Storage.FilePickerOpenOptions { Title = Title };
            if (InitialDirectory != null) o.SuggestedStartLocation = await Avalonia.Platform.Storage.StorageProviderExtensions.TryGetFolderFromPathAsync(owner.StorageProvider, InitialDirectory);
            var files = await owner.StorageProvider.OpenFilePickerAsync(o);
            return files.Count == 0 ? null : Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(files[0]);
        }
    }
}
