// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowStoreBindingTests
{
	private sealed class CapturingLogger : Microsoft.Extensions.Logging.ILogger
	{
		public List<string> Entries { get; } = [];

		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

		public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

		public void Log<TState>(
			Microsoft.Extensions.Logging.LogLevel logLevel,
			Microsoft.Extensions.Logging.EventId eventId,
			TState state,
			Exception? exception,
			Func<TState, Exception?, string> formatter)
		{
			ArgumentNullException.ThrowIfNull(formatter);
			lock (Entries)
			{
				Entries.Add($"[{logLevel}] {formatter(state, exception)} {exception}");
			}
		}
	}

	private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => now;
	}

	private sealed class FakeStore : IWorkflowStore
	{
		Task<WorkflowCountResult> IWorkflowStateStore.CountAsync(WorkflowQuery query, CancellationToken cancellationToken)
			=> Task.FromResult(new WorkflowCountResult { CountsByStatus = new Dictionary<WorkflowStatus, long>() });

		public WorkflowClaim? WorkflowClaim { get; set; }

		public StepClaim? StepClaim { get; set; }

		public IReadOnlyList<WorkflowHistoryEnvelope> History { get; set; } = [];

		public DateTime RenewedUntil { get; set; }

		public List<WorkflowStoreCheckpoint> Checkpoints { get; } = [];

		public List<StepCompletion> Completions { get; } = [];

		public string HubName => "test-hub";

		/// <summary>Gets the pools this fake has been asked to claim from, in order.</summary>
		/// <remarks>
		/// Recorded rather than ignored. Entity and workflow work are queued separately, so a binding that asked
		/// for the wrong pool would claim work it cannot run — and a fake that discarded the argument would let
		/// that ship green.
		/// </remarks>
		public List<WorkflowWorkItemKind> ClaimedKinds { get; } = [];

		public Task<WorkflowClaim?> TryClaimWorkflowAsync(WorkflowWorkItemKind kind, TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
		{
			ClaimedKinds.Add(kind);
			return Task.FromResult(WorkflowClaim);
		}

		public Task<StepClaim?> TryClaimStepAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
			=> Task.FromResult(StepClaim);

		public Task<IReadOnlyList<WorkflowHistoryEnvelope>> GetHistoryEventsAsync(string instanceId, string executionId, CancellationToken cancellationToken = default)
			=> Task.FromResult(History);

		/// <summary>Completes once the first checkpoint arrives, so a pump-driven test has a deterministic wait.</summary>
		public TaskCompletionSource Checkpointed { get; } = new();

		public Task CheckpointWorkflowAsync(WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken = default)
		{
			Checkpoints.Add(checkpoint);
			Checkpointed.TrySetResult();

			// One claim only: the pump would otherwise re-dispatch the same batch forever.
			WorkflowClaim = null;
			return Task.CompletedTask;
		}

		public Task CompleteStepAsync(StepCompletion completion, CancellationToken cancellationToken = default)
		{
			Completions.Add(completion);
			return Task.CompletedTask;
		}

		public Task<DateTime> RenewWorkflowLockAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default)
			=> Task.FromResult(RenewedUntil);

		public Task<DateTime> RenewStepLockAsync(string messageId, string lockToken, CancellationToken cancellationToken = default)
			=> Task.FromResult(RenewedUntil);

		/// <summary>Gets the instance id, lock token and delay the last delay-aware workflow abandon call was given.</summary>
		public (string InstanceId, string LockToken, TimeSpan RetryDelay)? LastWorkflowAbandonWithDelay { get; private set; }

		/// <summary>Gets the message id, lock token and delay the last delay-aware step abandon call was given.</summary>
		public (string MessageId, string LockToken, TimeSpan RetryDelay)? LastStepAbandonWithDelay { get; private set; }

		public Task AbandonWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => Task.CompletedTask;

		public Task AbandonWorkflowAsync(string instanceId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken = default)
		{
			LastWorkflowAbandonWithDelay = (instanceId, lockToken, retryDelay);
			return Task.CompletedTask;
		}

		public Task ReleaseWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => Task.CompletedTask;

		public Task AbandonStepAsync(string messageId, string lockToken, CancellationToken cancellationToken = default) => Task.CompletedTask;

		public Task AbandonStepAsync(string messageId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken = default)
		{
			LastStepAbandonWithDelay = (messageId, lockToken, retryDelay);
			return Task.CompletedTask;
		}

		public Task CreateWorkflowAsync(CreateWorkflowRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task SendMessagesAsync(IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		/// <summary>Gets or sets what the store holds as published for the claimed execution.</summary>
		public WorkflowSnapshot? State { get; set; }

		/// <summary>Gets or sets the failure reading that state raises, or <see langword="null"/> to answer.</summary>
		public Exception? StateFailure { get; set; }

		public Task<WorkflowSnapshot?> GetWorkflowStateAsync(string instanceId, string? executionId, CancellationToken cancellationToken = default)
			=> StateFailure is null ? Task.FromResult(State) : Task.FromException<WorkflowSnapshot?>(StateFailure);

		public Task<IReadOnlyList<WorkflowSnapshot>> GetAllExecutionStatesAsync(string instanceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowQueryResult> QueryAsync(WorkflowQuery query, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowPurgeResult> PurgeInstancesAsync(WorkflowPurgeFilter filter, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task CreateIfNotExistsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task DeleteAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task StartAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task StopAsync(bool isForced, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
