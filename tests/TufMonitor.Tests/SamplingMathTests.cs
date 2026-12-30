using System;
using System.Collections.Generic;
using TufMonitor.Monitoring;
using TufMonitor.Models;

namespace TufMonitor.Tests
{
    public sealed class CpuMathTests
    {
        [Test]
        public void CpuUsage_ComputesBusyShareOfKernelPlusUserDelta()
        {
            var previous = new CpuTimes(100, 200, 100);
            var current = new CpuTimes(150, 300, 200);
            // delta idle 50, delta kernel 100, delta user 100 -> 150 / 200 = 75 %.
            Assert.Close(75.0, CpuUsageCalculator.Compute(previous, current), 1e-9);
        }

        [Test]
        public void CpuUsage_FullBusyAndFullIdle()
        {
            Assert.Close(100.0, CpuUsageCalculator.Compute(new CpuTimes(0, 100, 100), new CpuTimes(0, 200, 200)), 1e-9);
            Assert.Close(0.0, CpuUsageCalculator.Compute(new CpuTimes(100, 200, 100), new CpuTimes(300, 300, 100)), 1e-9);
        }

        [Test]
        public void CpuUsage_ClampsIdleDeltaLargerThanTotal()
        {
            // Cas bizarre où le delta idle dépasse le delta total : le résultat reste borné à 0 %.
            Assert.Close(0.0, CpuUsageCalculator.Compute(new CpuTimes(0, 100, 100), new CpuTimes(500, 200, 100)), 1e-9);
        }

        [Test]
        public void CpuUsage_NoElapsedTimeReturnsNull()
        {
            var same = new CpuTimes(100, 200, 100);
            Assert.Null(CpuUsageCalculator.Compute(same, same));
        }

        [Test]
        public void CpuUsage_BackwardsCountersReturnNull()
        {
            Assert.Null(CpuUsageCalculator.Compute(new CpuTimes(100, 200, 100), new CpuTimes(90, 200, 100)));
            Assert.Null(CpuUsageCalculator.Compute(new CpuTimes(100, 200, 100), new CpuTimes(100, 190, 100)));
            Assert.Null(CpuUsageCalculator.Compute(new CpuTimes(100, 200, 100), new CpuTimes(100, 200, 90)));
        }

        [Test]
        public void ProcessCpu_NormalizesAgainstLogicalProcessors()
        {
            // 0,5 s de CPU en 1 s sur 8 processeurs logiques = 6,25 % de la capacité totale.
            Assert.Close(6.25, ProcessCpuCalculator.Compute(10000000UL, 15000000UL, 1.0, 8), 1e-9);
            // 1 s de CPU en 1 s sur 4 processeurs logiques = 25 %.
            Assert.Close(25.0, ProcessCpuCalculator.Compute(0UL, 10000000UL, 1.0, 4), 1e-9);
        }

        [Test]
        public void ProcessCpu_ClampsAndRejectsInvalidDeltas()
        {
            Assert.Close(100.0, ProcessCpuCalculator.Compute(0UL, 80000000UL, 1.0, 8), 1e-9);
            Assert.Null(ProcessCpuCalculator.Compute(100UL, 200UL, 0.0, 8));
            Assert.Null(ProcessCpuCalculator.Compute(100UL, 200UL, 1.0, 0));
            Assert.Null(ProcessCpuCalculator.Compute(200UL, 100UL, 1.0, 8));
        }
    }

    public sealed class GpuAggregationTests
    {
        private static KeyValuePair<string, double> Item(string name, double value)
        {
            return new KeyValuePair<string, double>(name, value);
        }

        [Test]
        public void SumsProcessesOfSameAdapterAndEngine_ThenTakesBusiestEngine()
        {
            var instances = new[]
            {
                Item("pid_10_luid_0x00000000_0x0000E631_phys_0_eng_0_engtype_3D", 20.0),
                Item("pid_20_luid_0x00000000_0x0000E631_phys_0_eng_0_engtype_3D", 10.0),
                Item("pid_10_luid_0x00000000_0x0000E631_phys_0_eng_1_engtype_Copy", 15.0),
                Item("pid_30_luid_0x00000000_0x0000D111_phys_0_eng_0_engtype_3D", 5.0)
            };
            Assert.Close(30.0, GpuEngineAggregator.ComputeOverall(instances), 1e-9);
        }

