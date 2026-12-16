// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowDispatcherTests
{
	[Theory]
	[InlineData(3600, 30)] // far from expiry: raw (3600-30=3570s) clamps down to the 30s ceiling.
	[InlineData(40, 10)] // within the band: raw (40-30=10s) passes through unclamped.
	[InlineData(35, 5)] // exactly at the floor boundary: raw (35-30=5s) equals MinRenewalInterval.
	[InlineData(32, 5)] // just inside the margin: raw (32-30=2s) clamps up to the 5s floor.
	[InlineData(0, 5)] // exactly at expiry: raw (0-30=-30s) is negative and must still clamp to the floor, not to zero.
	[InlineData(-100, 5)] // already expired: raw (-100-30=-130s) is deeply negative — same floor, not a negative/zero delay.
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ComputeRenewalDelay_ClampsToTheConfiguredBand(double lockedUntilOffsetSeconds, double expectedDelaySeconds)
	{
		// Advisor-flagged risk: a defensive Math.Max(TimeSpan.Zero, ...) inserted before the clamp would turn the
		// floor into a busy-loop the moment a lock is already inside its safety margin or already expired — the
		// negative-offset cases here are what would catch that regression.
		DateTimeOffset now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
		FixedTimeProvider timeProvider = new(now);
		using WorkflowDispatcher dispatcher = new("dispatcher", StubFetch, StubCheckpoint, new RegisteredInstanceCatalog<WorkflowDefinition>())
		{
			TimeProvider = timeProvider,
		};

		TimeSpan delay = dispatcher.ComputeRenewalDelay(now.UtcDateTime.AddSeconds(lockedUntilOffsetSeconds));

		Assert.Equal(TimeSpan.FromSeconds(expectedDelaySeconds), delay);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RenewWorkItem_InvokedRepeatedlyWhileTheBatchIsHeldOpen()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowWorkItem workItem = NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow");
		workItem.LockedUntilUtc = DateTime.UtcNow.AddMinutes(5);
		int renewCount = 0;
		SlowCheckpointRecorder recorder = new(TimeSpan.FromMilliseconds(150));
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));

		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(workItem), recorder.Handle, CatalogFor(definition))
		{
			RenewWorkItem = (_, _) => { Interlocked.Increment(ref renewCount); return Task.CompletedTask; },
			MinRenewalInterval = TimeSpan.FromMilliseconds(10),
			MaxRenewalInterval = TimeSpan.FromMilliseconds(10),
			RenewalSafetyMargin = TimeSpan.Zero,
		};

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		await recorder.Completed.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.True(renewCount >= 2, $"expected at least 2 renewal calls while the checkpoint was held open, saw {renewCount}.");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RenewWorkItem_NeverInvoked_WhenLockedUntilUtcIsMaxValue()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowWorkItem workItem = NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow");
		workItem.LockedUntilUtc = DateTime.MaxValue;
		int renewCount = 0;
		SlowCheckpointRecorder recorder = new(TimeSpan.FromMilliseconds(50));
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));

		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(workItem), recorder.Handle, CatalogFor(definition))
		{
			RenewWorkItem = (_, _) => { Interlocked.Increment(ref renewCount); return Task.CompletedTask; },
			MinRenewalInterval = TimeSpan.FromMilliseconds(5),
			MaxRenewalInterval = TimeSpan.FromMilliseconds(5),
		};

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		await recorder.Completed.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.Equal(0, renewCount);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RenewWorkItem_NeverInvoked_WhenHookIsNotWired()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowWorkItem workItem = NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow");
		workItem.LockedUntilUtc = DateTime.UtcNow.AddMinutes(5);
		SlowCheckpointRecorder recorder = new(TimeSpan.FromMilliseconds(50));
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));

		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(workItem), recorder.Handle, CatalogFor(definition));

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		await recorder.Completed.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		// No RenewWorkItem hook was wired; the batch simply must not throw or hang despite a finite lock expiry.
		Assert.Single(recorder.Requests);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LockRenewalLoop_StopsBeingInvoked_AfterTheBatchCompletes()
	{
		// The advisor-flagged sharpest check: a leaked renewal task would keep calling RenewWorkItem after
		// ProcessAsync has already returned. Proven by freezing the count shortly after the checkpoint completes
		// (giving ProcessAsync's finally time to cancel-and-await the loop), then confirming it stays frozen
		// across a window many multiples of the renewal interval — a leaked loop would keep incrementing it.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowWorkItem workItem = NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow");
		workItem.LockedUntilUtc = DateTime.UtcNow.AddMinutes(5);
		int renewCount = 0;
		SlowCheckpointRecorder recorder = new(TimeSpan.FromMilliseconds(100));
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));

		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(workItem), recorder.Handle, CatalogFor(definition))
		{
			RenewWorkItem = (_, _) => { Interlocked.Increment(ref renewCount); return Task.CompletedTask; },
			MinRenewalInterval = TimeSpan.FromMilliseconds(10),
			MaxRenewalInterval = TimeSpan.FromMilliseconds(10),
			RenewalSafetyMargin = TimeSpan.Zero,
		};

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		await recorder.Completed.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await Task.Delay(TimeSpan.FromMilliseconds(50), ct); // let ProcessAsync's finally cancel-and-await the loop
		int frozenCount = renewCount;
		await Task.Delay(TimeSpan.FromMilliseconds(100), ct); // a leaked loop would add ~10 more calls in this window
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.Equal(frozenCount, renewCount);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RenewWorkItem_ThrowingNonFatalException_LoopKeepsRenewing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowWorkItem workItem = NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow");
		workItem.LockedUntilUtc = DateTime.UtcNow.AddMinutes(5);
		int renewCount = 0;
		SlowCheckpointRecorder recorder = new(TimeSpan.FromMilliseconds(150));
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));

		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(workItem), recorder.Handle, CatalogFor(definition))
		{
			RenewWorkItem = (_, _) =>
			{
				Interlocked.Increment(ref renewCount);
				throw new InvalidOperationException("simulated transient renewal failure");
			},
			MinRenewalInterval = TimeSpan.FromMilliseconds(10),
			MaxRenewalInterval = TimeSpan.FromMilliseconds(10),
			RenewalSafetyMargin = TimeSpan.Zero,
		};

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		await recorder.Completed.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.True(renewCount >= 2, $"expected the loop to keep retrying past a throwing renewal, saw {renewCount} call(s).");
	}
}
