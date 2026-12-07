using System.Net;
using System.Net.Http;
using System.Net.Sockets;

namespace UcpIntegrator.Infrastructure.Connectors.Declarative.Outbound;

/// <summary>
/// SSRF guard at the socket: the host is resolved here and the connection goes to a vetted address, so a DNS
/// answer can't point a connector at the gateway's own network after the URL check passed.
/// </summary>
internal static class NetworkGuard
{
    public static Func<SocketsHttpConnectionContext, CancellationToken, ValueTask<Stream>> ConnectCallback(bool allowPrivateNetworks) =>
        async (context, cancellationToken) =>
        {
            var host = context.DnsEndPoint.Host;
            var addresses = IPAddress.TryParse(host, out var literal)
                ? [literal]
                : await Dns.GetHostAddressesAsync(host, cancellationToken);
            IPAddress[] permitted = [.. addresses.Where(a => allowPrivateNetworks || IsPublic(a))];
            if (permitted.Length == 0)
            {
                throw new HttpRequestException($"{host} resolves only to addresses connectors may not reach.");
            }

            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(permitted, context.DnsEndPoint.Port, cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        };

    public static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any)
            || address.Equals(IPAddress.Broadcast))
        {
            return false;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var bytes = address.GetAddressBytes();
            return !(address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast || (bytes[0] & 0xFE) == 0xFC
                || CarriesAnIPv4Address(bytes));
        }

        var b = address.GetAddressBytes();
        return b switch
        {
            [0, ..] or [10, ..] or [127, ..] => false,
            [100, >= 64 and <= 127, ..] => false,
            [169, 254, ..] => false,
            [172, >= 16 and <= 31, ..] => false,
            [192, 0, 0, _] or [192, 168, ..] => false,
            [198, 18 or 19, ..] => false,
            [>= 224, ..] => false,
            _ => true,
        };
    }

    /// <summary>
    /// IPv6 ranges whose addresses stand for an IPv4 address a translator or tunnel delivers to (security review L4):
    /// on a network with NAT64 or 6to4 they reach private IPv4 hosts. All are refused, whatever address they carry;
    /// a store is not served from one.
    /// </summary>
    private static bool CarriesAnIPv4Address(byte[] b) => b switch
    {
        // 64:ff9b::/96, the well-known NAT64 prefix (RFC 6052), and 64:ff9b:1::/48, the local-use one (RFC 8215).
        [0x00, 0x64, 0xFF, 0x9B, 0, 0, 0, 0, 0, 0, 0, 0, ..] => true,
        [0x00, 0x64, 0xFF, 0x9B, 0x00, 0x01, ..] => true,
        // 2002::/16, 6to4 (RFC 3056).
        [0x20, 0x02, ..] => true,
        // 2001::/32, Teredo (RFC 4380).
        [0x20, 0x01, 0x00, 0x00, ..] => true,
        // ::/96 other than :: and ::1, the deprecated IPv4-compatible form (RFC 4291).
        [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, ..] => true,
        _ => false,
    };
}
