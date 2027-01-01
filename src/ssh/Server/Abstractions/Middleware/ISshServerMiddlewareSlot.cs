// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>
/// The place of the custom middleware of one connection, for a subsystem that judges operations of its own.
/// </summary>
/// <remarks>
/// <para>
/// The server implements it on what it gives a subsystem. A subsystem asks here after its own checks passed, with a
/// context type of its own that it registered with the server.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshServerMiddlewareSlot
{
	/// <summary>Gets the name of the server that serves the connection.</summary>
	/// <value><see langword="null"/> for the unnamed server.</value>
	string? ServerName { get; }

	/// <summary>Gets the address of the client.</summary>
	/// <value><see langword="null"/> when the carrier names none.</value>
	EndPoint? RemoteEndPoint { get; }

	/// <summary>Gets the address the client reached.</summary>
	/// <value><see langword="null"/> when the carrier names none.</value>
	EndPoint? LocalEndPoint { get; }

	/// <summary>Gets the items of the connection.</summary>
	/// <value>The same items every middleware of the connection is given.</value>
	SshMiddlewareItems Items { get; }

	/// <summary>Runs the middleware of a context type before what follows them.</summary>
	/// <typeparam name="TContext">The type of the context.</typeparam>
	/// <param name="context">Makes what the middleware are told; it is not called when there is no middleware.</param>
	/// <param name="next">What follows the middleware; it returns whether the operation may go on.</param>
	/// <param name="refused">Records the refusal of the named middleware, which is <see langword="null"/> when none can be named.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns <see langword="false"/> when a middleware refused, threw or took too
	/// long, or what follows returned <see langword="false"/>.
	/// </returns>
	[SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "next is the name every middleware pipeline of .NET uses.")]
	ValueTask<bool> PassAsync<TContext>(
		Func<TContext> context,
		Func<CancellationToken, ValueTask<bool>> next,
		Func<string?, CancellationToken, ValueTask> refused,
		CancellationToken cancellationToken = default)
		where TContext : SshServerContext;
}
