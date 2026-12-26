// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Separation.Launch;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>Whether a server runs the network side of each connection in a process of its own.</summary>
/// <remarks>
/// <para>
/// Internal while separation is incomplete: the network process runs under the account of the server, a connection handed
/// to the server by a caller is not served, and sessions that outlive their connection, SFTP's and the publickey
/// subsystem's operations in the monitor, agent and X11 forwarding are not there.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal sealed class SshServerSeparationOptions
{
	/// <summary>Gets or sets whether the server is separated.</summary>
	/// <value><see langword="false"/> by default: everything runs in the server's process.</value>
	public bool Enabled { get; set; }

	/// <summary>Gets or sets the program that is started as a network process.</summary>
	/// <value><see langword="null"/> for this same program.</value>
	public SshNetworkCommand? Command { get; set; }

	/// <summary>Gets or sets how long a network process has to say hello.</summary>
	/// <value>30 seconds by default.</value>
	public TimeSpan StartTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets how many network processes serve connections at once, logged in or not.</summary>
	/// <value>512 by default. A connection over the limit is closed, never served in the server's process.</value>
	public int MaximumProcesses { get; set; } = 512;
}
