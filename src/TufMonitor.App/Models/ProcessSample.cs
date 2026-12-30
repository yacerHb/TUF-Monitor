namespace TufMonitor.Models
{
    /// <summary>Mesures d’un processus pour un cycle. CpuPercent vaut null tant que le delta n’est pas connu.</summary>
    public sealed class ProcessSample
    {
        public int Pid { get; set; }
        public string Name { get; set; }
        public double? CpuPercent { get; set; }
        /// <summary>Moteur graphique le plus sollicité par ce processus, tous GPU confondus.</summary>
        public double? GpuPercent { get; set; }
        public ulong WorkingSetBytes { get; set; }
        public ulong PrivateBytes { get; set; }
    }
}
