using System.Diagnostics;
using System.Net.NetworkInformation;

namespace NetworkShow;

/// <summary>Download/upload rates of one adapter, now and over the last minute.</summary>
internal sealed class AdapterTraffic
{
    public const int HistoryLength = 60;

    /// <summary>Bytes per second, oldest first; only the last <see cref="Count"/> entries are real.</summary>
    public float[] Down { get; } = new float[HistoryLength];
    public float[] Up { get; } = new float[HistoryLength];
    public int Count { get; private set; }

    public double DownRate => Count == 0 ? 0 : Down[^1];
    public double UpRate => Count == 0 ? 0 : Up[^1];

    internal long LastReceived;
    internal long LastSent;
    internal long LastTimestamp;

    internal void Push(float down, float up)
    {
        Array.Copy(Down, 1, Down, 0, HistoryLength - 1);
        Array.Copy(Up, 1, Up, 0, HistoryLength - 1);
        Down[^1] = down;
        Up[^1] = up;
        Count = Math.Min(Count + 1, HistoryLength);
    }
}

/// <summary>
/// Samples each adapter's byte counters (kept by Windows) once per call and turns the
/// difference into rates. Reads local counters only; sends nothing on the network.
/// </summary>
internal sealed class TrafficMonitor
{
    private readonly Dictionary<string, AdapterTraffic> adapters = new();

    // Listing adapters costs ~15 ms; reading counters of a known adapter well under 1 ms.
    // So the list is refreshed only with the address list (network change or every 10 s).
    private NetworkInterface[] interfaces = Array.Empty<NetworkInterface>();

    public AdapterTraffic? Get(string adapterId) => adapters.GetValueOrDefault(adapterId);

    /// <summary>Re-reads which adapters are up; call when the network may have changed.</summary>
    public void RefreshAdapters()
    {
        try
        {
            interfaces = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .ToArray();
        }
        catch (NetworkInformationException)
        {
            interfaces = Array.Empty<NetworkInterface>();
        }
    }

    public void Sample()
    {
        long now = Stopwatch.GetTimestamp();
        var seen = new HashSet<string>();

        foreach (var nic in interfaces)
        {
            long received, sent;
            try
            {
                var stats = nic.GetIPStatistics();
                received = stats.BytesReceived;
                sent = stats.BytesSent;
            }
            catch (NetworkInformationException)
            {
                continue;
            }

            seen.Add(nic.Id);
            if (!adapters.TryGetValue(nic.Id, out var traffic))
            {
                adapters[nic.Id] = new AdapterTraffic { LastReceived = received, LastSent = sent, LastTimestamp = now };
                continue;
            }

            double seconds = (now - traffic.LastTimestamp) / (double)Stopwatch.Frequency;
            if (seconds <= 0)
            {
                continue;
            }

            // Counters can reset (adapter restart); treat a negative difference as no traffic.
            float down = (float)Math.Max(0, (received - traffic.LastReceived) / seconds);
            float up = (float)Math.Max(0, (sent - traffic.LastSent) / seconds);
            traffic.Push(down, up);
            traffic.LastReceived = received;
            traffic.LastSent = sent;
            traffic.LastTimestamp = now;
        }

        foreach (var gone in adapters.Keys.Where(id => !seen.Contains(id)).ToList())
        {
            adapters.Remove(gone);
        }
    }

    /// <summary>"0 B/s", "812 B/s", "12.3 KB/s", "4.51 MB/s", "1.02 GB/s".</summary>
    public static string FormatRate(double bytesPerSecond)
    {
        string[] units = { "B/s", "KB/s", "MB/s", "GB/s" };
        double value = bytesPerSecond;
        int unit = 0;
        while (value >= 1000 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        string number = unit == 0 ? $"{value:0}" : value < 10 ? $"{value:0.00}" : value < 100 ? $"{value:0.0}" : $"{value:0}";
        return $"{number} {units[unit]}";
    }
}
