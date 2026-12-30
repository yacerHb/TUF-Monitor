using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using TufMonitor.Services;

namespace TufMonitor.Automation
{
    /// <summary>Raccourcis globaux via RegisterHotKey : aucun crochet clavier, aucune lecture des autres touches.</summary>
    public sealed class HotkeyManager : IDisposable
    {
        private const int FirstId = 0x5400, WmHotkey = 0x0312;
        private readonly AppServices _services;
        private readonly HwndSource _source;
        private readonly Dictionary<int, Hotkey> _registered = new Dictionary<int, Hotkey>();
        /// <summary>Raccourcis refusés, souvent déjà pris par une autre application.</summary>
        public List<string> Conflicts { get; private set; }

        public HotkeyManager(AppServices services, IntPtr window)
        {
            _services = services;
            _source = HwndSource.FromHwnd(window);
            _source.AddHook(Hook);
            Conflicts = new List<string>();
            Refresh();
        }

        public void Refresh()
        {
            foreach (int id in _registered.Keys) UnregisterHotKey(_source.Handle, id);
            _registered.Clear();
            Conflicts.Clear();
            int next = FirstId;
            foreach (Hotkey hotkey in _services.Config.Value.Automation.Hotkeys.ToArray())
            {
                uint modifiers, key;
                bool repeat = hotkey.Action.Type == Actions.VolumeStep || hotkey.Action.Type == Actions.BrightnessStep;
                if (HotkeyParser.TryParse(hotkey.Keys, out modifiers, out key) && RegisterHotKey(_source.Handle, next, modifiers | (repeat ? 0u : 0x4000u), key))
                    _registered[next++] = hotkey;
                else Conflicts.Add(hotkey.Keys);
            }
        }

        private IntPtr Hook(IntPtr window, int message, IntPtr w, IntPtr l, ref bool handled)
        {
            Hotkey hotkey;
            if (message == WmHotkey && _registered.TryGetValue(w.ToInt32(), out hotkey))
            {
                handled = true;
                _services.Automation.Execute("Raccourci " + hotkey.Keys, new[] { hotkey.Action });
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            foreach (int id in _registered.Keys) UnregisterHotKey(_source.Handle, id);
            _registered.Clear();
            _source.RemoveHook(Hook);
        }

        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr window, int id);
    }
}
