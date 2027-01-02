// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <content>Reads of the published state, and the copies it is kept and returned as.</content>
internal sealed partial class InMemoryWorkflowStore
{
	/// <summary>The most executions of one instance a read returns, the newest ones.</summary>
	private const int MAX_EXECUTIONS = 1000;

	/// <inheritdoc />
	public async Task<WorkflowSnapshot?> GetWorkflowStateAsync(string instanceId, string? executionId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		return await ExecuteAsync((hub, _) =>
		{
			InMemoryInstance? instance = hub.Instances.GetValueOrDefault(instanceId);
			string? id = executionId ?? instance?.CurrentExecutionId;

			return id is not null && hub.FindExecution(instanceId, id) is { } execution
				? ToSnapshot(execution, instance)
				: null;
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<IReadOnlyList<WorkflowSnapshot>> GetAllExecutionStatesAsync(string instanceId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		return await ExecuteAsync<IReadOnlyList<WorkflowSnapshot>>((hub, _) =>
		{
			InMemoryInstance? instance = hub.Instances.GetValueOrDefault(instanceId);

			return hub.Executions.TryGetValue(instanceId, out Dictionary<string, InMemoryExecution>? executions)
				? [.. executions.Values
					.OrderByDescending(execution => execution.CreatedAt)
					.ThenByDescending(execution => execution.ExecutionId, StringComparer.Ordinal)
					.Take(MAX_EXECUTIONS)
					.Select(execution => ToSnapshot(execution, instance))]
				: [];
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<IReadOnlyList<WorkflowHistoryEnvelope>> GetHistoryEventsAsync(string instanceId, string executionId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(executionId);

		return await ExecuteAsync<IReadOnlyList<WorkflowHistoryEnvelope>>((hub, _) =>
			hub.FindExecution(instanceId, executionId) is not null && hub.History.TryGetValue((instanceId, executionId), out SortedList<long, string>? history)
				? [.. history.Select(entry => new WorkflowHistoryEnvelope { SequenceNumber = entry.Key, Payload = entry.Value })]
				: [], cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Builds the snapshot of an execution. The parent carries no name or version, as neither is kept.</summary>
	private static WorkflowSnapshot ToSnapshot(InMemoryExecution execution, InMemoryInstance? instance) => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = execution.InstanceId, ExecutionId = execution.ExecutionId },
		Name = execution.Name,
		Version = execution.Version,
		Status = execution.Status,
		Input = execution.Input,
		Output = execution.Output,
		CustomStatus = execution.CustomStatus,
		PendingEvents = execution.PendingEvents is null ? null : [.. execution.PendingEvents],
		FailureDetails = CopyFailure(execution.FailureDetails),
		Tags = CopyTags(execution.Tags),
		IsHidden = instance?.IsHidden ?? false,
		FairnessKey = instance?.FairnessKey,
		Parent = ToParent(execution),
		CreatedTime = execution.CreatedAt,
		LastUpdatedTime = execution.LastUpdatedAt,
		CompletedTime = execution.CompletedTime,
		ScheduledStartTime = execution.ScheduledStartTime,
		Generation = execution.Generation,
		Size = execution.Size,
		CompressedSize = execution.CompressedSize,
	};

	/// <summary>Builds the snapshot a query returns: the summary of an execution, without its payloads.</summary>
	private static WorkflowSnapshot ToSummary(InMemoryExecution execution) => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = execution.InstanceId, ExecutionId = execution.ExecutionId },
		Name = execution.Name,
		Version = execution.Version,
		Status = execution.Status,
		CustomStatus = execution.CustomStatus,
		Tags = CopyTags(execution.Tags),
		IsHidden = execution.IsHidden,
		Parent = ToParent(execution),
		CreatedTime = execution.CreatedAt,
		LastUpdatedTime = execution.LastUpdatedAt,
		CompletedTime = execution.CompletedTime,
		ScheduledStartTime = execution.ScheduledStartTime,
	};

	private static ParentWorkflowInfo? ToParent(InMemoryExecution execution)
		=> execution.ParentInstanceId is null
			? null
			: new ParentWorkflowInfo
			{
				Instance = new WorkflowInstanceId { InstanceId = execution.ParentInstanceId, ExecutionId = execution.ParentExecutionId },
				TaskScheduleId = execution.ParentTaskScheduleId ?? 0,
			};

	private static Dictionary<string, string> CopyTags(IReadOnlyDictionary<string, string>? tags)
		=> tags is null ? [] : new Dictionary<string, string>(tags);

	private static FailureDetails? CopyFailure(FailureDetails? failure)
		=> failure is null
			? null
			: new FailureDetails(
				failure.ErrorType,
				failure.ErrorMessage,
				failure.StackTrace,
				CopyFailure(failure.InnerFailure),
				failure.IsNonRetriable,
				failure.Properties is null ? null : new Dictionary<string, string>(failure.Properties),
				failure.Category);
}
