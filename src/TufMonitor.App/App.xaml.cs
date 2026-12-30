using System;
using System.Windows;
using System.Windows.Threading;

namespace TufMonitor
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += OnDispatcherUnhandledException;
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            Services.AppLog.Error("Interface", e.Exception);
            MessageBox.Show(
                "TUF Monitor a rencontré une erreur inattendue :" + Environment.NewLine + Environment.NewLine + e.Exception.Message,
                "TUF Monitor",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            e.Handled = true;
        }
    }
}
