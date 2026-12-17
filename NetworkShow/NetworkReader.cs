using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace NetworkShow;

internal sealed record AdapterAddress(string AdapterName, string Address, string AdapterId);

/// <summary>Which adapters to leave out of the list.</summary>
internal sealed record AdapterFilter(bool HideVirtual, IReadOnlyCollection<string> Hidden)
{
    public static readonly AdapterFilter None = new(false, Array.Empty<string>());
}

internal static class NetworkReader
{
    // Adapters made by virtual-machine and container software. VPN adapters are deliberately
    // not here: they carry real traffic and their address is usually worth seeing.
    private static readonly string[] VirtualMarkers =
    {
        "VMware", "VirtualBox", "Hyper-V", "vEthernet", "WSL", "Docker", "Virtual Switch", "Parallels",
    };

    /// <summary>IPv4 addresses of every adapter that is up, excluding loopback and filtered adapters.</summary>
    public static List<AdapterAddress> GetIPv4Addresses(AdapterFilter filter)
    {
        var result = new List<AdapterAddress>();

        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up ||
                nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                (filter.HideVirtual && IsVirtual(nic)) ||
                filter.Hidden.Any(h => Matches(nic, h)))
            {
                continue;
            }

            foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
            {
                if (unicast.Address.AddressFamily == AddressFamily.InterNetwork)
                {
                    result.Add(new AdapterAddress(nic.Name, unicast.Address.ToString(), nic.Id));
                }
            }
        }

        return result;
    }

    public static bool IsVirtual(NetworkInterface nic) =>
        VirtualMarkers.Any(m => nic.Name.Contains(m, StringComparison.OrdinalIgnoreCase)
                             || nic.Description.Contains(m, StringComparison.OrdinalIgnoreCase));

    /// <summary>A HiddenAdapters entry matches the adapter's name or its description, ignoring case.</summary>
    private static bool Matches(NetworkInterface nic, string entry) =>
        !string.IsNullOrWhiteSpace(entry)
        && (string.Equals(nic.Name, entry.Trim(), StringComparison.OrdinalIgnoreCase)
            || string.Equals(nic.Description, entry.Trim(), StringComparison.OrdinalIgnoreCase));
}
