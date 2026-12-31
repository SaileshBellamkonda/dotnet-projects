// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Protocol.Middleware;

/// <summary>
/// The middleware of one context type, composed once and run for every request of it.
/// </summary>
/// <typeparam name="TContext">What is known of a request.</typeparam>
/// <remarks>
/// <para>
/// A request is allowed only when every middleware passed it on, so it fails closed: a middleware that does not call
/// <c>next</c>, that throws or runs out of time before <c>next</c>, or that returns before the task of <c>next</c>
/// completes, refuses. Once what follows the pipeline has started, the request is allowed and a later failure is logged.
/// </para>
/// <para>
/// The time limit is one for all middleware of a run and does not count the time what follows the pipeline takes. A
/// middleware that blocks its thread instead of returning a task cannot be given up.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed partial class SshMiddlewarePipeline<TContext>
	where TContext : class
{
	private readonly SshMiddlewareStep<TContext>[] _steps;
	private readonly TimeProvider _time;
	private readonly ILogger? _logger;

	/// <summary>Composes a pipeline.</summary>
	/// <param name="steps">The middleware, the first one to run first.</param>
	/// <param name="timeProvider">The clock of the time limit; <see langword="null"/> for the system clock.</param>
	/// <param name="logger">Receives the failures; <see langword="null"/> to log nothing.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="steps"/> is <see langword="null"/>.</exception>
	public SshMiddlewarePipeline(IEnumerable<SshMiddlewareStep<TContext>> steps, TimeProvider? timeProvider = null, ILogger? logger = null)
	{
		ArgumentNullException.ThrowIfNull(steps);
		_steps = [.. steps];
		_time = timeProvider ?? TimeProvider.System;
		_logger = logger;
	}

	/// <summary>Gets whether no middleware handles the context type, so that a run can be left out.</summary>
	/// <value><see langword="true"/> without middleware.</value>
	public bool IsEmpty => _steps.Length == 0;

	/// <summary>Gets the audit names of the middleware in the order they run.</summary>
	/// <value>One for each step.</value>
	public IReadOnlyList<string> Names => [.. _steps.Select(static step => step.Name)];

	/// <summary>Runs the middleware and, when every one of them passes the request on, what follows them.</summary>
	/// <param name="context">What is known of the request.</param>
	/// <param name="terminal">What follows the pipeline. It is given <paramref name="context"/> and <paramref name="cancellationToken"/>.</param>
	/// <param name="timeLimit">How long the middleware can take; <see langword="null"/> for no limit.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns how the run ended.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> or <paramref name="terminal"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="timeLimit"/> is not positive.</exception>
	/// <remarks>
	/// <para>What <paramref name="terminal"/> throws reaches the caller, whether a middleware catches it or not.</para>
	/// <para>
	/// A <paramref name="cancellationToken"/> cancelled before what follows the pipeline has started throws
	/// <see cref="OperationCanceledException"/>, whether a middleware observes it or not.
	/// </para>
	/// </remarks>
	public ValueTask<SshMiddlewareResult> RunAsync(
		TContext context,
		SshMiddlewareNext<TContext> terminal,
		TimeSpan? timeLimit = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(terminal);

		if (timeLimit is TimeSpan limit)
		{
			ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(limit, TimeSpan.Zero, nameof(timeLimit));
		}

		return _steps.Length == 0
			? PassAsync(context, terminal, cancellationToken)
			: new Run(this, context, terminal).ExecuteAsync(timeLimit, cancellationToken);
	}

	private static async ValueTask<SshMiddlewareResult> PassAsync(TContext context, SshMiddlewareNext<TContext> terminal, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		await terminal(context, cancellationToken).ConfigureAwait(false);

		return new SshMiddlewareResult(SshMiddlewareOutcome.Allowed);
	}
}
