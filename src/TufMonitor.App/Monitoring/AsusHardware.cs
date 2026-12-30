using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;

namespace TufMonitor.Monitoring
{
    // Only named, independently verified ASUS WMI endpoints. No probing by writes.
    public interface IAsusFirmware
    {
        uint? Read(uint device);
        bool Write(uint device, uint value);
    }

    public sealed class AsusWmi : IAsusFirmware
    {
        private static ManagementObjectSearcher Search()
        {
            return new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM AsusAtkWmi_WMNB",
                new EnumerationOptions { Timeout = TimeSpan.FromSeconds(3) });
        }

        private static uint? Invoke(string method, uint device, uint? value, string output)
        {
            using (var search = Search())
            using (var objects = search.Get())
            {
                foreach (ManagementObject instance in objects)
                using (instance)
                using (var input = instance.GetMethodParameters(method))
                {
                    if (input == null) return null;
                    input["Device_ID"] = device;
                    if (value.HasValue) input["Control_status"] = value.Value;
                    using (var result = instance.InvokeMethod(method, input, null))
                    {
                        if (result == null || result[output] == null) return null;
                        return Convert.ToUInt32(result[output]);
                    }
                }
            }
            return null;
        }

        public uint? Read(uint device)
        {
            try { return Invoke("DSTS", device, null, "device_status"); }
            catch { return null; }
        }

