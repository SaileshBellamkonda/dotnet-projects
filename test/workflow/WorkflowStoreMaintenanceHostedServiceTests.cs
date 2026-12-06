// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Proves <see cref="WorkflowStoreMaintenanceHostedService"/>'s round loop: it runs on every configured interval,
/// purges in bounded batches, tolerates a store that does not implement <see cref="IWorkflowStoreMaintenance"/>,
/// and survives a failed round.
/// </summary>
/// <remarks>
/// Proven with tiny, configurable intervals against the real <see cref="System.TimeProvider"/> and a short,
/// deterministic real-time wait — the same fake-clock-race-avoidance rationale <c>LockRenewalLoopTests</c> and
/// <c>WorkItemPumpTests</c> document for their own timer-driven loops.
/// </remarks>
public sealed class WorkflowStoreMaintenanceHostedServiceTests
{
	private static readonly TimeSpan _assertionTimeout = TimeSpan.FromSeconds(30);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ExecuteAsync_RunsStoreMaintenanceOnEachInterval()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		int callCount = 0;
		TaskCompletionSource sawThreeRounds = new();

		FakeMaintenanceStore store = new(() =>
		{
			if (Interlocked.Increment(ref callCount) >= 3)
			{
				sawThreeRounds.TrySetResult();
			}

			return Task.CompletedTask;
		});

		WorkflowStoreMaintenanceOptions options = new()
		{
			InitialDelay = TimeSpan.Zero,
			Interval = TimeSpan.FromMilliseconds(10),
		};

		using WorkflowStoreMaintenanceHostedService service = new(store, options, TimeProvider.System, NullLogger.Instance);
		await service.StartAsync(ct).ConfigureAwait(true);
		await sawThreeRounds.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await service.StopAsync(ct).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ExecuteAsync_PurgesInBatches_StopsOnceABatchIsPartial()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		const int batchSize = 5;
		int callCount = 0;
		TaskCompletionSource sawThePartialBatch = new();
		WorkflowPurgeFilter? purged = null;

		FakeStore store = new(filter =>
		{
			purged = filter;
			int call = Interlocked.Increment(ref callCount);

			// The first two batches are full (proving the loop keeps going while there is more to purge); the
			// third is partial, which must stop the loop before a fourth call ever happens.
			int deleted = call < 3 ? batchSize : 2;
			if (call == 3)
			{
				sawThePartialBatch.TrySetResult();
			}

			return new WorkflowPurgeResult(deleted);
		});

		WorkflowStoreMaintenanceOptions options = new()
		{
			InitialDelay = TimeSpan.Zero,

			// Long enough that only this test's own single round runs — a second round firing mid-assertion would
			// make the call count nondeterministic.
			Interval = TimeSpan.FromSeconds(30),
			TerminalRetention = TimeSpan.FromDays(1),
			PurgeBatchSize = batchSize,
			MaxPurgeBatchesPerRound = 10,
		};

		using WorkflowStoreMaintenanceHostedService service = new(store, options, TimeProvider.System, NullLogger.Instance);
		await service.StartAsync(ct).ConfigureAwait(true);
		await sawThePartialBatch.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await service.StopAsync(ct).ConfigureAwait(true);

		Assert.Equal(3, callCount);
		Assert.NotNull(purged!.CompletedTimeTo);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ExecuteAsync_StoreWithoutMaintenanceSupport_SkipsItWithoutThrowing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource purgeCalled = new();

		// Deliberately the plain FakeStore, not FakeMaintenanceStore — it does not implement
		// IWorkflowStoreMaintenance at all, exactly like a provider (e.g. the HTTP store) with nothing to run here.
		FakeStore store = new(_ =>
		{
			purgeCalled.TrySetResult();
			return new WorkflowPurgeResult(0);
		});

		WorkflowStoreMaintenanceOptions options = new()
		{
			InitialDelay = TimeSpan.Zero,
			Interval = TimeSpan.FromMilliseconds(10),
			RunStoreMaintenance = true,
			TerminalRetention = TimeSpan.FromDays(1),
		};

		using WorkflowStoreMaintenanceHostedService service = new(store, options, TimeProvider.System, NullLogger.Instance);
		await service.StartAsync(ct).ConfigureAwait(true);

		// If the RunStoreMaintenance branch threw instead of gracefully skipping a store that isn't
		// IWorkflowStoreMaintenance, the round would never reach its purge half and this would never fire.
		await purgeCalled.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);

		await service.StopAsync(ct).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ExecuteAsync_AFailedRound_TheNextRoundStillRuns()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		int callCount = 0;
		TaskCompletionSource secondRoundSucceeded = new();

		FakeMaintenanceStore store = new(() =>
		{
			if (Interlocked.Increment(ref callCount) == 1)
			{
				throw new InvalidOperationException("simulated maintenance failure");
			}

			secondRoundSucceeded.TrySetResult();
			return Task.CompletedTask;
		});

		WorkflowStoreMaintenanceOptions options = new()
		{
			InitialDelay = TimeSpan.Zero,
			Interval = TimeSpan.FromMilliseconds(10),
		};

		using WorkflowStoreMaintenanceHostedService service = new(store, options, TimeProvider.System, NullLogger.Instance);
		await service.StartAsync(ct).ConfigureAwait(true);
		await secondRoundSucceeded.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await service.StopAsync(ct).ConfigureAwait(true);
	}

	/// <summary>A minimal <see cref="IWorkflowStore"/> sufficient to drive the purge half of a round; every other member throws.</summary>
	private class FakeStore(Func<WorkflowPurgeFilter, WorkflowPurgeResult> purge) : IWorkflowStore
	{
		public string HubName => "test-hub";

		public Task<WorkflowPurgeResult> PurgeInstancesAsync(WorkflowPurgeFilter filter, CancellationToken cancellationToken = default)
			=> Task.FromResult(purge(filter));

		public Task CheckpointWorkflowAsync(WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task CompleteStepAsync(StepCompletion completion, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task CreateWorkflowAsync(CreateWorkflowRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowSnapshot?> GetWorkflowStateAsync(string instanceId, string? executionId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyList<WorkflowSnapshot>> GetAllExecutionStatesAsync(string instanceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyList<WorkflowHistoryEnvelope>> GetHistoryEventsAsync(string instanceId, string executionId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowQueryResult> QueryAsync(WorkflowQuery query, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowCountResult> CountAsync(WorkflowQuery query, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowClaim?> TryClaimWorkflowAsync(WorkflowWorkItemKind kind, TimeSpan receiveTimeout, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<DateTime> RenewWorkflowLockAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task AbandonWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task ReleaseWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<StepClaim?> TryClaimStepAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<DateTime> RenewStepLockAsync(string messageId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task AbandonStepAsync(string messageId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task SendMessagesAsync(IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task CreateIfNotExistsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task DeleteAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task StartAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task StopAsync(bool isForced, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	/// <summary>A <see cref="FakeStore"/> that also implements <see cref="IWorkflowStoreMaintenance"/>, for tests exercising that half of a round.</summary>
	private sealed class FakeMaintenanceStore(Func<Task> runMaintenance) : FakeStore(static _ => new WorkflowPurgeResult(0)), IWorkflowStoreMaintenance
	{
		public async Task<bool> RunMaintenanceAsync(CancellationToken cancellationToken = default)
		{
			await runMaintenance().ConfigureAwait(false);
			return true;
		}
	}
}