        [Test]
        public void DifferentEnginesAreNotAddedTogether()
        {
            var instances = new[]
            {
                Item("pid_1_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 20.0),
                Item("pid_2_luid_0x0_0x1_phys_0_eng_1_engtype_Copy", 25.0)
            };
            Assert.Close(25.0, GpuEngineAggregator.ComputeOverall(instances), 1e-9);
        }

        [Test]
        public void DifferentAdaptersAreNotAddedTogether()
        {
            var instances = new[]
            {
                Item("pid_1_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 20.0),
                Item("pid_2_luid_0x0_0x2_phys_0_eng_0_engtype_3D", 45.0)
            };
            Assert.Close(45.0, GpuEngineAggregator.ComputeOverall(instances), 1e-9);
        }

        [Test]
        public void OverallIsClampedToHundredAndIgnoresInvalidEntries()
        {
            var instances = new[]
            {
                Item("pid_1_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 70.0),
                Item("pid_2_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 60.0),
                Item("pid_3_luid_0x0_0x1_phys_0_eng_0_engtype_Copy", double.NaN),
                Item("pid_4_luid_0x0_0x1_phys_0_eng_0_engtype_Copy", -5.0),
                Item("instance_sans_type", 50.0),
                Item("", 50.0)
            };
            Assert.Close(100.0, GpuEngineAggregator.ComputeOverall(instances), 1e-9);
        }

        [Test]
        public void NoValidInstanceReturnsNull()
        {
            Assert.Null(GpuEngineAggregator.ComputeOverall(null));
            Assert.Null(GpuEngineAggregator.ComputeOverall(new KeyValuePair<string, double>[0]));
            Assert.Null(GpuEngineAggregator.ComputeOverall(new[] { Item("pid_1_luid_0x0_0x1_phys_0_eng_0_engtype_3D", double.NaN) }));
        }
    }

    public sealed class SensorMathTests
    {
        [Test]
        public void ThermalCounters_ConvertKelvinVariantsToCelsius()
        {
            Assert.Close(44.05, SensorMath.FromDeciKelvin(3172), 1e-9);
            Assert.Close(0.05, SensorMath.FromDeciKelvin(2732), 1e-9);
            Assert.Close(44.85, SensorMath.FromKelvin(318.0), 1e-9);
        }

        [Test]
        public void ThermalCounters_RejectImplausibleOrMissingValues()
        {
            Assert.Null(SensorMath.FromDeciKelvin(0));
            Assert.Null(SensorMath.FromDeciKelvin(double.NaN));
            Assert.Null(SensorMath.FromDeciKelvin(5000));
            Assert.Null(SensorMath.FromKelvin(0));
            Assert.Null(SensorMath.FromKelvin(double.PositiveInfinity));
            Assert.Null(SensorMath.FromKelvin(1000));
        }

        [Test]
        public void ClampPercent_BoundsValuesAndRejectsNaN()
        {
            Assert.Close(100.0, SensorMath.ClampPercent(123.4), 1e-9);
            Assert.Close(0.0, SensorMath.ClampPercent(-2.0), 1e-9);
            Assert.Close(42.5, SensorMath.ClampPercent(42.5), 1e-9);
            Assert.Null(SensorMath.ClampPercent(double.NaN));
            Assert.Null(SensorMath.ClampPercent(double.PositiveInfinity));
        }

        [Test]
        public void UnavailableGpu_NeverContainsInventedValues()
        {
            GpuMetrics unavailable = GpuMetrics.Unavailable(null);
            Assert.False(unavailable.IsAvailable);
            Assert.Equal("Capteur GPU indisponible", unavailable.UnavailableReason);
            Assert.Equal("Aucune", unavailable.Source);
            Assert.Null(unavailable.UsagePercent);
            Assert.Null(unavailable.MemoryUsedBytes);
            Assert.Null(unavailable.MemoryTotalBytes);
            Assert.Null(unavailable.TemperatureC);
            Assert.Null(unavailable.PowerWatts);
        }
    }
}
