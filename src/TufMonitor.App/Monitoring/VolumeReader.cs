using System;
using System.Collections.Generic;
using System.IO;
using TufMonitor.Models;

namespace TufMonitor.Monitoring
{
    /// <summary>Volumes fixes prêts, lus via DriveInfo (capacités réelles, aucune écriture).</summary>
    public static class VolumeReader
    {
        public static List<VolumeMetrics> ReadVolumes()
        {
            var volumes = new List<VolumeMetrics>();
            DriveInfo[] drives;
            try { drives = DriveInfo.GetDrives(); }
            catch { return volumes; }

            foreach (DriveInfo drive in drives)
            {
                try
                {
                    if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;
                    ulong total = (ulong)drive.TotalSize;
                    if (total == 0) continue;
                    ulong free = (ulong)drive.AvailableFreeSpace;
                    if (free > total) free = total;
                    ulong used = total - free;
                    string label = string.Empty;
                    string format = string.Empty;
                    try { label = drive.VolumeLabel ?? string.Empty; } catch { }
                    try { format = drive.DriveFormat ?? string.Empty; } catch { }
                    volumes.Add(new VolumeMetrics
                    {
                        Name = drive.Name.TrimEnd('\\'),
                        Label = label,
                        Format = format,
                        TotalBytes = total,
                        FreeBytes = free,
                        UsedBytes = used,
                        UsedPercent = (double)used * 100.0 / total
                    });
                }
                catch
                {
                    // Un volume qui disparaît ou refuse la lecture est simplement ignoré.
                }
            }
            return volumes;
        }
    }
}
