using System;
using TufMonitor.Services;

namespace TufMonitor.Tests
{
    public sealed class FormattingTests
    {
        [Test]
        public void Percent_Null_ReturnsMissing()
        {
            Assert.Equal("—", Formatting.Percent(null));
            Assert.Equal("—", Formatting.Percent(double.NaN, 1));
            Assert.Equal("—", Formatting.Percent(double.PositiveInfinity, 1));
        }

        [Test]
        public void Percent_UsesFrenchDecimalAndRoundsAwayFromZero()
        {
            Assert.Equal("23 %", Formatting.Percent(23.2, 0));
            Assert.Equal("24 %", Formatting.Percent(23.5, 0));
            Assert.Equal("23,5 %", Formatting.Percent(23.46, 1));
            Assert.Equal("23,4 %", Formatting.Percent(23.44, 1));
            Assert.Equal("0,0 %", Formatting.Percent(-0.01, 1));
        }

        [Test]
        public void Bytes_UsesBinaryUnits()
        {
            Assert.Equal("512 o", Formatting.Bytes(512, 1));
            Assert.Equal("1,5 Ko", Formatting.Bytes(1536, 1));
            Assert.Equal("16,0 Go", Formatting.Bytes(16.0 * 1024 * 1024 * 1024, 1));
            Assert.Equal("—", Formatting.Bytes(null));
            Assert.Equal("—", Formatting.Bytes(-1));
        }

        [Test]
        public void MemoryCompact_SwitchesToGigabytes()
        {
            Assert.Equal("245 Mo", Formatting.MemoryCompact(245.0 * 1048576));
            Assert.Equal("1,5 Go", Formatting.MemoryCompact(1.5 * 1024 * 1024 * 1024));
            Assert.Equal("—", Formatting.MemoryCompact(null));
        }

        [Test]
        public void TemperatureAndFrequency_FormatAndHideMissingValues()
        {
            Assert.Equal("44 °C", Formatting.Temperature(44.05));
            Assert.Equal("45 °C", Formatting.Temperature(44.6));
            Assert.Equal("—", Formatting.Temperature(null));
            Assert.Equal("—", Formatting.Temperature(double.NaN));
            Assert.Equal("2,50 GHz", Formatting.Frequency(2500));
            Assert.Equal("800 MHz", Formatting.Frequency(800));
            Assert.Equal("—", Formatting.Frequency(null));
            Assert.Equal("—", Formatting.Frequency(0));
        }

        [Test]
        public void DiskRate_AdaptsUnits()
        {
            Assert.Equal("0 Ko/s", Formatting.DiskRate(0));
            Assert.Equal("1,5 Mo/s", Formatting.DiskRate(1.5 * 1024 * 1024));
            Assert.Equal("250 Mo/s", Formatting.DiskRate(250.0 * 1024 * 1024));
            Assert.Equal("—", Formatting.DiskRate(null));
            Assert.Equal("—", Formatting.DiskRate(-3));
        }

        [Test]
        public void Uptime_FormatsDaysHoursMinutes()
        {
            Assert.Equal("1 j 1 h 1 min", Formatting.Uptime(new TimeSpan(1, 1, 1, 1)));
            Assert.Equal("1 h", Formatting.Uptime(TimeSpan.FromHours(1)));
            Assert.Equal("0 min", Formatting.Uptime(TimeSpan.FromSeconds(59)));
            Assert.Equal("0 min", Formatting.Uptime(TimeSpan.FromSeconds(-5)));
        }

        [Test]
        public void Number_NeverProducesNegativeZero()
        {
            Assert.Equal("0,00", Formatting.Number(-0.004, 2));
            Assert.Equal("1234,5", Formatting.Number(1234.5, 1));
            Assert.Equal("—", Formatting.Number(null, 2));
        }
    }
}
