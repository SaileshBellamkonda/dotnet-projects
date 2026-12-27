// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>The settings of X11 forwarding.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshX11ForwardingOptions
{
	/// <summary>Gets or sets the first display number that a server takes for a forwarded display.</summary>
	/// <value>10 by default, so that the displays of the computer itself are left alone. It is 0 to 59535.</value>
	public int DisplayOffset { get; set; } = 10;

	/// <summary>
	/// Gets or sets the program <c>xauth</c> that a server with operating system accounts writes authority files with.
	/// </summary>
	/// <value>
	/// A full path, or <see langword="null"/> to take the first of the system's <c>/usr/bin/xauth</c>, <c>/bin/xauth</c>
	/// and <c>/usr/X11R6/bin/xauth</c>. No search path is used. A Windows server writes the file itself and ignores this.
	/// </value>
	public string? XauthPath { get; set; }
}
