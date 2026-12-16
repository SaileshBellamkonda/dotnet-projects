// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowDispatcherTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DequeueCountExceedsMax_TheBodyStillRunsAndCanSucceed()
	{
		// A high DequeueCount alone is no longer poisoned before the body ever runs: there is no exception object
		// at that point to classify, so a crash loop caused by a transient store outage could not be told apart
		// from a genuine code/data problem. This attempt genuinely runs, and succeeds.
		CancellationToken ct = TestContext.Current.CancellationToken;
		bool bodyRan = false;
		ScriptedWorkflowDefinition definition = new((_, _) =>
		{
			bodyRan = true;
			return Task.FromResult<string?>("done");
		});

		WorkflowWorkItem workItem = NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow");
		workItem.DequeueCount = 11;

		CheckpointRecorder recorder = new();
		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(workItem), recorder.Handle, CatalogFor(definition))
		{
			MaxDeliveryAttempts = 10,
		};

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowCheckpointRequest request = await recorder.FirstRequest.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.True(bodyRan);
		ExecutionCompletedRecord completion = Assert.IsType<ExecutionCompletedRecord>(Assert.Single(request.ReplayState.NewEvents, e => e is ExecutionCompletedRecord));
		Assert.Equal(WorkflowStatus.Completed, completion.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DequeueCountExceedsMax_TransientStoreFailure_IsNeverPoisoned()
	{
		// A transient store failure recurring even well past MaxDeliveryAttempts is still not poisoned: failing
		// the workflow can't fix a struggling store, only recovering the store can.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowWorkItem workItem = NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow");
		workItem.DequeueCount = 50;

		CheckpointRecorder recorder = new();
		TaskCompletionSource<WorkflowWorkItem> abandoned = new();
		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(workItem), recorder.Handle, CatalogFor(new ScriptedWorkflowDefinition((_, _) => Task.FromResult<string?>("done"))))
		{
			MaxDeliveryAttempts = 10,
			AbandonWorkItem = item =>
			{
				abandoned.TrySetResult(item);
				return Task.CompletedTask;
			},
		};
		dispatcher.Use((_, _) => throw new TransientWorkflowStoreException("simulated store outage"));

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowWorkItem abandonedItem = await abandoned.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.Same(workItem, abandonedItem);
		Assert.Empty(recorder.Requests);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DequeueCountAtMax_ANonTransientMiddlewareFailure_IsStillPoisoned()
	{
		// Unlike a transient store failure, an ordinary infrastructure failure (e.g. a misbehaving middleware
		// component) is still poisoned once DequeueCount reaches the ceiling — the classification excludes only
		// the specific exception types a failed workflow can never fix.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowWorkItem workItem = NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow");
		workItem.DequeueCount = 10;

		CheckpointRecorder recorder = new();
		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(workItem), recorder.Handle, CatalogFor(new ScriptedWorkflowDefinition((_, _) => Task.FromResult<string?>("done"))))
		{
			MaxDeliveryAttempts = 10,
		};
		dispatcher.Use((_, _) => throw new InvalidOperationException("a misbehaving middleware component"));

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowCheckpointRequest request = await recorder.FirstRequest.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		ExecutionCompletedRecord completion = Assert.IsType<ExecutionCompletedRecord>(Assert.Single(request.ReplayState.NewEvents, e => e is ExecutionCompletedRecord));
		Assert.Equal(WorkflowStatus.Failed, completion.Status);
		Assert.True(completion.FailureDetails!.IsNonRetriable);
		Assert.Equal(typeof(PoisonedWorkItemException).FullName, completion.FailureDetails.ErrorType);
		Assert.Equal(typeof(InvalidOperationException).FullName, completion.FailureDetails.InnerFailure!.ErrorType);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DequeueCountAtMax_UnregisteredNameFailure_PoisonsWithoutAnotherAttempt()
	{
		// Below the crash-loop gate (DequeueCount == Max, not > Max), so this is the "poison after a failure"
		// path: the catalog resolution failure this attempt hit is itself evidence this attempt was the last one
		// worth making, without needing an (Max+1)-th claim to find that out the slow way.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowWorkItem workItem = NewInstanceWorkItem("inst-1", "exec-1", "UnregisteredWorkflow");
		workItem.DequeueCount = 10;

		CheckpointRecorder recorder = new();
		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(workItem), recorder.Handle, new RegisteredInstanceCatalog<WorkflowDefinition>())
		{
			MaxDeliveryAttempts = 10,
		};

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowCheckpointRequest request = await recorder.FirstRequest.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		ExecutionCompletedRecord completion = Assert.IsType<ExecutionCompletedRecord>(Assert.Single(request.ReplayState.NewEvents, e => e is ExecutionCompletedRecord));
		Assert.Equal(WorkflowStatus.Failed, completion.Status);
		Assert.NotNull(completion.FailureDetails!.InnerFailure);
		Assert.Equal(typeof(KeyNotFoundException).FullName, completion.FailureDetails.InnerFailure!.ErrorType);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DequeueCountBelowMax_UnregisteredNameFailure_StillRetriesInsteadOfPoisoning()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowWorkItem workItem = NewInstanceWorkItem("inst-1", "exec-1", "UnregisteredWorkflow");
		workItem.DequeueCount = 5;

		CheckpointRecorder recorder = new();
		TaskCompletionSource<WorkflowWorkItem> abandoned = new();
		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(workItem), recorder.Handle, new RegisteredInstanceCatalog<WorkflowDefinition>())
		{
			MaxDeliveryAttempts = 10,
			AbandonWorkItem = item =>
			{
				abandoned.TrySetResult(item);
				return Task.CompletedTask;
			},
		};

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowWorkItem abandonedItem = await abandoned.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.Same(workItem, abandonedItem);
		Assert.Empty(recorder.Requests);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task MaxDeliveryAttemptsZero_DisablesPoisoning_EvenWithAHugeDequeueCount()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		bool bodyRan = false;
		ScriptedWorkflowDefinition definition = new((_, _) =>
		{
			bodyRan = true;
			return Task.FromResult<string?>("done");
		});

		WorkflowWorkItem workItem = NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow");
		workItem.DequeueCount = 1_000;

		CheckpointRecorder recorder = new();
		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(workItem), recorder.Handle, CatalogFor(definition))
		{
			MaxDeliveryAttempts = 0,
		};

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowCheckpointRequest request = await recorder.FirstRequest.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.True(bodyRan);
		Assert.DoesNotContain(request.ReplayState.NewEvents, e => e is ExecutionCompletedRecord { Status: WorkflowStatus.Failed });
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Poisoning_NotifiesAWaitingParent()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ParentWorkflowInfo parent = new()
		{
			Instance = new WorkflowInstanceId { InstanceId = "parent-1", ExecutionId = "parent-exec-1" },
			TaskScheduleId = 7,
		};

		WorkflowWorkItem workItem = NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow", parent: parent);
		workItem.DequeueCount = 10;

		CheckpointRecorder recorder = new();
		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(workItem), recorder.Handle, CatalogFor(new ScriptedWorkflowDefinition((_, _) => Task.FromResult<string?>("unreachable"))))
		{
			MaxDeliveryAttempts = 10,
		};
		dispatcher.Use((_, _) => throw new InvalidOperationException("a misbehaving middleware component"));

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowCheckpointRequest request = await recorder.FirstRequest.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		WorkflowMessage notification = Assert.Single(request.WorkflowMessages, m => m.Event is SubWorkflowFailedRecord);
		SubWorkflowFailedRecord failed = Assert.IsType<SubWorkflowFailedRecord>(notification.Event);
		Assert.Equal(7, failed.TaskScheduledId);
		Assert.Equal("parent-1", notification.Instance.InstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DequeueCountExceedsMax_InstanceNeverStarted_SynthesizesAPlaceholderStart()
	{
		// A crash loop on an instance whose every previous claim failed before Reconcile ever folded in its
		// ExecutionStarted message: no name is resolvable, and this must still produce a valid, checkpointable
		// completion rather than throwing trying to read a name that was never recorded.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ExecutionId = "exec-1",
			ReplayState = new WorkflowReplayState(),
			NewMessages = [],
			DequeueCount = 11,
		};

		CheckpointRecorder recorder = new();
		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(workItem), recorder.Handle, new RegisteredInstanceCatalog<WorkflowDefinition>())
		{
			MaxDeliveryAttempts = 10,
		};

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowCheckpointRequest request = await recorder.FirstRequest.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		ExecutionStartedRecord started = Assert.IsType<ExecutionStartedRecord>(Assert.Single(request.ReplayState.NewEvents, e => e is ExecutionStartedRecord));
		Assert.Equal(EngineMetrics.UNRESOLVED_NAME, started.Name);
		ExecutionCompletedRecord completion = Assert.IsType<ExecutionCompletedRecord>(Assert.Single(request.ReplayState.NewEvents, e => e is ExecutionCompletedRecord));
		Assert.Equal(WorkflowStatus.Failed, completion.Status);
	}
}
