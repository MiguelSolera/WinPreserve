using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

internal sealed class OptimizationMetrics
{
    internal const int SampleSeconds = 10;
    internal double? CpuPercent;
    internal double? RamPercent;
    internal double? RamMb;
    internal double? DiskMbPerSecond;
    internal double? NetworkMbps;

    internal static async Task Sample(Action<OptimizationMetrics> publish)
    {
        using (var disk = new DiskCounter())
        {
            var first = CpuTimes.Read();
            long? networkFirst = NetworkBytes();
            var elapsed = Stopwatch.StartNew();
            double previous = 0;
            for (int second = 1; second <= SampleSeconds; second++)
            {
                var delay = TimeSpan.FromSeconds(second) - elapsed.Elapsed;
                if (delay > TimeSpan.Zero)
                    await Task.Delay(delay);
                double now = elapsed.Elapsed.TotalSeconds;
                var last = CpuTimes.Read();
                long? networkLast = NetworkBytes();
                var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf(typeof(MemoryStatus)) };
                bool memoryRead = GlobalMemoryStatusEx(ref memory);

                publish(new OptimizationMetrics
                {
                    CpuPercent = CpuTimes.Usage(first, last),
                    RamPercent = memoryRead ? (double?)memory.Load : null,
                    RamMb = memoryRead ? (double?)(memory.TotalPhysical - memory.AvailablePhysical) / 1048576 : null,
                    DiskMbPerSecond = disk.ReadMbPerSecond(),
                    NetworkMbps = networkFirst.HasValue && networkLast >= networkFirst
                        ? (networkLast - networkFirst) * 8 / (now - previous) / 1000000 : null
                });
                first = last;
                networkFirst = networkLast;
                previous = now;
            }
        }
    }

    internal static OptimizationMetrics Average(IList<OptimizationMetrics> samples)
    {
        return new OptimizationMetrics
        {
            CpuPercent = samples.Average(sample => sample.CpuPercent),
            RamPercent = samples.Average(sample => sample.RamPercent),
            RamMb = samples.Average(sample => sample.RamMb),
            DiskMbPerSecond = samples.Average(sample => sample.DiskMbPerSecond),
            NetworkMbps = samples.Average(sample => sample.NetworkMbps)
        };
    }

    private static long? NetworkBytes()
    {
        try
        {
            long total = 0;
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up ||
                    adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    adapter.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                    continue;
                var stats = adapter.GetIPStatistics();
                total += stats.BytesReceived + stats.BytesSent;
            }
            return total;
        }
        catch (NetworkInformationException) { return null; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CpuTimes
    {
        private ulong idle;
        private ulong kernel;
        private ulong user;

        internal static CpuTimes? Read()
        {
            ulong idle, kernel, user;
            if (!GetSystemTimes(out idle, out kernel, out user)) return null;
            return new CpuTimes { idle = idle, kernel = kernel, user = user };
        }

        internal static double? Usage(CpuTimes? first, CpuTimes? last)
        {
            if (!first.HasValue || !last.HasValue) return null;
            var a = first.Value;
            var b = last.Value;
            if (b.idle < a.idle || b.kernel < a.kernel || b.user < a.user) return null;
            ulong total = (b.kernel - a.kernel) + (b.user - a.user);
            ulong idle = b.idle - a.idle;
            return total > 0 && idle <= total ? 100.0 * (total - idle) / total : (double?)null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        internal uint Length;
        internal uint Load;
        internal ulong TotalPhysical;
        internal ulong AvailablePhysical;
        internal ulong TotalPageFile;
        internal ulong AvailablePageFile;
        internal ulong TotalVirtual;
        internal ulong AvailableVirtual;
        internal ulong AvailableExtendedVirtual;
    }

    private sealed class DiskCounter : IDisposable
    {
        private const uint FormatDouble = 0x200;
        private IntPtr query;
        private IntPtr counter;
        private readonly bool ready;

        internal DiskCounter()
        {
            ready = PdhOpenQuery(null, IntPtr.Zero, out query) == 0 &&
                PdhAddEnglishCounter(query, @"\PhysicalDisk(_Total)\Disk Bytes/sec", IntPtr.Zero, out counter) == 0 &&
                PdhCollectQueryData(query) == 0;
        }

        internal double? ReadMbPerSecond()
        {
            FormattedCounter value;
            if (!ready || PdhCollectQueryData(query) != 0 ||
                PdhGetFormattedCounterValue(counter, FormatDouble, IntPtr.Zero, out value) != 0 ||
                value.Status > 1 || value.Value < 0 || double.IsNaN(value.Value) || double.IsInfinity(value.Value))
                return null;
            return value.Value / 1000000;
        }

        public void Dispose()
        {
            if (query != IntPtr.Zero) PdhCloseQuery(query);
        }
    }

    [StructLayout(LayoutKind.Explicit, Size = 16)]
    private struct FormattedCounter
    {
        [FieldOffset(0)] internal uint Status;
        [FieldOffset(8)] internal double Value;
    }

    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQuery(string source, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")] private static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out FormattedCounter value);
    [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(IntPtr query);
}
