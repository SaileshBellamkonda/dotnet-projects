// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>Matches names against the patterns of a scope and addresses against a <c>source-address</c> list.</summary>
/// <remarks>Specification: draft-ietf-sshm-cert-03 sections 2.4 and 6.</remarks>
internal static class SshCertificatePatterns
{
	/// <summary>Says whether <paramref name="text"/> matches: <c>*</c> stands for any run of characters, <c>?</c> for one.</summary>
	/// <remarks>The time is at most the product of the two lengths, whatever the pattern is.</remarks>
	public static bool Matches(ReadOnlySpan<char> pattern, ReadOnlySpan<char> text, bool ignoreCase)
	{
		int at = 0;
		int position = 0;
		int star = -1;
		int resume = 0;

		while (position < text.Length)
		{
			if (at < pattern.Length && pattern[at] == '*')
			{
				star = at++;
				resume = position;
			}
			else if (at < pattern.Length && (pattern[at] == '?' || Same(pattern[at], text[position], ignoreCase)))
			{
				at++;
				position++;
			}
			else if (star >= 0)
			{
				at = star + 1;
				position = ++resume;
			}
			else
			{
				return false;
			}
		}

		return !pattern[at..].ContainsAnyExcept('*');
	}

	/// <summary>Says whether a <c>source-address</c> list names the client.</summary>
	/// <remarks>
	/// An entry is a network in CIDR form, an address, or an address with <c>*</c> and <c>?</c> that is matched against
	/// the canonical text of the client's. Anything else names nobody. An IPv4-mapped IPv6 address counts as its IPv4
	/// address.
	/// </remarks>
	// Gaps EXP-G2, EXP-G36.
	public static bool IsListed(string list, IPAddress client)
	{
		IPAddress plain = Plain(client);
		string text = plain.ToString();

		foreach (string entry in list.Split(','))
		{
			if (entry.Contains('/', StringComparison.Ordinal))
			{
				if (IsInNetwork(entry, plain))
				{
					return true;
				}
			}
			else if (entry.AsSpan().ContainsAny('*', '?') ? Matches(entry, text, ignoreCase: true) : IsAddress(entry, plain))
			{
				return true;
			}
		}

		return false;
	}

	private static bool Same(char one, char other, bool ignoreCase) =>
		one == other || (ignoreCase && char.IsAsciiLetter(one) && (one | 0x20) == (other | 0x20));

	// An IPv4 address is taken with its four parts only: the shorter forms of the framework would name other hosts.
	private static bool TryRead(ReadOnlySpan<char> text, [NotNullWhen(true)] out IPAddress? address) =>
		IPAddress.TryParse(text, out address)
		&& (address.AddressFamily != AddressFamily.InterNetwork || text.Count('.') == 3);

	private static bool IsAddress(string entry, IPAddress client) => TryRead(entry, out IPAddress? one) && Plain(one).Equals(client);

	// An address with bits beyond the prefix is not taken for its whole network, which the framework would do.
	private static bool IsInNetwork(string entry, IPAddress client)
	{
		if (!IPNetwork.TryParse(entry, out IPNetwork network)
			|| !TryRead(entry.AsSpan(0, entry.IndexOf('/', StringComparison.Ordinal)), out IPAddress? written)
			|| !written.Equals(network.BaseAddress))
		{
			return false;
		}

		return network.BaseAddress.IsIPv4MappedToIPv6 && network.PrefixLength >= 96
			? new IPNetwork(network.BaseAddress.MapToIPv4(), network.PrefixLength - 96).Contains(client)
			: network.BaseAddress.AddressFamily == client.AddressFamily && network.Contains(client);
	}

	// Without the zone of a link-local address, which no list can name.
	private static IPAddress Plain(IPAddress address) =>
		address.IsIPv4MappedToIPv6 ? address.MapToIPv4()
			: address.AddressFamily == AddressFamily.InterNetworkV6 ? new IPAddress(address.GetAddressBytes())
			: address;
}
