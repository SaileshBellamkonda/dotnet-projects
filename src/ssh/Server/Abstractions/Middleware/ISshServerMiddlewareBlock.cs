// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>
/// The ordered middleware of one context type.
/// </summary>
/// <typeparam name="TContext">The context type.</typeparam>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshServerMiddlewareBlock<TContext>
	where TContext : SshServerContext
{
	/// <summary>Registers a class as middleware and places it next in the block. Its audit name is its type name.</summary>
	/// <typeparam name="TMiddleware">The class; it is made with services of the host, once for each name of host.</typeparam>
	/// <returns>This block.</returns>
	ISshServerMiddlewareBlock<TContext> Use<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TMiddleware>()
		where TMiddleware : class, ISshServerMiddleware<TContext>;

	/// <summary>Places a registered middleware next in the block.</summary>
	/// <param name="name">Its owner and name, as <c>owner/name</c>.</param>
	/// <returns>This block.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is <see langword="null"/> or blank.</exception>
	ISshServerMiddlewareBlock<TContext> Use(string name);
}
