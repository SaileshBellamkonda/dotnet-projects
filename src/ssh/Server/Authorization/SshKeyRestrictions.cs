// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Net;

namespace GoldBull.Ssh.Server.Authorization;

/// <summary>
/// What the attributes of the keys a user logged in with keep it from. They come before the policies, and only ever take
/// away. The attributes of several keys all apply.
/// </summary>
/// <remarks>
/// <para>
/// The lists of <c>port-forward</c> and <c>reverse-forward</c> are read for the forwarding the server runs itself, which
/// knows where a channel goes and what a client asks it to listen on. A handler of a consumer does not say that, so
/// either attribute refuses it whatever it lists.
/// </para>
/// <para>
/// A <c>port-forward</c> list names hosts, as RFC 4819 defines it. The attribute says nothing of ports, which we read
/// as: a listed host is reached on every port. A <c>reverse-forward</c> list names ports.
/// </para>
/// <para>
/// A <c>subsystem</c> list names what may be started when the key is in use, and <c>command-override</c> speaks of
/// <c>exec</c> and <c>shell</c> only (RFC 4819 section 4.1), so a listed subsystem starts beside a forced command.
/// Without a list, a forced command leaves no subsystem. The public key subsystem is refused to a key that expires or has any other
/// restriction, whatever its list says, since a key added through it would carry none of them. A list that names
/// <c>publickey</c> on a key with no other restriction lets it add keys that are free of the list.
/// </para>
/// <para>
/// <see cref="SshRestrictionNames"/> holds what goes beyond RFC 4819: a login without a terminal, and a forced command
/// that runs in place of every subsystem as well. No subsystem of the server or of a consumer runs for such a login.
/// </para>
/// <para>
/// <see cref="SshAuthorizedKeyOption.PERMIT_OPEN"/> and <see cref="SshAuthorizedKeyOption.PERMIT_LISTEN"/> go beyond it
/// too: they list host and port pairs, and are read as <c>port-forward</c> and <c>reverse-forward</c> are.
/// </para>
/// <para>
/// Specification: RFC 4819 sections 3.1 and 4.1.
/// </para>
/// </remarks>
internal static class SshKeyRestrictions
{
	private const string COMMENT = "comment";
	private const string COMMENT_LANGUAGE = "comment-language";
	private const string COMMAND_OVERRIDE = "command-override";
	private const string SUBSYSTEM = "subsystem";
	private const string X11 = "x11";
	private const string SHELL = "shell";
	private const string EXEC = "exec";
	private const string AGENT = "agent";
	private const string ENV = "env";
	private const string FROM = "from";
	private const string PORT_FORWARD = "port-forward";
	private const string REVERSE_FORWARD = "reverse-forward";

	/// <summary>Says whether every attribute that has to be applied is one of RFC 4819 or of <see cref="SshRestrictionNames"/>.</summary>
	public static bool Understood(IReadOnlyList<SshAuthorizedKeyOption> options) => options.All(static option => !option.IsCritical
		|| option.Name is COMMENT or COMMENT_LANGUAGE or COMMAND_OVERRIDE or SUBSYSTEM or X11 or SHELL or EXEC or AGENT or ENV or FROM
			or PORT_FORWARD or REVERSE_FORWARD or SshRestrictionNames.NO_TERMINAL or SshRestrictionNames.FORCED_SUBSYSTEM
			or SshRestrictionNames.EXPIRES
			or SshAuthorizedKeyOption.PERMIT_OPEN or SshAuthorizedKeyOption.PERMIT_LISTEN);

	/// <summary>Says whether every <c>from</c> list names the client.</summary>
	/// <remarks>
	/// A list is matched by address only: an entry is an IP address or a network in CIDR form, one that is neither admits
	/// nobody, and neither does a client without an address. An IPv4-mapped IPv6 address counts as its IPv4 address.
	/// </remarks>
	public static bool Admits(IReadOnlyList<SshAuthorizedKeyOption> options, EndPoint? remoteEndPoint) =>
		Values(options, FROM).All(hosts => remoteEndPoint is IPEndPoint client
			&& hosts.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
				.Any(host => IsListed(host, Plain(client.Address))));

