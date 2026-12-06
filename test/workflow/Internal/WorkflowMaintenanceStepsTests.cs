// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Behavior coverage for <see cref="WorkflowMaintenanceSteps"/>.
/// </summary>
public sealed class WorkflowMaintenanceStepsTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeWorkflowsV1Async_SendsOnlyTerminalStatuses()
	{
		// Suspended is not terminal -- an operator can resume it at any time, so purging it would destroy history
		// a later turn still replays from. The filter this step sends must never include it.
		FakeStore store = new();
		WorkflowMaintenanceSteps steps = new(new WorkflowClient(store), meterFactory: null);

		DateTime threshold = DateTime.UtcNow;
		_ = await steps.PurgeWorkflowsV1Async(threshold, 100).ConfigureAwait(true);

		WorkflowPurgeFilter filter = Assert.Single(store.PurgeFilters);
		Assert.Equal(threshold, filter.CompletedTimeTo);
		Assert.DoesNotContain(WorkflowStatus.Suspended, filter.RuntimeStatus);
		Assert.DoesNotContain(WorkflowStatus.Running, filter.RuntimeStatus);
		Assert.DoesNotContain(WorkflowStatus.Pending, filter.RuntimeStatus);
		Assert.Equal(
			[WorkflowStatus.Completed, WorkflowStatus.ContinuedAsNew, WorkflowStatus.Failed, WorkflowStatus.Canceled, WorkflowStatus.Terminated],
			filter.RuntimeStatus);
	}

	/// <summary>A store that records the purge filter it was asked to apply.</summary>
	private sealed class FakeStore : IWorkflowStore
	{
		public List<WorkflowPurgeFilter> PurgeFilters { get; } = [];

		public string HubName => "test-hub";

		public Task<WorkflowPurgeResult> PurgeInstancesAsync(WorkflowPurgeFilter filter, CancellationToken cancellationToken = default)
		{
			PurgeFilters.Add(filter);
			return Task.FromResult(new WorkflowPurgeResult(3));
		}

		public Task CreateWorkflowAsync(CreateWorkflowRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task SendMessagesAsync(IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowSnapshot?> GetWorkflowStateAsync(string instanceId, string? executionId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task CheckpointWorkflowAsync(WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task CompleteStepAsync(StepCompletion completion, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyList<WorkflowSnapshot>> GetAllExecutionStatesAsync(string instanceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyList<WorkflowHistoryEnvelope>> GetHistoryEventsAsync(string instanceId, string executionId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowQueryResult> QueryAsync(WorkflowQuery query, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		Task<WorkflowCountResult> IWorkflowStateStore.CountAsync(WorkflowQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();

		public Task<WorkflowClaim?> TryClaimWorkflowAsync(WorkflowWorkItemKind kind, TimeSpan receiveTimeout, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<DateTime> RenewWorkflowLockAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task AbandonWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task ReleaseWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<StepClaim?> TryClaimStepAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<DateTime> RenewStepLockAsync(string messageId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task AbandonStepAsync(string messageId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task CreateIfNotExistsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task DeleteAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task StartAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task StopAsync(bool isForced, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
