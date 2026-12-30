using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

namespace TufMonitor.Diagnostics
{
    public sealed class InterfaceInfo
    {
        public string Name, Kind, Address, Gateway;
        public long? SpeedMbps;
        public double? DownBytesPerSecond, UpBytesPerSecond;
    }

    public sealed class PingResult
    {
        public string Target;
        public int Sent, Received;
        public double? AverageMs, MaximumMs, JitterMs;
        public double LossPercent { get { return Sent == 0 ? 0 : 100.0 * (Sent - Received) / Sent; } }

        public static PingResult From(string target, IList<long?> times)
        {
            List<long> ok = times.Where(t => t.HasValue).Select(t => t.Value).ToList();
            var r = new PingResult { Target = target, Sent = times.Count, Received = ok.Count };
            if (ok.Count == 0) return r;
            r.AverageMs = ok.Average();
            r.MaximumMs = ok.Max();
            if (ok.Count > 1) r.JitterMs = Enumerable.Range(1, ok.Count - 1).Average(i => (double)Math.Abs(ok[i] - ok[i - 1]));
            return r;
        }
    }

    public sealed class AppConnections { public string Name { get; set; } public int Count { get; set; } public int RemoteHosts { get; set; } }

    public sealed class NetworkProbe
    {
        private readonly Dictionary<string, Tuple<long, long, long>> _last = new Dictionary<string, Tuple<long, long, long>>();

        public List<InterfaceInfo> Read()
        {
            var result = new List<InterfaceInfo>();
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
            {
                bool wifi = n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211, ethernet = n.NetworkInterfaceType == NetworkInterfaceType.Ethernet || n.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet;
                if ((!wifi && !ethernet) || n.OperationalStatus != OperationalStatus.Up) continue;
                IPInterfaceProperties properties = n.GetIPProperties();
                UnicastIPAddressInformation ip = properties.UnicastAddresses.FirstOrDefault(u => u.Address.AddressFamily == AddressFamily.InterNetwork);
                GatewayIPAddressInformation gateway = properties.GatewayAddresses.FirstOrDefault(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
                var info = new InterfaceInfo
                {
                    Name = n.Name, Kind = wifi ? "Wi-Fi" : "Ethernet", Address = ip == null ? null : ip.Address.ToString(), Gateway = gateway == null ? null : gateway.Address.ToString(),
                    SpeedMbps = n.Speed > 0 ? (long?)(n.Speed / 1000000) : null
                };
                IPInterfaceStatistics s = n.GetIPStatistics();
                long now = Stopwatch.GetTimestamp();
                Tuple<long, long, long> before;
                if (_last.TryGetValue(n.Id, out before))
                {
                    double seconds = (now - before.Item1) / (double)Stopwatch.Frequency;
                    info.DownBytesPerSecond = Rate(before.Item2, s.BytesReceived, seconds);
                    info.UpBytesPerSecond = Rate(before.Item3, s.BytesSent, seconds);
                }
                _last[n.Id] = Tuple.Create(now, s.BytesReceived, s.BytesSent);
                result.Add(info);
            }
            return result.OrderByDescending(i => i.Gateway != null).ToList();
        }

        public static double? Rate(long before, long now, double seconds) { return seconds <= 0 || now < before ? (double?)null : (now - before) / seconds; }

        public static PingResult Ping(string target, int count = 10)
        {
            var times = new List<long?>();
            using (var ping = new Ping())
                for (int i = 0; i < count; i++)
                {
                    try { PingReply r = ping.Send(target, 1000); times.Add(r != null && r.Status == IPStatus.Success ? (long?)r.RoundtripTime : null); }
                    catch (PingException) { times.Add(null); }
                    Thread.Sleep(100);
                }
            return PingResult.From(target, times);
        }

        /// <summary>
        /// Connexions TCP établies par application. Le débit par application exige des droits administrateur : il n'est pas affiché.
        /// </summary>
        public static List<AppConnections> Connections()
        {
            var byPid = new Dictionary<int, HashSet<uint>>();
            var counts = new Dictionary<int, int>();
            int size = 0;
            GetExtendedTcpTable(IntPtr.Zero, ref size, false, 2, 5, 0);
            IntPtr buffer = Marshal.AllocHGlobal(Math.Max(size, 4) + 4096);
            try
            {
                size += 4096;
                if (GetExtendedTcpTable(buffer, ref size, false, 2, 5, 0) != 0) return new List<AppConnections>();
                int rows = Marshal.ReadInt32(buffer);
                for (int i = 0; i < rows; i++)
                {
                    int offset = 4 + i * 24;
                    if (Marshal.ReadInt32(buffer, offset) != 5) continue; // ESTABLISHED
                    uint remote = unchecked((uint)Marshal.ReadInt32(buffer, offset + 12));
                    if ((remote & 0xFF) == 127) continue;
                    int pid = Marshal.ReadInt32(buffer, offset + 20);
                    if (!byPid.ContainsKey(pid)) { byPid[pid] = new HashSet<uint>(); counts[pid] = 0; }
                    byPid[pid].Add(remote);
                    counts[pid]++;
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
            return byPid.Select(p => new { Name = NameOf(p.Key), Count = counts[p.Key], Hosts = p.Value })
                .GroupBy(p => p.Name).Select(g => new AppConnections { Name = g.Key, Count = g.Sum(x => x.Count), RemoteHosts = g.SelectMany(x => x.Hosts).Distinct().Count() })
                .OrderByDescending(a => a.Count).ThenBy(a => a.Name).ToList();
        }

        private static string NameOf(int pid)
        {
            try { using (Process p = Process.GetProcessById(pid)) return p.ProcessName; } catch { return "PID " + pid; }
        }

        [DllImport("iphlpapi.dll")]
        private static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool order, int family, int tableClass, uint reserved);
    }
}
