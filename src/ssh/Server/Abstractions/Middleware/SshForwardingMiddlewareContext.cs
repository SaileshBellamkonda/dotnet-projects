// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Forwarding;

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>
/// A forwarding that is about to be connected or listened on.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshForwardingMiddlewareContext : SshRequestMiddlewareContext
{
	/// <summary>Gets what is forwarded.</summary>
	/// <value>The kind.</value>
	public required SshForwardingKind ForwardingKind { get; init; }

	/// <summary>Gets what is asked for.</summary>
	/// <value>Connecting to a target or listening on a place.</value>
	public required SshForwardingOperation Direction { get; init; }

	/// <summary>Gets the target or the place to listen on.</summary>
	/// <value>As the client sent it; <see langword="null"/> for a forwarding that names none.</value>
	public SshForwardingEndpoint? Target { get; init; }
}
