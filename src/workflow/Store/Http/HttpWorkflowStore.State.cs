// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

internal sealed partial class HttpWorkflowStore
{
	#region IWorkflowStateStore

	/// <inheritdoc/>
	/// <remarks>
	/// A <c>404</c> here means "no such instance or execution," per this member's own contract — never translated
	/// into <see cref="HubNotFoundException"/>. The store-plane route answers an identical bare <c>404</c> for an
	/// unknown hub, which this single-hub-bound client cannot distinguish from "not found" on a read route (the
	/// local providers this interface also describes have the same limitation: a store already bound to one hub
	/// has no way to report "hub not found" from a state read either).
	/// </remarks>
	public async Task<WorkflowSnapshot?> GetWorkflowStateAsync(string instanceId, string? executionId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		ApiResponse<WorkflowSnapshot> response = await ExecuteAsync(
			StoreMetrics.OPERATION_GET_WORKFLOW_STATE,
			ct => client.GetWorkflowStateAsync(HubName, instanceId, executionId, ct),
			cancellationToken).ConfigureAwait(false);

		return response.StatusCode switch
		{
			HttpStatusCode.NotFound => null,
			_ when response.IsSuccessStatusCode => response.Content,
			_ => throw TranslateFailure(response),
		};
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<WorkflowSnapshot>> GetAllExecutionStatesAsync(string instanceId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		ApiResponse<IReadOnlyList<WorkflowSnapshot>> response = await ExecuteAsync(
			StoreMetrics.OPERATION_GET_ALL_EXECUTION_STATES,
			ct => client.GetAllExecutionStatesAsync(HubName, instanceId, ct),
			cancellationToken).ConfigureAwait(false);

		return response.StatusCode switch
		{
			HttpStatusCode.NotFound => [],
			_ when response.IsSuccessStatusCode => response.Content ?? [],
			_ => throw TranslateFailure(response),
		};
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<WorkflowHistoryEnvelope>> GetHistoryEventsAsync(string instanceId, string executionId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(executionId);

		ApiResponse<IReadOnlyList<WorkflowHistoryEnvelope>> response = await ExecuteAsync(
			StoreMetrics.OPERATION_GET_HISTORY_EVENTS,
			ct => client.GetHistoryEventsAsync(HubName, instanceId, executionId, ct),
			cancellationToken).ConfigureAwait(false);

		return response.StatusCode switch
		{
			HttpStatusCode.NotFound => [],
			_ when response.IsSuccessStatusCode => response.Content ?? [],
			_ => throw TranslateFailure(response),
		};
	}

	/// <inheritdoc/>
	/// <exception cref="ContinuationTokenMismatchException">The continuation token was issued for the other sort order (the store plane's <c>400</c> of that problem type).</exception>
	/// <exception cref="WorkflowStoreException">The underlying HTTP call failed.</exception>
	public async Task<WorkflowQueryResult> QueryAsync(WorkflowQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);

		ApiResponse<WorkflowQueryResult> response = await ExecuteAsync(
			StoreMetrics.OPERATION_QUERY,
			ct => client.QueryAsync(HubName, query, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateQueryFailure(response);
		}

		return response.Content!;
	}

	/// <inheritdoc/>
	public async Task<WorkflowCountResult> CountAsync(WorkflowQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);

		ApiResponse<WorkflowCountResult> response = await ExecuteAsync(
			StoreMetrics.OPERATION_COUNT,
			ct => client.CountAsync(HubName, query, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateFailure(response);
		}

		return response.Content!;
	}

	/// <inheritdoc/>
	public async Task<WorkflowPurgeResult> PurgeInstancesAsync(WorkflowPurgeFilter filter, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(filter);

		ApiResponse<WorkflowPurgeResult> response = await ExecuteAsync(
			StoreMetrics.OPERATION_PURGE,
			ct => client.PurgeInstancesAsync(HubName, filter, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateFailure(response);
		}

		return response.Content!;
	}

	#endregion

	#region IWorkflowStepQueueStore

	/// <inheritdoc/>
	/// <remarks>
	/// <see langword="null"/> when the server answers <c>404</c>, as one that predates the route does, or <c>501</c>, as one
	/// whose store lacks the facet does. A read for display has nothing to retry or fail in either case.
	/// </remarks>
	public async Task<IReadOnlyList<WorkflowStepQueueEntry>?> GetStepQueueAsync(string instanceId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		ApiResponse<IReadOnlyList<WorkflowStepQueueEntry>> response = await ExecuteAsync(
			StoreMetrics.OPERATION_GET_STEP_QUEUE,
			ct => client.GetStepQueueAsync(HubName, instanceId, ct),
			cancellationToken).ConfigureAwait(false);

		return response.StatusCode switch
		{
			HttpStatusCode.NotFound or HttpStatusCode.NotImplemented => null,
			_ when response.IsSuccessStatusCode => response.Content ?? [],
			_ => throw TranslateFailure(response),
		};
	}

	#endregion

	#region IWorkflowLogStore

	/// <inheritdoc/>
	/// <remarks>
	/// Dropped without an error when the server answers <c>404</c>, as one that predates the route does, or <c>501</c>, as
	/// one whose store lacks the facet does: logs are kept on a best-effort basis. Appends made in the five minutes after
	/// such an answer are dropped without being sent; the first one after that asks again, so an upgraded server is
	/// picked up without restarting the caller. A <c>404</c> that says the hub was deleted throws
	/// <see cref="HubNotFoundException"/> instead.
	/// </remarks>
	public async Task AppendLogsAsync(WorkflowLogAppendRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		long refusedAt = Volatile.Read(ref _logAppendRefusedAt);
		if (refusedAt != 0 && TimeProvider.GetElapsedTime(refusedAt) < _logAppendPause)
		{
			return;
		}

		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_APPEND_LOGS,
			ct => client.AppendLogsAsync(HubName, request, ct),
			cancellationToken).ConfigureAwait(false);

		if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.NotImplemented && !IsDeletedHub(response))
		{
			Volatile.Write(ref _logAppendRefusedAt, TimeProvider.GetTimestamp());
			return;
		}

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateFailure(response);
		}

		Volatile.Write(ref _logAppendRefusedAt, 0);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <see langword="null"/> when the server answers <c>404</c>, as one that predates the route does, or <c>501</c>, as one
	/// whose store lacks the facet does.
	/// </remarks>
	public async Task<IReadOnlyList<WorkflowLogEntry>?> GetLogsAsync(WorkflowLogQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);

		ApiResponse<IReadOnlyList<WorkflowLogEntry>> response = await ExecuteAsync(
			StoreMetrics.OPERATION_GET_LOGS,
			ct => client.GetLogsAsync(HubName, query, ct),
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
