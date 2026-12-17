// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

public sealed partial class EngineMetricsTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WorkItem_FetchedAndProcessed_RecordsAClaimedFetch_AndReturnsActiveToZero()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using Meter meter = new("EngineMetricsTests.PumpClaimed", "V1");
		using MeasurementRecorder recorder = new(meter);
		TaskCompletionSource processed = new();
		int fetchCount = 0;

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			(_, _) => Task.FromResult(Interlocked.Increment(ref fetchCount) == 1 ? "item-1" : null),
			_ =>
			{
				processed.TrySetResult();
				return Task.CompletedTask;
			})
		{
			Meter = meter,
		};

		await pump.StartAsync(ct);
		await processed.Task.WaitAsync(_assertionTimeout, ct);
		await pump.StopAsync(forced: false, ct);

		Assert.NotEmpty(recorder.Values("workflow.engine.work_item.fetch.duration", ("workflow.dispatcher", "pump"), ("workflow.outcome", "claimed")));

		// +1 on hand-off, -1 when processing finishes: the sum, not the count, is what an operator reads.
		Assert.Equal(0, recorder.Values("workflow.engine.work_item.active", ("workflow.dispatcher", "pump")).Sum());
		Assert.Equal([1, -1], recorder.Values("workflow.engine.work_item.active", ("workflow.dispatcher", "pump")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WorkItem_IdleFetch_RecordsAnEmptyFetchRatherThanAFailedOne()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using Meter meter = new("EngineMetricsTests.PumpEmpty", "V1");
		using MeasurementRecorder recorder = new(meter);

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			static (_, _) => Task.FromResult<string?>(null),
			static _ => Task.CompletedTask)
		{
			Meter = meter,
		};

		await pump.StartAsync(ct);
		await recorder.WaitForAsync("workflow.engine.work_item.fetch.duration", ct, ("workflow.dispatcher", "pump"), ("workflow.outcome", "empty"));
		await pump.StopAsync(forced: true, ct);

		Assert.Empty(recorder.Values("workflow.engine.work_item.fetch.duration", ("workflow.outcome", "failed")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WorkItem_FetchThrows_RecordsAFailedFetch()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using Meter meter = new("EngineMetricsTests.PumpFetchFailed", "V1");
		using MeasurementRecorder recorder = new(meter);

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			static (_, _) => throw new InvalidOperationException("store unreachable"),
			static _ => Task.CompletedTask)
		{
			Meter = meter,
		};

		await pump.StartAsync(ct);
		await recorder.WaitForAsync("workflow.engine.work_item.fetch.duration", ct, ("workflow.dispatcher", "pump"), ("workflow.outcome", "failed"));
		await pump.StopAsync(forced: true, ct);

		Assert.Empty(recorder.Values("workflow.engine.work_item.fetch.duration", ("workflow.outcome", "empty")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WorkItem_ProcessingThrows_CountsAnAbandonedWorkItem()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using Meter meter = new("EngineMetricsTests.PumpAbandoned", "V1");
		using MeasurementRecorder recorder = new(meter);
		TaskCompletionSource abandoned = new();
		int fetchCount = 0;

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			(_, _) => Task.FromResult(Interlocked.Increment(ref fetchCount) == 1 ? "item-1" : null),
			static _ => throw new InvalidOperationException("processing blew up"))
		{
			Meter = meter,
			AbandonWorkItem = _ =>
			{
				abandoned.TrySetResult();
				return Task.CompletedTask;
			},
		};

		await pump.StartAsync(ct);
		await abandoned.Task.WaitAsync(_assertionTimeout, ct);
		await pump.StopAsync(forced: true, ct);

		Assert.Equal([1], recorder.Values("workflow.engine.work_item.abandoned", ("workflow.dispatcher", "pump")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LockRenewal_Succeeds_CountsRenewed()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using Meter meter = new("EngineMetricsTests.RenewalOk", "V1");
		using MeasurementRecorder recorder = new(meter);

		await DriveRenewalLoopAsync(meter, _ => Task.CompletedTask, ct).ConfigureAwait(true);

		Assert.NotEmpty(recorder.Values("workflow.engine.lock.renewal.count", ("workflow.dispatcher", "loop"), ("workflow.outcome", "renewed")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LockRenewal_Throws_CountsFailed()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using Meter meter = new("EngineMetricsTests.RenewalFailed", "V1");
		using MeasurementRecorder recorder = new(meter);

		await DriveRenewalLoopAsync(meter, static _ => throw new InvalidOperationException("lease already reassigned"), ct).ConfigureAwait(true);

		Assert.NotEmpty(recorder.Values("workflow.engine.lock.renewal.count", ("workflow.dispatcher", "loop"), ("workflow.outcome", "failed")));
		Assert.Empty(recorder.Values("workflow.engine.lock.renewal.count", ("workflow.outcome", "renewed")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void UpdateInstanceCounts_PublishesEachStatusCount_TaggedByStatus()
	{
		using Meter meter = new("EngineMetricsTests.InstanceCounts", "V1");
		using MeasurementRecorder recorder = new(meter);
		EngineMetrics metrics = EngineMetrics.For(meter);

		metrics.UpdateInstanceCounts(new Dictionary<WorkflowStatus, long>
		{
			[WorkflowStatus.Running] = 3,
			[WorkflowStatus.Completed] = 7,
		});
		recorder.CollectObservableInstruments();

		Assert.Equal([3], recorder.Values("workflow.engine.instances.by_status", ("workflow.status", "Running")));
		Assert.Equal([7], recorder.Values("workflow.engine.instances.by_status", ("workflow.status", "Completed")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void UpdateInstanceCounts_AStatusMissingFromTheLatestUpdate_PublishesZero_RatherThanKeepingItsLastValue()
	{
		// The regression this guards: a gauge that only ever writes present keys would keep reporting a status's
		// last nonzero count forever, even after every instance in that status has moved on.
		using Meter meter = new("EngineMetricsTests.InstanceCountsZeroed", "V1");
		using MeasurementRecorder recorder = new(meter);
		EngineMetrics metrics = EngineMetrics.For(meter);

		metrics.UpdateInstanceCounts(new Dictionary<WorkflowStatus, long> { [WorkflowStatus.Running] = 5 });
		recorder.CollectObservableInstruments();
		Assert.Equal([5], recorder.Values("workflow.engine.instances.by_status", ("workflow.status", "Running")));

		metrics.UpdateInstanceCounts(new Dictionary<WorkflowStatus, long> { [WorkflowStatus.Completed] = 1 });
		recorder.CollectObservableInstruments();

		Assert.Equal([5, 0], recorder.Values("workflow.engine.instances.by_status", ("workflow.status", "Running")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CleanupWorkflowMetrics_AreCreatedOncePerMeter_NotOncePerCallLikeAPerTurnWorkflowInstanceWould()
	{
		// The regression CleanupWorkflowV2 fixes: it used to call Meter.CreateCounter/CreateUpDownCounter inside
		// its own (replayed, per-turn-reconstructed) ExecuteAsync body. EngineMetrics.For's cache is what makes
		// repeated calls against the same meter cheap and duplicate-instrument-free — this proves the cache
		// actually holds for the two instrument kinds CleanupWorkflowV2 uses, the same way For_TheSameMeter_...
		// above proves it for the instrument set as a whole.
		using Meter meter = new("EngineMetricsTests.CleanupCache", "V1");
		using MeasurementRecorder recorder = new(meter);
		EngineMetrics first = EngineMetrics.For(meter);
		EngineMetrics second = EngineMetrics.For(meter);

		first.RecordCleanupPurged(3);
		first.CleanupStarted();
		second.RecordCleanupPurged(4);
		second.CleanupFinished();

		// Both "instances" resolve to the same cached instrument set, so their measurements land on one series —
		// exactly what would NOT be true if each call had minted its own fresh Counter/UpDownCounter.
		Assert.Equal([3, 4], recorder.Values("workflow.cleanup.purged_entries"));
		Assert.Equal([1, -1], recorder.Values("workflow.cleanup.active"));
	}

	/// <summary>Runs the shared renewal loop against the real clock with tiny intervals until it has fired at least three times.</summary>
	/// <remarks>
	/// Real <see cref="TimeProvider"/> and a short deterministic wait, never a fake clock advanced from outside —
	/// the loop registers its own delay on a background task and racing it from the test thread has no race-free
	/// synchronization point, as <c>LockRenewalLoopTests</c> documents.
	/// </remarks>
	private static async Task DriveRenewalLoopAsync(Meter meter, Func<CancellationToken, Task> renew, CancellationToken cancellationToken)
	{
		LockRenewalLoop loop = new("loop", TimeProvider.System, NullLogger.Instance)
		{
			MinInterval = TimeSpan.FromMilliseconds(10),
			MaxInterval = TimeSpan.FromMilliseconds(10),
			SafetyMargin = TimeSpan.Zero,
			Metrics = EngineMetrics.For(meter),
		};

		int renewCount = 0;
		TaskCompletionSource sawThreeRenewals = new();
		DateTime lockedUntilUtc = DateTime.UtcNow.AddMinutes(5);

		using CancellationTokenSource cancellation = new();
		Task? renewTask = loop.StartIfNeeded(
			() => lockedUntilUtc,
			"item-1",
			async ct =>
			{
				try
				{
					await renew(ct).ConfigureAwait(false);
				}
				finally
				{
					if (Interlocked.Increment(ref renewCount) >= 3)
					{
						sawThreeRenewals.TrySetResult();
					}
				}
			},
			cancellation.Token);

		Assert.NotNull(renewTask);
		await sawThreeRenewals.Task.WaitAsync(_assertionTimeout, cancellationToken).ConfigureAwait(true);

		await cancellation.CancelAsync().ConfigureAwait(true);
		await renewTask!.ConfigureAwait(true);
	}
}
