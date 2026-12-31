// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Client.Middleware;

/// <summary>
/// Orders the middleware of one SSH client: blocks of context types, and the middleware in each.
/// </summary>
/// <remarks>
/// <para>
/// For one request, the blocks whose context type matches run in the order they were declared, their entries in order,
/// and after them what no matching block placed, in the order of registration.
/// </para>
/// <para>
/// The host does not start when a middleware is placed twice in overlapping blocks, or is placed in a block whose context
/// it does not handle.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshClientPipelineBuilder
{
	/// <summary>Declares a block for every request.</summary>
	/// <param name="configure">Places the middleware of the block.</param>
	/// <returns>This builder.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="configure"/> is <see langword="null"/>.</exception>
	ISshClientPipelineBuilder ForAll(Action<ISshClientMiddlewareBlock<SshClientContext>> configure);

	/// <summary>Declares a block for one context type and those that derive from it.</summary>
	/// <typeparam name="TContext">The context type.</typeparam>
	/// <param name="configure">Places the middleware of the block.</param>
	/// <returns>This builder.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="configure"/> is <see langword="null"/>.</exception>
	[SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "For reads as the block of one context type.")]
	ISshClientPipelineBuilder For<TContext>(Action<ISshClientMiddlewareBlock<TContext>> configure)
		where TContext : SshClientContext;
}