	/// <summary>Says whether every list of a key names the target of a forwarding.</summary>
	/// <remarks>
	/// An entry names the target as the client asked for it: by the same name whatever its case, or by the same address.
	/// No name is resolved, and an empty list names none. A <c>port-forward</c> list limits hosts and not ports.
	/// </remarks>
	public static bool PermitsForwardTo(IReadOnlyList<SshAuthorizedKeyOption> options, string host, int port) =>
		Values(options, PORT_FORWARD).All(hosts => hosts.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			.Any(listed => IsSameHost(listed, host)))
		&& Values(options, SshAuthorizedKeyOption.PERMIT_OPEN).All(pairs => pairs.Split(',', StringSplitOptions.RemoveEmptyEntries)
			.Any(listed => IsPair(listed, host, port)));

	/// <summary>Gets whether the key may have the server listen on a port of an address.</summary>
	/// <remarks>
	/// A <c>reverse-forward</c> attribute lists the ports; an empty one allows none. A pair without a host allows its port
	/// on every address, and one with a host only where the client asks for that host.
	/// </remarks>
	public static bool PermitsListenOn(IReadOnlyList<SshAuthorizedKeyOption> options, string address, int port) =>
		Values(options, REVERSE_FORWARD).All(ports => ports.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			.Any(listed => IsPort(listed, port)))
		&& Values(options, SshAuthorizedKeyOption.PERMIT_LISTEN).All(places => places.Split(',', StringSplitOptions.RemoveEmptyEntries)
			.Any(listed => IsPort(listed, port) || IsPair(listed, address, port)));

	private static bool IsListed(string entry, IPAddress client)
	{
		if (IPAddress.TryParse(entry, out IPAddress? one))
		{
			return Plain(one).Equals(client);
		}

		// An address with bits beyond the prefix is not taken for its whole network, which the framework would do.
		if (!IPNetwork.TryParse(entry, out IPNetwork network)
			|| !IPAddress.TryParse(entry.AsSpan(0, entry.IndexOf('/', StringComparison.Ordinal)), out IPAddress? written)
			|| !written.Equals(network.BaseAddress))
		{
			return false;
		}

		return network.BaseAddress.IsIPv4MappedToIPv6 && network.PrefixLength >= 96
			? new IPNetwork(network.BaseAddress.MapToIPv4(), network.PrefixLength - 96).Contains(client)
			: network.BaseAddress.AddressFamily == client.AddressFamily && network.Contains(client);
	}

	private static bool IsSameHost(string listed, string host) => string.Equals(listed, host, StringComparison.OrdinalIgnoreCase)
		|| (IPAddress.TryParse(listed, out IPAddress? one) && IPAddress.TryParse(host, out IPAddress? other) && Plain(one).Equals(Plain(other)));

	private static bool IsPort(ReadOnlySpan<char> listed, int port) =>
		int.TryParse(listed, NumberStyles.None, CultureInfo.InvariantCulture, out int one) && one == port;

	// host:port, where square brackets set an IPv6 address apart from the port.
	private static bool IsPair(string listed, string host, int port)
	{
		int colon = listed.LastIndexOf(':');

		return colon > 0 && IsPort(listed.AsSpan(colon + 1), port) && IsSameHost(listed[..colon].TrimStart('[').TrimEnd(']'), host);
	}

	/// <summary>Gets the command that runs for <c>exec</c> and <c>shell</c> requests in place of what they ask.</summary>
	/// <returns>The command, or <see langword="null"/> where no key sets one, or none that can run.</returns>
	public static string? ForcedCommand(IReadOnlyList<SshAuthorizedKeyOption> options)
	{
		string[] commands = [.. Values(options, COMMAND_OVERRIDE).Distinct(StringComparer.Ordinal)];

		return commands is [{ Length: > 0 } command] ? command : null;
	}

	/// <summary>Says whether a key sets a command, whether or not it can run.</summary>
	public static bool ForcesCommand(IReadOnlyList<SshAuthorizedKeyOption> options) => Has(options, COMMAND_OVERRIDE);

	/// <summary>Says whether a key has the command it sets run in place of every subsystem too.</summary>
	public static bool ReplacesSubsystems(IReadOnlyList<SshAuthorizedKeyOption> options) =>
		Has(options, SshRestrictionNames.FORCED_SUBSYSTEM) && ForcesCommand(options);

