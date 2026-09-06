// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Workflows;

/// <summary>
/// Provides the helpers shared by the ticket-dedup workflow bases: input checks, retry policy, and bounded failure messages.
/// </summary>
/// <remarks>
/// <para>
/// Everything here runs inside a workflow body, which is re-executed from the start on every replay, so it must decide the same way every time:
/// no clock, random numbers, identifiers, I/O, logging, or metrics. The retry predicate inspects the exception chain and the recorded failure details with plain type and
/// enum tests, never a regular expression or a timeout. See the determinism rules in the remarks of <see cref="TicketDedupWorkflowBase{TInput}.ResolveDuplicatesAsync"/>.
/// </para>
/// </remarks>
internal static class TicketDedupWorkflowSupport
{
	/// <summary>The most resolve step calls one run makes, which bounds the history of a run with many duplicates.</summary>
	internal const int MAX_RESOLVE_CALLS = 100;

	/// <summary>The deepest exception chain the retry predicate follows.</summary>
	private const int MAX_EXCEPTION_DEPTH = 16;

	/// <summary>
	/// Throws when an input check reported a problem.
	/// </summary>
	/// <param name="error">The message from a <see cref="TicketDedupValidation"/> method, or <see langword="null"/> when valid.</param>
	/// <param name="paramName">The name of the input parameter.</param>
	/// <exception cref="ArgumentException"><paramref name="error"/> is not <see langword="null"/>.</exception>
	public static void Require(string? error, string paramName)
	{
		if (error is not null)
		{
			throw new ArgumentException(error, paramName);
		}
	}

	/// <summary>
	/// Throws when an input check reported problems.
	/// </summary>
	/// <param name="errors">The messages from a <see cref="TicketDedupValidation"/> <c>…All</c> method, or an empty list when valid.</param>
	/// <param name="paramName">The name of the input parameter.</param>
	/// <exception cref="ArgumentNullException"><paramref name="errors"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="errors"/> is not empty. Its message holds the problems, joined and bounded by <see cref="TicketDedupValidation.Join"/>.</exception>
	public static void Require(IReadOnlyList<string> errors, string paramName)
	{
		ArgumentNullException.ThrowIfNull(errors);
		if (errors.Count > 0)
		{
			throw new ArgumentException(TicketDedupValidation.Join(errors), paramName);
		}
	}

	/// <summary>
	/// Creates the retry policy for the find step, which only reads.
	/// </summary>
	/// <param name="policy">The policy, or <see langword="null"/> for the default.</param>
	/// <returns>A policy that retries every failure except a deterministic one (see <see cref="IsNonRetriable(Exception)"/>), or <see langword="null"/> when the policy allows a single attempt.</returns>
	public static StepRetryPolicy? CreateRetryOptions(TicketRetryPolicyV1? policy)
	{
		TicketRetryPolicyV1 effective = policy ?? new TicketRetryPolicyV1();
		if (effective.MaxAttempts <= 1)
		{
			return null;
		}

		return new StepRetryPolicy(effective.FirstInterval, effective.MaxAttempts)
		{
			BackoffCoefficient = effective.BackoffCoefficient,
			MaxRetryInterval = effective.MaxInterval,
			ShouldRetry = static exception => !IsNonRetriable(exception),
		};
	}

	/// <summary>
	/// Decides whether a failed find step would fail the same way again.
	/// </summary>
	/// <param name="exception">The failure the workflow received.</param>
	/// <returns>
	/// <see langword="true"/> when the failure, or an exception it wraps, is an argument or invalid-operation error, or its recorded failure details say the same (see <see cref="IsNonRetriable(FailureDetails?)"/>):
	/// the request was refused, or the comparison rule cannot be evaluated for the data, and neither changes by trying again. Any other failure, such as a network or product error, may be transient.
	/// </returns>
	/// <remarks>
	/// A failed step reaches the workflow as a step-failed exception that carries no inner exception; the type of the exception the step threw travels, classified, in its failure details, so
	/// those are inspected too.
	/// </remarks>
	public static bool IsNonRetriable(Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);
		Exception? current = exception;
		for (int depth = 0; current is not null && depth < MAX_EXCEPTION_DEPTH; depth++)
		{
			if (current is ArgumentException or InvalidOperationException)
			{
				return true;
			}

			if (current is StepFailedException { FailureDetails: { } details } && IsNonRetriable(details))
			{
				return true;
			}

			current = current.InnerException;
		}

		return false;
	}

	/// <summary>
	/// Decides from the failure details of a failed step whether it would fail the same way again.
	/// </summary>
	/// <param name="details">The failure details, or <see langword="null"/> when the failure carries none.</param>
	/// <returns>
	/// <see langword="true"/> when the step declared the failure non-retriable (<see cref="FailureDetails.IsNonRetriable"/>), or classified it as a caller or configuration error
	/// (<see cref="FailureCategory.CallerOrConfig"/>: an argument, invalid-operation, format, or missing-key exception), in the details themselves or in any failure they wrap.
	/// </returns>
	/// <remarks>
	/// The category is recorded once, when the failure is captured, so it is the same on every replay. It stands in for a check of the exception type, which the details cannot answer
	/// for a subclass: <see cref="FailureDetails.IsCausedBy{TException}"/> compares the type name exactly.
	/// </remarks>
	public static bool IsNonRetriable(FailureDetails? details)
	{
		for (int depth = 0; details is not null && depth < MAX_EXCEPTION_DEPTH; depth++)
		{
			if (details.IsNonRetriable || details.Category == FailureCategory.CallerOrConfig)
			{
				return true;
			}

			details = details.InnerFailure;
		}

		return false;
	}

	/// <summary>
	/// Cuts a message to <see cref="ServiceNowWorkflowConstants.MAX_ERROR_LENGTH"/> characters.
	/// </summary>
	/// <param name="message">The message.</param>
	/// <returns>The message, shortened when necessary; empty when there is none.</returns>
	public static string Bound(string? message)
		=> message is null ? string.Empty : message.Length <= ServiceNowWorkflowConstants.MAX_ERROR_LENGTH ? message : message[..ServiceNowWorkflowConstants.MAX_ERROR_LENGTH];

	/// <summary>
	/// Reads a bounded message from a failed step.
	/// </summary>
	/// <param name="exception">The failure.</param>
	/// <returns>The message, shortened when necessary.</returns>
	public static string Describe(Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);
		return Bound(exception.Message);
	}

	/// <summary>
	/// Chooses how many tickets one resolve call carries, so that a run makes at most <see cref="MAX_RESOLVE_CALLS"/> calls.
	/// </summary>
	/// <param name="requested">The batch size the caller asked for.</param>
	/// <param name="itemCount">The number of duplicates to resolve.</param>
	/// <returns>
	/// The requested size, raised when it would need more than <see cref="MAX_RESOLVE_CALLS"/> calls, and never above <see cref="ServiceNowWorkflowConstants.MAX_RESOLVE_BATCH_SIZE"/>, which is
	/// what the step accepts in one request.
	/// </returns>
	public static int EffectiveBatchSize(int requested, int itemCount)
	{
		int needed = itemCount <= 0 ? 1 : (itemCount + MAX_RESOLVE_CALLS - 1) / MAX_RESOLVE_CALLS;
		return Math.Min(ServiceNowWorkflowConstants.MAX_RESOLVE_BATCH_SIZE, Math.Max(Math.Max(1, requested), needed));
	}
}
