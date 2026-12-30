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

        [Test]
        public void Fans_AcceptFirmwareWithoutPresenceBit()
        {
            Assert.Equal<int?>(2200, AsusHardware.FanRpm(22));
            Assert.Null(AsusHardware.FanRpm(121));
        }

        [Test]
        public void LegacyProfile_RequiresExplicitConsentAndReadback()
        {
            var fake = new FakeFirmware();
            fake.Values[AsusHardware.FanModeDevice] = 0x10000;
            var hw = new AsusHardware(fake);
            Assert.True(hw.Read().LegacyProfileOnly);
            Assert.Equal(AsusChangeResult.Unsupported, hw.SetProfile(2, true, false));
            Assert.Equal(0, fake.Writes);
            Assert.Equal(AsusChangeResult.Refused, hw.SetProfile(1, false, true));
            Assert.Equal(AsusChangeResult.Confirmed, hw.SetProfile(2, true, true));
            Assert.Equal(AsusHardware.FanModeDevice, fake.LastDevice);
            // Le profil moderne reste prioritaire dès qu'il est lisible.
            fake.Values[AsusHardware.ProfileDevice] = 0x10000;
            Assert.Equal(AsusChangeResult.Confirmed, hw.SetProfile(2, true, true));
            Assert.Equal(AsusHardware.ProfileDevice, fake.LastDevice);
        }

        [Test]
        public void CpuTemperature_RejectsImplausibleValues()
        {
            Assert.Equal<int?>(47, AsusHardware.TemperatureValue(0x1002F));
            Assert.Null(AsusHardware.TemperatureValue(0x10000));
            Assert.Null(AsusHardware.TemperatureValue(0x100FF));
            Assert.Null(AsusHardware.TemperatureValue(0xFFFFFFFE));
        }

        [Test]
        public void AcpiRequest_HasDocumentedLayout()
        {
            Assert.SequenceEqual(new byte[] { 0x44, 0x53, 0x54, 0x53, 8, 0, 0, 0, 0x75, 0, 0x12, 0, 0, 0, 0, 0 },
                AsusAcpi.BuildRequest(0x53545344, AsusHardware.ProfileDevice, 0));
        }

        [Test]
        public void MissingAsusDriver_IsReportedWithoutThrowing()
        {
            using (var firmware = new AsusFirmware())
            {
                if (firmware.IsNative) throw new SkipException("Pilote ASUS présent sur cette machine.");
                Assert.Contains("WMI (repli", firmware.Transport);
                Assert.False(new AsusHardware(firmware).Read().AnyDetected);
            }
        }
    }

    public sealed class BatteryDeviceTests
    {
        private static byte[] Info(uint capabilities, uint design, uint full, uint cycles)
        {
            var data = new byte[36];
            System.BitConverter.GetBytes(capabilities).CopyTo(data, 0);
            System.Text.Encoding.ASCII.GetBytes("LION").CopyTo(data, 8);
            System.BitConverter.GetBytes(design).CopyTo(data, 12);
            System.BitConverter.GetBytes(full).CopyTo(data, 16);
            System.BitConverter.GetBytes(cycles).CopyTo(data, 32);
            return data;
        }

        [Test]
        public void Information_DecodesCapacitiesAndRejectsRelativeUnits()
        {
            BatteryDetails d = BatteryDevice.DecodeInformation(Info(0x80000000, 48000, 41280, 312));
            Assert.Equal<uint?>(48000, d.DesignMwh);
            Assert.Equal<uint?>(41280, d.FullMwh);
            Assert.Equal<uint?>(312, d.CycleCount);
            Assert.Equal("LION", d.Chemistry);
            BatteryDetails relative = BatteryDevice.DecodeInformation(Info(0x40000000, 100, 86, 0));
            Assert.Null(relative.DesignMwh);
            Assert.Null(relative.CycleCount);
        }

        [Test]
        public void Status_KeepsSignAndRejectsUnknownRate()
        {
            var d = new BatteryDetails { FullMwh = 41280 };
            var status = new byte[16];
            System.BitConverter.GetBytes(30000u).CopyTo(status, 4);
            System.BitConverter.GetBytes(11800u).CopyTo(status, 8);
            System.BitConverter.GetBytes(-15500).CopyTo(status, 12);
            BatteryDevice.DecodeStatus(d, status);
            Assert.Equal<int?>(-15500, d.RateMw);
            Assert.Equal<uint?>(30000, d.RemainingMwh);
            var unknown = new BatteryDetails();
            System.BitConverter.GetBytes(int.MinValue).CopyTo(status, 12);
            BatteryDevice.DecodeStatus(unknown, status);
            Assert.Null(unknown.RateMw);
            Assert.Null(unknown.RemainingMwh);
        }

        [Test]
        public void EffectiveFrequency_FollowsPerformanceAndNeverGuesses()
        {
            Assert.Close(4200, CpuSampler.EffectiveFrequencyMhz(2500, 168), 0.01);
            Assert.Null(CpuSampler.EffectiveFrequencyMhz(null, 168));
            Assert.Null(CpuSampler.EffectiveFrequencyMhz(2500, null));
        }
    }
}
