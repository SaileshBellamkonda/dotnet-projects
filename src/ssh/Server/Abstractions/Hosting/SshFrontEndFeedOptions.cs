// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>The feed on which a separated server takes the connections of a front end process.</summary>
/// <remarks>
/// <para>
/// The feed is a Unix domain socket that only the account of the front end may open, and the peer of every connection is
/// checked. A front end is taken as compromised: the server never reads what it passes on, and the address it reports for
/// a client is only recorded, as reported. No decision rests on it, so for these connections the server knows no address:
/// a list of allowed or denied networks and an address restriction of a key refuse them, and limits per source count none.
/// </para>
/// <para>The socket is that of the manual page unix(7).</para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
public sealed class SshFrontEndFeedOptions
{
	/// <summary>Gets or sets the path of the socket.</summary>
	/// <value>
	/// Empty by default. On Linux an absolute path; where the server runs as root, its folder has to belong to root and be
	/// writable by nobody else. On Windows the name of a pipe of this computer, as <c>\\.\pipe\name</c>.
	/// </value>
	public string SocketPath { get; set; } = "";

	/// <summary>Gets or sets the name of the account the front end runs as.</summary>
	/// <value>
	/// Empty by default. It may not be root, nor the service account of the network processes. On Windows it is an account
	/// name such as <c>NT AUTHORITY\NetworkService</c>, and may not be SYSTEM, LocalService or a group of many, such as SERVICE or LOCAL.
	/// </value>
	public string FrontEndAccount { get; set; } = "";

	/// <summary>Gets or sets how many connections the front end may have open at once.</summary>
	/// <value>1024 by default. One over the limit is closed.</value>
	public int MaximumConnections { get; set; } = 1024;
}
