using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using TufMonitor.Models;
using TufMonitor.Services;

namespace TufMonitor.Tests
{
    public sealed class HistoryCsvTests
    {
        private static SystemSnapshot Snapshot(DateTime timestamp)
        {
            return new SystemSnapshot
            {
                Timestamp = timestamp,
                Cpu = new CpuMetrics { UsagePercent = 23.46, FrequencyMhz = 2500, LogicalProcessors = 8 },
                Memory = new MemoryMetrics
                {
                    IsAvailable = true,
                    TotalBytes = 16UL * 1024 * 1024 * 1024,
                    AvailableBytes = 8UL * 1024 * 1024 * 1024,
                    UsedBytes = 8UL * 1024 * 1024 * 1024,
                    UsagePercent = 50.0
                },
                Gpu = new GpuMetrics
                {
                    IsAvailable = true,
                    Name = "Test GPU",
                    Source = "NVML",
                    DriverVersion = "1.0",
                    UsagePercent = 33.34,
                    MemoryUsedBytes = 512UL * 1024 * 1024,
                    MemoryTotalBytes = 4UL * 1024 * 1024 * 1024,
                    TemperatureC = 41.26,
                    PowerWatts = 15.04
                },
                Disk = new DiskMetrics
                {
                    ActivePercent = 12.34,
                    ReadBytesPerSec = 2.0 * 1024 * 1024,
                    WriteBytesPerSec = 1.5 * 1024 * 1024
                },
                CpuTemperatureC = 44.06,
                CpuTemperatureSource = "ACPI \\_TZ.THRM"
            };
        }

        [Test]
        public void Headers_AreStableAndUnitBearing()
        {
            Assert.Equal(16, CsvExporter.Headers.Length);
            Assert.Equal("Horodatage", CsvExporter.Headers[0]);
            Assert.Equal("CPU (%)", CsvExporter.Headers[1]);
            Assert.Equal("Température CPU (°C)", CsvExporter.Headers[3]);
            Assert.Equal("GPU (%)", CsvExporter.Headers[7]);
            Assert.Equal("Écriture disque (Mo/s)", CsvExporter.Headers[14]);
            Assert.Equal("Source charge GPU", CsvExporter.Headers[15]);
        }

        [Test]
        public void ToCsv_HeaderOnlyWhenNoSnapshots()
        {
            Assert.Equal(string.Join(";", CsvExporter.Headers) + "\r\n", CsvExporter.ToCsv(new SystemSnapshot[0]));
        }

        [Test]
        public void ToCsv_WritesFrenchNumbersAndEmptyMissingCells()
        {
            DateTime timestamp = new DateTime(2026, 12, 30, 15, 4, 5, DateTimeKind.Local);
            string csv = CsvExporter.ToCsv(new[] { Snapshot(timestamp) });
            string[] lines = csv.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(2, lines.Length);
            string[] fields = lines[1].Split(';');
            Assert.Equal(16, fields.Length);
            Assert.Equal(timestamp.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture), fields[0]);
            Assert.Equal("23,5", fields[1]);
            Assert.Equal("2500", fields[2]);
            Assert.Equal("44,1", fields[3]);
            Assert.Equal("8192,0", fields[4]);
            Assert.Equal("16384,0", fields[5]);
            Assert.Equal("50,0", fields[6]);
            Assert.Equal("33,3", fields[7]);
            Assert.Equal("512,0", fields[8]);
            Assert.Equal("4096,0", fields[9]);
            Assert.Equal("41,3", fields[10]);
            Assert.Equal("15,0", fields[11]);
            Assert.Equal("12,3", fields[12]);
            Assert.Equal("2,00", fields[13]);
            Assert.Equal("1,50", fields[14]);
            Assert.Equal("NVML", fields[15]);
        }

        [Test]
        public void ToCsv_UnavailableSensorsBecomeEmptyCellsNotZero()
        {
            var snapshot = new SystemSnapshot
            {
                Timestamp = new DateTime(2026, 12, 30, 15, 4, 5, DateTimeKind.Local),
                Cpu = new CpuMetrics { UsagePercent = null, FrequencyMhz = null },
                Memory = new MemoryMetrics { IsAvailable = false },
                Gpu = GpuMetrics.Unavailable("Capteur absent"),
                Disk = new DiskMetrics(),
                CpuTemperatureC = null
            };
            string csv = CsvExporter.ToCsv(new[] { snapshot });
            string[] lines = csv.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            string[] fields = lines[1].Split(';');
            Assert.Equal(16, fields.Length);
            Assert.True(fields[0].Length > 0);
            for (int i = 1; i < fields.Length; i++)
            {
                Assert.Equal(string.Empty, fields[i], "La colonne " + CsvExporter.Headers[i] + " doit rester vide.");
            }
        }

