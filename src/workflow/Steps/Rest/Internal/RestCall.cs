// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Steps.Rest.Internal;

/// <summary>Says how the call of one operation failed.</summary>
/// <param name="target">The operation.</param>
internal sealed class RestCall(RestStepTarget target)
{
	/// <summary>A failure that repeating the call does not help.</summary>
	public RestOperationException Final(string reason, int? status = null)
		=> new(Describe(reason, status), target.Connector, target.Operation, status);

	/// <summary>A failure that a retry policy may repeat.</summary>
	public RestOperationTransientException Transient(string reason, int? status = null)
		=> new(Describe(reason, status), target.Connector, target.Operation, status);

	/// <summary>Turns a failure of a call that has been sent into the one the step ends with.</summary>
	/// <param name="exception">What happened.</param>
	/// <param name="status">The status of the answer, or <see langword="null"/> when none was read.</param>
	/// <param name="repeatable">Whether sending the call again is harmless.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	public Exception AfterSend(Exception exception, int? status, bool repeatable, CancellationToken cancellationToken)
	{
		status ??= (exception as ConnectionException)?.StatusCode ?? (exception as RestOperationException)?.Status ?? (exception as RestOperationTransientException)?.Status;
		Exception failure = exception switch
		{
			RestOperationException or RestOperationTransientException => exception,
			OperationCanceledException when cancellationToken.IsCancellationRequested => exception,
			ConnectionException { Reason: ConnectionFailureReason.Unreachable or ConnectionFailureReason.Timeout } => Transient(exception.Message, status),
			ConnectionException => Final(exception.Message, status),
			HttpRequestException or IOException or OperationCanceledException or TimeoutException => Transient("the service could not be reached.", status),

			// The message of anything else could quote the request or the answer.
			_ => Final($"the call failed with {exception.GetType().Name}.", status),
		};
		if (repeatable)
		{
			return failure;
		}

		// The service may have acted, so no retry policy may send the call again.
		string message = failure is OperationCanceledException ? Describe("the call was cancelled after it was sent.", status) : failure.Message;
		// A named type has a full name.
		return new StepFailureException(message, new FailureDetails(
			typeof(RestOperationException).FullName!,
			message,
			isNonRetriable: true,
			category: status is null ? FailureCategory.Transient : FailureCategory.CallerOrConfig));
	}

	private string Describe(string reason, int? status)
		=> string.Create(CultureInfo.InvariantCulture, $"REST operation '{target.Connector}/{target.Operation}' failed{(status is null ? string.Empty : $" with status {status}")}: {reason}");
}
