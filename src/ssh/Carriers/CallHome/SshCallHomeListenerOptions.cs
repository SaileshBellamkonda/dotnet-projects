// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Carriers.CallHome;

/// <summary>
/// The servers that a client takes calls from, and the limits on those who call.
/// </summary>
/// <remarks>
/// <para>
/// A caller is pending until it has authenticated and its result waits to be taken. A connection beyond any limit is
/// closed before the key exchange. At most <see cref="MaximumPendingCallers"/> results wait for
/// <c>AcceptAsync</c>; further callers stay pending until there is room.
/// </para>
/// <para>
/// Specification: RFC 8071 section 3.1.
/// </para>
/// </remarks>
public sealed class SshCallHomeListenerOptions
{
	/// <summary>Gets the servers that may call.</summary>
	/// <value>
	/// Empty at first. A caller is known by its host key alone: it is the first entry whose host trust accepts the key,
	/// asked with the <see cref="SshConnectionIdentity.HostName"/> of the entry, which is the registered name, and its
	/// port. Its user name and credentials are the only ones offered to that caller, and an unknown key is never
	/// accepted, whatever an entry's <c>UnknownKeys</c> says. Every entry needs a host trust and credentials, and its
	/// carrier connector is not used. The listener takes the list as it is when it is made.
	/// </value>
	public IList<SshConnectionIdentity> Servers { get; } = [];

	/// <summary>Gets or sets how many callers can be pending at once.</summary>
	/// <value>100 by default.</value>
	public int MaximumPendingCallers { get; set; } = 100;

	/// <summary>Gets or sets how many callers of one source address can be pending at once.</summary>
	/// <value>10 by default.</value>
	public int MaximumPendingCallersPerAddress { get; set; } = 10;

	/// <summary>Gets or sets how many connections of one source address are taken in a second.</summary>
	/// <value>10 by default.</value>
	public int MaximumCallersPerAddressPerSecond { get; set; } = 10;

	/// <summary>Gets or sets how long a caller has to complete the key exchange.</summary>
	/// <value>30 seconds by default.</value>
	public TimeSpan HandshakeTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets how long a caller has to authenticate after its key exchange.</summary>
	/// <value>
	/// 1 minute by default. A caller is given up then, also while a method waits for something on this side. The
	/// authentication timeout of the client's limits applies too.
	/// </value>
	public TimeSpan AuthenticationTimeout { get; set; } = TimeSpan.FromMinutes(1);

	/// <summary>Gets or sets how much of an IPv6 address tells one source from another.</summary>
	/// <value>
	/// The first 64 bits by default, since one caller commonly has all of them; from 1 to 128. Connections without an IP
	/// address are one source together.
	/// </value>
	public int IPv6SourcePrefixLength { get; set; } = 64;

	/// <summary>Gets or sets the clock of the limits.</summary>
	/// <value>The system clock by default.</value>
	public TimeProvider TimeProvider { get; set; } = TimeProvider.System;

	/// <summary>Gets or sets where refused and failed callers are written.</summary>
	/// <value><see langword="null"/>, the default, writes nothing.</value>
	public ILogger? Logger { get; set; }
}
