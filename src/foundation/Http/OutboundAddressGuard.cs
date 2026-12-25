// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

using GoldBull.Http.Internal;

namespace GoldBull.Http;

/// <summary>Says which addresses a request that leaves the host must not reach.</summary>
/// <remarks>
/// <para>
/// The classes are those of the IANA special purpose registries. An IPv4 mapped address, one of the NAT64 well-known prefix and a 6to4 address are judged by the
/// IPv4 address that they carry. Of the other IPv6 addresses only global unicast and unique local ones can be permitted.
/// </para>
/// <list type="bullet">
/// <item><description>Never permitted: link-local addresses, the addresses of the metadata and platform services of cloud vendors, multicast, and the unspecified,
/// reserved, documentation, benchmarking, discard and local use NAT64 and Teredo ranges.</description></item>
/// <item><description><see cref="OutboundAddressGuardOptions.AllowPrivate"/>: the private ranges of RFC 1918, the shared address space and unique local
/// addresses.</description></item>
/// <item><description><see cref="OutboundAddressGuardOptions.AllowLoopback"/>: <c>127.0.0.0/8</c> and <c>::1</c>.</description></item>
/// </list>
/// </remarks>
public static class OutboundAddressGuard
{
	// Metadata and platform services outside the link-local ranges, which are blocked as a whole: Alibaba Cloud, Azure, AWS, AWS EKS pod identity, Google Cloud
	// and Oracle Cloud. The vendor pages are named in the tests.
	private static readonly IPAddress[] _metadata =
	[
		IPAddress.Parse("100.100.100.200"),
		IPAddress.Parse("168.63.129.16"),
		IPAddress.Parse("fd00:ec2::254"),
		IPAddress.Parse("fd00:ec2::23"),
		IPAddress.Parse("fd20:ce::254"),
		IPAddress.Parse("fd00:c1::a9fe:a9fe"),
	];

	private static readonly IPNetwork _loopback = IPNetwork.Parse("127.0.0.0/8");

	private static readonly IPNetwork[] _private =
		[IPNetwork.Parse("10.0.0.0/8"), IPNetwork.Parse("100.64.0.0/10"), IPNetwork.Parse("172.16.0.0/12"), IPNetwork.Parse("192.168.0.0/16")];

	// "This network", link-local, protocol assignments, documentation, the 6a44 relay, benchmarking, multicast and reserved, the broadcast address among it.
	private static readonly IPNetwork[] _blocked =
	[
		IPNetwork.Parse("0.0.0.0/8"),
		IPNetwork.Parse("169.254.0.0/16"),
		IPNetwork.Parse("192.0.0.0/24"),
		IPNetwork.Parse("192.0.2.0/24"),
		IPNetwork.Parse("192.88.99.2/32"),
		IPNetwork.Parse("198.18.0.0/15"),
		IPNetwork.Parse("198.51.100.0/24"),
		IPNetwork.Parse("203.0.113.0/24"),
		IPNetwork.Parse("224.0.0.0/4"),
		IPNetwork.Parse("240.0.0.0/4"),
	];

	// The two of the protocol assignments that are globally reachable.
	private static readonly IPAddress[] _reachableAssignments = [IPAddress.Parse("192.0.0.9"), IPAddress.Parse("192.0.0.10")];

	private static readonly IPNetwork _nat64 = IPNetwork.Parse("64:ff9b::/96");

	private static readonly IPNetwork _sixToFour = IPNetwork.Parse("2002::/16");

	private static readonly IPNetwork _uniqueLocal = IPNetwork.Parse("fc00::/7");

	private static readonly IPNetwork _globalUnicast = IPNetwork.Parse("2000::/3");

	// Protocol assignments, with Teredo and benchmarking, and documentation.
	private static readonly IPNetwork[] _blockedUnicast = [IPNetwork.Parse("2001::/23"), IPNetwork.Parse("2001:db8::/32"), IPNetwork.Parse("3fff::/20")];

	// What the registry calls globally reachable inside the protocol assignments.
	private static readonly IPNetwork[] _reachableUnicast =
	[
		IPNetwork.Parse("2001:1::1/128"),
		IPNetwork.Parse("2001:1::2/128"),
		IPNetwork.Parse("2001:1::3/128"),
		IPNetwork.Parse("2001:3::/32"),
		IPNetwork.Parse("2001:4:112::/48"),
		IPNetwork.Parse("2001:20::/28"),
		IPNetwork.Parse("2001:30::/28"),
	];

	/// <summary>Tests whether an address is blocked.</summary>
	/// <param name="address">The address that would be connected to.</param>
	/// <param name="options">What is permitted beyond the public addresses. Only <see cref="OutboundAddressGuardOptions.AllowPrivate"/> and <see cref="OutboundAddressGuardOptions.AllowLoopback"/> are read.</param>
	/// <returns><see langword="true"/> when no connection to <paramref name="address"/> may be made.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public static bool IsBlocked(IPAddress address, OutboundAddressGuardOptions options)
	{
		ArgumentNullException.ThrowIfNull(address);
		ArgumentNullException.ThrowIfNull(options);

		return IsBlocked(address, options.AllowPrivate, options.AllowLoopback);
	}

