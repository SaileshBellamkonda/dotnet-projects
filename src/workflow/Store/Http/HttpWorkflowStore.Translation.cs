// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

internal sealed partial class HttpWorkflowStore
{
	#region Transport and translation

	/// <summary>
	/// Ensures a claim's requested wait cannot outlast the client's own transport timeout; see
	/// <see cref="HttpWorkflowStoreOptions.HttpClientTimeout"/>.
	/// </summary>
	/// <param name="receiveTimeout">The caller's requested wait.</param>
	private void GuardReceiveTimeout(TimeSpan receiveTimeout)
	{
		if (receiveTimeout >= httpClientTimeout)
		{
			throw new ArgumentOutOfRangeException(
				nameof(receiveTimeout),
				receiveTimeout,
				$"The requested receive timeout ({receiveTimeout}) must be shorter than {nameof(HttpWorkflowStoreOptions)}.{nameof(HttpWorkflowStoreOptions.HttpClientTimeout)} " +
				$"({httpClientTimeout}), or a legitimate empty-queue wait is aborted by the transport before the server would have answered.");
		}
	}

	/// <summary>
	/// Runs one Refit call, translating a transport-level failure (as opposed to a non-success HTTP status, which
	/// <see cref="ApiResponse{T}"/> already represents without throwing) into <see cref="TransientWorkflowStoreException"/>.
	/// </summary>
	/// <typeparam name="T">The response payload type.</typeparam>
	/// <param name="operation">One of <see cref="StoreMetrics"/>'s <c>OPERATION_*</c> values.</param>
	/// <param name="call">The Refit call to run.</param>
	/// <param name="cancellationToken">The caller's own cancellation token, so a genuine caller-requested cancellation is never mistaken for a transport timeout.</param>
	private async Task<ApiResponse<T>> ExecuteAsync<T>(string operation, Func<CancellationToken, Task<ApiResponse<T>>> call, CancellationToken cancellationToken)
	{
		long start = Stopwatch.GetTimestamp();
		try
		{
			ApiResponse<T> response = await call(cancellationToken).ConfigureAwait(false);
			_metrics.RecordRequest(operation, StoreMetrics.OUTCOME_SUCCESS, start);
			return response;
		}
		catch (HttpRequestException ex)
		{
			_metrics.RecordRequest(operation, StoreMetrics.OUTCOME_TRANSPORT_ERROR, start);
			throw new TransientWorkflowStoreException(ex.Message, ex.HttpRequestError.ToString(), ex);
		}
		catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
		{
			_metrics.RecordRequest(operation, StoreMetrics.OUTCOME_TRANSPORT_ERROR, start);

			// The transport's own HttpClient.Timeout fired rather than the caller's token - always transient.
			throw new TransientWorkflowStoreException("The request to the store plane timed out.", providerErrorCode: null, ex);
		}
	}

	/// <summary>Translates a non-success response into the generic failure family: <c>404</c> → hub not found, <c>5xx</c> → transient, anything else → the base exception.</summary>
	/// <param name="response">The failed response.</param>
	/// <returns>The translated exception.</returns>
	private static WorkflowStoreException TranslateFailure<T>(ApiResponse<T> response)
	{
		string message = DescribeFailure(response);

		return response.StatusCode switch
		{
			HttpStatusCode.NotFound => new HubNotFoundException(message, response.StatusCode.ToString()),
			>= HttpStatusCode.InternalServerError => new TransientWorkflowStoreException(message, response.StatusCode.ToString()),
			_ => new WorkflowStoreException(message, response.StatusCode.ToString()),
		};
	}

	/// <summary>Like <see cref="TranslateFailure{T}"/>, but a <c>409</c> means the claim's lease was lost.</summary>
	/// <param name="response">The failed response.</param>
	/// <returns>The translated exception.</returns>
	private static WorkflowStoreException TranslateLeaseFailure<T>(ApiResponse<T> response)
		=> response.StatusCode == HttpStatusCode.Conflict
			? new LeaseLostException(DescribeFailure(response), response.StatusCode.ToString())
			: TranslateFailure(response);

	/// <summary>
	/// Like <see cref="TranslateFailure{T}"/>, but for a route a server need not have: a <c>404</c> or <c>501</c> means
	/// this server cannot serve approvals for the hub.
	/// </summary>
	/// <param name="response">The failed response.</param>
	/// <returns>The translated exception.</returns>
	/// <remarks>
	/// A configuration failure rather than <see cref="HubNotFoundException"/>: the engine retries it without counting it
	/// against the workflow, which has done nothing wrong and carries on once the server is upgraded.
	/// </remarks>
	private static WorkflowStoreException TranslateApprovalFailure<T>(ApiResponse<T> response)
		=> response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.NotImplemented
			? new WorkflowStoreConfigurationException(
				$"The store plane cannot serve approvals for this task hub: the hub is unknown, the server predates approvals, or its store does not implement them. {DescribeFailure(response)}",
				response.StatusCode.ToString())
			: TranslateFailure(response);

	/// <summary>Like <see cref="TranslateApprovalFailure{T}"/>, for the route that takes a request to run again.</summary>
	/// <param name="response">The failed response.</param>
	/// <returns>The translated exception.</returns>
	private static WorkflowStoreException TranslateRerunFailure<T>(ApiResponse<T> response)
		=> response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.NotImplemented && !IsDeletedHub(response)
			? new WorkflowStoreConfigurationException(
				$"The store plane cannot deliver a request to run again for this task hub: the hub is unknown, the server predates running again, or its store cannot revive a finished instance. Nothing was sent. {DescribeFailure(response)}",
				response.StatusCode.ToString())
			: TranslateFailure(response);

