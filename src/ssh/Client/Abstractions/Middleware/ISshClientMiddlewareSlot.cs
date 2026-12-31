// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Client.Middleware;

/// <summary>
/// The place of the middleware of one connection, for a library that carries out operations of its own on a channel.
/// </summary>
/// <remarks>
/// <para>
/// The session channels of a client implement it. A library asks here before it sends anything of an operation, with a
/// context type of its own that it registered with the client. A channel that does not implement it, such as one a broker
/// carries, has no middleware to ask.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshClientMiddlewareSlot
{
	/// <summary>Gets the name of the client that made the connection.</summary>
	/// <value><see langword="null"/> for the unnamed client.</value>
	string? ClientName { get; }

	/// <summary>Gets who the connection is made to and as whom.</summary>
	/// <value><see langword="null"/> when it is not known.</value>
	SshClientIdentity? Identity { get; }

	/// <summary>Gets the items of the connection.</summary>
	/// <value>The same items every middleware of the connection is given.</value>
	SshMiddlewareItems Items { get; }

	/// <summary>Runs the middleware of a context type before an operation.</summary>
	/// <typeparam name="TContext">The type of the context.</typeparam>
	/// <typeparam name="TResult">The type the operation answers with.</typeparam>
	/// <param name="context">Makes what the middleware are told; it is not called when there is no middleware.</param>
	/// <param name="operation">The operation, which is not started when a middleware refuses.</param>
	/// <param name="denied">Makes the audit event of a refusal; the name of the middleware is added to it.</param>
	/// <param name="refusal">Makes what is thrown for a refusal, of the name of the middleware when there is one.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns what the operation answered.</returns>
	/// <remarks>When a middleware refuses, the <see cref="SshException"/> that <paramref name="refusal"/> makes is thrown.</remarks>
	ValueTask<TResult> PassAsync<TContext, TResult>(
		Func<TContext> context,
		Func<CancellationToken, ValueTask<TResult>> operation,
		Func<SshAuditEvent> denied,
		Func<string?, SshException> refusal,
		CancellationToken cancellationToken = default)
		where TContext : SshClientContext;
}
