// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Middleware;

/// <summary>
/// A connection the client is about to open, or that a server opened by call home.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshConnectMiddlewareContext : SshClientContext
{
	/// <summary>Gets the place of the connection in a chain of jump hosts.</summary>
	/// <value>0 for a connection that no jump host carries.</value>
	public int Hop { get; init; }

	/// <summary>Gets whether the server opened the connection.</summary>
	/// <value><see langword="true"/> for call home.</value>
	public bool CallHome { get; init; }
}
