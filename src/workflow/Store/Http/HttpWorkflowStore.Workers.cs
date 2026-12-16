// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

internal sealed partial class HttpWorkflowStore
{
	#region IWorkflowWorkerRegistry

	/// <inheritdoc/>
	/// <remarks>
	/// Dropped without an error when the server answers <c>404</c>, as one that predates the route does, or <c>501</c>, as
	/// one whose store lacks the facet does. A <c>404</c> that says the hub was deleted throws
	/// <see cref="HubNotFoundException"/> instead.
	/// </remarks>
	public async Task RegisterWorkerAsync(WorkflowWorkerRegistration registration, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(registration);
		if (WorkflowWorkerRegistryLimits.Validate(registration) is { } problem)
		{
			throw new ArgumentException(problem, nameof(registration));
		}

		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_REGISTER_WORKER,
			ct => client.RegisterWorkerAsync(HubName, registration, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode
			&& (response.StatusCode is not (HttpStatusCode.NotFound or HttpStatusCode.NotImplemented) || IsDeletedHub(response)))
		{
			throw TranslateFailure(response);
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <see langword="false"/> when the server answers <c>404</c> or <c>501</c>, so that a server upgraded while the
	/// worker runs is registered with at the next heartbeat.
	/// </remarks>
	public async Task<bool> HeartbeatWorkerAsync(string workerId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(workerId);

		ApiResponse<WorkerHeartbeatResponse> response = await ExecuteAsync(
			StoreMetrics.OPERATION_HEARTBEAT_WORKER,
			ct => client.HeartbeatWorkerAsync(HubName, new WorkerIdRequest { WorkerId = workerId }, ct),
			cancellationToken).ConfigureAwait(false);

		return response.StatusCode switch
		{
			HttpStatusCode.NotFound or HttpStatusCode.NotImplemented => false,
			_ when response.IsSuccessStatusCode => response.Content?.Known ?? false,
			_ => throw TranslateFailure(response),
		};
	}

	/// <inheritdoc/>
	/// <remarks>Does nothing when the server answers <c>404</c> or <c>501</c>.</remarks>
	public async Task RemoveWorkerAsync(string workerId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(workerId);

		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_REMOVE_WORKER,
			ct => client.RemoveWorkerAsync(HubName, new WorkerIdRequest { WorkerId = workerId }, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode && response.StatusCode is not (HttpStatusCode.NotFound or HttpStatusCode.NotImplemented))
		{
			throw TranslateFailure(response);
		}
	}

	/// <inheritdoc/>
	/// <remarks><see langword="null"/> when the server answers <c>404</c> or <c>501</c>.</remarks>
	public async Task<IReadOnlyList<WorkflowWorkerInfo>?> ListWorkersAsync(CancellationToken cancellationToken = default)
	{
		ApiResponse<IReadOnlyList<WorkflowWorkerInfo>> response = await ExecuteAsync(
			StoreMetrics.OPERATION_LIST_WORKERS,
			ct => client.ListWorkersAsync(HubName, ct),
			cancellationToken).ConfigureAwait(false);

		return response.StatusCode switch
		{
			HttpStatusCode.NotFound or HttpStatusCode.NotImplemented => null,
			_ when response.IsSuccessStatusCode => response.Content ?? [],
			_ => throw TranslateFailure(response),
		};
	}

	#endregion
}
