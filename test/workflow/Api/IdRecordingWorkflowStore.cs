// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api;

/// <summary>
/// A store that answers every state, history and entity read and records the exact id it was asked for.
/// </summary>
/// <remarks>
/// For the tests of what an id or an entity key turns into between the client and the store. Reads are the only
/// calls it records; it is not thread-safe, because those tests send one request at a time.
/// </remarks>
internal sealed class IdRecordingWorkflowStore : FakeWorkflowStore, IWorkflowStateStore, IWorkflowEntityStore, IWorkflowInsightsStore
{
	private readonly List<(string Kind, string Id)> _calls = [];

	/// <summary>Gets what the store was asked for since the last <see cref="Reset"/>: the kind of read and the id.</summary>
	public IReadOnlyList<(string Kind, string Id)> Calls => _calls;

	/// <summary>Forgets what was recorded.</summary>
	public void Reset() => _calls.Clear();

	/// <inheritdoc/>
	Task<WorkflowSnapshot?> IWorkflowStateStore.GetWorkflowStateAsync(string instanceId, string? executionId, CancellationToken cancellationToken)
	{
		_calls.Add(("state", instanceId));
		return Task.FromResult<WorkflowSnapshot?>(new WorkflowSnapshot
		{
			Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = "e1" },
			Name = "Sample",
			Status = WorkflowStatus.Running,
			CreatedTime = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
			LastUpdatedTime = new DateTime(2026, 1, 2, 3, 4, 6, DateTimeKind.Utc),
		});
	}

	/// <inheritdoc/>
	Task<IReadOnlyList<WorkflowSnapshot>> IWorkflowStateStore.GetAllExecutionStatesAsync(string instanceId, CancellationToken cancellationToken)
	{
		_calls.Add(("executions", instanceId));
		return Task.FromResult<IReadOnlyList<WorkflowSnapshot>>([]);
	}

	/// <inheritdoc/>
	Task<IReadOnlyList<WorkflowHistoryEnvelope>> IWorkflowStateStore.GetHistoryEventsAsync(string instanceId, string executionId, CancellationToken cancellationToken)
	{
		_calls.Add(("history", instanceId));
		return Task.FromResult<IReadOnlyList<WorkflowHistoryEnvelope>>([]);
	}

	/// <inheritdoc/>
	Task<IReadOnlyList<WorkflowHistoryEnvelope>> IWorkflowInsightsStore.GetHistoryPageAsync(
		string instanceId,
		string executionId,
		long? afterSequence,
		int? pageSize,
		CancellationToken cancellationToken)
	{
		_calls.Add(("history", instanceId));
		return Task.FromResult<IReadOnlyList<WorkflowHistoryEnvelope>>([]);
	}

	/// <inheritdoc/>
	Task<WorkflowEntityMetadata?> IWorkflowEntityStore.GetEntityAsync(string instanceId, bool includeState, CancellationToken cancellationToken)
	{
		_calls.Add(("entity", instanceId));
		return Task.FromResult<WorkflowEntityMetadata?>(new WorkflowEntityMetadata { InstanceId = instanceId, LastModifiedTime = DateTime.UtcNow });
	}
}
