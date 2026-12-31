// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Forwarding;

namespace GoldBull.Ssh.Client.Middleware;

/// <summary>
/// A forwarding the client is about to ask for.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshClientForwardingMiddlewareContext : SshOperationMiddlewareContext
{
	/// <summary>Gets what is forwarded.</summary>
	/// <value>The kind.</value>
	public required SshForwardingKind ForwardingKind { get; init; }

	/// <summary>Gets what is asked for.</summary>
	/// <value>Connecting to a target or listening on a place.</value>
	public required SshForwardingOperation Direction { get; init; }

	/// <summary>Gets the target or the place to listen on.</summary>
	/// <value><see langword="null"/> for a forwarding that names none.</value>
	public SshForwardingEndpoint? Target { get; init; }
}
