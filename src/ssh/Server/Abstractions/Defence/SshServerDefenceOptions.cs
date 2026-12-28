// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Defence;

/// <summary>
/// The settings that guard a server against abuse.
/// </summary>
/// <remarks>
/// <para>
/// It is settable, so that configuration can bind it. A server does not start with a limit that is zero or negative, or
/// a network it cannot read.
/// </para>
/// <para>
/// A connection that is refused gets the identification of the server and a disconnect, before any key exchange: with
/// HOST_NOT_ALLOWED_TO_CONNECT for a network or a locked source, with TOO_MANY_CONNECTIONS for a rate or a count.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshServerDefenceOptions
{
	/// <summary>Gets or sets the most new connections in one second.</summary>
	/// <value>100 by default.</value>
	public int MaximumNewConnectionsPerSecond { get; set; } = 100;

	/// <summary>Gets or sets the most new connections one source may bring in one second.</summary>
	/// <value>
	/// <para>
	/// 20 by default. A source is what the lockout counts as one: an IPv4 address, or an IPv6 prefix of
	/// <see cref="IPv6SourcePrefixLength"/> bits; behind a trusted relay, that of the address the relay names. A connection
	/// over it is refused with TOO_MANY_CONNECTIONS and takes nothing from
	/// <see cref="MaximumNewConnectionsPerSecond"/>, so that one source cannot use up the rate of all.
	/// </para>
	/// <para>
	/// A relay or a load balancer that does not name its clients is one source to this limit: raise it there, to at most
	/// <see cref="MaximumNewConnectionsPerSecond"/>.
	/// </para>
	/// </value>
	public int MaximumNewConnectionsPerSecondPerSource { get; set; } = 20;

	/// <summary>Gets or sets the most connections that have not authenticated.</summary>
	/// <value>100 by default.</value>
	public int MaximumUnauthenticatedConnections { get; set; } = 100;

	/// <summary>Gets or sets the most connections of one source that have not authenticated.</summary>
	/// <value>10 by default.</value>
	public int MaximumUnauthenticatedPerSource { get; set; } = 10;

	/// <summary>Gets or sets how many bits of an IPv6 address make one source.</summary>
	/// <value>64 by default.</value>
	// Gap OPS-G15.
	public int IPv6SourcePrefixLength { get; set; } = 64;

	/// <summary>Gets or sets how many failures of one source lock it out.</summary>
	/// <value>10 by default.</value>
	public int LockoutFailures { get; set; } = 10;

	/// <summary>Gets or sets the time the failures are counted over.</summary>
	/// <value>10 minutes by default.</value>
	public TimeSpan LockoutWindow { get; set; } = TimeSpan.FromMinutes(10);

	/// <summary>Gets or sets how long a source stays locked out.</summary>
	/// <value>15 minutes by default.</value>
	public TimeSpan LockoutDuration { get; set; } = TimeSpan.FromMinutes(15);

	/// <summary>Gets or sets how many failures for one account, from any source, slow its attempts down.</summary>
	/// <value>100 by default, counted over <see cref="LockoutWindow"/>. An account is never locked.</value>
	public int AccountFailureThreshold { get; set; } = 100;

	/// <summary>Gets or sets how long the answers of a slowed account are held back.</summary>
	/// <value>2 seconds by default.</value>
	public TimeSpan AccountDelay { get; set; } = TimeSpan.FromSeconds(2);

	/// <summary>Gets or sets the most sources and accounts whose failures are remembered.</summary>
	/// <value>10000 by default.</value>
	public int MaximumTrackedEntries { get; set; } = 10000;

	/// <summary>Gets the networks that are served.</summary>
	/// <value>
	/// In CIDR form, with no bit of the address set beyond the prefix; empty, the default, for every network that is not
	/// denied. An IPv4-mapped IPv6 address is in the IPv4 networks of its address.
	/// </value>
	public IList<string> AllowedNetworks { get; } = [];

	/// <summary>Gets the networks that are refused.</summary>
	/// <value>
	/// Written as <see cref="AllowedNetworks"/> is. A denial wins over it. While a network is denied, a client whose address
	/// the server does not know, as one on a front end feed, is refused too: nothing says that it is not in that network.
	/// </value>
	public IList<string> DeniedNetworks { get; } = [];
}
