using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Options;

namespace Flowchemy.Infrastructure.Network;

/// <summary>
/// Guards every server-side call to a user-supplied URL against server-side request forgery (<c>docs/SECURITY.md</c>):
/// only http and https; no redirects and no proxy; and the address is checked when the connection is made, which
/// defeats DNS rebinding. Cloud metadata and link-local addresses are always blocked; private and loopback addresses
/// only when <see cref="NetworkOptions.AllowPrivateNetworks"/> is <see langword="false"/>.
/// </summary>
public sealed class OutboundRequestGuard
{
    /// <summary>The name of the guarded <see cref="HttpClient"/> registered with <c>IHttpClientFactory</c>.</summary>
    public const string HttpClientName = "Flowchemy.Outbound";

    private static readonly string[] MetadataHostNames =
        ["metadata", "metadata.google.internal", "metadata.goog", "instance-data", "instance-data.ec2.internal"];

    // Always blocked: "this network", link-local (cloud metadata lives at 169.254.169.254), multicast, reserved and
    // broadcast; IPv6 unspecified, link-local, multicast and the AWS metadata address.
    private static readonly (IPAddress Network, int PrefixLength)[] BlockedRanges =
    [
        (IPAddress.Parse("0.0.0.0"), 8),
        (IPAddress.Parse("169.254.0.0"), 16),
        (IPAddress.Parse("224.0.0.0"), 4),
        (IPAddress.Parse("240.0.0.0"), 4),
        (IPAddress.Parse("::"), 128),
        (IPAddress.Parse("fe80::"), 10),
        (IPAddress.Parse("ff00::"), 8),
        (IPAddress.Parse("fd00:ec2::254"), 128),
    ];

    // Allowed only when AllowPrivateNetworks is true: private, shared (CGNAT), loopback and unique local addresses.
    private static readonly (IPAddress Network, int PrefixLength)[] PrivateRanges =
    [
        (IPAddress.Parse("10.0.0.0"), 8),
        (IPAddress.Parse("100.64.0.0"), 10),
        (IPAddress.Parse("127.0.0.0"), 8),
        (IPAddress.Parse("172.16.0.0"), 12),
        (IPAddress.Parse("192.168.0.0"), 16),
        (IPAddress.Parse("::1"), 128),
        (IPAddress.Parse("fc00::"), 7),
    ];

    // NAT64 embeds an IPv4 address in the last four bytes; check that address instead.
    private static readonly IPAddress Nat64Prefix = IPAddress.Parse("64:ff9b::");

    private readonly IOptions<NetworkOptions> _options;
    private readonly IHostResolver _resolver;

    /// <summary>Creates the guard.</summary>
    /// <param name="options">The network rules.</param>
    /// <param name="resolver">Resolves host names when connecting.</param>
    public OutboundRequestGuard(IOptions<NetworkOptions> options, IHostResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(resolver);
        _options = options;
        _resolver = resolver;
    }

    /// <summary>Checks a user-supplied URL before it is stored or used.</summary>
    /// <param name="text">The URL as the user typed it.</param>
    /// <param name="url">The parsed URL, when it passes.</param>
    /// <param name="problem">What is wrong with it, written for the user, when it doesn't.</param>
    /// <returns><see langword="true"/> when the URL may be used; its address is checked again when connecting.</returns>
    public bool TryCheckUrl(string? text, [NotNullWhen(true)] out Uri? url, [NotNullWhen(false)] out string? problem)
    {
        url = null;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var parsed) || parsed.Scheme is not ("http" or "https"))
        {
            problem = "Enter an http or https URL, such as http://localhost:11434.";
            return false;
        }

        if (!string.IsNullOrEmpty(parsed.UserInfo))
        {
            problem = "Don't put a user name or password in the URL; use the credential's secret fields.";
            return false;
        }

        var host = parsed.IdnHost;
        if (MetadataHostNames.Contains(host, StringComparer.OrdinalIgnoreCase)
            || (IPAddress.TryParse(host, out var address) && !IsAllowed(address)))
        {
            problem = BlockedMessage(host);
            return false;
        }

        url = parsed;
        problem = null;
        return true;
    }

    /// <summary>Returns whether the guard lets a connection reach an address.</summary>
    /// <param name="address">The address.</param>
    /// <returns><see langword="false"/> for blocked addresses, and for private ones unless they are allowed.</returns>
    public bool IsAllowed(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }
        else if (InRange(address, Nat64Prefix, 96))
        {
            address = new IPAddress(address.GetAddressBytes()[12..]);
        }

        if (address.Equals(IPAddress.Broadcast) || BlockedRanges.Any(range => InRange(address, range.Network, range.PrefixLength)))
        {
            return false;
        }

        return _options.Value.AllowPrivateNetworks || !IsLocalAddress(address);
    }

    /// <summary>Returns whether an address is on this machine or a private network: loopback, private, shared or unique local.</summary>
    /// <param name="address">The address.</param>
    /// <returns><see langword="true"/> for local addresses; data sent there stays on the user's own network.</returns>
    public static bool IsLocalAddress(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        var unwrapped = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        return PrivateRanges.Any(range => InRange(unwrapped, range.Network, range.PrefixLength));
    }

    /// <summary>
    /// Opens the connection of a guarded request: resolves the host and connects to its first allowed address, so the
    /// address checked is the address used.
    /// </summary>
    /// <param name="context">The connection the handler needs.</param>
    /// <param name="cancellationToken">Cancels the connection.</param>
    /// <returns>The connected stream.</returns>
    /// <exception cref="OutboundRequestBlockedException">Every address of the host is blocked.</exception>
    public async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var host = context.DnsEndPoint.Host;
        var addresses = IPAddress.TryParse(host, out var literal)
            ? [literal]
            : await _resolver.ResolveAsync(host, cancellationToken).ConfigureAwait(false);
        var address = addresses.FirstOrDefault(IsAllowed) ?? throw new OutboundRequestBlockedException(BlockedMessage(host));

        var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), cancellationToken).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>Creates the message handler of the guarded <see cref="HttpClient"/>.</summary>
    /// <returns>A handler that connects through <see cref="ConnectAsync"/>, never follows redirects and never uses a proxy.</returns>
    public SocketsHttpHandler CreateHandler() => new()
    {
        ConnectCallback = ConnectAsync,
        AllowAutoRedirect = false,
        UseProxy = false,
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(10),
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
    };

    private string BlockedMessage(string host) => _options.Value.AllowPrivateNetworks
        ? $"Flowchemy doesn't connect to \"{host}\": cloud metadata and link-local addresses are blocked."
        : $"Flowchemy doesn't connect to \"{host}\": this server blocks cloud metadata, link-local, private and local network addresses (Flowchemy:Network:AllowPrivateNetworks is false).";

    private static bool InRange(IPAddress address, IPAddress network, int prefixLength)
    {
        var bytes = address.GetAddressBytes();
        var networkBytes = network.GetAddressBytes();
        if (bytes.Length != networkBytes.Length)
        {
            return false;
        }

        var whole = prefixLength / 8;
        var rest = prefixLength % 8;
        return bytes.AsSpan(0, whole).SequenceEqual(networkBytes.AsSpan(0, whole))
            && (rest == 0 || bytes[whole] >> (8 - rest) == networkBytes[whole] >> (8 - rest));
    }
}
