using System.Net;
using System.Net.Sockets;

namespace NetworkShow;

/// <summary>
/// Asks a public "what is my IP" service for the address the internet sees. This is the only
/// request the widget makes outside the local network, and it can be turned off (PublicIp: false).
/// </summary>
internal static class PublicIpMonitor
{
    private static readonly string[] Services =
    {
        "https://api.ipify.org",
        "https://icanhazip.com",
    };

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };

    static PublicIpMonitor()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("NetworkShow-widget");
    }

    /// <summary>The public IPv4 address, or null if no service answered with one.</summary>
    public static async Task<string?> FetchAsync()
    {
        foreach (var url in Services)
        {
            try
            {
                string text = (await Http.GetStringAsync(url)).Trim();
                if (IPAddress.TryParse(text, out var address) && address.AddressFamily == AddressFamily.InterNetwork)
                {
                    return address.ToString();
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                // Try the next service.
            }
        }

        return null;
    }
}
