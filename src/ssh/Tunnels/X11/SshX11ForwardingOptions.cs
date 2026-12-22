// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>
/// Settings of X11 forwarding.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshX11ForwardingOptions
{
	/// <summary>Gets or sets the first display number that a server takes for a forwarded display.</summary>
	/// <value>10 by default, so that the displays of the computer itself are left alone.</value>
	public int DisplayOffset { get; set; } = 10;
}
