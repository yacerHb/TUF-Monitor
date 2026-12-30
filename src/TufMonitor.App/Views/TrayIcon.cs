using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using TufMonitor.Automation;
using TufMonitor.Services;

namespace TufMonitor.Views
{
    /// <summary>Icône de la zone de notification et ses raccourcis. Le menu est reconstruit à chaque ouverture.</summary>
    internal sealed class TrayIcon : IDisposable
    {
        private readonly NotifyIcon _icon;
        private readonly AppServices _services = AppServices.Current;

        public TrayIcon(Action open, Action compact, Action quit)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("TufMonitor.icon.ico"))
                _icon = new NotifyIcon { Icon = new Icon(s, SystemInformation.SmallIconSize), Text = "TUF Monitor", Visible = true, ContextMenuStrip = new ContextMenuStrip() };
            _icon.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) open(); };
            _icon.ContextMenuStrip.Opening += (s, e) => { Build(open, compact, quit); e.Cancel = false; };
            Build(open, compact, quit);
            _services.SnapshotTaken += Update;
        }

        private void Build(Action open, Action compact, Action quit)
        {
            ToolStripItemCollection items = _icon.ContextMenuStrip.Items;
            items.Clear();
            items.Add(L.T("Ouvrir TUF Monitor"), null, (s, e) => open());
            items.Add(L.T("Mode compact"), null, (s, e) => compact());
            items.Add(new ToolStripSeparator());
            foreach (Scene scene in _services.Config.Value.Automation.Scenes)
            {
                string id = scene.Id;
                items.Add(L.T("Profil d'usage") + " " + L.T(scene.Name), null, (s, e) => _services.Automation.RunScene(id));
            }
            var pause = new ToolStripMenuItem(L.T("Suspendre les automatisations")) { Checked = _services.Config.Value.Automation.Paused };
            pause.Click += (s, e) => _services.Automation.TogglePause();
            items.Add(pause);
            items.Add(new ToolStripSeparator());
            items.Add(L.T("Quitter"), null, (s, e) => quit());
        }

        private void Update(Models.SystemSnapshot s)
        {
            string text = "CPU " + Formatting.Percent(s.Cpu.UsagePercent) + " " + Formatting.Temperature(s.CpuTemperatureC) + "\nGPU " + Formatting.Percent(s.Gpu.UsagePercent) + " " + Formatting.Temperature(s.Gpu.TemperatureC);
            try { _icon.Text = text.Length < 64 ? text : "TUF Monitor"; } catch { }
        }

        public void Dispose() { _services.SnapshotTaken -= Update; _icon.Visible = false; _icon.ContextMenuStrip.Dispose(); _icon.Dispose(); }
    }
}
