// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>
/// The settings of a connection through jump hosts.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshJumpOptions
{
	/// <summary>Gets or sets the number of jump hosts a route can have.</summary>
	/// <value>8 by default. The target is not counted.</value>
	public int MaximumHops { get; set; } = 8;
}
