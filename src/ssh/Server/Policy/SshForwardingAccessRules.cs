// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>The rules about forwarding, copied from the options.</summary>
/// <remarks>Specification: RFC 4254 section 7.</remarks>
internal sealed class SshForwardingAccessRules(IEnumerable<SshForwardingAccessRule> rules)
{
	private readonly Rule[] _rules =
	[
		.. rules.Select(static rule => new Rule(
			rule.Effect,
			rule.Operation,
			rule.Network is null ? null : Network(rule.Network),
			rule.Port,
			rule.UserName,
			rule.ProtocolName)),
	];

	public bool Grants => _rules.Any(static rule => rule.Effect != SshAccessRuleEffect.Deny);

	public bool GrantsTo(string user) =>
		_rules.Any(rule => rule.Effect != SshAccessRuleEffect.Deny && SshAccessRuleMatch.IsFor(rule.UserName, user, rule.Effect));

	public SshForwardingDecision Decide(SshForwardingContext context)
	{
		if (context.Connection?.UserName is not { Length: > 0 } user || context.Endpoint is not { Address: { } host })
		{
			return SshForwardingDecision.Deny;
		}

		IPAddress[] places = Places(context, host);

		if (context.Operation == SshForwardingOperation.Connect && places.Any(Unspecified))
		{
			return SshForwardingDecision.Deny;
		}

		Rule[] applying = [.. _rules.Where(rule => rule.Operation == context.Operation && SshAccessRuleMatch.IsFor(rule.UserName, user, rule.Effect))];

		if (applying.Any(rule => rule.Effect == SshAccessRuleEffect.Deny && Restricts(rule, context, places)))
		{
			return SshForwardingDecision.Deny;
		}

		bool covered = places.Length == 0
			? applying.Any(rule => Covers(rule, context, place: null))
			: places.All(place => applying.Any(rule => Covers(rule, context, place)));

		// A request that only partly falls under a rule that holds is not to be let through by approving it.
		if (applying.Any(rule => rule.Effect == SshAccessRuleEffect.RequireApproval && Restricts(rule, context, places)))
		{
			return covered ? SshForwardingDecision.RequireApproval : SshForwardingDecision.Deny;
		}

		return covered ? SshForwardingDecision.Allow : SshForwardingDecision.Abstain;
	}

	/// <summary>
	/// Gets the network that a text stands for; <see langword="null"/> when it cannot be read. One of IPv4-mapped
	/// addresses is that of their IPv4 addresses, which is how an address is compared.
	/// </summary>
	public static IPNetwork? Network(string text)
	{
		// The framework drops bits beyond the prefix, which would make a rule about one address cover its whole network.
		if (!IPNetwork.TryParse(text, out IPNetwork network)
			|| !IPAddress.TryParse(text.AsSpan(0, text.IndexOf('/', StringComparison.Ordinal)), out IPAddress? written)
			|| !written.Equals(network.BaseAddress))
		{
			return null;
		}

		return network.BaseAddress.IsIPv4MappedToIPv6 && network.PrefixLength >= 96
			? new IPNetwork(network.BaseAddress.MapToIPv4(), network.PrefixLength - 96)
			: network;
	}

	// What would be connected to or listened on. The empty address and localhost stand for both families.
	private static IPAddress[] Places(SshForwardingContext context, string host)
	{
		if (context.ResolvedAddress is not { } address)
		{
			return [];
		}

		if (context.Operation == SshForwardingOperation.Listen)
		{
			if (host.Length == 0)
			{
				return [IPAddress.Any, IPAddress.IPv6Any];
			}

			if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
			{
				return [IPAddress.Loopback, IPAddress.IPv6Loopback];
			}
		}

		return [address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address];
	}

	private static bool Unspecified(IPAddress address) => address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any);

	// Whether a rule that denies or holds has a say: it takes any doubt as a match.
	private static bool Restricts(Rule rule, SshForwardingContext context, IPAddress[] places)
	{
		int port = context.Endpoint.Port;

		// A port the server chooses may turn out to be the one of the rule.
		bool samePort = rule.Port is null || rule.Port == port || (port == 0 && context.Operation == SshForwardingOperation.Listen && places.Length > 0);

		if (!samePort || (rule.ProtocolName is not null && rule.ProtocolName != context.ProtocolName))
		{
			return false;
		}

		return rule.Network is not { } network || places.Length == 0 || places.Any(place => Reaches(network, place));
	}

	// A wildcard listens on every address of its family, and the one of IPv6 may take IPv4 clients too.
	private static bool Reaches(IPNetwork network, IPAddress place) =>
		place.Equals(IPAddress.IPv6Any)
		|| (place.Equals(IPAddress.Any) ? network.BaseAddress.AddressFamily == place.AddressFamily : Contains(network, place));

	// Whether a rule that allows or holds covers one place; without a place, only a rule that names the protocol does.
	private static bool Covers(Rule rule, SshForwardingContext context, IPAddress? place)
	{
		if (rule.Effect == SshAccessRuleEffect.Deny
			|| (rule.Port is not null && rule.Port != context.Endpoint.Port)
			|| (rule.ProtocolName is null ? place is null : rule.ProtocolName != context.ProtocolName))
		{
			return false;
		}

		return rule.Network is not { } network
			|| (place is not null && Contains(network, place) && (!Unspecified(place) || network.PrefixLength == 0));
	}

	private static bool Contains(IPNetwork network, IPAddress address) =>
		network.BaseAddress.AddressFamily == address.AddressFamily && network.Contains(address);

	private sealed record Rule(
		SshAccessRuleEffect Effect,
		SshForwardingOperation Operation,
		IPNetwork? Network,
		int? Port,
		string? UserName,
		string? ProtocolName);
}
