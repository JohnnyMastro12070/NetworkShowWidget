using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace NetworkShow;

internal enum InternetState
{
    Unknown,
    Internet,
    LocalOnly,
    None,
}

internal readonly record struct ConnectionStatus(InternetState Internet, int? GatewayMs);

/// <summary>
/// Whether this PC has internet (asked from Windows, which already checks this itself) and
/// the round-trip time to the default gateway (the local router). Nothing is sent outside
/// the local network.
/// </summary>
internal static class ConnectionMonitor
{
    public static async Task<ConnectionStatus> CheckAsync()
    {
        var internet = QueryInternet();
        int? gatewayMs = null;

        var gateway = FindDefaultGateway();
        if (gateway is not null)
        {
            try
            {
                using var ping = new Ping();
                var reply = await ping.SendPingAsync(gateway, 1000);
                if (reply.Status == IPStatus.Success)
                {
                    gatewayMs = (int)reply.RoundtripTime;
                }
            }
            catch (PingException)
            {
                // Some routers drop ping; the status line then shows no latency.
            }
        }

        return new ConnectionStatus(internet, gatewayMs);
    }

    /// <summary>Asks Windows' Network List Manager (the same check behind the taskbar's "No internet").</summary>
    private static InternetState QueryInternet()
    {
        const int Ipv4Internet = 0x40, Ipv6Internet = 0x400;
        const int Ipv4Local = 0x10 | 0x20, Ipv6Local = 0x100 | 0x200;

        object? manager = null;
        try
        {
            var type = Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"));
            if (type is null)
            {
                return InternetState.Unknown;
            }

            manager = Activator.CreateInstance(type);
            if (manager is null)
            {
                return InternetState.Unknown;
            }

            int connectivity = (int)((dynamic)manager).GetConnectivity();
            if ((connectivity & (Ipv4Internet | Ipv6Internet)) != 0)
            {
                return InternetState.Internet;
            }

            return (connectivity & (Ipv4Local | Ipv6Local)) != 0 ? InternetState.LocalOnly : InternetState.None;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            return InternetState.Unknown;
        }
        finally
        {
            if (manager is not null && Marshal.IsComObject(manager))
            {
                Marshal.FinalReleaseComObject(manager);
            }
        }
    }

    /// <summary>The IPv4 gateway of the adapter Windows would use for internet traffic.</summary>
    private static IPAddress? FindDefaultGateway()
    {
        try
        {
            // Route lookup only: asks which interface reaches a public address; nothing is sent.
            uint destination = BitConverter.ToUInt32(IPAddress.Parse("8.8.8.8").GetAddressBytes(), 0);
            if (GetBestInterface(destination, out uint index) != 0)
            {
                return null;
            }

            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                var props = nic.GetIPProperties();
                if (props.GetIPv4Properties()?.Index != index)
                {
                    continue;
                }

                return props.GatewayAddresses
                    .Select(g => g.Address)
                    .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any));
            }
        }
        catch (Exception ex) when (ex is NetworkInformationException or NotSupportedException)
        {
        }

        return null;
    }

    [DllImport("iphlpapi.dll")]
    private static extern int GetBestInterface(uint destAddr, out uint bestIfIndex);
}
