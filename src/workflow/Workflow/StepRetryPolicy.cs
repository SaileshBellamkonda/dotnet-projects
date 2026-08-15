// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// How a retryable step client re-attempts a step that failed: how many times, how long it waits between
/// attempts, and which failures are worth retrying at all.
/// </summary>
/// <remarks>
/// <para>
/// <strong>The waiting is durable, not a sleep.</strong> Each interval is served by a workflow timer, so the
/// workflow's lease is released and its state persisted while it waits — a policy that backs off for an hour
/// costs nothing for that hour, and survives the worker being restarted in the middle of it. That is also why
/// every value here must be treated as part of the workflow's logic rather than as tuning: changing a policy
/// changes how many timer records an in-flight workflow writes, and a workflow replaying against history written
/// under the old policy will diverge.
/// </para>
/// <para>
/// A <see cref="Func{T, TResult}"/> rather than a record of exception types for <see cref="ShouldRetry"/>,
/// because the interesting predicates are not type tests — an HTTP step wants to retry a 503 and not a 400, and
/// both arrive as the same exception type.
/// </para>
/// </remarks>
public sealed class StepRetryPolicy
{
	/// <summary>Initializes a new instance of the <see cref="StepRetryPolicy"/> class.</summary>
	/// <param name="firstRetryInterval">How long to wait before the second attempt.</param>
	/// <param name="maxAttempts">The total number of attempts, the first one included.</param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="firstRetryInterval"/> is negative, or <paramref name="maxAttempts"/> is less than one.</exception>
	/// <remarks>
	/// <paramref name="maxAttempts"/> counts attempts, not retries: <c>1</c> means run once and do not retry, so
	/// there is no value that means "never run".
	/// </remarks>
	public StepRetryPolicy(TimeSpan firstRetryInterval, int maxAttempts)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(firstRetryInterval, TimeSpan.Zero);
		ArgumentOutOfRangeException.ThrowIfLessThan(maxAttempts, 1);

		FirstRetryInterval = firstRetryInterval;
		MaxAttempts = maxAttempts;
	}

	/// <summary>Gets how long to wait before the second attempt.</summary>
	public TimeSpan FirstRetryInterval { get; }

	/// <summary>Gets the total number of attempts, the first one included.</summary>
	public int MaxAttempts { get; }

	/// <summary>Gets the factor each successive wait is multiplied by.</summary>
	/// <value>Defaults to <c>1</c> — a fixed interval, not a backoff.</value>
	/// <remarks>The Nth wait is <see cref="FirstRetryInterval"/> × this raised to the power N, capped by <see cref="MaxRetryInterval"/>.</remarks>
	public double BackoffCoefficient { get; init; } = 1;

	/// <summary>Gets the longest any single wait may grow to.</summary>
	/// <value>Defaults to <see cref="TimeSpan.MaxValue"/> — uncapped, which only matters once <see cref="BackoffCoefficient"/> is above one.</value>
	public TimeSpan MaxRetryInterval { get; init; } = TimeSpan.MaxValue;

	/// <summary>Gets how long the whole chain of attempts may run before retrying stops.</summary>
	/// <value>Defaults to <see cref="TimeSpan.MaxValue"/> — bounded only by <see cref="MaxAttempts"/>.</value>
	/// <remarks>
	/// Measured from the first attempt and checked before scheduling each wait, so it bounds when a retry may
	/// <em>start</em>; an attempt already running is never interrupted by it.
	/// </remarks>
	public TimeSpan RetryTimeout { get; init; } = TimeSpan.MaxValue;

	/// <summary>Gets the predicate deciding whether a given failure is worth retrying.</summary>
	/// <value>Defaults to retrying every failure.</value>
	/// <remarks>
	/// Runs inside the workflow body and must therefore be deterministic — the same exception has to yield the
	/// same answer on replay. A failure the step already marked non-retriable stops the chain before this is
	/// consulted, so this need only express the caller's own policy.
	/// </remarks>
	public Func<Exception, bool> ShouldRetry { get; init; } = static _ => true;
}
