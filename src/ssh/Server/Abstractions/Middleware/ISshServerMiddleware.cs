// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>
/// A middleware of an SSH server, whatever it handles.
/// </summary>
/// <remarks>
/// <para>
/// It is what the registry holds. A middleware implements <see cref="ISshServerMiddleware{TContext}"/> once for each
/// context it handles.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1040:Avoid empty interfaces", Justification = "The type the registry holds middleware of every context as.")]
public interface ISshServerMiddleware;

/// <summary>
/// A middleware of an SSH server over one category of request.
/// </summary>
/// <typeparam name="TContext">The category.</typeparam>
/// <remarks>
/// <para>
/// The context type is the category. A middleware over a base context also sees every context that derives from it. A
/// class must not handle both a context and one of its base contexts: the host does not start.
/// </para>
/// <para>
/// It refuses by not calling <c>next</c>. A throw or a time limit before <c>next</c> refuses too, as does returning before
/// the task of <c>next</c> completes; a throw after <c>next</c> returned is only logged. A second call of <c>next</c> throws,
/// as does a call after the request is refused.
/// </para>
/// <para>
/// One instance serves every connection, so it must be safe to use from several threads.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshServerMiddleware<TContext> : ISshServerMiddleware
	where TContext : SshServerContext
{
	/// <summary>Judges or observes one request.</summary>
	/// <param name="context">What is known of the request.</param>
	/// <param name="next">Passes the request on; it takes <paramref name="context"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the middleware is done with the request.</returns>
	[SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "next is the name every middleware pipeline of .NET uses.")]
	ValueTask InvokeAsync(TContext context, SshMiddlewareNext<TContext> next, CancellationToken cancellationToken = default);
}
