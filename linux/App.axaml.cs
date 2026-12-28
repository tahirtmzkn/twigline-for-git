using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace Twigline
{
    public class App : Application
    {
        public override void Initialize() { AvaloniaXamlLoader.Load(this); }

        public override void OnFrameworkInitializationCompleted()
        {
            foreach (var t in new[] { typeof(Palette), typeof(DiffLine), typeof(Syntax), typeof(SideNode), typeof(System.Windows.Media.Brushes) }) RuntimeHelpers.RunClassConstructor(t.TypeHandle);
            Theme.Set(Settings.LightTheme);
            var desktop = ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
            if (desktop != null) desktop.MainWindow = new MainWindow(desktop.Args == null ? null : desktop.Args.FirstOrDefault());
            base.OnFrameworkInitializationCompleted();
        }
    }
}
