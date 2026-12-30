using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace TufMonitor.Services
{
    public enum MediaAction { Previous, PlayPause, Next }
    public enum PowerAction { Lock, Sleep, Restart, Shutdown }
    public enum LocalApp { Chrome, Explorer, Calculator, Notepad }

    public sealed class AudioState
    {
        public AudioState(int? volume, bool? muted, string unavailableReason = null)
        {
            Volume = volume;
            Muted = muted;
            UnavailableReason = unavailableReason;
        }
        public int? Volume { get; }
        public bool? Muted { get; }
        public string UnavailableReason { get; }
        public bool IsAvailable => Volume.HasValue && Muted.HasValue;
    }

    public sealed class BrightnessState
    {
        public BrightnessState(int? percent, string unavailableReason = null)
        {
            Percent = percent;
            UnavailableReason = unavailableReason;
        }
        public int? Percent { get; }
        public string UnavailableReason { get; }
        public bool IsAvailable => Percent.HasValue;
    }

    public interface IWindowsControlService
    {
        AudioState ReadAudio();
        BrightnessState ReadBrightness();
        void SetVolume(int percent);
        void SetMute(bool muted);
        void SetBrightness(int percent);
        void SendMedia(MediaAction action);
        void Launch(LocalApp application);
        void RequestPower(PowerAction action);
    }

    /// <summary>Validation pure, partagée entre l'interface et les tests. Aucune action système sans confirmation.</summary>
    public static class ControlPolicy
    {
        public static int VolumePercent(double value) => Percent(value, 0);
        // Une luminosité nulle peut rendre l'écran inutilisable. Garder au moins 5 %.
        public static int BrightnessPercent(double value) => Percent(value, 5);

        private static int Percent(double value, int minimum)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < minimum || value > 100)
                throw new ArgumentOutOfRangeException(nameof(value));
            return (int)Math.Round(value, MidpointRounding.AwayFromZero);
        }

        public static byte NearestBrightnessLevel(int requested, byte[] levels)
        {
            BrightnessPercent(requested);
            if (levels == null) throw new InvalidOperationException(L.T("Niveaux de luminosité non exposés."));
            var usable = levels.Where(x => x >= 5 && x <= 100).Distinct().ToArray();
            if (usable.Length == 0) throw new InvalidOperationException(L.T("Aucun niveau de luminosité compatible détecté."));
            return usable.OrderBy(x => Math.Abs(requested - x)).ThenByDescending(x => x).First();
        }

        public static bool PowerRequiresConfirmation(PowerAction action)
        {
            switch (action)
            {
                case PowerAction.Lock: return false;
                case PowerAction.Sleep:
                case PowerAction.Restart:
                case PowerAction.Shutdown: return true;
                default: throw new ArgumentOutOfRangeException(nameof(action));
            }
        }

        public static bool TryRequestPower(IWindowsControlService service, PowerAction action, bool confirmed)
        {
            if (service == null) throw new ArgumentNullException(nameof(service));
            if (PowerRequiresConfirmation(action) && !confirmed) return false;
            service.RequestPower(action);
            return true;
        }

        public static string ShutdownArguments(PowerAction action)
        {
            switch (action)
            {
                // Sans /f et délai zéro : ne pas imposer la fermeture des applications.
                case PowerAction.Restart: return "/r /t 0";
                case PowerAction.Shutdown: return "/s /t 0";
                default: throw new ArgumentOutOfRangeException(nameof(action));
            }
        }
    }

    /// <summary>Commandes natives Windows, sans service ni élévation. Les exceptions sont présentées dans l'interface.</summary>
    public sealed class WindowsControlService : IWindowsControlService
    {
        public AudioState ReadAudio()
        {
            try
            {
                return WithAudio(device =>
                {
                    float volume;
                    bool mute;
                    Check(device.GetMasterVolumeLevelScalar(out volume));
                    Check(device.GetMute(out mute));
                    if (float.IsNaN(volume) || float.IsInfinity(volume) || volume < 0 || volume > 1)
                        return new AudioState(null, null, L.T("Valeur audio invalide."));
                    return new AudioState(ControlPolicy.VolumePercent(volume * 100.0), mute);
                });
            }
            catch (Exception ex) { return new AudioState(null, null, ex.Message); }
        }

        public void SetVolume(int percent)
        {
            int value = ControlPolicy.VolumePercent(percent);
            WithAudio(device =>
            {
                Guid context = Guid.Empty;
                Check(device.SetMasterVolumeLevelScalar(value / 100f, ref context));
                return true;
            });
        }

        public void SetMute(bool muted)
        {
            WithAudio(device =>
            {
                Guid context = Guid.Empty;
                Check(device.SetMute(muted, ref context));
                return true;
            });
        }

        private static T WithAudio<T>(Func<IAudioEndpointVolume, T> operation)
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            object activated = null;
            try
            {
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
                // eRender, eMultimedia : sortie audio Windows principale.
                Check(enumerator.GetDefaultAudioEndpoint(0, 1, out device));
                Guid iid = typeof(IAudioEndpointVolume).GUID;
                Check(device.Activate(ref iid, 23, IntPtr.Zero, out activated));
                return operation((IAudioEndpointVolume)activated);
            }
            finally
            {
                Release(activated);
                Release(device);
                Release(enumerator);
            }
        }

        private static void Check(int hr) { Marshal.ThrowExceptionForHR(hr); }
        private static void Release(object value)
        {
            if (value != null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, int stateMask, out IntPtr devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, uint clsctx, IntPtr activationParams,
                [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
            [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
            [PreserveSig] int GetChannelCount(out uint channels);
            [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid context);
            [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
            [PreserveSig] int GetMasterVolumeLevel(out float db);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
            [PreserveSig] int SetChannelVolumeLevel(uint channel, float db, ref Guid context);
            [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
            [PreserveSig] int GetChannelVolumeLevel(uint channel, out float db);
            [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }

        private sealed class BrightnessTarget
        {
            public string InstanceName;
            public int Percent;
            public byte[] Levels;
        }

        private static BrightnessTarget GetBrightnessTarget()
        {
            using (var search = new ManagementObjectSearcher(@"root\WMI", "SELECT InstanceName, CurrentBrightness, Level FROM WmiMonitorBrightness WHERE Active = TRUE"))
            using (var items = search.Get())
            {
                foreach (ManagementObject item in items)
                {
                    using (item)
                    {
                        string instance = item["InstanceName"] as string;
                        if (string.IsNullOrEmpty(instance) || item["CurrentBrightness"] == null) continue;
                        int percent = Convert.ToInt32(item["CurrentBrightness"]);
                        if (percent < 0 || percent > 100) continue;
                        return new BrightnessTarget { InstanceName = instance, Percent = percent, Levels = item["Level"] as byte[] };
                    }
                }
            }
            throw new InvalidOperationException(L.T("Aucun écran intégré compatible WMI détecté."));
        }

        public BrightnessState ReadBrightness()
        {
            try
            {
                BrightnessTarget target = GetBrightnessTarget();
                if (target.Levels == null || !target.Levels.Any(x => x >= 5 && x <= 100))
                    return new BrightnessState(null, L.T("Réglage de luminosité non exposé."));
                return new BrightnessState(target.Percent);
            }
            catch (Exception ex) { return new BrightnessState(null, ex.Message); }
        }

        public void SetBrightness(int percent)
        {
            ControlPolicy.BrightnessPercent(percent);
            BrightnessTarget target = GetBrightnessTarget();
            byte level = ControlPolicy.NearestBrightnessLevel(percent, target.Levels);
            using (var search = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active = TRUE"))
            using (var items = search.Get())
            {
                foreach (ManagementObject item in items)
                {
                    using (item)
                    {
                        if (!String.Equals(item["InstanceName"] as string, target.InstanceName, StringComparison.OrdinalIgnoreCase)) continue;
                        using (ManagementBaseObject args = item.GetMethodParameters("WmiSetBrightness"))
                        {
                            args["Timeout"] = 0u;
                            args["Brightness"] = level;
                            using (ManagementBaseObject result = item.InvokeMethod("WmiSetBrightness", args, null))
                            {
                                if (result == null || Convert.ToUInt32(result["ReturnValue"]) != 0)
                                    throw new InvalidOperationException(L.T("Le pilote a refusé la luminosité."));
                            }
                        }
                        return;
                    }
                }
            }
            throw new InvalidOperationException(L.T("Commande WMI de cet écran indisponible."));
        }

        public void SendMedia(MediaAction action)
        {
            ushort key;
            switch (action)
            {
                case MediaAction.Previous: key = 0xB1; break;
                case MediaAction.PlayPause: key = 0xB3; break;
                case MediaAction.Next: key = 0xB0; break;
                default: throw new ArgumentOutOfRangeException(nameof(action));
            }
            var input = new[]
            {
                new Input { Type = 1, Data = new InputData { Keyboard = new KeyboardInput { VirtualKey = key, Flags = 1 } } },
                new Input { Type = 1, Data = new InputData { Keyboard = new KeyboardInput { VirtualKey = key, Flags = 3 } } }
            };
            uint sent = SendInput((uint)input.Length, input, Marshal.SizeOf(typeof(Input)));
            if (sent != (uint)input.Length)
            {
                if (sent == 1) SendInput(1, new[] { input[1] }, Marshal.SizeOf(typeof(Input)));
                throw new Win32Exception(Marshal.GetLastWin32Error(), L.T("La commande multimédia n'a pas été entièrement transmise."));
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Input { public uint Type; public InputData Data; }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputData
        {
            [FieldOffset(0)] public KeyboardInput Keyboard;
            [FieldOffset(0)] public MouseInput Mouse; // assure la taille native de l'union INPUT (x64).
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KeyboardInput
        {
            public ushort VirtualKey, Scan;
            public uint Flags, Time;
            public UIntPtr ExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput
        {
            public int X, Y;
            public uint Data, Flags, Time;
            public UIntPtr ExtraInfo;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint count, Input[] inputs, int inputSize);

        public void Launch(LocalApp application)
        {
            string path;
            switch (application)
            {
                case LocalApp.Chrome: path = FindChrome(); break;
                case LocalApp.Explorer: path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"); break;
                case LocalApp.Calculator: path = Path.Combine(Environment.SystemDirectory, "calc.exe"); break;
                case LocalApp.Notepad: path = Path.Combine(Environment.SystemDirectory, "notepad.exe"); break;
                default: throw new ArgumentOutOfRangeException(nameof(application));
            }
            if (!File.Exists(path)) throw new FileNotFoundException(L.T("Application introuvable."), path);
            using (Process process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })) { }
        }

        private static string FindChrome()
        {
            const string appPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe";
            foreach (RegistryKey root in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                try
                {
                    using (RegistryKey key = root.OpenSubKey(appPath))
                    {
                        string path = key?.GetValue(null) as string;
                        if (!String.IsNullOrWhiteSpace(path))
                        {
                            path = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
                            if (Path.IsPathRooted(path) && File.Exists(path)) return path;
                        }
                    }
                }
                catch (Exception) { /* les emplacements habituels restent essayés */ }
            }
            foreach (Environment.SpecialFolder folder in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData })
            {
                string root = Environment.GetFolderPath(folder);
                if (String.IsNullOrEmpty(root)) continue;
                string path = Path.Combine(root, @"Google\Chrome\Application\chrome.exe");
                if (File.Exists(path)) return path;
            }
            throw new InvalidOperationException(L.T("Google Chrome n'est pas installé ou son chemin n'est pas accessible."));
        }

        public void RequestPower(PowerAction action)
        {
            switch (action)
            {
                case PowerAction.Lock:
                    if (!LockWorkStation()) throw new Win32Exception(Marshal.GetLastWin32Error(), L.T("Verrouillage refusé."));
                    break;
                case PowerAction.Sleep:
                    if (!SetSuspendState(false, false, false))
                        throw new Win32Exception(Marshal.GetLastWin32Error(), L.T("Mise en veille refusée ou indisponible."));
                    break;
                case PowerAction.Restart:
                case PowerAction.Shutdown:
                    var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), ControlPolicy.ShutdownArguments(action))
                    { UseShellExecute = false, CreateNoWindow = true };
                    using (Process process = Process.Start(info))
                    {
                        if (process == null) throw new InvalidOperationException(L.T("Commande Windows non démarrée."));
                        if (!process.WaitForExit(10000)) throw new TimeoutException(L.T("Réponse de la commande d'alimentation non confirmée."));
                        if (process.ExitCode != 0) throw new InvalidOperationException(L.T("Commande refusée par Windows (code ") + process.ExitCode + ").");
                    }
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(action));
            }
        }

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool LockWorkStation();

        [DllImport("powrprof.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool SetSuspendState([MarshalAs(UnmanagedType.U1)] bool hibernate,
            [MarshalAs(UnmanagedType.U1)] bool forceCritical, [MarshalAs(UnmanagedType.U1)] bool disableWakeEvent);
    }
}
