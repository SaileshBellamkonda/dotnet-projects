// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowClientTests
{
	/// <summary>A clock that never advances — only safe where nothing waits on a deadline.</summary>
	private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => now;
	}

	/// <summary>A store that records what the client asked of it and serves scripted state reads.</summary>
	private sealed class FakeStore : IWorkflowStore
	{
		Task<WorkflowCountResult> IWorkflowStateStore.CountAsync(WorkflowQuery query, CancellationToken cancellationToken)
			=> Task.FromResult(new WorkflowCountResult { CountsByStatus = new Dictionary<WorkflowStatus, long>() });

		public List<CreateWorkflowRequest> Created { get; } = [];

		public List<IReadOnlyList<WorkflowOutboundMessage>> Sent { get; } = [];

		public List<WorkflowPurgeFilter> PurgeFilters { get; } = [];

		/// <summary>The execution id supplied on each state read, in order — <see langword="null"/> once the client stops pinning one.</summary>
		public List<string?> StateReads { get; } = [];

		public Queue<WorkflowSnapshot?> States { get; } = new();

		/// <summary>The history returned for any execution.</summary>
		public IReadOnlyList<WorkflowHistoryEnvelope> History { get; set; } = [];

		public bool CanReviveForRerun { get; init; } = true;

		public string HubName => "test-hub";

		public Task CreateWorkflowAsync(CreateWorkflowRequest request, CancellationToken cancellationToken = default)
		{
			Created.Add(request);
			return Task.CompletedTask;
		}

		public Task SendMessagesAsync(IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken = default)
		{
			Sent.Add(messages);
			return Task.CompletedTask;
		}

		public Task<WorkflowSnapshot?> GetWorkflowStateAsync(string instanceId, string? executionId, CancellationToken cancellationToken = default)
		{
			StateReads.Add(executionId);
			return Task.FromResult(States.Count > 0 ? States.Dequeue() : null);
		}

		public Task<WorkflowPurgeResult> PurgeInstancesAsync(WorkflowPurgeFilter filter, CancellationToken cancellationToken = default)
		{
			PurgeFilters.Add(filter);
			return Task.FromResult(new WorkflowPurgeResult(7));
		}

		public Task CheckpointWorkflowAsync(WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task CompleteStepAsync(StepCompletion completion, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyList<WorkflowSnapshot>> GetAllExecutionStatesAsync(string instanceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyList<WorkflowHistoryEnvelope>> GetHistoryEventsAsync(string instanceId, string executionId, CancellationToken cancellationToken = default) => Task.FromResult(History);

		public Task<WorkflowQueryResult> QueryAsync(WorkflowQuery query, CancellationToken cancellationToken = default) => throw new NotSupportedException();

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