	/// <summary>Like <see cref="TranslateApprovalFailure{T}"/>, for the routes that take step limits, where a <c>409</c> still means a lost lease.</summary>
	/// <param name="response">The failed response.</param>
	/// <returns>The translated exception.</returns>
	private static WorkflowStoreException TranslateLimitFailure<T>(ApiResponse<T> response)
		=> response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.NotImplemented && !IsDeletedHub(response)
			? new WorkflowStoreConfigurationException(
				$"The store plane cannot enforce step limits, priority or fairness keys for this task hub: the hub is unknown, the server predates step limits, or its store does not support what was sent. Nothing was written. {DescribeFailure(response)}",
				response.StatusCode.ToString())
			: TranslateLeaseFailure(response);

	/// <summary>Translates a failed connector read, whose caller gives up on a configuration failure and tries again on any other.</summary>
	/// <param name="response">The failed response.</param>
	/// <returns>The translated exception.</returns>
	/// <remarks>
	/// Access refused, a server without the routes and a store without connectors are final. A deleted hub is told as for
	/// every member, and everything else is transient, a <c>400</c> included.
	/// </remarks>
	private static WorkflowStoreException TranslateConnectorFailure<T>(ApiResponse<T> response)
		=> response.StatusCode switch
		{
			HttpStatusCode.NotFound when IsDeletedHub(response) => TranslateFailure(response),
			HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.NotImplemented
				=> new WorkflowStoreConfigurationException(
					$"The store plane does not serve the connectors of this task hub to this worker: access is refused, the hub is unknown, the server predates connectors, or its store does not implement them. {DescribeFailure(response)}",
					response.StatusCode.ToString()),
			_ => new TransientWorkflowStoreException(DescribeFailure(response), response.StatusCode?.ToString()),
		};

	/// <summary>Like <see cref="TranslateFailure{T}"/>, but a <c>409</c> means an instance with that id already exists and a <c>400</c> means the dedupe statuses were invalid.</summary>
	/// <param name="response">The failed response.</param>
	/// <returns>The translated exception.</returns>
	private static WorkflowStoreException TranslateCreateFailure<T>(ApiResponse<T> response)
		=> response.StatusCode switch
		{
			HttpStatusCode.Conflict => new WorkflowInstanceAlreadyExistsException(DescribeFailure(response), response.StatusCode.ToString()),
			HttpStatusCode.BadRequest => new InvalidDedupeStatusException(DescribeFailure(response), response.StatusCode.ToString()),
			_ => TranslateFailure(response),
		};

	/// <summary>Like <see cref="TranslateFailure{T}"/>, but a <c>400</c> of the token-mismatch problem type means the continuation token belongs to the other sort order.</summary>
	/// <param name="response">The failed response.</param>
	/// <returns>The translated exception.</returns>
	private static WorkflowStoreException TranslateQueryFailure<T>(ApiResponse<T> response)
		=> response.StatusCode == HttpStatusCode.BadRequest && HasProblemType(response, CONTINUATION_TOKEN_MISMATCH_PROBLEM_TYPE)
			? new ContinuationTokenMismatchException(DescribeFailure(response), response.StatusCode.ToString())
			: TranslateFailure(response);

	/// <summary>Determines whether a failed response says the task hub was deleted, rather than that the server has no such route.</summary>
	/// <param name="response">The failed response.</param>
	/// <returns><see langword="true"/> for a <c>404</c> of the hub-not-found problem type.</returns>
	private static bool IsDeletedHub<T>(ApiResponse<T> response)
		=> response.StatusCode == HttpStatusCode.NotFound && HasProblemType(response, HUB_NOT_FOUND_PROBLEM_TYPE);

	/// <summary>Determines whether a failed response carries problem details of one particular type.</summary>
	/// <param name="response">The failed response.</param>
	/// <param name="problemType">The problem type to look for.</param>
	/// <returns><see langword="true"/> when the body is a JSON object whose <c>type</c> is <paramref name="problemType"/>.</returns>
	private static bool HasProblemType<T>(ApiResponse<T> response, string problemType)
	{
		if (!response.HasResponseError(out ApiException? apiException) || apiException?.Content is not { Length: > 0 } content)
		{
			return false;
		}

		try
		{
			using JsonDocument problem = JsonDocument.Parse(content);
			return problem.RootElement.ValueKind == JsonValueKind.Object
				&& problem.RootElement.TryGetProperty("type", out JsonElement type)
				&& type.ValueKind == JsonValueKind.String
				&& type.ValueEquals(problemType);
		}
		catch (JsonException)
		{
			// A body that is not the store plane's, such as a proxy's error page.
			return false;
		}
	}

	/// <summary>Builds a diagnostic message from a failed response's problem-details body, falling back to the bare status code.</summary>
	/// <param name="response">The failed response.</param>
	/// <returns>The message.</returns>
	private static string DescribeFailure<T>(ApiResponse<T> response)
	{
		if (response.HasResponseError(out ApiException? apiException))
		{
			return apiException?.Content is { Length: > 0 } content
				? content
				: $"The store plane returned {(int?)response.StatusCode} {response.StatusCode}.";
		}
		return response.Error?.Message
			?? "The request to the store plane failed, but no further error details were captured.";
	}
	#endregion
}
