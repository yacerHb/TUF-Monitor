using System.Collections.Generic;
using System.Linq;
using TufMonitor.Models;
using TufMonitor.Services;

namespace TufMonitor.Tests
{
    public sealed class ProcessListFilterTests
    {
        private static ProcessSample Sample(int pid, string name, double? cpu, ulong memoryMb)
        {
            return new ProcessSample { Pid = pid, Name = name, CpuPercent = cpu, WorkingSetBytes = memoryMb * 1024UL * 1024UL };
        }

        private static List<ProcessSample> Fixture()
        {
            return new List<ProcessSample>
            {
                Sample(100, "chrome.exe", 25.0, 500),
                Sample(200, "game.exe", 50.0, 1024),
                Sample(300, "tiny.exe", null, 50),
                Sample(400, "System", null, 10),
                Sample(401, "idle.exe", null, 50)
            };
        }

        [Test]
        public void DefaultSort_PutsKnownCpuFirstThenMemoryAndName()
        {
            List<ProcessSample> result = ProcessListFilter.Apply(Fixture(), null);
            Assert.SequenceEqual(
                new[] { "game.exe", "chrome.exe", "idle.exe", "tiny.exe", "System" },
                result.Select(s => s.Name));
        }

        [Test]
        public void Filter_MatchesNameIgnoringCase()
        {
            List<ProcessSample> result = ProcessListFilter.Apply(Fixture(), "GAME");
            Assert.Equal(1, result.Count);
            Assert.Equal(200, result[0].Pid);
        }

        [Test]
        public void Filter_MatchesPidSubstring()
        {
            List<ProcessSample> result = ProcessListFilter.Apply(Fixture(), "40");
            Assert.SequenceEqual(new[] { 401, 400 }, result.Select(s => s.Pid));
        }

        [Test]
        public void Filter_TrimsQueryAndReturnsEmptyWhenNoMatch()
        {
            Assert.Equal(1, ProcessListFilter.Apply(Fixture(), "  chro  ").Count);
            Assert.Empty(ProcessListFilter.Apply(Fixture(), "processus-inexistant"));
        }

        [Test]
        public void MaxCount_LimitsResultsAfterSorting()
        {
            List<ProcessSample> result = ProcessListFilter.Apply(Fixture(), string.Empty, 2);
            Assert.SequenceEqual(new[] { "game.exe", "chrome.exe" }, result.Select(s => s.Name));
            Assert.Equal(0, ProcessListFilter.Apply(Fixture(), string.Empty, 0).Count);
        }

        [Test]
        public void EqualCpu_IsBrokenByMemoryThenName()
        {
            var samples = new List<ProcessSample>
            {
                Sample(1, "beta.exe", 5.0, 100),
                Sample(2, "alpha.exe", 5.0, 100),
                Sample(3, "gros.exe", 5.0, 200),
                Sample(4, "petit.exe", 5.0, 50)
            };
            Assert.SequenceEqual(
                new[] { "gros.exe", "alpha.exe", "beta.exe", "petit.exe" },
                ProcessListFilter.Apply(samples, null).Select(s => s.Name));
        }

        [Test]
        public void NullInputs_AreHandledWithoutException()
        {
            Assert.Empty(ProcessListFilter.Apply(null, "x"));
            Assert.Empty(ProcessListFilter.Apply(new ProcessSample[] { null, null }, null));
            Assert.Equal(2, ProcessListFilter.Apply(new[] { null, Sample(1, "a.exe", 1.0, 1), Sample(2, "b.exe", 2.0, 1) }, null).Count);
        }
    }
}
