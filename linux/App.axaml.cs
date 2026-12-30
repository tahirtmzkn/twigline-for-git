using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace Twigline
{
    public class App : Application
    {
        public override void Initialize()
        {
            foreach (var t in new[] { typeof(Palette), typeof(DiffLine), typeof(Syntax), typeof(SideNode), typeof(ConflictRow), typeof(System.Windows.Media.Brushes) }) RuntimeHelpers.RunClassConstructor(t.TypeHandle);
            AppTheme.Load();
            FocusRing.Watch();
            Motion.AskDesktop();
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
            var desktop = ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
            if (desktop != null)
            {
                var w = new MainWindow(desktop.Args == null ? null : desktop.Args.FirstOrDefault());
                Dispatcher.UIThread.UnhandledException += (s, e) => { e.Handled = true; w.ShowCrash(e.Exception); };
                desktop.MainWindow = w;
            }
            base.OnFrameworkInitializationCompleted();
        }
    }
}
