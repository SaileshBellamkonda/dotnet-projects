// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Separation.Launch;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>Whether a server runs the network side of each connection in a process of its own.</summary>
/// <remarks>
/// <para>
/// Internal while the monitor cannot serve a connection: a server with it on starts only when a network process fits, and
/// refuses every connection rather than serving it in its own process.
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
}
