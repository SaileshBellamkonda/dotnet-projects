// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Middleware;

/// <summary>
/// The rest of a middleware pipeline: what a middleware calls to pass a request on.
/// </summary>
/// <typeparam name="TContext">What is known of the request.</typeparam>
/// <param name="context">The context the middleware was given; another one is refused.</param>
/// <param name="cancellationToken">
/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
/// </param>
/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
/// <exception cref="InvalidOperationException">
/// Thrown when it was called before, or when the request is refused or has timed out.
/// </exception>
/// <remarks>
/// <para>
/// A middleware refuses a request by not calling it. A middleware that returns before the task of this call completes
/// has refused too, unless what follows the pipeline has started already.
/// </para>
/// <para>
/// The task completes when the request is answered, not when a program ends. Later middleware see the token cancelled,
/// and cancelling it before what follows the pipeline has started refuses the request.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public delegate ValueTask SshMiddlewareNext<in TContext>(TContext context, CancellationToken cancellationToken = default);