	/// <summary>Says whether a key limits what a session can do.</summary>
	public static bool LimitsSessions(IReadOnlyList<SshAuthorizedKeyOption> options) => options.Any(static option =>
		option.Name is COMMAND_OVERRIDE or SUBSYSTEM or X11 or SHELL or EXEC or AGENT or ENV or SshRestrictionNames.NO_TERMINAL);

	/// <summary>Says whether the attributes leave a request to the policies.</summary>
	public static bool Permits(IReadOnlyList<SshAuthorizedKeyOption> options, SshAuthorizationRequest request) =>
		options.Count == 0
		|| request.Kind switch
		{
			SshAuthorizationKind.ChannelOpen => request.ChannelType != "direct-tcpip"
				|| !(Has(options, PORT_FORWARD) || Has(options, SshAuthorizedKeyOption.PERMIT_OPEN)),
			SshAuthorizationKind.GlobalRequest => request.RequestName != "tcpip-forward"
				|| !(Has(options, REVERSE_FORWARD) || Has(options, SshAuthorizedKeyOption.PERMIT_LISTEN)),
			SshAuthorizationKind.ChannelRequest => PermitsRequest(options, request),
			_ => true,
		};

	private static bool PermitsRequest(IReadOnlyList<SshAuthorizedKeyOption> options, SshAuthorizationRequest request) => request.RequestName switch
	{
		SshSessionRequestNames.EXEC => !Has(options, EXEC) && RunsSomething(options),
		SshSessionRequestNames.SHELL => !Has(options, SHELL) && RunsSomething(options),
		// A variable of the client could change what the command of a key does.
		SshSessionRequestNames.ENVIRONMENT => !Has(options, ENV) && !ForcesCommand(options),
		SshSessionRequestNames.SUBSYSTEM => PermitsSubsystem(options, request.Target),
		"x11-req" => !Has(options, X11),
		SshSessionRequestNames.PSEUDO_TERMINAL => !Has(options, SshRestrictionNames.NO_TERMINAL),
		// RFC 9987 sections 7.2 and 7.3, and the name RFC 4819 uses.
		"agent-req" or "auth-agent-req@openssh.com" or "auth-agent-req" => !Has(options, AGENT),
		_ => true,
	};

	// An empty command, or two that differ, leave nothing to run.
	private static bool RunsSomething(IReadOnlyList<SshAuthorizedKeyOption> options) => !ForcesCommand(options) || ForcedCommand(options) is not null;

	private static bool PermitsSubsystem(IReadOnlyList<SshAuthorizedKeyOption> options, string? name)
	{
		if (name is null)
		{
			return false;
		}

		// The public key subsystem adds keys, which would be free of what restricts this one. A list that names it is no
		// restriction of it; every other one is.
		bool addsKeys = name == "publickey" || name.StartsWith("publickey@", StringComparison.Ordinal);

		if (addsKeys && options.Any(static option => option.Name is COMMAND_OVERRIDE or X11 or SHELL or EXEC or AGENT or ENV or FROM
			or PORT_FORWARD or REVERSE_FORWARD or SshRestrictionNames.NO_TERMINAL
			or SshAuthorizedKeyOption.PERMIT_OPEN or SshAuthorizedKeyOption.PERMIT_LISTEN or SshRestrictionNames.EXPIRES))
		{
			return false;
		}

		if (Has(options, SUBSYSTEM))
		{
			return Values(options, SUBSYSTEM).All(value => value.Split(',', StringSplitOptions.TrimEntries).Contains(name, StringComparer.Ordinal));
		}

		// Without a list of its own, a forced command stands for all a key may run: the subsystem may be asked for only
		// where the command is to run in its place.
		return !ForcesCommand(options) || (ReplacesSubsystems(options) && ForcedCommand(options) is not null);
	}

	private static IPAddress Plain(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

	private static bool Has(IReadOnlyList<SshAuthorizedKeyOption> options, string name) => options.Any(option => option.Name == name);

	private static IEnumerable<string> Values(IReadOnlyList<SshAuthorizedKeyOption> options, string name) =>
		options.Where(option => option.Name == name).Select(static option => option.Value);
}