        [Test]
        public void Escape_QuotesDelimitersAndLineBreaks()
        {
            Assert.Equal(string.Empty, CsvExporter.Escape(null));
            Assert.Equal("abc", CsvExporter.Escape("abc"));
            Assert.Equal("\"a;b\"", CsvExporter.Escape("a;b"));
            Assert.Equal("\"a\"\"b\"", CsvExporter.Escape("a\"b"));
            Assert.Equal("\"a\nb\"", CsvExporter.Escape("a\nb"));
            Assert.Equal("\"a;\"\"b\"\"\nc\"", CsvExporter.Escape("a;\"b\"\nc"));
        }

        [Test]
        public void Number_ReturnsEmptyForMissingAndUsesComma()
        {
            Assert.Equal(string.Empty, CsvExporter.Number(null, 2));
            Assert.Equal(string.Empty, CsvExporter.Number(double.NaN, 2));
            Assert.Equal(string.Empty, CsvExporter.Number(double.PositiveInfinity, 2));
            Assert.Equal("1,26", CsvExporter.Number(1.256, 2));
            Assert.Equal("0,0", CsvExporter.Number(-0.01, 1));
        }

        [Test]
        public void WriteFile_UsesUtf8BomAndMatchesToCsv()
        {
            string dir = Path.Combine(Path.GetTempPath(), "TUF-Monitor-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "export.csv");
            try
            {
                var snapshots = new List<SystemSnapshot>
                {
                    Snapshot(new DateTime(2026, 12, 30, 15, 4, 5, DateTimeKind.Local)),
                    Snapshot(new DateTime(2026, 12, 30, 15, 4, 6, DateTimeKind.Local))
                };
                CsvExporter.WriteFile(path, snapshots);
                byte[] bytes = File.ReadAllBytes(path);
                Assert.True(bytes.Length > 3);
                Assert.Equal((byte)0xEF, bytes[0]);
                Assert.Equal((byte)0xBB, bytes[1]);
                Assert.Equal((byte)0xBF, bytes[2]);
                string text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
                Assert.Equal(CsvExporter.ToCsv(snapshots), text);
                string[] lines = text.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
                Assert.Equal(3, lines.Length);
                Assert.True(text.EndsWith("\r\n", StringComparison.Ordinal));
                Assert.Equal(16, lines[1].Split(';').Length);
                Assert.Equal(16, lines[2].Split(';').Length);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        [Test]
        public void WriteFile_RejectsEmptyPath()
        {
            Assert.Throws<ArgumentException>(() => CsvExporter.WriteFile(" ", new SystemSnapshot[0]));
        }
    }

    public sealed class HistoryBufferTests
    {
        private static SystemSnapshot At(int second)
        {
            return new SystemSnapshot { Timestamp = new DateTime(2026, 12, 30, 15, 0, second, DateTimeKind.Local) };
        }

        [Test]
        public void Add_EvictsOldestWhenCapacityReached()
        {
            var buffer = new HistoryBuffer(3);
            for (int i = 1; i <= 5; i++) buffer.Add(At(i));
            Assert.Equal(3, buffer.Capacity);
            Assert.Equal(3, buffer.Count);
            int[] seconds = buffer.ToArray().Select(s => s.Timestamp.Second).ToArray();
            Assert.SequenceEqual(new[] { 3, 4, 5 }, seconds);
        }

        [Test]
        public void GetNewest_ReturnsReverseChronologicalOrderAndHonoursLimit()
        {
            var buffer = new HistoryBuffer(10);
            for (int i = 1; i <= 5; i++) buffer.Add(At(i));
            int[] newest = buffer.GetNewest(2).Select(s => s.Timestamp.Second).ToArray();
            Assert.SequenceEqual(new[] { 5, 4 }, newest);
            Assert.Equal(5, buffer.GetNewest(99).Length);
            Assert.Empty(buffer.GetNewest(0));
            Assert.Empty(buffer.GetNewest(-3));
        }

        [Test]
        public void InvalidArguments_AreRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new HistoryBuffer(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new HistoryBuffer(-1));
            var buffer = new HistoryBuffer(2);
            Assert.Throws<ArgumentNullException>(() => buffer.Add(null));
        }

        [Test]
        public void Clear_EmptiesTheBuffer()
        {
            var buffer = new HistoryBuffer(4);
            buffer.Add(At(1));
            buffer.Add(At(2));
            buffer.Clear();
            Assert.Equal(0, buffer.Count);
            Assert.Empty(buffer.ToArray());
            Assert.Empty(buffer.GetNewest(10));
        }
    }
}
