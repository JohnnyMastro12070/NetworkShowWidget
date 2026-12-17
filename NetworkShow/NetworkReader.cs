using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace NetworkShow;

internal sealed record AdapterAddress(string AdapterName, string Address);

internal static class NetworkReader
{
    /// <summary>IPv4 addresses of every adapter that is up, excluding loopback.</summary>
    public static List<AdapterAddress> GetIPv4Addresses()
    {
        var result = new List<AdapterAddress>();

        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up ||
                nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
            {
                continue;
            }

            foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
            {
                if (unicast.Address.AddressFamily == AddressFamily.InterNetwork)
                {
                    result.Add(new AdapterAddress(nic.Name, unicast.Address.ToString()));
                }
            }
        }

        return result;
    }
}
