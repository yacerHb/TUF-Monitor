using System.Collections.Generic;
using TufMonitor.Models;
using TufMonitor.Monitoring;

namespace TufMonitor.Tests
{
    public sealed class AsusHardwareTests
    {
        private sealed class FakeFirmware : IAsusFirmware
        {
            public Dictionary<uint, uint> Values = new Dictionary<uint, uint>();
            public int Writes;
            public uint LastDevice, LastValue;
            public bool Accept = true, Update = true;
            public uint? Read(uint id)
            {
                uint value;
                return Values.TryGetValue(id, out value) ? (uint?)value : null;
            }
            public bool Write(uint id, uint value)
            {
                Writes++;
                LastDevice = id; LastValue = value;
                if (Accept && Update) Values[id] = 0x10000u | value;
                return Accept;
            }
        }

        [Test]
        public void Fans_DecodeHundredsOfRpmAndRejectUnsupported()
        {
            Assert.Equal<int?>(2200, AsusHardware.FanRpm(0x10016));
            Assert.Equal<int?>(0, AsusHardware.FanRpm(0x10000));
            Assert.Null(AsusHardware.FanRpm(0xFFFFfffe));
            Assert.Null(AsusHardware.FanRpm(0));
            Assert.Null(AsusHardware.FanRpm(0x10079));
            Assert.Null(AsusHardware.FanRpm(0x30000));
        }

        [Test]
        public void Profile_RejectsAmbiguousLegacyStateAndMissingPresence()
        {
            Assert.Equal<int?>(2, AsusHardware.ProfileValue(0x10002));
            Assert.Null(AsusHardware.ProfileValue(0x10003));
            Assert.Null(AsusHardware.ProfileValue(2));
        }

        [Test]
        public void UnsupportedDeviceNeverWrites()
        {
            var fake = new FakeFirmware();
            fake.Values[AsusHardware.FanModeDevice] = 0x10002;
            var hw = new AsusHardware(fake);
            Assert.Equal(AsusChangeResult.Unsupported, hw.SetProfile(0, true));
            Assert.Equal(AsusChangeResult.Unsupported, hw.SetChargeLimit(80));
            Assert.Equal(AsusChangeResult.Unsupported, hw.SetKeyboard(2));
            Assert.Equal(0, fake.Writes);
        }

        [Test]
        public void Profile_RejectsTurboWithoutAcAndInvalidModes()
        {
            var fake = new FakeFirmware();
            fake.Values[AsusHardware.ProfileDevice] = 0x10000;
            var hw = new AsusHardware(fake);
            Assert.Equal(AsusChangeResult.Refused, hw.SetProfile(1, false));
            Assert.Equal(AsusChangeResult.Refused, hw.SetProfile(3, true));
            Assert.Equal(0, fake.Writes);
            Assert.Equal(AsusChangeResult.Confirmed, hw.SetProfile(1, true));
            Assert.Equal(AsusHardware.ProfileDevice, fake.LastDevice);
            Assert.Equal(1u, fake.LastValue);
            Assert.Equal(1, fake.Writes);
            Assert.Equal(AsusChangeResult.Confirmed, hw.SetProfile(1, true));
            Assert.Equal(1, fake.Writes);
        }

        [Test]
        public void Profile_ReportsRefusalAndUnconfirmedReadback()
        {
            var fake = new FakeFirmware { Accept = false };
            fake.Values[AsusHardware.ProfileDevice] = 0x10000;
            var hw = new AsusHardware(fake);
            Assert.Equal(AsusChangeResult.Refused, hw.SetProfile(2, true));
            fake.Accept = true; fake.Update = false;
            Assert.Equal(AsusChangeResult.Unverified, hw.SetProfile(2, true));
        }

        [Test]
        public void ChargeAndKeyboard_AreBoundedAndVerified()
        {
            var fake = new FakeFirmware();
            fake.Values[AsusHardware.ChargeDevice] = 0x10064;
            fake.Values[AsusHardware.KeyboardDevice] = 0x10081;
            var hw = new AsusHardware(fake);
            Assert.Equal(AsusChangeResult.Refused, hw.SetChargeLimit(75));
            Assert.Equal(AsusChangeResult.Refused, hw.SetKeyboard(4));
            Assert.Equal(0, fake.Writes);
            Assert.Equal(AsusChangeResult.Confirmed, hw.SetChargeLimit(80));
            Assert.Equal(80u, fake.LastValue);
            Assert.Equal(AsusChangeResult.Confirmed, hw.SetKeyboard(3));
            Assert.Equal(0x83u, fake.LastValue);
            Assert.Equal(AsusChangeResult.Confirmed, hw.SetKeyboard(0));
            Assert.Equal(0u, fake.LastValue);
        }

        [Test]
        public void BatteryHealth_UsesCapacityNotChargeLevel()
        {
            Assert.Equal<double?>(75.0, BatteryReader.Health(48000, 36000));
            Assert.Null(BatteryReader.Health(0, 36000));
            Assert.Null(BatteryReader.Health(48000, uint.MaxValue));
            Assert.Null(BatteryReader.Health(null, 36000));
        }

        [Test]
        public void Read_OnlyUsesReadOperations()
        {
            var fake = new FakeFirmware();
            fake.Values[AsusHardware.CpuFanDevice] = 0x10016;
            fake.Values[AsusHardware.GpuFanDevice] = 0x1001E;
            var state = new AsusHardware(fake).Read();
            Assert.Equal<int?>(2200, state.CpuRpm);
            Assert.Equal<int?>(3000, state.GpuRpm);
            Assert.Equal(0, fake.Writes);
        }

        [Test]
        public void GpuFallback_PreservesNvmlSensorsAndLabelsGlobalUsage()
        {
            var primary = new GpuMetrics { IsAvailable = true, Source = "NVML", TemperatureC = 45, MemoryTotalBytes = 4000 };
            var result = GpuSampler.WithFallback(primary, 18);
            Assert.Equal<double?>(18, result.UsagePercent);
            Assert.Equal<double?>(45, result.TemperatureC);
            Assert.Equal<ulong?>(4000, result.MemoryTotalBytes);
            Assert.Equal("NVML", result.Source);
            Assert.Equal(GpuSampler.GlobalUsageSource, result.UsageSource);
        }

        [Test]
        public void GpuFallback_PrioritizesRealNvmlUsageAndNeverInventsZero()
        {
            var primary = new GpuMetrics { IsAvailable = true, Source = "NVML", UsagePercent = 0 };
            Assert.Equal<double?>(0, GpuSampler.WithFallback(primary, 60).UsagePercent);
            Assert.Equal("NVML", primary.UsageSource);
            var missing = GpuSampler.WithFallback(new GpuMetrics { IsAvailable = true, Source = "NVML" }, null);
            Assert.Null(missing.UsagePercent);
            Assert.Null(missing.UsageSource);
        }
    }
}