        public bool Write(uint device, uint value)
        {
            try { return Invoke("DEVS", device, value, "result") == 1u; }
            catch { return false; }
        }
    }

    public sealed class AsusState
    {
        public uint? ProfileRaw { get; set; }
        public uint? FanModeRaw { get; set; }
        public uint? CpuFanRaw { get; set; }
        public uint? GpuFanRaw { get; set; }
        public uint? MidFanRaw { get; set; }
        public uint? ChargeRaw { get; set; }
        public uint? KeyboardRaw { get; set; }
        public int? Profile { get { return AsusHardware.ProfileValue(ProfileRaw); } }
        public int? FanMode { get { return AsusHardware.ProfileValue(FanModeRaw); } }
        public int? CpuRpm { get { return AsusHardware.FanRpm(CpuFanRaw); } }
        public int? GpuRpm { get { return AsusHardware.FanRpm(GpuFanRaw); } }
        public int? MidRpm { get { return AsusHardware.FanRpm(MidFanRaw); } }
        /// <summary>Fonctions réellement exposées par ce modèle.</summary>
        public List<string> Capabilities()
        {
            var list = new List<string>();
            if (Profile.HasValue) list.Add("Profils"); else if (FanMode.HasValue) list.Add("Mode de ventilation");
            if (CpuRpm.HasValue) list.Add("Ventilateur CPU");
            if (GpuRpm.HasValue) list.Add("Ventilateur GPU");
            if (MidRpm.HasValue) list.Add("Ventilateur central");
            if (ChargeLimit.HasValue) list.Add("Limite de charge");
            if (Keyboard.HasValue) list.Add("Rétroéclairage du clavier");
            return list;
        }
        public int? ChargeLimit { get { return AsusHardware.ChargeValue(ChargeRaw); } }
        public int? Keyboard { get { return AsusHardware.KeyboardValue(KeyboardRaw); } }
        /// <summary>Vrai si seul l'ancien point d'entrée « fan boost mode » (0x00110018) expose un état lisible.</summary>
        public bool LegacyProfileOnly { get { return !Profile.HasValue && FanMode.HasValue; } }
        public int? EffectiveProfile { get { return Profile ?? FanMode; } }
        public bool AnyDetected { get { return EffectiveProfile.HasValue || CpuRpm.HasValue || GpuRpm.HasValue || ChargeLimit.HasValue || Keyboard.HasValue; } }
    }

    public enum AsusChangeResult { Confirmed, Unsupported, Refused, Unverified }

    public sealed class AsusHardware
    {
        public const uint ProfileDevice = 0x00120075;
        public const uint FanModeDevice = 0x00110018;
        public const uint CpuFanDevice = 0x00110013;
        public const uint GpuFanDevice = 0x00110014;
        public const uint MidFanDevice = 0x00110031;
        public const uint ChargeDevice = 0x00120057;
        public const uint KeyboardDevice = 0x00050021;
        public const uint CpuTemperatureDevice = 0x00120094;

        private readonly IAsusFirmware _firmware;
        public AsusHardware(IAsusFirmware firmware)
        {
            _firmware = firmware ?? throw new ArgumentNullException("firmware");
        }

        private static bool Present(uint? raw)
        {
            return raw.HasValue && (raw.Value & 0xFFFF0000u) == 0x00010000u;
        }
        private static int? Range(uint? raw, int min, int max)
        {
            if (!Present(raw)) return null;
            int value = (int)(raw.Value & 0xFFFFu);
            return value >= min && value <= max ? (int?)value : null;
        }
        public static int? ProfileValue(uint? raw) { return Range(raw, 0, 2); }
        public static int? ChargeValue(uint? raw) { return Range(raw, 20, 100); }
        public static int? FanRpm(uint? raw)
        {
            int? speed = Range(raw, 0, 120);
            // Certains firmwares TUF renvoient la vitesse sans le bit de présence ; zéro reste alors ambigu.
            if (!speed.HasValue && raw.HasValue && raw.Value >= 1 && raw.Value <= 120) speed = (int)raw.Value;
            return speed.HasValue ? (int?)(speed.Value * 100) : null;
        }
        /// <summary>Température CPU du contrôleur embarqué. Une valeur hors plage plausible est rejetée.</summary>
        public static int? TemperatureValue(uint? raw) { return Range(raw, 10, 115); }
        public int? ReadCpuTemperature() { return TemperatureValue(_firmware.Read(CpuTemperatureDevice)); }
        public static int? KeyboardValue(uint? raw)
        {
            if (!Present(raw) || (raw.Value & 0xF800u) != 0) return null;
            int level = (int)(raw.Value & 0x7Fu);
            return level <= 3 ? (int?)level : null;
        }
        public AsusState Read()
        {
            return new AsusState {
                ProfileRaw = _firmware.Read(ProfileDevice), FanModeRaw = _firmware.Read(FanModeDevice),
                CpuFanRaw = _firmware.Read(CpuFanDevice), GpuFanRaw = _firmware.Read(GpuFanDevice),
                MidFanRaw = _firmware.Read(MidFanDevice), ChargeRaw = _firmware.Read(ChargeDevice), KeyboardRaw = _firmware.Read(KeyboardDevice)
            };
        }
        private AsusChangeResult Apply(uint id, int value, uint payload, Func<uint?, int?> decode)
        {
            int? previous = decode(_firmware.Read(id));
            if (!previous.HasValue) return AsusChangeResult.Unsupported;
            if (previous.Value == value) return AsusChangeResult.Confirmed;
            if (!_firmware.Write(id, payload)) return AsusChangeResult.Refused;
            // Do not report a successful change until the firmware confirms it.
            for (int attempt = 0; attempt < 3; attempt++)
            {
                if (decode(_firmware.Read(id)) == value) return AsusChangeResult.Confirmed;
                if (attempt < 2) System.Threading.Thread.Sleep(150);
            }
            return AsusChangeResult.Unverified;
        }
        public AsusChangeResult SetProfile(int mode, bool acConnected)
        {
            return SetProfile(mode, acConnected, false);
        }
        /// <summary>
        /// allowLegacy autorise l'ancien point d'entrée documenté par le noyau Linux (fan_boost_mode : 0 normal,
        /// 1 boost, 2 silencieux), uniquement si le profil moderne est absent et si l'utilisateur l'a accepté.
        /// </summary>
        public AsusChangeResult SetProfile(int mode, bool acConnected, bool allowLegacy)
        {
            if (mode < 0 || mode > 2 || (mode == 1 && !acConnected)) return AsusChangeResult.Refused;
            AsusChangeResult result = Apply(ProfileDevice, mode, (uint)mode, ProfileValue);
            return result == AsusChangeResult.Unsupported && allowLegacy
                ? Apply(FanModeDevice, mode, (uint)mode, ProfileValue) : result;
        }
        public AsusChangeResult SetChargeLimit(int limit)
        {
            if (limit != 60 && limit != 80 && limit != 100) return AsusChangeResult.Refused;
            return Apply(ChargeDevice, limit, (uint)limit, ChargeValue);
        }
        public AsusChangeResult SetKeyboard(int level)
        {
            if (level < 0 || level > 3) return AsusChangeResult.Refused;
            return Apply(KeyboardDevice, level, level == 0 ? 0u : (uint)(0x80 | level), KeyboardValue);
        }
    }

    public sealed class BatteryState
    {
        public int? Percent { get; set; }
        public bool? OnAc { get; set; }
        public bool? Charging { get; set; }
        public uint? RemainingSeconds { get; set; }
        public uint? DesignMwh { get; set; }
        public uint? FullMwh { get; set; }
        public uint? CycleCount { get; set; }
        public uint? VoltageMv { get; set; }
        public int? RateMw { get; set; }
        public double? HealthPercent
        {
            get { return BatteryReader.Health(DesignMwh, FullMwh); }
        }
    }

    public static class BatteryReader
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct PowerStatus
        {
            public byte Ac, Flag, Percent, Reserved;
            public uint Life, FullLife;
        }
        [DllImport("kernel32.dll")]
        private static extern bool GetSystemPowerStatus(out PowerStatus status);

        public static double? Health(uint? design, uint? full)
        {
            if (!design.HasValue || !full.HasValue || design == 0 || full == 0 ||
                design == uint.MaxValue || full == uint.MaxValue) return null;
            return 100.0 * full.Value / design.Value;
        }

        private static Dictionary<string, uint> Capacities(string name, string property)
        {
            var values = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var search = new ManagementObjectSearcher(@"root\wmi",
                    "SELECT InstanceName, " + property + " FROM " + name,
                    new EnumerationOptions { Timeout = TimeSpan.FromSeconds(3) }))
                using (var objects = search.Get())
                foreach (ManagementObject item in objects)
                using (item)
                {
                    string instance = item["InstanceName"] as string;
                    if (string.IsNullOrEmpty(instance) || item[property] == null) continue;
                    uint capacity = Convert.ToUInt32(item[property]);
                    if (capacity > 0 && capacity != uint.MaxValue) values[instance] = capacity;
                }
            }
            catch { }
            return values;
        }

        /// <summary>Charge et alimentation uniquement (GetSystemPowerStatus) : assez léger pour chaque cycle.</summary>
        public static BatteryState ReadQuick()
        {
            var state = new BatteryState();
            PowerStatus power;
            if (GetSystemPowerStatus(out power))
            {
                if (power.Ac <= 1) state.OnAc = power.Ac == 1;
                if (power.Flag != 255 && (power.Flag & 128) == 0)
                {
                    if (power.Percent <= 100) state.Percent = power.Percent;
                    state.Charging = (power.Flag & 8) != 0;
                    if (power.Life != uint.MaxValue && state.OnAc == false) state.RemainingSeconds = power.Life;
                }
            }
            return state;
        }

        public static BatteryState Read()
        {
            BatteryState state = ReadQuick();
            BatteryDetails details = BatteryDevice.TryRead();
            if (details != null)
            {
                state.CycleCount = details.CycleCount;
                state.VoltageMv = details.VoltageMv;
                state.RateMw = details.RateMw;
                state.DesignMwh = details.DesignMwh;
                state.FullMwh = details.FullMwh;
                if (state.DesignMwh.HasValue && state.FullMwh.HasValue) return state;
            }
            var designs = Capacities("BatteryStaticData", "DesignedCapacity");
            var fulls = Capacities("BatteryFullChargedCapacity", "FullChargedCapacity");
            // Refuse to combine capacities from different or multiple batteries.
            if (designs.Count == 1 && fulls.Count == 1)
            foreach (var pair in designs)
            {
                uint full;
                if (fulls.TryGetValue(pair.Key, out full))
                {
                    state.DesignMwh = pair.Value;
                    state.FullMwh = full;
                }
            }
            return state;
        }
    }
}
