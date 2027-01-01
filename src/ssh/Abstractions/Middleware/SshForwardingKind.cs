// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Middleware;

/// <summary>
/// What kind of forwarding a middleware is asked about.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshForwardingKind
{
	/// <summary>A TCP connection or listener.</summary>
	Tcp = 0,

	/// <summary>A Unix domain socket or listener.</summary>
	UnixSocket = 1,

	/// <summary>The authentication agent.</summary>
	Agent = 2,

	/// <summary>An X11 display.</summary>
	X11 = 3,

	/// <summary>A forwarding protocol of a consumer's own.</summary>
	Other = 4,
}
