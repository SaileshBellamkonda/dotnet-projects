// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Re-attempts a call from inside a workflow body according to a <see cref="StepRetryPolicy"/>, waiting between
/// attempts on durable workflow timers.
/// </summary>
/// <remarks>
/// Lives in the hosting layer rather than the engine deliberately: <see cref="WorkflowRunContext"/> exposes no
/// retry overload, so retry is a policy layered over <see cref="WorkflowRunContext.ScheduleStep{TResult}(string, string?, object?[])"/>
/// rather than a behaviour of scheduling. Nothing here touches storage, and everything it does — the attempts,
/// the timers, the final rethrow — is expressed in terms a replay reproduces exactly.
/// <para>
/// <strong>Two deliberate behaviours, both stated rather than absorbed.</strong> First, no
/// trailing timer once the attempts are spent: after the final attempt there is nothing left to wait for, so an
/// exhausted chain of N attempts writes N-1 timers rather than N. Second, the delay computation saturates
/// instead of overflowing — a compounding delay computed in <see cref="double"/> milliseconds
/// and, with the uncapped default
/// <see cref="StepRetryPolicy.MaxRetryInterval"/>, can reach a value <see cref="DateTime.Add"/> rejects, which would turn
/// a retry policy into an exception thrown from inside the workflow body.
/// </para>
/// </remarks>
internal static class StepRetry
{
	/// <summary>Runs <paramref name="call"/>, re-attempting it per <paramref name="policy"/> until it succeeds or the policy is spent.</summary>
	/// <typeparam name="TResult">The call's result type.</typeparam>
	/// <param name="context">The workflow run context, used for its replay-stable clock and its durable timers.</param>
	/// <param name="policy">How many times to attempt, how long to wait, and which failures to retry.</param>
	/// <param name="call">The call to attempt. Invoked afresh per attempt, so it must be re-runnable.</param>
	/// <param name="deadlineToken">
	/// A token an enclosing <see cref="StepDeadlineProxy"/> cancels once its total timeout elapses, or
	/// <see cref="CancellationToken.None"/> when no deadline wraps this call. Checked before every attempt — including
	/// the first — and, once tripped, ends the chain instead of retrying, so a deadline that fires mid-attempt does
	/// not spend the rest of the policy's budget on doomed, un-awaited attempts.
	/// </param>
	/// <returns>A task completing with the first successful attempt's result.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="policy"/>, or <paramref name="call"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The failure from the <em>last</em> attempt is rethrown with its original type and stack trace preserved,
	/// so a caller catching a specific exception still sees it. Awaits capture the synchronization context —
	/// this runs on the replay path, where capturing is the determinism mechanism rather than an oversight.
	/// <para>
	/// Each step scheduled by <paramref name="call"/> records the number of the attempt, from one, and each delay the
	/// number of the attempt it follows. When replay reaches a rewind of an execution whose delays are numbered, the
	/// budget starts again: the attempt in flight counts as the first, and the intervals and
	/// <see cref="StepRetryPolicy.RetryTimeout"/> are measured from the rewind.
	/// </para>
	/// </remarks>
	internal static async Task<TResult?> RunAsync<TResult>(WorkflowRunContext context, StepRetryPolicy policy, Func<Task<TResult>> call, CancellationToken deadlineToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(policy);
		ArgumentNullException.ThrowIfNull(call);

		Exception? lastFailure = null;
		DateTime firstAttempt = context.CurrentUtcDateTime;
		RetryScope scope = new();

		for (int attempt = 0; attempt < policy.MaxAttempts; attempt++)
		{
			if (deadlineToken.IsCancellationRequested)
			{
				lastFailure ??= new OperationCanceledException(deadlineToken);
				break;
			}

			try
			{
				// Read by every step the call schedules, however deep; it does not outlive this method.
				scope.Attempt = attempt + 1;
				ReplayWorkflowRunContext.Retry.Value = scope;
				return await call().ConfigureAwait(true);
			}
			catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
			{
				// A step that declared its own failure non-retriable has already said no further attempt can
				// succeed; retrying anyway would spend the whole budget, and the durable timers between them,
				// on a guaranteed failure.
				if (IsNonRetriable(exception))
				{
					throw;
				}

				lastFailure = exception;

				// A deadline that fired while this attempt was in flight -- stop now rather than looping back to
				// the top, where the check above would catch it anyway only after paying for a wasted backoff wait.
				if (deadlineToken.CanBeCanceled && exception is OperationCanceledException canceled && canceled.CancellationToken == deadlineToken)
				{
					break;
				}
			}

			// A rewind replayed while this attempt was in flight gave the whole budget back: this attempt is the first.
			if (scope.TryTakeRestart(out DateTime restartedAt))
			{
				attempt = 0;
				firstAttempt = restartedAt;
			}

			if (attempt + 1 == policy.MaxAttempts)
			{
				break;
			}

			TimeSpan delay = ComputeNextDelay(policy, attempt, firstAttempt, context.CurrentUtcDateTime, lastFailure);
			if (delay == TimeSpan.Zero)
			{
				break;
			}

			// Marked while the timer is created, so that history records which attempt the delay follows.
			scope.Attempt = attempt + 1;
			scope.IsDelaying = true;
			Task<string> delayed = context.CreateTimer(AddSaturating(context.CurrentUtcDateTime, delay), $"step retry {attempt + 1}", deadlineToken);
			scope.IsDelaying = false;
			await delayed.ConfigureAwait(true);

			// Rewound during the delay: the attempt that follows it is the first.
			if (scope.TryTakeRestart(out restartedAt))
			{
				attempt = -1;
				firstAttempt = restartedAt;
			}
		}

		if (lastFailure is not null)
		{
			ExceptionDispatchInfo.Capture(lastFailure).Throw();
		}

		return default;
	}

