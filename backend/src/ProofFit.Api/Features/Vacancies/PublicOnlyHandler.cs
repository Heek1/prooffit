using System.Net;
using System.Net.Sockets;

namespace ProofFit.Api.Features.Vacancies;

/// <summary>Thrown when a fetch would reach an address that is not on the public internet.</summary>
public class BlockedAddressException(string host) : Exception($"{host} is not a public internet address.");

/// <summary>
/// The connection layer for fetching visitors' links. The address is checked when the socket
/// connects, after DNS has answered, and the socket connects to the address that was checked.
/// Checking the URL alone would not do: a public name can resolve to a private address, or
/// resolve to a public one when checked and a private one a moment later (DNS rebinding).
/// </summary>
public static class PublicOnlyHandler
{
    public static SocketsHttpHandler Create() => new()
    {
        // Each redirect is followed by the fetcher, which checks it like the first address.
        AllowAutoRedirect = false,
        // A proxy would be what the socket connects to, and the check would pass through it.
        UseProxy = false,
        UseCookies = false,
        AutomaticDecompression = DecompressionMethods.All,
        ConnectTimeout = TimeSpan.FromSeconds(5),
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        ConnectCallback = ConnectAsync,
    };

    private static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken ct)
    {
        var host = context.DnsEndPoint.Host;
        var addresses = IPAddress.TryParse(host, out var literal) ? [literal] : await Dns.GetHostAddressesAsync(host, ct);

        // A name with any private address among its answers is refused outright, rather than
        // connected to through whichever of its addresses is public.
        if (addresses.Length == 0 || !addresses.All(PublicAddress.IsPublic))
            throw new BlockedAddressException(host);

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, ct);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
