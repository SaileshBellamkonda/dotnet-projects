// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Approvals.Services;

/// <summary>
/// Keeps a failed API call on the screen that made it, and says which state the screen is in after one.
/// </summary>
internal static class ApprovalCalls
{
	/// <summary>Runs one client call.</summary>
	/// <typeparam name="T">The response content type.</typeparam>
	/// <param name="call">The call to run.</param>
	/// <param name="cancellationToken">The token the call was given, which tells the caller's cancellation from a time-out.</param>
	/// <returns>A task completing with the client's response, or <see langword="null"/> when the call threw instead of answering.</returns>
	public static async Task<ApiResponse<T>?> TrySendAsync<T>(Func<Task<ApiResponse<T>>> call, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(call);

		try
		{
			return await call().ConfigureAwait(false);
		}
		catch (Exception exception) when (IsTransportFailure(exception, cancellationToken))
		{
			return null;
		}
	}

	/// <summary>Gets whether an exception means the API could not be reached or did not answer usably.</summary>
	/// <param name="exception">The exception a call threw.</param>
	/// <param name="cancellationToken">The token the call was given.</param>
	/// <returns><see langword="true"/> for a transport, API or time-out failure; <see langword="false"/> for the caller's own cancellation and anything else.</returns>
	public static bool IsTransportFailure(Exception exception, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(exception);

		return exception is HttpRequestException or ApiExceptionBase or TimeoutException
			|| (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested);
	}

	/// <summary>Gets the status an exception carries.</summary>
	/// <param name="exception">The exception a call or a permission lookup threw.</param>
	/// <returns>The status the API answered with, or <see langword="null"/> when it did not answer.</returns>
	public static HttpStatusCode? StatusOf(Exception exception) => exception switch
	{
		HttpRequestException request => request.StatusCode,
		ApiException api => api.StatusCode,
		_ => null,
	};

	/// <summary>Gets the state a screen is in when it could not read what it shows.</summary>
	/// <param name="status">The status the API answered with, or <see langword="null"/> when it did not answer.</param>
	/// <returns>The state.</returns>
	public static ViewStateKind StateOf(HttpStatusCode? status) => status switch
	{
		HttpStatusCode.Unauthorized => ViewStateKind.SignInRequired,
		HttpStatusCode.Forbidden => ViewStateKind.Forbidden,
		HttpStatusCode.NotFound => ViewStateKind.NotFound,
		HttpStatusCode.NotImplemented => ViewStateKind.FeatureOff,
		_ => ViewStateKind.Error,
	};

	/// <summary>Builds the message for something that failed.</summary>
	/// <param name="action">What was being attempted, completing the sentence "Could not ...".</param>
	/// <param name="status">The status the API answered with, or <see langword="null"/> when it did not answer.</param>
	/// <param name="failure">What the call threw, or the <c>Error</c> of its response, which tells a timeout of the client from an API that could not be reached.</param>
	/// <returns>The message: the status when the API answered, how long the client waited when it gave up waiting, and otherwise that the API could not be reached.</returns>
	public static string Describe(string action, HttpStatusCode? status, Exception? failure = null)
		=> status is { } answered
			? string.Create(CultureInfo.InvariantCulture, $"Could not {action} ({(int)answered}).")
			: WorkflowApiTimeoutException.FindIn(failure) is { } timedOut
				? $"Could not {action}: the workflow API did not answer within {timedOut.WaitedFor}. Try again."
				: $"Could not {action}: the workflow API could not be reached.";
}
