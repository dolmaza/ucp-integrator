using System.Net;
using System.Net.Sockets;

namespace UcpIntegrator.Api.Authorization;

/// <summary>
/// What a per-IP rate limit counts as one client: an IPv4 address, or an IPv6 /64. A single IPv6 subscriber holds a
/// whole /64, so counting full addresses would hand it as many budgets as it cares to use.
/// </summary>
public static class ClientNetwork
{
    public static string Of(IPAddress? address)
    {
        if (address is null)
        {
            return "unknown";
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return address.ToString();
        }

        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new IPAddress(bytes) + "/64";
    }
}