	/// <summary>Computes how long to wait before the attempt following <paramref name="attempt"/>.</summary>
	/// <param name="policy">The policy supplying the interval, coefficient, cap, timeout and predicate.</param>
	/// <param name="attempt">The zero-based index of the attempt that just failed.</param>
	/// <param name="firstAttempt">When the first attempt began, which <see cref="StepRetryPolicy.RetryTimeout"/> is measured from.</param>
	/// <param name="now">The workflow's current logical time.</param>
	/// <param name="failure">The failure being retried, passed to <see cref="StepRetryPolicy.ShouldRetry"/>.</param>
	/// <returns>The wait, or <see cref="TimeSpan.Zero"/> to stop retrying.</returns>
	/// <remarks>
	/// A pure function of its arguments, so the compounding, the cap and the timeout can be proven directly
	/// rather than inferred from a scripted workflow — the same split the lock-renewal loop uses.
	/// <para>
	/// A <see cref="StepRetryPolicy.ShouldRetry"/> that throws is treated as "stop retrying" rather than being
	/// allowed to propagate. It is caller-supplied code, and letting its fault escape would replace the failure
	/// actually being retried — the caller would debug their predicate instead of their step.
	/// </para>
	/// </remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A caller-supplied predicate's fault must never replace the failure being retried; see the remarks.")]
	internal static TimeSpan ComputeNextDelay(StepRetryPolicy policy, int attempt, DateTime firstAttempt, DateTime now, Exception? failure)
	{
		ArgumentNullException.ThrowIfNull(policy);

		try
		{
			if (failure is not null && !policy.ShouldRetry(failure))
			{
				return TimeSpan.Zero;
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
		{
			return TimeSpan.Zero;
		}

		if (policy.RetryTimeout != TimeSpan.MaxValue && now >= AddSaturating(firstAttempt, policy.RetryTimeout))
		{
			return TimeSpan.Zero;
		}

		double milliseconds = policy.FirstRetryInterval.TotalMilliseconds * Math.Pow(policy.BackoffCoefficient, attempt);

		// Compared in milliseconds rather than converted first, because the converted value is exactly what can
		// overflow: an out-of-range double reaches here as infinity or NaN, and both must land on the cap.
		return double.IsFinite(milliseconds) && milliseconds < policy.MaxRetryInterval.TotalMilliseconds
			? TimeSpan.FromMilliseconds(milliseconds)
			: policy.MaxRetryInterval;
	}

	/// <summary>Adds <paramref name="delay"/> to <paramref name="instant"/>, clamping at <see cref="DateTime.MaxValue"/> rather than throwing.</summary>
	private static DateTime AddSaturating(DateTime instant, TimeSpan delay)
		=> delay >= DateTime.MaxValue - instant ? DateTime.MaxValue : instant + delay;

	/// <summary>Reports whether a failure carries structured detail marking it as not worth retrying.</summary>
	private static bool IsNonRetriable(Exception exception) => exception switch
	{
		StepFailedException step => step.FailureDetails?.IsNonRetriable == true,
		SubWorkflowFailedException subWorkflow => subWorkflow.FailureDetails?.IsNonRetriable == true,
		_ => false,
	};
}
