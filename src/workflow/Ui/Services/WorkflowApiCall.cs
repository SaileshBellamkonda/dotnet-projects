// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Services;

/// <summary>
/// Keeps a failed workflow API call on the page that made it: the failure does not escape into the renderer, and it
/// always has a message.
/// </summary>
/// <remarks>
/// The generated Refit client does not throw when the API cannot be reached. It returns a response that has no status
/// code and carries an <see cref="ApiRequestException"/> in <c>Error</c>, and it throws only when the caller's own
/// token is cancelled. The catch here covers an <see cref="IWorkflowApiClient"/> that does throw, such as a host's own
/// decorator or replacement.
/// </remarks>
internal static class WorkflowApiCall
{
	/// <summary>Runs one client call.</summary>
	/// <typeparam name="T">The response content type.</typeparam>
	/// <param name="call">The call to run.</param>
	/// <param name="cancellationToken">The token the call was given, which tells the caller's cancellation from a time-out.</param>
	/// <returns>A task completing with the client's response, or <see langword="null"/> when the call threw instead of answering.</returns>
	/// <remarks>A cancellation requested through <paramref name="cancellationToken"/> is not a failure and is thrown to the caller.</remarks>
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
	/// <param name="exception">The exception a client call threw.</param>
	/// <param name="cancellationToken">The token the call was given.</param>
	/// <returns><see langword="true"/> for a transport, API or time-out failure; <see langword="false"/> otherwise, including the caller's own cancellation.</returns>
	public static bool IsTransportFailure(Exception exception, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(exception);

		return exception is HttpRequestException or ApiExceptionBase or TimeoutException
			|| (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested);
	}

	/// <summary>Builds the message for a failure that was thrown, such as a permission lookup.</summary>
	/// <param name="action">What was being attempted, completing the sentence "Could not ...".</param>
	/// <param name="exception">What was thrown.</param>
	/// <returns>The message, naming the status code when the API answered and saying it was not reached when it did not.</returns>
	public static string DescribeError(string action, Exception exception)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(action);
		ArgumentNullException.ThrowIfNull(exception);

		HttpStatusCode? answered = exception switch
		{
			HttpRequestException request => request.StatusCode,
			ApiException api => api.StatusCode,
			_ => null,
		};

		return Describe(action, answered, WorkflowApiTimeoutException.FindIn(exception));
	}

	/// <summary>Builds the message for a call that did not succeed.</summary>
	/// <param name="action">What was being attempted, completing the sentence "Could not ...".</param>
	/// <param name="response">The response, or <see langword="null"/> when the call threw.</param>
	/// <returns>The message, naming the status code when the API answered and saying it was not reached when it did not.</returns>
	public static string DescribeFailure(string action, IApiResponse? response)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(action);

		return Describe(action, response?.StatusCode, WorkflowApiTimeoutException.FindIn(response?.Error));
	}

	/// <summary>Builds the message for a call the API refused, with the reason it gave.</summary>
	/// <param name="action">What was being attempted, completing the sentence "Could not ...".</param>
	/// <param name="response">The response, or <see langword="null"/> when the call threw.</param>
	/// <returns>The message of <see cref="DescribeFailure"/>, followed by the problem detail when the response has one.</returns>
	public static string DescribeRefusal(string action, IApiResponse? response)
	{
		string failure = DescribeFailure(action, response);

		return ReadProblemDetail(response) is { Length: > 0 } detail ? $"{failure} {detail}" : failure;
	}

	/// <summary>Reads the <c>problems</c> member of a problem response, which lists what is wrong with a document.</summary>
	/// <param name="response">The response, or <see langword="null"/> when the call threw.</param>
	/// <returns>The texts of the member; empty when the response has none.</returns>
	public static IReadOnlyList<string> ReadProblems(IApiResponse? response)
	{
		if (response?.Error is not ApiException { Content: { Length: > 0 } content })
		{
			return [];
		}

		try
		{
			using JsonDocument problem = JsonDocument.Parse(content);

			return problem.RootElement.ValueKind == JsonValueKind.Object
				&& problem.RootElement.TryGetProperty("problems", out JsonElement problems)
				&& problems.ValueKind == JsonValueKind.Array
					? [.. problems.EnumerateArray().Where(static item => item.ValueKind == JsonValueKind.String).Select(static item => item.GetString()!)]
					: [];
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException)
		{
			return [];
		}
	}

	// The detail member of a problem response; a body that is none says nothing. The client reads a response typed as a
	// problem into ValidationApiException and leaves any other body as text.
	private static string? ReadProblemDetail(IApiResponse? response) => response?.Error switch
	{
		ValidationApiException { Content.Detail: { Length: > 0 } detail } => detail,
		ApiException { Content: { Length: > 0 } content } => ParseProblemDetail(content),
		_ => null,
	};

	private static string? ParseProblemDetail(string content)
	{
		try
		{
			using JsonDocument problem = JsonDocument.Parse(content);

			return problem.RootElement.ValueKind == JsonValueKind.Object
				&& problem.RootElement.TryGetProperty("detail", out JsonElement detail)
				&& detail.ValueKind == JsonValueKind.String
					? detail.GetString()
					: null;
		}
		catch (JsonException)
		{
			return null;
		}
	}

	/// <summary>Gets the state a screen is in when it could not read what it shows.</summary>
	/// <param name="status">The status the API answered with, or <see langword="null"/> when it did not answer.</param>
	/// <returns>
	/// A sign-in, access or feature state for the statuses that mean one, and <see cref="ViewStateKind.Error"/> for
	/// every other, whose message says what happened.
	/// </returns>
	public static ViewStateKind StateOf(HttpStatusCode? status) => status switch
	{
		HttpStatusCode.Unauthorized => ViewStateKind.SignInRequired,
		HttpStatusCode.Forbidden => ViewStateKind.Forbidden,
		HttpStatusCode.NotImplemented => ViewStateKind.FeatureOff,
		_ => ViewStateKind.Error,
	};

	// The one place where a failure becomes the text of a screen. A timeout of the client says how long it waited; an API that
	// could not be reached at all keeps the old words.
	private static string Describe(string action, HttpStatusCode? answered, WorkflowApiTimeoutException? timedOut)
		=> answered is { } status
			? $"Could not {action} ({(int)status})."
			: timedOut is not null
				? $"Could not {action}: the workflow API did not answer within {timedOut.WaitedFor}. Try again."
				: $"Could not {action}: the workflow API could not be reached.";
}
