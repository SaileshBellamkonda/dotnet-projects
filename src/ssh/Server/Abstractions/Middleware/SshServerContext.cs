// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>
/// What every server middleware is told of a request.
/// </summary>
/// <remarks>
/// <para>
/// Contexts are immutable apart from their items. None gives a channel, a carrier or a stream: middleware only
/// refuses or observes.
/// </para>
/// <para>
/// An assembly may derive a context of its own from this type or from <see cref="SshRequestMiddlewareContext"/>.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public abstract class SshServerContext
{
	/// <summary>Initializes what every context has.</summary>
	protected SshServerContext()
	{
	}

	/// <summary>Gets the name of the server.</summary>
	/// <value><see langword="null"/> for the unnamed one.</value>
	public required string? ServerName { get; init; }

	/// <summary>Gets the address of the client.</summary>
	/// <value><see langword="null"/> when the carrier has none.</value>
	public EndPoint? RemoteEndPoint { get; init; }

	/// <summary>Gets the address the client reached.</summary>
	/// <value><see langword="null"/> when the carrier has none.</value>
	public EndPoint? LocalEndPoint { get; init; }

	/// <summary>Gets what the middleware of this connection carry from stage to stage.</summary>
	/// <value>The same for every request of the connection.</value>
	public required SshMiddlewareItems Items { get; init; }
}
