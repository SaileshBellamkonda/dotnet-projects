// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Middleware;

/// <summary>
/// What every client middleware is told of a request.
/// </summary>
/// <remarks>
/// <para>
/// Contexts are immutable apart from their items. None gives a channel, a carrier or a stream: middleware only
/// refuses or observes.
/// </para>
/// <para>
/// An assembly may derive a context of its own from this type or from <see cref="SshOperationMiddlewareContext"/>.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public abstract class SshClientContext
{
	/// <summary>Initializes what every context has.</summary>
	protected SshClientContext()
	{
	}

	/// <summary>Gets the name of the client.</summary>
	/// <value><see langword="null"/> for the unnamed one.</value>
	public required string? ClientName { get; init; }

	/// <summary>Gets the server and the user.</summary>
	/// <value><see langword="null"/> when the server is not known; the client libraries always set it, on call home too.</value>
	public SshClientIdentity? Identity { get; init; }

	/// <summary>Gets what the middleware of this connection carry from stage to stage.</summary>
	/// <value>The same for every request of the connection.</value>
	public required SshMiddlewareItems Items { get; init; }
}
