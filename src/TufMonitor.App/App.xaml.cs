using System;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using TufMonitor.Gaming;
using TufMonitor.Services;
using TufMonitor.Views;

namespace TufMonitor
{
    public partial class App : Application
    {
        private const string InstanceName = @"Local\TUFMonitor.Instance", ShowName = @"Local\TUFMonitor.Show";
        /// <summary>Les tests graphiques créent eux-mêmes leurs fenêtres.</summary>
        public static bool HostedByTests;
        private Mutex _instance;
        private EventWaitHandle _show;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            if (HostedByTests) return;
            if (e.Args.Length == 3 && e.Args[0] == PresentFeed.HelperArgument)
            {
                int code = 1, parent;
                try { if (int.TryParse(e.Args[2], out parent)) code = PresentFeed.RunHelper(e.Args[1], parent); }
                catch (Exception ex) { AppLog.Error("Module FPS", ex); }
                Shutdown(code);
                return;
            }
            DispatcherUnhandledException += OnDispatcherUnhandledException;

            bool first;
            _instance = new Mutex(true, InstanceName, out first);
            _show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowName);
            if (!first)
            {
                _show.Set(); // la fenêtre déjà ouverte passe au premier plan
                Shutdown();
                return;
            }
            AppLog.Info("Démarrage v" + typeof(App).Assembly.GetName().Version.ToString(3) + " · " + Environment.OSVersion);
            var window = new MainWindow();
            MainWindow = window;
            ThreadPool.RegisterWaitForSingleObject(_show, (state, timeout) =>
                Dispatcher.BeginInvoke(new Action(window.BringToFront)), null, Timeout.Infinite, false);
            window.Show();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (MainWindow != null && !HostedByTests) AppServices.Current.Dispose();
            base.OnExit(e);
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            AppLog.Error("Interface", e.Exception);
            MessageBox.Show(
                "TUF Monitor a rencontré une erreur inattendue :" + Environment.NewLine + Environment.NewLine + e.Exception.Message,
                "TUF Monitor", MessageBoxButton.OK, MessageBoxImage.Warning);
            e.Handled = true;
        }
    }
}
