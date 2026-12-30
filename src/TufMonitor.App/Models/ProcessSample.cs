namespace TufMonitor.Models
{
    /// <summary>Mesures d’un processus pour un cycle. CpuPercent vaut null tant que le delta n’est pas connu.</summary>
    public sealed class ProcessSample
    {
        public int Pid { get; set; }
        public string Name { get; set; }
        public double? CpuPercent { get; set; }
        public ulong WorkingSetBytes { get; set; }
        public ulong PrivateBytes { get; set; }
    }
}
