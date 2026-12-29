// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace GoldBull.Ssh.Server.Defence;

/// <summary>The allow and deny lists of the settings, read once.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshAddressLists(SshServerDefenceOptions options)
{
	private readonly IPNetwork[] _allowed = Read(options.AllowedNetworks);
	private readonly IPNetwork[] _denied = Read(options.DeniedNetworks);

	/// <summary>
	/// Reads a network in CIDR form; one of IPv4-mapped addresses is read as its IPv4 network. An address with bits beyond
	/// its prefix is not read as its whole network, which would be wider than what was written.
	/// </summary>
	public static bool TryParse([NotNullWhen(true)] string? text, out IPNetwork network)
	{
		if (text is null || !text.Contains('/', StringComparison.Ordinal) || !IPNetwork.TryParse(text, out network)
			|| !IPAddress.TryParse(text.AsSpan(0, text.IndexOf('/', StringComparison.Ordinal)), out IPAddress? written)
			|| !written.Equals(network.BaseAddress))
		{
			network = default;

			return false;
		}

		// The first 96 bits say that an address is a mapped one; a shorter prefix is a network of IPv6.
		if (network.BaseAddress.IsIPv4MappedToIPv6 && network.PrefixLength >= 96)
		{
			network = new IPNetwork(network.BaseAddress.MapToIPv4(), network.PrefixLength - 96);
		}

		return true;
	}

	/// <summary>Says whether an address is served: not denied, and allowed when there is an allow list.</summary>
	public bool Admits(EndPoint? remoteEndPoint)
	{
		IPAddress? address = SshSourceAddress.Unmapped(remoteEndPoint) is IPEndPoint end ? end.Address : null;

		// Who has no address may be in any network, so no list at all admits it.
		if (address is null)
		{
			return _allowed.Length == 0 && _denied.Length == 0;
		}

		return !Contains(_denied, address) && (_allowed.Length == 0 || Contains(_allowed, address));
	}

	private static bool Contains(IPNetwork[] networks, IPAddress address) =>
		Array.Exists(networks, network => network.Contains(address));

	// What cannot be read stops the start, so it never gets this far.
	private static IPNetwork[] Read(IList<string> networks) =>
	[
		.. networks.Select(static text => TryParse(text, out IPNetwork network)
			? network
			: throw new ArgumentException($"'{text}' is not a network.", nameof(networks))),
	];
}
