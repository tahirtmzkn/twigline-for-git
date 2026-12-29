using System.Globalization;
using System.Threading;
using System.Windows;

namespace Twigline
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            var en = CultureInfo.GetCultureInfo("en-US");
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = en;
            Thread.CurrentThread.CurrentCulture = Thread.CurrentThread.CurrentUICulture = en;
            base.OnStartup(e);
            DispatcherUnhandledException += (s, a) =>
            {
                MessageBox.Show(a.Exception.ToString(), "Twigline – unexpected error", MessageBoxButton.OK, MessageBoxImage.Error);
                a.Handled = true;
            };
            FocusRing.Watch();
            new MainWindow(e.Args.Length > 0 ? e.Args[0] : null).Show();
        }
    }
}
