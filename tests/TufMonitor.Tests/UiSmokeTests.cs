using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using TufMonitor.ViewModels;
using TufMonitor.Views;

namespace TufMonitor.Tests
{
    public sealed class UiSmokeTests
    {
        [Test]
        public void MainWindowLoadsReadOnlyGaugeBindingsAndControlNavigation()
        {
            // Le runner possède un point d'entrée STA. On construit l'interface sans afficher
            // la fenêtre, sans activer le monitoring et sans déclencher de commande système.
            var app = new TufMonitor.App();
            app.InitializeComponent();
            MainWindow window = null;
            try
            {
                window = new MainWindow();
                window.Measure(new Size(1200, 760));
                window.Arrange(new Rect(0, 0, 1200, 760));
                window.UpdateLayout();

                foreach (string name in new[] { "CpuGauge", "RamGauge", "GpuGauge", "DiskGauge" })
                {
                    var gauge = window.FindName(name) as ProgressBar;
                    Assert.NotNull(gauge, "Barre de monitoring absente : " + name);
                    Binding binding = BindingOperations.GetBinding(gauge, RangeBase.ValueProperty);
                    Assert.NotNull(binding);
                    Assert.Equal(BindingMode.OneWay, binding.Mode);
                }

                Assert.NotNull(window.FindName("PcControlsPage"));
                Assert.NotNull(window.FindName("AsusControlsPage"));
                var vm = (MainViewModel)window.DataContext;
                Assert.True(vm.IsDashboardVisible);
                vm.Navigate("controls");
                Assert.True(vm.IsControlsVisible);
                Assert.False(vm.IsDashboardVisible);
                vm.Navigate("asus");
                Assert.True(vm.IsAsusVisible);
                Assert.False(vm.IsControlsVisible);
                vm.Navigate("dashboard");
                Assert.False(vm.IsAsusVisible);
                Assert.True(vm.IsDashboardVisible);
                Assert.False(vm.IsControlsVisible);
            }
            finally
            {
                if (window != null) window.Close();
                app.Shutdown();
            }
        }
    }
}
