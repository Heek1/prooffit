using System.Net;
using System.Net.Sockets;

namespace ProofFit.Api.Features.Vacancies;

/// <summary>
/// Whether an address belongs to the public internet. The server fetches pages on a visitor's
/// behalf, so anything else (its own loopback, the host's private network, the cloud metadata
/// service at 169.254.169.254) must stay out of reach, whatever a URL or a DNS answer says.
/// </summary>
public static class PublicAddress
{
    // Special-purpose IPv4 blocks (RFC 6890 and its updates): none of them is a public host.
    private static readonly (byte[] Prefix, int Bits)[] BlockedV4 =
    [
        ([0, 0, 0, 0], 8),         // "this network"
        ([10, 0, 0, 0], 8),        // private
        ([100, 64, 0, 0], 10),     // carrier-grade NAT
        ([127, 0, 0, 0], 8),       // loopback
        ([169, 254, 0, 0], 16),    // link-local, including cloud metadata services
        ([172, 16, 0, 0], 12),     // private
        ([192, 0, 0, 0], 24),      // protocol assignments
        ([192, 0, 2, 0], 24),      // documentation
        ([192, 88, 99, 0], 24),    // 6to4 relay
        ([192, 168, 0, 0], 16),    // private
        ([198, 18, 0, 0], 15),     // benchmarking
        ([198, 51, 100, 0], 24),   // documentation
        ([203, 0, 113, 0], 24),    // documentation
        ([224, 0, 0, 0], 4),       // multicast
        ([240, 0, 0, 0], 4),       // reserved, and the broadcast address
    ];

    // Inside global unicast (2000::/3), the blocks that are not ordinary hosts or that carry
    // an IPv4 address an attacker could choose.
    private static readonly (byte[] Prefix, int Bits)[] BlockedV6 =
    [
        ([0x20, 0x01, 0x00, 0x00], 23), // IETF protocol assignments, including Teredo
        ([0x20, 0x01, 0x0d, 0xb8], 32), // documentation
        ([0x20, 0x02, 0x00, 0x00], 16), // 6to4
        ([0x3f, 0xff, 0x00, 0x00], 20), // documentation
    ];

    public static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        var bytes = address.GetAddressBytes();

        return address.AddressFamily switch
        {
            AddressFamily.InterNetwork => !BlockedV4.Any(block => Matches(bytes, block.Prefix, block.Bits)),
            // Only global unicast is public; loopback, link-local, unique-local, multicast and
            // the embedded-IPv4 forms all fall outside 2000::/3.
            AddressFamily.InterNetworkV6 => (bytes[0] & 0xE0) == 0x20 && !BlockedV6.Any(block => Matches(bytes, block.Prefix, block.Bits)),
            _ => false,
        };
    }

    private static bool Matches(byte[] address, byte[] prefix, int bits)
    {
        for (var bit = 0; bit < bits; bit++)
        {
            var mask = 0x80 >> (bit % 8);
            if ((address[bit / 8] & mask) != (prefix[bit / 8] & mask)) return false;
        }
        return true;
    }
}