	/// <summary>Creates a handler with the guard, for a client that <see cref="IHttpClientFactory"/> does not build.</summary>
	/// <param name="options">What is permitted beyond the public addresses, and the proxy.</param>
	/// <returns>The handler, which the caller disposes.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when a proxy is named without <see cref="OutboundAddressGuardOptions.ProxyEnforcesAddressPolicy"/> or is not an http or https address.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The handler guards as a client with <c>AddOutboundAddressGuard</c> does: it checks every address of a target name and connects to one it checked,
	/// refuses a blocked IP literal, <c>localhost</c> (unless permitted) and the names of the metadata services before anything is sent, follows no redirect,
	/// keeps no cookie, uses only a proxy that the options name, under the same rule, and does not use HTTP/3. A refused request fails with
	/// <see cref="OutboundAddressBlockedException"/>. What that guard does not cover, this one does not cover either.
	/// </para>
	/// <para>A handler built this way does not get what <see cref="IHttpClientFactory"/> gives its clients:</para>
	/// <list type="bullet">
	/// <item><description>no handler that the host adds to every client or to one, and none of its defaults: no logging, retry, timeout or other
	/// resilience;</description></item>
	/// <item><description>no replacement of the handler over time: a connection is given up after two minutes, so that a changed name entry is seen, and
	/// the lifetime of the handler is the caller's;</description></item>
	/// <item><description>no check that the guard is still whole: a client of the factory refuses to be created when the connect callback, redirect,
	/// cookie or proxy setting of its handler was changed, this handler notices no change.</description></item>
	/// </list>
	/// <para>
	/// The handler is a <see cref="DelegatingHandler"/> whose <see cref="DelegatingHandler.InnerHandler"/> is the <see cref="SocketsHttpHandler"/> that
	/// connects. Before the first request a caller may change settings of it that the guard does not rest on, such as TLS options and client
	/// certificates, time limits, pool sizes, <see cref="SocketsHttpHandler.ActivityHeadersPropagator"/> and
	/// <see cref="SocketsHttpHandler.MeterFactory"/>. A change of <see cref="SocketsHttpHandler.ConnectCallback"/>,
	/// <see cref="SocketsHttpHandler.PlaintextStreamFilter"/>, <see cref="SocketsHttpHandler.AllowAutoRedirect"/>,
	/// <see cref="SocketsHttpHandler.UseCookies"/>, <see cref="SocketsHttpHandler.UseProxy"/> or <see cref="SocketsHttpHandler.Proxy"/> voids the guard,
	/// and so does another inner handler. Requests sent through the inner handler alone skip the refusals by name.
	/// </para>
	/// <para>Use <c>AddOutboundAddressGuard</c> for a client of the factory.</para>
	/// </remarks>
	public static HttpMessageHandler CreateHandler(OutboundAddressGuardOptions options) =>
		CreateHandler(options, static (host, cancellationToken) => Dns.GetHostAddressesAsync(host, cancellationToken));

	// The resolver is a parameter so that a test can name the addresses of a host.
	internal static HttpMessageHandler CreateHandler(OutboundAddressGuardOptions options, Func<string, CancellationToken, Task<IPAddress[]>> resolve)
	{
		ArgumentNullException.ThrowIfNull(options);

		OutboundConnector connector = new(options, resolve);
		SocketsHttpHandler transport = connector.CreateHandler();

		// As long as the factory keeps a handler by default, so that a changed name entry is seen
		transport.PooledConnectionLifetime = TimeSpan.FromMinutes(2);
		return new OutboundTargetGuardHandler(connector) { InnerHandler = transport };
	}

	internal static bool IsBlocked(IPAddress address, bool allowPrivate, bool allowLoopback)
	{
		IPAddress judged = Carried(address);
		if (_metadata.Contains(judged))
		{
			return true;
		}

		return judged.AddressFamily == AddressFamily.InterNetwork
			? IsBlockedIPv4(judged, allowPrivate, allowLoopback)
			: IsBlockedIPv6(judged, allowPrivate, allowLoopback);
	}

	// The IPv4 address that an IPv6 address carries, or the address itself without its zone.
	private static IPAddress Carried(IPAddress address)
	{
		ReadOnlySpan<byte> bytes = address.GetAddressBytes();
		if (bytes.Length == 4)
		{
			return new IPAddress(bytes);
		}

		if (address.IsIPv4MappedToIPv6 || _nat64.Contains(address))
		{
			return new IPAddress(bytes[12..]);
		}

		return new IPAddress(_sixToFour.Contains(address) ? bytes[2..6] : bytes);
	}

	private static bool IsBlockedIPv4(IPAddress address, bool allowPrivate, bool allowLoopback)
	{
		if (_loopback.Contains(address))
		{
			return !allowLoopback;
		}

		if (Array.Exists(_private, network => network.Contains(address)))
		{
			return !allowPrivate;
		}

		return Array.Exists(_blocked, network => network.Contains(address)) && !_reachableAssignments.Contains(address);
	}

	private static bool IsBlockedIPv6(IPAddress address, bool allowPrivate, bool allowLoopback)
	{
		if (address.Equals(IPAddress.IPv6Loopback))
		{
			return !allowLoopback;
		}

		if (_uniqueLocal.Contains(address))
		{
			return !allowPrivate;
		}

		// Whatever is not global unicast is unspecified, link-local, multicast or reserved.
		return !_globalUnicast.Contains(address)
			|| (Array.Exists(_blockedUnicast, network => network.Contains(address)) && !Array.Exists(_reachableUnicast, network => network.Contains(address)));
	}
}
