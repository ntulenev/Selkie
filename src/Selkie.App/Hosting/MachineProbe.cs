using System.IO;
using System.Runtime.InteropServices;

namespace Selkie.App.Hosting;

/// <summary>
/// Samples Windows processor load and the local application data volume.
/// </summary>
internal sealed class MachineProbe
{
    internal string Sample()
    {
        if (GetSystemTimes(out var idle, out var kernel, out var user))
        {
            var total = kernel + user;
            if (_total > 0 && total > _total)
                _cpu = 1 - (idle - _idle) / (double)(total - _total);
            _idle = idle;
            _total = total;
        }
        var memory = GC.GetGCMemoryInfo();
        var ratio = (double)memory.MemoryLoadBytes / Math.Max(1, memory.TotalAvailableMemoryBytes);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var free = new DriveInfo(Path.GetPathRoot(local)!).AvailableFreeSpace;
        Status = $"CPU {_cpu:P0}   ·   memory {ratio:P0}   ·   local disk {free / (double)GiB:N1} GiB free";
        if (free < FreeFloor) return "Low disk space";
        if (ratio >= HighLoad) return "Memory pressure";
        return _cpu >= HighLoad ? "CPU pressure" : "";
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    internal string Status { get; private set; } = "";
    private const long GiB = 1024L * 1024 * 1024;
    private const long FreeFloor = 2 * GiB;
    private const double HighLoad = .90;
    private long _total;
    private long _idle;
    private double _cpu;
}
