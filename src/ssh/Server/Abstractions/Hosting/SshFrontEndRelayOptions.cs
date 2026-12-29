// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>Where a front end finds the server's feed.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
public sealed class SshFrontEndRelayOptions
{
	/// <summary>Gets or sets the path of the server's feed socket.</summary>
	/// <value>Empty by default.</value>
	public string SocketPath { get; set; } = "";

	/// <summary>Gets or sets the user id the server has to run as, so that nothing else can pose as it.</summary>
	/// <value>0, root, by default. Not used on Windows, where the server has to run as SYSTEM.</value>
	public uint ServerUserId { get; set; }
}
