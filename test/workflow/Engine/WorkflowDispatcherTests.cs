// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves <see cref="WorkflowDispatcher"/>'s single-batch dispatch pipeline:
/// reconciliation drop rules (DR-1 through DR-6), action→message translation for all four non-terminal action kinds plus
/// completion/parent-notify, and the bounded continue-as-new loop; the lock-renewal loop that
/// spans one dispatched batch; and rewind as a first-class operation. Extended sessions are not
/// covered here (they are blocked on an incremental-resume capability that doesn't exist yet).
/// </summary>
/// <remarks>
/// Two advisor-flagged invariants get their own dedicated tests rather than being assumed: exactly one checkpoint
/// call per dispatched batch, even across a chained continue-as-new, and the
/// chain-length cap failing the workflow instead of looping forever. The lock-renewal tests deliberately avoid asserting exact
/// fake-clock-driven timing, for the same unavoidable-race reason documented on <c>WorkItemPumpTests</c>: the test
/// thread advancing a fake clock races the renewal loop's own <c>Task.Run</c> registering its delay, with no
/// race-free synchronization point available from outside the loop. Instead: the delay-clamping arithmetic is
/// proven as a pure function (<see cref="WorkflowDispatcher.ComputeRenewalDelay"/>, no timing
/// involved), and the loop's actually-fires/actually-stops behavior is proven with tiny, configurable renewal
/// intervals against the real <see cref="System.TimeProvider"/> and a short, deterministic real-time wait — never
/// a fake clock advanced from outside.
/// </remarks>
public sealed class WorkflowDispatcherTests
{
	private static readonly TimeSpan _assertionTimeout = TimeSpan.FromSeconds(30);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_NullOrWhiteSpaceName_ThrowsArgumentException()
		=> Assert.Throws<ArgumentException>(() => new WorkflowDispatcher(" ", StubFetch, StubCheckpoint, new RegisteredInstanceCatalog<WorkflowDefinition>()));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_NullFetch_ThrowsArgumentNullException()
		=> Assert.Throws<ArgumentNullException>(() => new WorkflowDispatcher("dispatcher", null!, StubCheckpoint, new RegisteredInstanceCatalog<WorkflowDefinition>()));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_NullCheckpoint_ThrowsArgumentNullException()
		=> Assert.Throws<ArgumentNullException>(() => new WorkflowDispatcher("dispatcher", StubFetch, null!, new RegisteredInstanceCatalog<WorkflowDefinition>()));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_NullCatalog_ThrowsArgumentNullException()
		=> Assert.Throws<ArgumentNullException>(() => new WorkflowDispatcher("dispatcher", StubFetch, StubCheckpoint, null!));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NewInstance_ScheduleStepAction_ProducesStepScheduledHistoryAndStepMessage()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowDefinition definition = new(ScheduleAndReturn);

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct).ConfigureAwait(true);

		StepScheduledRecord historyEvent = Assert.IsType<StepScheduledRecord>(Assert.Single(request.ReplayState.NewEvents, e => e is StepScheduledRecord));
		Assert.Equal("DoWork", historyEvent.Name);
		WorkflowMessage message = Assert.Single(request.StepMessages);
		StepScheduledRecord messageEvent = Assert.IsType<StepScheduledRecord>(message.Event);
		Assert.Equal("DoWork", messageEvent.Name);
		Assert.Equal("inst-1", message.Instance.InstanceId);
		Assert.Equal("exec-1", message.Instance.ExecutionId);

		// The message's event id must equal the history record's, because that id is the entire correlation
		// mechanism: the step dispatcher echoes it back as the completion's TaskScheduledId and replay matches it
		// against the scheduled event to resolve the awaited task. An earlier version of this test compared only
		// the names, which is how a message built with the -1 "not yet in a history" convention shipped — every
		// completion unmatchable, and every workflow that awaited a step stuck Running forever. Nothing at unit
		// level failed; it took an end-to-end run to surface.
		Assert.Equal(0, historyEvent.EventId);
		Assert.Equal(historyEvent.EventId, messageEvent.EventId);

		static async Task<string?> ScheduleAndReturn(WorkflowRunContext context, string? input)
		{
			await context.ScheduleStep<string>("DoWork", null).ConfigureAwait(true);
			return "unreachable";
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RetriedStep_RecordsItsAttemptOnTheHistoryRecordAndTheStepMessage()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		StepRetryPolicy retry = new(TimeSpan.FromSeconds(1), maxAttempts: 2);
		ScriptedWorkflowDefinition definition = new((context, _) => context.RetryAsync(retry, () => context.ScheduleStep<string>("DoWork", null)));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct).ConfigureAwait(true);

		Assert.Equal(1, Assert.Single(request.ReplayState.NewEvents.OfType<StepScheduledRecord>()).Attempt);
		Assert.Equal(1, Assert.IsType<StepScheduledRecord>(Assert.Single(request.StepMessages).Event).Attempt);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NewInstance_CreateTimerAction_ProducesTimerCreatedHistoryAndTimerMessage()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		DateTime fireAt = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
		ScriptedWorkflowDefinition definition = new(CreateTimerAndReturn);

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct).ConfigureAwait(true);

		TimerCreatedRecord historyEvent = Assert.IsType<TimerCreatedRecord>(Assert.Single(request.ReplayState.NewEvents, e => e is TimerCreatedRecord));
		Assert.Equal(fireAt, historyEvent.FireAt);
		WorkflowMessage message = Assert.Single(request.TimerMessages);
		TimerFiredRecord messageEvent = Assert.IsType<TimerFiredRecord>(message.Event);
		Assert.Equal(historyEvent.EventId, messageEvent.TimerId);
		Assert.Equal(fireAt, messageEvent.FireAt);

		async Task<string?> CreateTimerAndReturn(WorkflowRunContext context, string? input)
		{
			await context.CreateTimer(fireAt, 0).ConfigureAwait(true);
			return "unreachable";
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Deadline_SetByTheBodyOrAtStart_IsAcceptedByTheNextReplay(bool setAtStart)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		DateTime deadline = new(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			if (!setAtStart)
			{
				context.SetDeadline(deadline);
			}

			return await context.ReceiveEvent<string>("go").ConfigureAwait(true);
		});
		WorkflowWorkItem start = new()
		{
			InstanceId = "inst-1",
			ReplayState = new WorkflowReplayState(),
			NewMessages = [new WorkflowMessage { Event = new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance, Deadline = setAtStart ? deadline : null }, Instance = instance }],
		};

		WorkflowCheckpointRequest started = await RunSingleBatchAsync(start, definition, ct).ConfigureAwait(true);
		Assert.True(Assert.Single(started.ReplayState.NewEvents.OfType<TimerCreatedRecord>()).IsExecutionDeadline);

		WorkflowMessage go = new() { Event = new EventRaisedRecord { EventId = -1, Name = "go", Input = "\"ok\"" }, Instance = instance };
		WorkflowCheckpointRequest finished = await RunSingleBatchAsync(NextTurn(started, go), definition, ct).ConfigureAwait(true);

		ExecutionCompletedRecord completed = Assert.Single(finished.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>());
		Assert.Equal(WorkflowStatus.Completed, completed.Status);
		Assert.Equal("ok", completed.Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Deadline_RecordedByTheDispatcher_FailsTheExecutionWhenItFires()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		DateTime deadline = new(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			context.SetDeadline(deadline);
			return await context.ReceiveEvent<string>("go").ConfigureAwait(true);
		});

		WorkflowCheckpointRequest started = await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest expired = await RunSingleBatchAsync(NextTurn(started, [.. started.TimerMessages]), definition, ct).ConfigureAwait(true);

		ExecutionCompletedRecord completed = Assert.Single(expired.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>());
		Assert.Equal(WorkflowStatus.Failed, completed.Status);
		Assert.True(completed.FailureDetails!.IsCausedBy<ExecutionDeadlineExceededException>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Deadline_PersistedWithoutItsFlag_StillFailsTheExecutionWhenItFires()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		DateTime deadline = new(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };

		// What an earlier dispatcher left behind after the first turn: the deadline recorded as a plain timer.
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = new WorkflowReplayState(
			[
				new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance, Deadline = deadline },
				new TimerCreatedRecord { EventId = 0, FireAt = deadline },
			]),
			NewMessages = [new WorkflowMessage { Event = new TimerFiredRecord { EventId = -1, TimerId = 0, FireAt = deadline }, Instance = instance }],
		};
		ScriptedWorkflowDefinition definition = new(async (context, _) => await context.ReceiveEvent<string>("go").ConfigureAwait(true));

		WorkflowCheckpointRequest expired = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		ExecutionCompletedRecord completed = Assert.Single(expired.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>());
		Assert.True(completed.FailureDetails!.IsCausedBy<ExecutionDeadlineExceededException>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NewInstance_CreateSubWorkflowAction_ProducesSubWorkflowCreatedHistoryAndFreshChildExecution()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowDefinition definition = new(CreateSubWorkflowAndReturn);

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct).ConfigureAwait(true);

		SubWorkflowCreatedRecord historyEvent = Assert.IsType<SubWorkflowCreatedRecord>(Assert.Single(request.ReplayState.NewEvents, e => e is SubWorkflowCreatedRecord));
		Assert.Equal("child-1", historyEvent.InstanceId);
		WorkflowMessage message = Assert.Single(request.WorkflowMessages);
		ExecutionStartedRecord startedEvent = Assert.IsType<ExecutionStartedRecord>(message.Event);
		Assert.Equal("child-1", startedEvent.Instance!.InstanceId);
		Assert.NotNull(startedEvent.Instance.ExecutionId);
		Assert.Equal("inst-1", startedEvent.Parent!.Instance.InstanceId);
		Assert.Equal(historyEvent.EventId, startedEvent.Parent.TaskScheduleId);

		static async Task<string?> CreateSubWorkflowAndReturn(WorkflowRunContext context, string? input)
		{
			await context.CreateSubWorkflow<string>("ChildWorkflow", null, "child-1", null).ConfigureAwait(true);
			return "unreachable";
		}
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NewInstance_CreateSubWorkflowAction_RecordsItsVisibilityOnBothRecords(bool optedOut)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			Task<string> child = optedOut
				? context.CreateSubWorkflow<string>("ChildWorkflow", null, "child-1", null, new SubWorkflowOptions { IsHidden = false })
				: context.CreateSubWorkflow<string>("ChildWorkflow", null, "child-1", null);
			return await child.ConfigureAwait(true);
		});

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct).ConfigureAwait(true);

		SubWorkflowCreatedRecord created = Assert.Single(request.ReplayState.NewEvents.OfType<SubWorkflowCreatedRecord>());
		ExecutionStartedRecord started = Assert.IsType<ExecutionStartedRecord>(Assert.Single(request.WorkflowMessages).Event);
		Assert.Equal(!optedOut, created.IsHidden);
		Assert.Equal(!optedOut, started.IsHidden);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ContinueAsNew_SeedStartKeepsWhetherTheInstanceIsHidden(bool isHidden)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		ExecutionStartedRecord start = new() { EventId = -1, Name = "TestWorkflow", Instance = instance, IsHidden = isHidden };
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = new WorkflowReplayState(),
			NewMessages = [new WorkflowMessage { Event = start, Instance = instance }],
		};
		ScriptedWorkflowDefinition definition = new((context, input) =>
		{
			if (input is null)
			{
				context.ContinueAsNew("next");
			}

			return Task.FromResult<string?>("done");
		});

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		ExecutionStartedRecord seedStart = Assert.Single(request.NewExecution!.SeedState.NewEvents.OfType<ExecutionStartedRecord>());
		Assert.Equal(isHidden, seedStart.IsHidden);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NewInstance_SendEventAction_ProducesEventSentHistoryAndEventRaisedMessage()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowDefinition definition = new((context, _) =>
		{
			context.SendEvent("target-instance", "SomeEvent", "payload");
			return Task.FromResult<string?>("done");
		});

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct).ConfigureAwait(true);

		EventSentRecord historyEvent = Assert.IsType<EventSentRecord>(Assert.Single(request.ReplayState.NewEvents, e => e is EventSentRecord));
		Assert.Equal("target-instance", historyEvent.InstanceId);
		WorkflowMessage message = Assert.Single(request.WorkflowMessages, m => m.Event is EventRaisedRecord);
		EventRaisedRecord raised = Assert.IsType<EventRaisedRecord>(message.Event);
		Assert.Equal("SomeEvent", raised.Name);
		Assert.Equal("target-instance", message.Instance.InstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NewInstance_CompletesWithNoParent_ProducesNoParentNotifyMessage()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct).ConfigureAwait(true);

		ExecutionCompletedRecord historyEvent = Assert.IsType<ExecutionCompletedRecord>(Assert.Single(request.ReplayState.NewEvents, e => e is ExecutionCompletedRecord and not ContinueAsNewRecord));
		Assert.Equal(WorkflowStatus.Completed, historyEvent.Status);
		Assert.Empty(request.WorkflowMessages);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SubWorkflow_CompletesWithParent_NotifiesParentViaSubWorkflowCompleted()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("child-result"));
		ParentWorkflowInfo parent = new()
		{
			TaskScheduleId = 7,
			Instance = new WorkflowInstanceId { InstanceId = "parent-instance", ExecutionId = "parent-exec" },
		};

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(NewInstanceWorkItem("child-1", "child-exec", "TestWorkflow", parent: parent), definition, ct).ConfigureAwait(true);

		WorkflowMessage message = Assert.Single(request.WorkflowMessages);
		SubWorkflowCompletedRecord notify = Assert.IsType<SubWorkflowCompletedRecord>(message.Event);
		Assert.Equal(7, notify.TaskScheduledId);
		Assert.Equal("child-result", notify.Result);
		Assert.Equal("parent-instance", message.Instance.InstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ContinueAsNew_ProducesNewExecutionSeedAndExactlyOneCheckpointCall()
	{
		// A single checkpoint per whole dispatched batch, not per generation — verified by asserting
		// the checkpoint recorder saw exactly one call even though the workflow continued-as-new.
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowDefinition definition = new((context, input) =>
		{
			if (input is null)
			{
				context.ContinueAsNew("carried-input");
			}

			return Task.FromResult<string?>("done");
		});

		CheckpointRecorder recorder = new();
		WorkflowCheckpointRequest request = await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct, recorder).ConfigureAwait(true);

		Assert.Single(recorder.Requests);
		Assert.NotNull(request.NewExecution);
		Assert.Equal(WorkflowNewExecutionReason.ContinueAsNew, request.NewExecution!.Reason);
		Assert.NotEqual("exec-1", request.NewExecution.NewExecutionId);

		// ContinueAsNew's input is serialized like any other payload, so a plain string round-trips as a JSON string literal.
		ContinueAsNewRecord continueAsNew = Assert.IsType<ContinueAsNewRecord>(Assert.Single(request.ReplayState.NewEvents, e => e is ContinueAsNewRecord));
		Assert.Equal("\"carried-input\"", continueAsNew.Result);

		ExecutionStartedRecord seedStart = Assert.IsType<ExecutionStartedRecord>(request.NewExecution.SeedState.NewEvents[1]);
		Assert.Equal("\"carried-input\"", seedStart.Input);
		Assert.Equal(request.NewExecution.NewExecutionId, seedStart.Instance!.ExecutionId);
		Assert.IsType<TurnStartedRecord>(request.NewExecution.SeedState.NewEvents[0]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ContinueAsNewChainExceedingCap_FailsTheWorkflowInsteadOfLoopingForever()
	{
		// Without a cap this would spin forever; it must fail loudly and bounded instead.
		// With a cap of 1, exactly one transition (generation 1 -> generation 2) is allowed; generation 2's own
		// attempt at a second transition is rejected, so generation 2 itself ends Failed rather than continuing —
		// it is still the last generation created (a coherent, real execution whose first turn already failed),
		// not a generation that silently never existed.
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowDefinition definition = new((context, _) =>
		{
			context.ContinueAsNew(null);
			return Task.FromResult<string?>("unreachable");
		});

		CheckpointRecorder recorder = new();
		using WorkflowDispatcher dispatcher = new(
			"dispatcher",
			FetchOnce(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow")),
			recorder.Handle,
			CatalogFor(definition))
		{
			MaxContinueAsNewChainLength = 1,
		};

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowCheckpointRequest request = await recorder.FirstRequest.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.Single(recorder.Requests);
		Assert.NotNull(request.NewExecution);
		ExecutionCompletedRecord finalEvent = Assert.IsType<ExecutionCompletedRecord>(request.NewExecution!.SeedState.NewEvents[^1]);
		Assert.Equal(WorkflowStatus.Failed, finalEvent.Status);
		Assert.NotNull(finalEvent.FailureDetails);

		// The one transition that WAS allowed still shows up as a normal continue-as-new on the original execution.
		Assert.Contains(request.ReplayState.NewEvents, e => e is ContinueAsNewRecord);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ContinueAsNewChainCapFailure_EventIdDoesNotCollideWithTaskIdsFromEarlierTurns()
	{
		// Advisor should-verify: a chain-cap failure's EventId is assigned by the SAME per-execution, monotonically-
		// increasing nextTaskId counter used for every other action — reconstructed by replaying this execution's
		// own past history before any new action gets an id, so it can never collide with an id an earlier turn
		// already consumed. (A collision within a single turn is structurally impossible regardless: WorkflowReplayExecutor
		// only calls CompleteWorkflow once every open task has resolved, so a turn can never produce both a
		// fresh, unconfirmed schedule action and a completion action at once.) Proven with cap=0: the workflow
		// resumes past a step scheduled in an earlier turn (task id 0, already in PastEvents), then immediately
		// attempts continue-as-new, which the cap rejects on its very first attempt.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowReplayState priorHistory = new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance },
			new StepScheduledRecord { EventId = 0, Name = "A" },
		]);
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = priorHistory,
			NewMessages = [new WorkflowMessage { Event = new StepCompletedRecord { EventId = -1, TaskScheduledId = 0, Result = "\"a-result\"" }, Instance = instance }],
		};

		ScriptedWorkflowDefinition definition = new(ScheduleThenContinueAsNew);

		CheckpointRecorder recorder = new();
		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(workItem), recorder.Handle, CatalogFor(definition))
		{
			MaxContinueAsNewChainLength = 0,
		};

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowCheckpointRequest request = await recorder.FirstRequest.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		ExecutionCompletedRecord failure = Assert.IsType<ExecutionCompletedRecord>(Assert.Single(request.ReplayState.NewEvents, e => e is ExecutionCompletedRecord));
		Assert.Equal(WorkflowStatus.Failed, failure.Status);
		Assert.NotEqual(0, failure.EventId);
		Assert.DoesNotContain(request.ReplayState.PastEvents, e => e.EventId == failure.EventId);

		static async Task<string?> ScheduleThenContinueAsNew(WorkflowRunContext context, string? input)
		{
			await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			context.ContinueAsNew(null);
			return "unreachable";
		}
	}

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

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CorruptedHistory_AcksWithEmptyCheckpointRatherThanThrowing()
	{
		// DR-1: more than the just-added marker present, but no ExecutionStarted ever recorded.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowReplayState corrupted = new([new StepCompletedRecord { EventId = 0, TaskScheduledId = 0 }]);
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = corrupted,
			NewMessages = [new WorkflowMessage { Event = new StepCompletedRecord { EventId = -1, TaskScheduledId = 0 }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } }],
		};

		ScriptedWorkflowDefinition definition = new((_, _) => throw new InvalidOperationException("must not run"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		Assert.Empty(request.StepMessages);
		Assert.Empty(request.TimerMessages);
		Assert.Empty(request.WorkflowMessages);
		Assert.Null(request.NewExecution);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task MessageForPurgedInstance_AcksWithEmptyCheckpointRatherThanThrowing()
	{
		// DR-2: nothing but the just-added marker present, and this message isn't ExecutionStarted.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = new WorkflowReplayState(),
			NewMessages = [new WorkflowMessage { Event = new StepCompletedRecord { EventId = -1, TaskScheduledId = 0 }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } }],
		};

		ScriptedWorkflowDefinition definition = new((_, _) => throw new InvalidOperationException("must not run"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		Assert.Empty(request.WorkflowMessages);
		Assert.Empty(request.StepMessages);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RewindAlongsideOtherMessagesAtTerminalInstance_DropsTheWholeBatch()
	{
		// DR-3. A Failed instance, the only one a rewind revives, is exempt.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowReplayState terminalState = new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance },
			new ExecutionCompletedRecord { EventId = 1, Status = WorkflowStatus.Completed, Result = "\"done\"" },
		]);
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = terminalState,
			NewMessages =
			[
				new WorkflowMessage { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = instance },
				new WorkflowMessage { Event = new StepCompletedRecord { EventId = -1, TaskScheduledId = 0 }, Instance = instance },
			],
		};

		ScriptedWorkflowDefinition definition = new((_, _) => throw new InvalidOperationException("must not run"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		Assert.DoesNotContain(request.ReplayState.NewEvents, e => e is ExecutionRewoundRecord);
		Assert.Empty(request.WorkflowMessages);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RewindAloneAtTerminalInstance_IsNotDropped()
	{
		// The complementary carve-out DR-3 leaves open — the only path that can revive a terminal instance.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowReplayState terminalState = new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance },
			new ExecutionCompletedRecord { EventId = 1, Status = WorkflowStatus.Completed, Result = "\"done\"" },
		]);
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = terminalState,
			NewMessages = [new WorkflowMessage { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = instance }],
		};

		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("re-completed"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		Assert.Contains(request.ReplayState.NewEvents, e => e is ExecutionRewoundRecord);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DuplicateGenesisMessage_KeepsOnlyTheFirst()
	{
		// DR-4.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = new WorkflowReplayState(),
			NewMessages =
			[
				new WorkflowMessage { Event = new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance }, Instance = instance },
				new WorkflowMessage { Event = new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance }, Instance = instance },
			],
		};

		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		Assert.Single(request.ReplayState.NewEvents, e => e is ExecutionStartedRecord);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StaleExecutionIdMessage_IsDropped()
	{
		// DR-5.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId currentInstance = new() { InstanceId = "inst-1", ExecutionId = "current-exec" };
		WorkflowReplayState state = new([new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = currentInstance }]);
		WorkflowInstanceId staleInstance = new() { InstanceId = "inst-1", ExecutionId = "stale-exec" };
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = state,
			NewMessages = [new WorkflowMessage { Event = new StepCompletedRecord { EventId = -1, TaskScheduledId = 0, Result = "\"stale\"" }, Instance = staleInstance }],
		};

		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		Assert.DoesNotContain(request.ReplayState.NewEvents, e => e is StepCompletedRecord);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NewInstance_ClaimedWithAnEventAheadOfItsStart_StartsAndAppliesTheEventAfterTheStart()
	{
		// A message that reached the inbox before the instance's start (a send racing the creation) sorts ahead of
		// the start in the claim. The batch must still start the instance, with the event after the start in the history.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowMessage raised = RaisedMessage("ahead");
		WorkflowMessage start = StartedMessage(instance);
		WorkflowWorkItem workItem = ClaimedBatch(raised, start);
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		Assert.Equal(["TurnStarted", "ExecutionStarted", "EventRaised:ahead"], HistoryHead(request, 3));

		// The claimed list is read again by the callers (the last rewind and rerun, the event links) and every claimed
		// message is still consumed, whether or not it was applied.
		Assert.Equal([raised, start], request.WorkItem.NewMessages);
		Assert.Equal(["m-1", "m-2"], request.WorkItem.ConsumedMessageIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NewInstance_ClaimedWithSeveralEventsAheadOfItsStart_KeepsThemInOrderAfterTheStart()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowMessage first = RaisedMessage("first");
		WorkflowMessage second = RaisedMessage("second");
		WorkflowMessage start = StartedMessage(instance);
		WorkflowWorkItem workItem = ClaimedBatch(first, second, start);
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		Assert.Equal(["TurnStarted", "ExecutionStarted", "EventRaised:first", "EventRaised:second"], HistoryHead(request, 4));
		Assert.Equal([first, second, start], request.WorkItem.NewMessages);
		Assert.Equal(["m-1", "m-2", "m-3"], request.WorkItem.ConsumedMessageIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NewInstance_ClaimedWithItsStartFirst_KeepsTheClaimOrder()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowMessage start = StartedMessage(instance);
		WorkflowMessage first = RaisedMessage("first");
		WorkflowMessage second = RaisedMessage("second");
		WorkflowWorkItem workItem = ClaimedBatch(start, first, second);
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		Assert.Equal(["TurnStarted", "ExecutionStarted", "EventRaised:first", "EventRaised:second"], HistoryHead(request, 4));
		Assert.Equal([start, first, second], request.WorkItem.NewMessages);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NewInstance_ClaimedWithTwoStartsBehindAnEvent_MovesOnlyTheFirstAndDropsTheDuplicate()
	{
		// DR-4: the second genesis is a duplicate. Only the first start moves to the front; the second stays where it is
		// and is dropped as a duplicate, whatever its place in the claim.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowMessage raised = RaisedMessage("ahead");
		WorkflowMessage first = StartedMessage(instance, "first");
		WorkflowMessage duplicate = StartedMessage(instance, "duplicate");
		WorkflowWorkItem workItem = ClaimedBatch(raised, first, duplicate);
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		Assert.Equal(["TurnStarted", "ExecutionStarted", "EventRaised:ahead"], HistoryHead(request, 3));
		ExecutionStartedRecord recorded = Assert.Single(request.ReplayState.Events.OfType<ExecutionStartedRecord>());
		Assert.Equal("first", recorded.Input);
		Assert.Equal(["m-1", "m-2", "m-3"], request.WorkItem.ConsumedMessageIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartedInstance_ClaimedWithAnEventAndADuplicateStart_AppliesTheEventAndDropsTheStart()
	{
		// The state already holds more than the just-added marker: nothing is reordered, the duplicate genesis is dropped
		// where it stands and the history keeps the start it already has.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowMessage raised = RaisedMessage("later");
		WorkflowMessage duplicate = StartedMessage(instance, "duplicate");
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = new WorkflowReplayState([new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Input = "original", Instance = instance }]),
			NewMessages = [raised, duplicate],
			ConsumedMessageIds = ["m-1", "m-2"],
		};
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		Assert.Equal(["TurnStarted", "EventRaised:later"], HistoryHead(request, 2));
		ExecutionStartedRecord recorded = Assert.Single(request.ReplayState.Events.OfType<ExecutionStartedRecord>());
		Assert.Equal("original", recorded.Input);
		Assert.Equal([raised, duplicate], request.WorkItem.NewMessages);
		Assert.Equal(["m-1", "m-2"], request.WorkItem.ConsumedMessageIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NewInstance_ClaimedWithOnlyStaleResponses_DiscardsThemAndStartsNothing()
	{
		// DR-2: with no start in the batch the messages are what a purged instance receives afterwards. The batch is
		// still discarded and every claimed message is still consumed.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowMessage stale = new() { Event = new StepCompletedRecord { EventId = -1, TaskScheduledId = 0 }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } };
		WorkflowMessage raised = RaisedMessage("stale");
		WorkflowWorkItem workItem = ClaimedBatch(stale, raised);
		ScriptedWorkflowDefinition definition = new((_, _) => throw new InvalidOperationException("must not run"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		Assert.Equal(["TurnStarted"], HistoryHead(request, 10));
		Assert.Null(request.ReplayState.ExecutionStartedEvent);
		Assert.Empty(request.WorkflowMessages);
		Assert.Equal(["m-1", "m-2"], request.WorkItem.ConsumedMessageIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NewInstance_ClaimedWithARewindAheadOfItsStart_StartsAndLeavesTheRewindUnapplied()
	{
		// A rewind aimed at an instance that has not started cannot be applied: the instance is still running when the
		// rewind is reached (DR-6). The claimed list is untouched, so the rewind the callers look for is still in it.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowMessage rewind = new() { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } };
		WorkflowMessage start = StartedMessage(instance);
		WorkflowWorkItem workItem = ClaimedBatch(rewind, start);
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		Assert.Equal(["TurnStarted", "ExecutionStarted"], HistoryHead(request, 2));
		Assert.DoesNotContain(request.ReplayState.Events, e => e is ExecutionRewoundRecord);
		Assert.Null(request.NewExecution);
		Assert.Equal([rewind, start], request.WorkItem.NewMessages);
		Assert.Equal(["m-1", "m-2"], request.WorkItem.ConsumedMessageIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NewInstance_ClaimedWithARerunAheadOfItsStart_StartsAndLeavesTheRerunUnapplied()
	{
		// A request to run again from a task needs a finished execution. Claimed ahead of the start it is consumed
		// without being appended (DR-8) and the instance starts.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowMessage rerun = new() { Event = new ExecutionRerunRecord { EventId = -1, FromSequenceNumber = 1, ExpectedExecutionId = "exec-1" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } };
		WorkflowMessage start = StartedMessage(instance);
		WorkflowWorkItem workItem = ClaimedBatch(rerun, start);
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		Assert.Equal(["TurnStarted", "ExecutionStarted"], HistoryHead(request, 2));
		Assert.DoesNotContain(request.ReplayState.Events, e => e is ExecutionRerunRecord);
		Assert.Null(request.NewExecution);
		Assert.Equal([rerun, start], request.WorkItem.NewMessages);
		Assert.Equal(["m-1", "m-2"], request.WorkItem.ConsumedMessageIds);
	}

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

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RewindAloneAtTerminalInstance_MintsNewExecutionAndSelfTriggerMessage()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowReplayState terminalState = new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance },
			new ExecutionCompletedRecord { EventId = 0, Status = WorkflowStatus.Failed },
		]);
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = terminalState,
			NewMessages = [new WorkflowMessage { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = instance }],
		};
		ScriptedWorkflowDefinition definition = new((_, _) => throw new InvalidOperationException("must not run — a rewind pass never invokes the workflow body"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		Assert.NotNull(request.NewExecution);
		Assert.Equal(WorkflowNewExecutionReason.Rewind, request.NewExecution!.Reason);
		Assert.NotEqual("exec-1", request.NewExecution.NewExecutionId);

		ExecutionStartedRecord seedStart = Assert.IsType<ExecutionStartedRecord>(Assert.Single(request.NewExecution.SeedState.NewEvents, e => e is ExecutionStartedRecord));
		Assert.Equal(request.NewExecution.NewExecutionId, seedStart.Instance!.ExecutionId);
		Assert.DoesNotContain(request.NewExecution.SeedState.NewEvents, e => e is ExecutionCompletedRecord);
		Assert.Contains(request.NewExecution.SeedState.NewEvents, e => e is TurnCompletedRecord);

		// No failed sub-workflow survived the strip, so the only outbound message is the dummy self-trigger,
		// targeting the freshly-minted execution — never added to history (DR-6 already consumes it on arrival).
		WorkflowMessage message = Assert.Single(request.WorkflowMessages);
		ExecutionRewoundRecord dummy = Assert.IsType<ExecutionRewoundRecord>(message.Event);
		Assert.Equal(string.Empty, dummy.Reason);
		Assert.Equal("inst-1", message.Instance.InstanceId);
		Assert.Equal(request.NewExecution.NewExecutionId, message.Instance.ExecutionId);

		// The ORIGINAL, terminal execution is left as-is beyond this batch's own marker + rewind-trigger events —
		// routed through NewExecution, not a delta-append onto the terminal state.
		Assert.DoesNotContain(request.ReplayState.NewEvents, e => e is ExecutionStartedRecord);
		Assert.Contains(request.ReplayState.NewEvents, e => e is ExecutionRewoundRecord);

		// The seed's full shape, pinned exactly — a cloned ExecutionStarted, then this batch's own
		// TurnStarted marker and triggering ExecutionRewound carried over from the terminal execution's
		// events, then the terminal TurnCompleted marker. Guards against a future change to marker
		// handling silently altering what the store receives.
		Assert.Collection(
			request.NewExecution.SeedState.NewEvents,
			e => Assert.IsType<ExecutionStartedRecord>(e),
			e => Assert.IsType<TurnStartedRecord>(e),
			e => Assert.IsType<ExecutionRewoundRecord>(e),
			e => Assert.IsType<TurnCompletedRecord>(e));

		// The TurnStarted marker and the triggering ExecutionRewound are the exact same object instances
		// in both the old execution's ReplayState.NewEvents and the new execution's SeedState.NewEvents — a
		// deliberate shared-reference decision (see TranslateRewind's remarks), not an oversight, safe because
		// WorkflowEvent is never mutated after construction.
		Assert.Same(request.ReplayState.NewEvents[0], request.NewExecution.SeedState.NewEvents[1]);
		Assert.Same(request.ReplayState.NewEvents[1], request.NewExecution.SeedState.NewEvents[2]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_StripsFailedTaskAndItsSchedulingRecord()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowReplayState terminalState = new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance },
			new StepScheduledRecord { EventId = 0, Name = "A" },
			new StepFailedRecord { EventId = 1, TaskScheduledId = 0, Reason = "boom" },
			new ExecutionCompletedRecord { EventId = 2, Status = WorkflowStatus.Failed },
		]);
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = terminalState,
			NewMessages = [new WorkflowMessage { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = instance }],
		};
		ScriptedWorkflowDefinition definition = new((_, _) => throw new InvalidOperationException("must not run"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		IReadOnlyList<WorkflowEvent> seedEvents = request.NewExecution!.SeedState.NewEvents;
		Assert.DoesNotContain(seedEvents, e => e is StepScheduledRecord);
		Assert.DoesNotContain(seedEvents, e => e is StepFailedRecord);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_RetainsASuccessfullyCompletedTask()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowReplayState terminalState = new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance },
			new StepScheduledRecord { EventId = 0, Name = "A" },
			new StepCompletedRecord { EventId = 1, TaskScheduledId = 0, Result = "\"ok\"" },
			new StepScheduledRecord { EventId = 2, Name = "B" },
			new StepFailedRecord { EventId = 3, TaskScheduledId = 2, Reason = "boom" },
			new ExecutionCompletedRecord { EventId = 4, Status = WorkflowStatus.Failed },
		]);
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = terminalState,
			NewMessages = [new WorkflowMessage { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = instance }],
		};
		ScriptedWorkflowDefinition definition = new((_, _) => throw new InvalidOperationException("must not run"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		IReadOnlyList<WorkflowEvent> seedEvents = request.NewExecution!.SeedState.NewEvents;
		Assert.Contains(seedEvents, e => e is StepScheduledRecord scheduled && scheduled.Name == "A");
		Assert.Contains(seedEvents, e => e is StepCompletedRecord);
		Assert.DoesNotContain(seedEvents, e => e is StepScheduledRecord scheduled && scheduled.Name == "B");
		Assert.DoesNotContain(seedEvents, e => e is StepFailedRecord);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_RetainsAPinnedVersion()
	{
		// VersionRecordedRecord has no dedicated case in TranslateRewind -- this pins down that the default branch's
		// generic passthrough is genuinely exercised for it, not merely asserted by reading the switch.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowReplayState terminalState = new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance },
			new VersionRecordedRecord { EventId = 0, VersionKey = "feature-x", Value = "v1" },
			new StepScheduledRecord { EventId = 1, Name = "A" },
			new StepFailedRecord { EventId = 2, TaskScheduledId = 1, Reason = "boom" },
			new ExecutionCompletedRecord { EventId = 3, Status = WorkflowStatus.Failed },
		]);
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = terminalState,
			NewMessages = [new WorkflowMessage { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = instance }],
		};
		ScriptedWorkflowDefinition definition = new((_, _) => throw new InvalidOperationException("must not run"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		IReadOnlyList<WorkflowEvent> seedEvents = request.NewExecution!.SeedState.NewEvents;
		VersionRecordedRecord carried = Assert.IsType<VersionRecordedRecord>(Assert.Single(seedEvents, e => e is VersionRecordedRecord));
		Assert.Equal("feature-x", carried.VersionKey);
		Assert.Equal("v1", carried.Value);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_RetainsFailedSubWorkflowCreatedEventAndEmitsChildRewindMessage()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowReplayState terminalState = new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance },
			new SubWorkflowCreatedRecord { EventId = 0, InstanceId = "child-1", Name = "Child" },
			new SubWorkflowFailedRecord { EventId = 1, TaskScheduledId = 0, Reason = "child failed" },
			new ExecutionCompletedRecord { EventId = 2, Status = WorkflowStatus.Failed },
		]);
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = terminalState,
			NewMessages = [new WorkflowMessage { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = instance }],
		};
		ScriptedWorkflowDefinition definition = new((_, _) => throw new InvalidOperationException("must not run"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		IReadOnlyList<WorkflowEvent> seedEvents = request.NewExecution!.SeedState.NewEvents;
		Assert.Contains(seedEvents, e => e is SubWorkflowCreatedRecord);
		Assert.DoesNotContain(seedEvents, e => e is SubWorkflowFailedRecord);

		// The recursive child message, not the terminal-leaf dummy, since a failed sub-workflow survived.
		WorkflowMessage message = Assert.Single(request.WorkflowMessages);
		ExecutionRewoundRecord childRewind = Assert.IsType<ExecutionRewoundRecord>(message.Event);
		Assert.Equal("retry", childRewind.Reason);
		Assert.Equal(request.NewExecution!.NewExecutionId, childRewind.ParentExecutionId);
		Assert.Equal("child-1", childRewind.InstanceId);
		Assert.Equal("child-1", message.Instance.InstanceId);
		Assert.Null(message.Instance.ExecutionId);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_KeepsWhetherTheInstanceIsHidden(bool isHidden)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowReplayState failedState = new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance, IsHidden = isHidden },
			new ExecutionCompletedRecord { EventId = 0, Status = WorkflowStatus.Failed },
		]);
		ScriptedWorkflowDefinition definition = new((_, _) => throw new InvalidOperationException("must not run"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(FailedInstanceRewindWorkItem(failedState), definition, ct).ConfigureAwait(true);

		ExecutionStartedRecord seedStart = Assert.Single(request.NewExecution!.SeedState.NewEvents.OfType<ExecutionStartedRecord>());
		Assert.Equal(isHidden, seedStart.IsHidden);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_StripsAContinueAsNewRecord_ViaTheExecutionCompletedSubtypeMatch()
	{
		// ContinueAsNewRecord : ExecutionCompletedRecord — the strip's `case ExecutionCompletedRecord:` is a type
		// pattern, so it must also match this subtype without an explicit case of its own. Pins that behavior
		// directly, since a future refactor to `case ExecutionCompletedRecord { Status: not ContinuedAsNew }:`
		// (narrowing the match to exact status) would silently stop stripping this case.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowReplayState continuedState = new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance },
			new ContinueAsNewRecord { EventId = 0, Result = "next", Status = WorkflowStatus.ContinuedAsNew },
		]);
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = continuedState,
			NewMessages = [new WorkflowMessage { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = instance }],
		};
		ScriptedWorkflowDefinition definition = new((_, _) => throw new InvalidOperationException("must not run"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		Assert.NotNull(request.NewExecution);
		Assert.DoesNotContain(request.NewExecution!.SeedState.NewEvents, e => e is ContinueAsNewRecord);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_SuspendedInstance_IsAllowed()
	{
		// The gate is "!= Running", not "terminal" — a Suspended-but-still-live instance is rewindable too,
		// rather than narrowing it to only completed/failed/terminated instances.
		// A failed task is included so this test proves TWO things at once, not just "rewind runs": the strip
		// still applies at a non-terminal instance, AND the surviving ExecutionSuspendedRecord is carried forward
		// unchanged into the new execution's seed — meaning the rewound execution itself starts Suspended, not
		// Running, a genuinely surprising (but correct, see TranslateRewind's remarks) outcome.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowReplayState suspendedState = new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance },
			new StepScheduledRecord { EventId = 0, Name = "A" },
			new StepFailedRecord { EventId = 1, TaskScheduledId = 0, Reason = "boom" },
			new ExecutionSuspendedRecord { EventId = 2, Reason = "paused" },
		]);
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = suspendedState,
			NewMessages = [new WorkflowMessage { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = instance }],
		};
		ScriptedWorkflowDefinition definition = new((_, _) => throw new InvalidOperationException("must not run"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		Assert.NotNull(request.NewExecution);
		Assert.Equal(WorkflowNewExecutionReason.Rewind, request.NewExecution!.Reason);

		IReadOnlyList<WorkflowEvent> seedEvents = request.NewExecution.SeedState.NewEvents;
		Assert.DoesNotContain(seedEvents, e => e is StepScheduledRecord);
		Assert.DoesNotContain(seedEvents, e => e is StepFailedRecord);
		Assert.Contains(seedEvents, e => e is ExecutionSuspendedRecord);
		Assert.Equal(WorkflowStatus.Suspended, request.NewExecution.SeedState.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RewindMessageAtRunningInstance_IsNotTreatedAsARewindTrigger()
	{
		// DR-6's existing gate: an ExecutionRewound arriving while Running has already been applied (the dummy
		// self-trigger case) — it must be consumed, not re-processed as a fresh rewind request.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowReplayState runningState = new([new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance }]);
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = runningState,
			NewMessages = [new WorkflowMessage { Event = new ExecutionRewoundRecord { EventId = -1, Reason = string.Empty }, Instance = instance }],
		};
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		Assert.Null(request.NewExecution);
		Assert.DoesNotContain(request.ReplayState.NewEvents, e => e is ExecutionRewoundRecord);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_ReceiveTimeoutPendingAtRewind_StillTimesOutInTheNewExecution()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			Task<string> approval = context.ReceiveEvent<string>("approve", TimeSpan.FromHours(1));
			await context.ScheduleStep<string>("Work", null).ConfigureAwait(true);
			try
			{
				return await approval.ConfigureAwait(true);
			}
			catch (EventReceiveTimeoutException)
			{
				return "timed out";
			}
		});

		WorkflowCheckpointRequest started = await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct).ConfigureAwait(true);
		WorkflowMessage work = Assert.Single(started.StepMessages);
		WorkflowMessage workFailed = new() { Event = new StepFailedRecord { EventId = -1, TaskScheduledId = work.Event.EventId, Reason = "boom" }, Instance = work.Instance };

		WorkflowCheckpointRequest failed = await RunSingleBatchAsync(NextTurn(started, workFailed), definition, ct).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, failed.ReplayState.Status);

		WorkflowMessage rewind = new() { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } };
		WorkflowCheckpointRequest rewound = await RunSingleBatchAsync(NextTurn(failed, rewind), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest retried = await RunSingleBatchAsync(NextTurn(rewound, [.. rewound.WorkflowMessages]), definition, ct).ConfigureAwait(true);

		WorkflowMessage retriedWork = Assert.Single(retried.StepMessages);
		WorkflowMessage workCompleted = new() { Event = new StepCompletedRecord { EventId = -1, TaskScheduledId = retriedWork.Event.EventId, Result = "\"ok\"" }, Instance = retriedWork.Instance };
		WorkflowCheckpointRequest waiting = await RunSingleBatchAsync(NextTurn(retried, workCompleted), definition, ct).ConfigureAwait(true);

		// The hour passes: every timer either execution queued comes due, including the one addressed to the old one.
		WorkflowCheckpointRequest due = await RunSingleBatchAsync(NextTurn(waiting, [.. started.TimerMessages, .. rewound.TimerMessages]), definition, ct).ConfigureAwait(true);

		ExecutionCompletedRecord completed = Assert.Single(due.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>());
		Assert.Equal(WorkflowStatus.Completed, completed.Status);
		Assert.Equal("timed out", completed.Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_QueuesOnlyTimersHistoryHasNotSeenFire_ForTheNewExecution()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		DateTime fireAt = new(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
		WorkflowReplayState terminalState = new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance },
			new TimerCreatedRecord { EventId = 0, FireAt = fireAt },
			new TimerCreatedRecord { EventId = 1, FireAt = fireAt.AddHours(1) },
			new TimerFiredRecord { EventId = -1, TimerId = 0, FireAt = fireAt },
			new ExecutionCompletedRecord { EventId = 2, Status = WorkflowStatus.Failed },
		]);
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = terminalState,
			NewMessages = [new WorkflowMessage { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = instance }],
		};
		ScriptedWorkflowDefinition definition = new((_, _) => throw new InvalidOperationException("must not run"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		WorkflowMessage queued = Assert.Single(request.TimerMessages);
		TimerFiredRecord timer = Assert.IsType<TimerFiredRecord>(queued.Event);
		Assert.Equal(1, timer.TimerId);
		Assert.Equal(fireAt.AddHours(1), timer.FireAt);
		Assert.Equal("inst-1", queued.Instance.InstanceId);
		Assert.Equal(request.NewExecution!.NewExecutionId, queued.Instance.ExecutionId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_KeepsTheStartDeadline_SoTheNewExecutionReplaysItsTimer()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		DateTime deadline = new(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
		WorkflowReplayState terminalState = new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance, Deadline = deadline },
			new TimerCreatedRecord { EventId = 0, FireAt = deadline, IsExecutionDeadline = true },
			new StepScheduledRecord { EventId = 1, Name = "A" },
			new StepFailedRecord { EventId = -1, TaskScheduledId = 1, Reason = "boom" },
			new ExecutionCompletedRecord { EventId = 2, Status = WorkflowStatus.Failed },
		]);
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = terminalState,
			NewMessages = [new WorkflowMessage { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = instance }],
		};
		ScriptedWorkflowDefinition definition = new(async (context, _) => await context.ScheduleStep<string>("A", null).ConfigureAwait(true));

		WorkflowCheckpointRequest rewound = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest retried = await RunSingleBatchAsync(NextTurn(rewound, [.. rewound.WorkflowMessages]), definition, ct).ConfigureAwait(true);

		Assert.DoesNotContain(retried.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
		Assert.Equal(1, Assert.Single(retried.StepMessages).Event.EventId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_ClaimedWithADueTimer_IsAppliedAndQueuesTheTimerAgain()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		DateTime fireAt = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
		WorkflowReplayState failedState = new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance },
			new TimerCreatedRecord { EventId = 0, FireAt = fireAt },
			new ExecutionCompletedRecord { EventId = 1, Status = WorkflowStatus.Failed },
		]);

		// A store hands a claim out oldest first, so the timer that came due precedes the rewind.
		WorkflowMessage due = new() { Event = new TimerFiredRecord { EventId = -1, TimerId = 0, FireAt = fireAt }, Instance = instance };
		ScriptedWorkflowDefinition definition = new((_, _) => throw new InvalidOperationException("must not run"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(FailedInstanceRewindWorkItem(failedState, due), definition, ct).ConfigureAwait(true);

		Assert.NotNull(request.NewExecution);
		Assert.Equal(WorkflowNewExecutionReason.Rewind, request.NewExecution.Reason);
		Assert.DoesNotContain(request.NewExecution.SeedState.NewEvents, e => e is TimerFiredRecord);
		WorkflowMessage queued = Assert.Single(request.TimerMessages);
		Assert.Equal(0, Assert.IsType<TimerFiredRecord>(queued.Event).TimerId);
		Assert.Equal(request.NewExecution.NewExecutionId, queued.Instance.ExecutionId);
	}

	[Theory]
	[InlineData(WorkflowEventType.StepCompleted)]
	[InlineData(WorkflowEventType.SubWorkflowCompleted)]
	[InlineData(WorkflowEventType.EntityCallCompleted)]
	[InlineData(WorkflowEventType.EntityLockGranted)]
	[InlineData(WorkflowEventType.EventRaised)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_ClaimedWithWhatAWaitNeeds_CompletesThatWaitInTheNewExecution(WorkflowEventType arrival)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		(WorkflowEvent recorded, WorkflowEvent arrived, Func<WorkflowRunContext, Task<string>> wait) = OutstandingWait(arrival);

		// Failed with the wait still open, as a poisoned workflow is; what it waits for reached the inbox afterwards.
		WorkflowReplayState failedState = new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance },
			recorded,
			new ExecutionCompletedRecord { EventId = -1, Status = WorkflowStatus.Failed },
		]);
		ScriptedWorkflowDefinition definition = new(async (context, _) => await wait(context).ConfigureAwait(true));

		WorkflowCheckpointRequest rewound = await RunSingleBatchAsync(FailedInstanceRewindWorkItem(failedState, new WorkflowMessage { Event = arrived, Instance = instance }), definition, ct).ConfigureAwait(true);

		Assert.NotNull(rewound.NewExecution);
		WorkflowCheckpointRequest retried = await RunSingleBatchAsync(NextTurn(rewound, [.. rewound.WorkflowMessages]), definition, ct).ConfigureAwait(true);

		ExecutionCompletedRecord completed = Assert.Single(retried.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>());
		Assert.Equal(WorkflowStatus.Completed, completed.Status);
		Assert.Equal("ok", completed.Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_ClaimedWithRequestsAimedAtTheFailedExecution_DoesNotCarryThemOver()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowInstanceId target = new() { InstanceId = "inst-1" };
		WorkflowReplayState failedState = new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance },
			new ExecutionCompletedRecord { EventId = 0, Status = WorkflowStatus.Failed },
		]);
		WorkflowWorkItem workItem = FailedInstanceRewindWorkItem(
			failedState,
			new WorkflowMessage { Event = new ExecutionSuspendedRecord { EventId = -1, Reason = "pause" }, Instance = target },
			new WorkflowMessage { Event = new ExecutionResumedRecord { EventId = -1, Reason = "go" }, Instance = target },
			new WorkflowMessage { Event = new ExecutionTerminatedRecord { EventId = -1, Input = "stop" }, Instance = target });
		ScriptedWorkflowDefinition definition = new((_, _) => throw new InvalidOperationException("must not run"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		Assert.NotNull(request.NewExecution);
		Assert.DoesNotContain(request.NewExecution.SeedState.NewEvents, e => e is ExecutionSuspendedRecord or ExecutionResumedRecord or ExecutionTerminatedRecord);
		Assert.Equal(WorkflowStatus.Running, request.NewExecution.SeedState.Status);
	}

	[Theory]
	[InlineData(WorkflowEventType.StepCompleted)]
	[InlineData(WorkflowEventType.SubWorkflowCompleted)]
	[InlineData(WorkflowEventType.EntityCallCompleted)]
	[InlineData(WorkflowEventType.EntityLockGranted)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_ResultArrivingAfterwards_CompletesThatWaitInTheNewExecution(WorkflowEventType arrival)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		(WorkflowEvent recorded, WorkflowEvent arrived, Func<WorkflowRunContext, Task<string>> wait) = OutstandingWait(arrival);
		WorkflowReplayState failedState = new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance },
			recorded,
			new ExecutionCompletedRecord { EventId = -1, Status = WorkflowStatus.Failed },
		]);
		ScriptedWorkflowDefinition definition = new(async (context, _) => await wait(context).ConfigureAwait(true));

		WorkflowCheckpointRequest rewound = await RunSingleBatchAsync(FailedInstanceRewindWorkItem(failedState), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest retried = await RunSingleBatchAsync(NextTurn(rewound, [.. rewound.WorkflowMessages]), definition, ct).ConfigureAwait(true);

		// The result is still addressed to the execution that asked for it.
		WorkflowCheckpointRequest answered = await RunSingleBatchAsync(NextTurn(retried, new WorkflowMessage { Event = arrived, Instance = instance }), definition, ct).ConfigureAwait(true);

		ExecutionCompletedRecord completed = Assert.Single(answered.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>());
		Assert.Equal(WorkflowStatus.Completed, completed.Status);
		Assert.Equal("ok", completed.Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RewoundExecution_TakesOnlyTaskResultsFromTheExecutionsItWasRewoundFrom()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId current = new() { InstanceId = "inst-1", ExecutionId = "exec-2" };
		WorkflowInstanceId rewoundFrom = current with { ExecutionId = "exec-1" };
		WorkflowEvent[] results =
		[
			new StepCompletedRecord { EventId = -1, TaskScheduledId = 0 },
			new StepFailedRecord { EventId = -1, TaskScheduledId = 1 },
			new SubWorkflowCompletedRecord { EventId = -1, TaskScheduledId = 2 },
			new SubWorkflowFailedRecord { EventId = -1, TaskScheduledId = 3 },
			new EntityCallCompletedRecord { EventId = -1, TaskScheduledId = 4 },
			new EntityCallFailedRecord { EventId = -1, TaskScheduledId = 5 },
			new EntityLockGrantedRecord { EventId = -1, TaskScheduledId = 6 },
		];
		TimerFiredRecord timer = new() { EventId = -1, TimerId = 7, FireAt = DateTime.UnixEpoch };
		StepCompletedRecord unrelated = new() { EventId = -1, TaskScheduledId = 8 };
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = new WorkflowReplayState([new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = current, RewoundFromExecutionIds = ["exec-1"] }]),
			NewMessages =
			[
				.. results.Select(result => new WorkflowMessage { Event = result, Instance = rewoundFrom }),
				new WorkflowMessage { Event = timer, Instance = rewoundFrom },
				new WorkflowMessage { Event = unrelated, Instance = current with { ExecutionId = "exec-0" } },
			],
		};
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		Assert.All(results, result => Assert.Contains(result, request.ReplayState.NewEvents));
		Assert.DoesNotContain(request.ReplayState.NewEvents, e => ReferenceEquals(e, timer) || ReferenceEquals(e, unrelated));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_ListsEveryExecutionItWasRewoundFrom_OldestFirst()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowReplayState failedState = new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance, RewoundFromExecutionIds = ["exec-0"] },
			new ExecutionCompletedRecord { EventId = 0, Status = WorkflowStatus.Failed },
		]);
		ScriptedWorkflowDefinition definition = new((_, _) => throw new InvalidOperationException("must not run"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(FailedInstanceRewindWorkItem(failedState), definition, ct).ConfigureAwait(true);

		ExecutionStartedRecord seedStart = Assert.Single(request.NewExecution!.SeedState.NewEvents.OfType<ExecutionStartedRecord>());
		Assert.Equal(["exec-0", "exec-1"], seedStart.RewoundFromExecutionIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ContinueAsNew_FromARewoundExecution_DoesNotCopyTheListForward()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-2" };
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = new WorkflowReplayState(),
			NewMessages = [new WorkflowMessage { Event = new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance, RewoundFromExecutionIds = ["exec-1"] }, Instance = instance }],
		};
		ScriptedWorkflowDefinition definition = new((context, input) =>
		{
			if (input is null)
			{
				context.ContinueAsNew("next");
			}

			return Task.FromResult<string?>("done");
		});

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		ExecutionStartedRecord seedStart = Assert.Single(request.NewExecution!.SeedState.NewEvents.OfType<ExecutionStartedRecord>());
		Assert.Null(seedStart.RewoundFromExecutionIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_SuspendedInstance_SettlesInsteadOfRewindingItselfAgain()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowInstanceId target = new() { InstanceId = "inst-1" };
		WorkflowReplayState suspendedState = new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance },
			new StepScheduledRecord { EventId = 0, Name = "A" },
			new StepFailedRecord { EventId = -1, TaskScheduledId = 0, Reason = "boom" },
			new ExecutionSuspendedRecord { EventId = -1, Reason = "paused" },
		]);
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = suspendedState,
			NewMessages = [new WorkflowMessage { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = target }],
		};
		ScriptedWorkflowDefinition definition = new(async (context, _) => await context.ScheduleStep<string>("A", null).ConfigureAwait(true));

		WorkflowCheckpointRequest settled = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		// A store hands out next whatever a turn queued for its own instance. Bounded, so a loop fails instead of hanging.
		for (int turn = 0; turn < 3 && settled.WorkflowMessages.Count > 0; turn++)
		{
			settled = await RunSingleBatchAsync(NextTurn(settled, [.. settled.WorkflowMessages]), definition, ct).ConfigureAwait(true);
		}

		Assert.Empty(settled.WorkflowMessages);
		Assert.NotNull(settled.NewExecution);
		Assert.Equal(WorkflowStatus.Suspended, settled.NewExecution.SeedState.Status);

		WorkflowMessage resume = new() { Event = new ExecutionResumedRecord { EventId = -1, Reason = "go" }, Instance = target };
		WorkflowCheckpointRequest resumed = await RunSingleBatchAsync(NextTurn(settled, resume), definition, ct).ConfigureAwait(true);

		Assert.Null(resumed.NewExecution);
		Assert.Equal(WorkflowStatus.Running, resumed.ReplayState.Status);
		Assert.Equal(0, Assert.Single(resumed.StepMessages).Event.EventId);
	}

	[Theory]
	[InlineData(1, false)]
	[InlineData(2, false)]
	[InlineData(1, true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_RetriedStepThatSpentEveryAttempt_GetsItsWholeBudgetAgain(int rewinds, bool suspendedWhenItFirstFails)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId target = new() { InstanceId = "inst-1" };
		StepRetryPolicy retry = new(TimeSpan.FromSeconds(1), maxAttempts: 2);
		ScriptedWorkflowDefinition definition = new((context, _) => context.RetryAsync(retry, () => context.ScheduleStep<string>("DoWork", null)));

		WorkflowCheckpointRequest first = await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest waiting;
		if (suspendedWhenItFirstFails)
		{
			// The body sees the failure, and starts the delay, only in the turn that resumes it.
			WorkflowMessage suspend = new() { Event = new ExecutionSuspendedRecord { EventId = -1, Reason = "paused" }, Instance = target };
			WorkflowCheckpointRequest suspended = await RunSingleBatchAsync(NextTurn(first, suspend), definition, ct).ConfigureAwait(true);
			WorkflowCheckpointRequest held = await RunSingleBatchAsync(NextTurn(suspended, FailedStep(first)), definition, ct).ConfigureAwait(true);
			WorkflowMessage resume = new() { Event = new ExecutionResumedRecord { EventId = -1, Reason = "go" }, Instance = target };
			waiting = await RunSingleBatchAsync(NextTurn(held, resume), definition, ct).ConfigureAwait(true);
		}
		else
		{
			waiting = await RunSingleBatchAsync(NextTurn(first, FailedStep(first)), definition, ct).ConfigureAwait(true);
		}

		WorkflowCheckpointRequest second = await RunSingleBatchAsync(NextTurn(waiting, [.. waiting.TimerMessages]), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest latest = await RunSingleBatchAsync(NextTurn(second, FailedStep(second)), definition, ct).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, latest.ReplayState.Status);

		for (int rewind = 1; rewind <= rewinds; rewind++)
		{
			WorkflowMessage request = new() { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = target };
			WorkflowCheckpointRequest rewound = await RunSingleBatchAsync(NextTurn(latest, request), definition, ct).ConfigureAwait(true);
			WorkflowCheckpointRequest again = await RunSingleBatchAsync(NextTurn(rewound, [.. rewound.WorkflowMessages]), definition, ct).ConfigureAwait(true);

			Assert.DoesNotContain(again.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
			StepScheduledRecord scheduled = Assert.IsType<StepScheduledRecord>(Assert.Single(again.StepMessages).Event);
			Assert.Equal(rewind * 2, scheduled.EventId);
			Assert.Equal(1, scheduled.Attempt);

			// The whole budget: a failure of the attempt run again is followed by a delay and a second attempt.
			WorkflowCheckpointRequest delayed = await RunSingleBatchAsync(NextTurn(again, FailedStep(again)), definition, ct).ConfigureAwait(true);
			Assert.DoesNotContain(delayed.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
			Assert.Equal(1, Assert.Single(delayed.ReplayState.NewEvents.OfType<TimerCreatedRecord>()).RetryAttempt);

			WorkflowCheckpointRequest retried = await RunSingleBatchAsync(NextTurn(delayed, [.. delayed.TimerMessages]), definition, ct).ConfigureAwait(true);
			Assert.Equal(2, Assert.IsType<StepScheduledRecord>(Assert.Single(retried.StepMessages).Event).Attempt);

			latest = await RunSingleBatchAsync(NextTurn(retried, rewind < rewinds ? FailedStep(retried) : CompletedStep(retried)), definition, ct).ConfigureAwait(true);
			Assert.Equal(rewind < rewinds ? WorkflowStatus.Failed : WorkflowStatus.Completed, latest.ReplayState.Status);
		}

		Assert.Equal(WorkflowStatus.Completed, latest.ReplayState.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_RetriedStepRecordedWithoutAttemptNumbers_RunsOnlyItsLastAttemptAgain()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		StepRetryPolicy retry = new(TimeSpan.FromSeconds(1), maxAttempts: 2);
		ScriptedWorkflowDefinition definition = new((context, _) => context.RetryAsync(retry, () => context.ScheduleStep<string>("DoWork", null)));
		WorkflowCheckpointRequest first = await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest waiting = await RunSingleBatchAsync(NextTurn(first, FailedStep(first)), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest second = await RunSingleBatchAsync(NextTurn(waiting, [.. waiting.TimerMessages]), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest failed = await RunSingleBatchAsync(NextTurn(second, FailedStep(second)), definition, ct).ConfigureAwait(true);

		// The same history as a worker without the property wrote it.
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = new WorkflowReplayState(failed.ReplayState.Events.Select(WithoutRetryAttempt)),
			NewMessages = [new WorkflowMessage { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } }],
		};
		WorkflowCheckpointRequest rewound = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest again = await RunSingleBatchAsync(NextTurn(rewound, [.. rewound.WorkflowMessages]), definition, ct).ConfigureAwait(true);

		Assert.Equal(2, Assert.IsType<StepScheduledRecord>(Assert.Single(again.StepMessages).Event).Attempt);

		WorkflowCheckpointRequest spent = await RunSingleBatchAsync(NextTurn(again, FailedStep(again)), definition, ct).ConfigureAwait(true);

		Assert.Empty(spent.TimerMessages);
		Assert.Equal(WorkflowStatus.Failed, spent.ReplayState.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_RestartsTheIntervalsAndTheRetryTimeoutFromTheRewind()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FixedTimeProvider started = new(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
		FixedTimeProvider later = new(new DateTimeOffset(2026, 1, 1, 2, 0, 0, TimeSpan.Zero));
		StepRetryPolicy retry = new(TimeSpan.FromSeconds(1), maxAttempts: 3) { BackoffCoefficient = 2, RetryTimeout = TimeSpan.FromHours(1) };
		ScriptedWorkflowDefinition definition = new((context, _) => context.RetryAsync(retry, () => context.ScheduleStep<string>("DoWork", null)));

		WorkflowCheckpointRequest latest = await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct, timeProvider: started).ConfigureAwait(true);
		for (int attempt = 1; attempt < 3; attempt++)
		{
			WorkflowCheckpointRequest waiting = await RunSingleBatchAsync(NextTurn(latest, FailedStep(latest)), definition, ct, timeProvider: started).ConfigureAwait(true);
			latest = await RunSingleBatchAsync(NextTurn(waiting, [.. waiting.TimerMessages]), definition, ct, timeProvider: started).ConfigureAwait(true);
		}

		WorkflowCheckpointRequest failed = await RunSingleBatchAsync(NextTurn(latest, FailedStep(latest)), definition, ct, timeProvider: started).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, failed.ReplayState.Status);

		WorkflowMessage rewind = new() { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } };
		WorkflowCheckpointRequest rewound = await RunSingleBatchAsync(NextTurn(failed, rewind), definition, ct, timeProvider: later).ConfigureAwait(true);
		WorkflowCheckpointRequest again = await RunSingleBatchAsync(NextTurn(rewound, [.. rewound.WorkflowMessages]), definition, ct, timeProvider: later).ConfigureAwait(true);
		WorkflowCheckpointRequest delayed = await RunSingleBatchAsync(NextTurn(again, FailedStep(again)), definition, ct, timeProvider: later).ConfigureAwait(true);

		TimerCreatedRecord delay = Assert.Single(delayed.ReplayState.NewEvents.OfType<TimerCreatedRecord>());
		Assert.Equal(later.GetUtcNow().UtcDateTime + TimeSpan.FromSeconds(1), delay.FireAt);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_ParallelRetriedStepsThatBothSpentEveryAttempt_BothGetTheirWholeBudgetAgain()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		StepRetryPolicy retry = new(TimeSpan.FromSeconds(1), maxAttempts: 2);
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			Task<string?> a = context.RetryAsync(retry, () => context.ScheduleStep<string>("A", null));
			Task<string?> b = context.RetryAsync(retry, () => context.ScheduleStep<string>("B", null));
			await Task.WhenAll(a, b).ConfigureAwait(true);
			return "done";
		});

		WorkflowCheckpointRequest first = await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest waiting = await RunSingleBatchAsync(NextTurn(first, FailedSteps(first)), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest second = await RunSingleBatchAsync(NextTurn(waiting, [.. waiting.TimerMessages]), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest failed = await RunSingleBatchAsync(NextTurn(second, FailedSteps(second)), definition, ct).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, failed.ReplayState.Status);

		WorkflowMessage rewind = new() { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } };
		WorkflowCheckpointRequest rewound = await RunSingleBatchAsync(NextTurn(failed, rewind), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest again = await RunSingleBatchAsync(NextTurn(rewound, [.. rewound.WorkflowMessages]), definition, ct).ConfigureAwait(true);

		Assert.Equal([1, 1], again.StepMessages.Select(message => Assert.IsType<StepScheduledRecord>(message.Event).Attempt!.Value));

		WorkflowCheckpointRequest delayed = await RunSingleBatchAsync(NextTurn(again, FailedSteps(again)), definition, ct).ConfigureAwait(true);

		Assert.Equal(2, delayed.TimerMessages.Count);
		Assert.DoesNotContain(delayed.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_ARetriedAttemptWhoseStepsFailedTurnsApart_KeepsTheWholeAttempt()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		StepRetryPolicy retry = new(TimeSpan.FromSeconds(1), maxAttempts: 2);
		ScriptedWorkflowDefinition definition = new((context, _) => context.RetryAsync(retry, async () =>
		{
			Task<string> x = context.ScheduleStep<string>("X", null);
			Task<string> y = context.ScheduleStep<string>("Y", null);
			await Task.WhenAll(x, y).ConfigureAwait(true);
			return "done";
		}));

		WorkflowCheckpointRequest first = await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct).ConfigureAwait(true);
		WorkflowInstanceId instance = first.StepMessages[0].Instance;
		WorkflowCheckpointRequest xFailed = await RunSingleBatchAsync(NextTurn(first, new WorkflowMessage { Event = new StepFailedRecord { EventId = -1, TaskScheduledId = 0, Reason = "boom" }, Instance = instance }), definition, ct).ConfigureAwait(true);

		// The delay follows Y, a turn after X failed.
		WorkflowCheckpointRequest waiting = await RunSingleBatchAsync(NextTurn(xFailed, new WorkflowMessage { Event = new StepCompletedRecord { EventId = -1, TaskScheduledId = 1 }, Instance = instance }), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest second = await RunSingleBatchAsync(NextTurn(waiting, [.. waiting.TimerMessages]), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest failed = await RunSingleBatchAsync(NextTurn(second, FailedSteps(second)), definition, ct).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, failed.ReplayState.Status);

		WorkflowMessage rewind = new() { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } };
		WorkflowCheckpointRequest rewound = await RunSingleBatchAsync(NextTurn(failed, rewind), definition, ct).ConfigureAwait(true);

		Assert.Contains(rewound.NewExecution!.SeedState.Events, e => e is StepFailedRecord { TaskScheduledId: 0 });

		WorkflowCheckpointRequest again = await RunSingleBatchAsync(NextTurn(rewound, [.. rewound.WorkflowMessages]), definition, ct).ConfigureAwait(true);

		Assert.DoesNotContain(again.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
		Assert.Equal([3, 4], again.StepMessages.Select(message => message.Event.EventId));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_AfterARetriedStepSucceeded_RunsOnlyTheLaterFailureAgain()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		StepRetryPolicy retry = new(TimeSpan.FromSeconds(1), maxAttempts: 2);
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			await context.RetryAsync(retry, () => context.ScheduleStep<string>("Flaky", null)).ConfigureAwait(true);
			return await context.ScheduleStep<string>("Next", null).ConfigureAwait(true);
		});

		WorkflowCheckpointRequest first = await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest waiting = await RunSingleBatchAsync(NextTurn(first, FailedStep(first)), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest second = await RunSingleBatchAsync(NextTurn(waiting, [.. waiting.TimerMessages]), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest next = await RunSingleBatchAsync(NextTurn(second, CompletedStep(second)), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest failed = await RunSingleBatchAsync(NextTurn(next, FailedStep(next)), definition, ct).ConfigureAwait(true);

		WorkflowMessage rewind = new() { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } };
		WorkflowCheckpointRequest rewound = await RunSingleBatchAsync(NextTurn(failed, rewind), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest again = await RunSingleBatchAsync(NextTurn(rewound, [.. rewound.WorkflowMessages]), definition, ct).ConfigureAwait(true);

		Assert.DoesNotContain(again.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
		Assert.Equal("Next", Assert.IsType<StepScheduledRecord>(Assert.Single(again.StepMessages).Event).Name);

		WorkflowCheckpointRequest done = await RunSingleBatchAsync(NextTurn(again, CompletedStep(again)), definition, ct).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, done.ReplayState.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_RetriedSubWorkflowThatSpentEveryAttempt_RewindsOnlyTheLastChild()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		StepRetryPolicy retry = new(TimeSpan.FromSeconds(1), maxAttempts: 2);
		ScriptedWorkflowDefinition definition = new((context, _) => context.CreateRetryableSubWorkflowAsync<string>("Child", null, "child-1", null, retry));
		static WorkflowMessage ChildFailed(int taskId, WorkflowInstanceId parent) => new() { Event = new SubWorkflowFailedRecord { EventId = -1, TaskScheduledId = taskId, Reason = "boom" }, Instance = parent };

		WorkflowCheckpointRequest first = await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest waiting = await RunSingleBatchAsync(NextTurn(first, ChildFailed(0, instance)), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest second = await RunSingleBatchAsync(NextTurn(waiting, [.. waiting.TimerMessages]), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest failed = await RunSingleBatchAsync(NextTurn(second, ChildFailed(2, instance)), definition, ct).ConfigureAwait(true);

		WorkflowMessage rewind = new() { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } };
		WorkflowCheckpointRequest rewound = await RunSingleBatchAsync(NextTurn(failed, rewind), definition, ct).ConfigureAwait(true);

		WorkflowMessage childRewind = Assert.Single(rewound.WorkflowMessages);
		Assert.Equal("child-1:attempt-2", childRewind.Instance.InstanceId);

		WorkflowMessage childDone = new()
		{
			Event = new SubWorkflowCompletedRecord { EventId = -1, TaskScheduledId = 2, Result = "\"ok\"" },
			Instance = instance with { ExecutionId = rewound.NewExecution!.NewExecutionId },
		};
		WorkflowCheckpointRequest done = await RunSingleBatchAsync(NextTurn(rewound, childDone), definition, ct).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, done.ReplayState.Status);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_SuspendedInstanceClaimedWithAnotherMessage_RewindsAndKeepsTheMessage(bool rewindFirst)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowInstanceId target = new() { InstanceId = "inst-1" };
		WorkflowMessage rewind = new() { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = target };
		WorkflowMessage go = new() { Event = new EventRaisedRecord { EventId = -1, Name = "go", Input = "\"gone\"" }, Instance = instance };
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = SuspendedAfterAFailedStep(instance),
			NewMessages = rewindFirst ? [rewind, go] : [go, rewind],
		};
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			return await context.ReceiveEvent<string>("go").ConfigureAwait(true);
		});

		WorkflowCheckpointRequest rewound = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);
		Assert.NotNull(rewound.NewExecution);
		Assert.Empty(rewound.WorkflowMessages);

		WorkflowMessage resume = new() { Event = new ExecutionResumedRecord { EventId = -1, Reason = "go" }, Instance = target };
		WorkflowCheckpointRequest resumed = await RunSingleBatchAsync(NextTurn(rewound, resume), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest done = await RunSingleBatchAsync(NextTurn(resumed, CompletedStep(resumed)), definition, ct).ConfigureAwait(true);

		ExecutionCompletedRecord completed = Assert.Single(done.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>());
		Assert.Equal(WorkflowStatus.Completed, completed.Status);
		Assert.Equal("gone", completed.Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_RetriedSubWorkflowThatSpentEveryAttempt_GetsItsWholeBudgetAgain()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		StepRetryPolicy retry = new(TimeSpan.FromSeconds(1), maxAttempts: 2);
		ScriptedWorkflowDefinition definition = new((context, _) => context.CreateRetryableSubWorkflowAsync<string>("Child", null, "child-1", null, retry));
		static WorkflowMessage ChildFailed(int taskId, WorkflowInstanceId parent) => new() { Event = new SubWorkflowFailedRecord { EventId = -1, TaskScheduledId = taskId, Reason = "boom" }, Instance = parent };

		WorkflowCheckpointRequest first = await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest waiting = await RunSingleBatchAsync(NextTurn(first, ChildFailed(0, instance)), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest second = await RunSingleBatchAsync(NextTurn(waiting, [.. waiting.TimerMessages]), definition, ct).ConfigureAwait(true);
		WorkflowCheckpointRequest failed = await RunSingleBatchAsync(NextTurn(second, ChildFailed(2, instance)), definition, ct).ConfigureAwait(true);

		WorkflowMessage rewind = new() { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } };
		WorkflowCheckpointRequest rewound = await RunSingleBatchAsync(NextTurn(failed, rewind), definition, ct).ConfigureAwait(true);

		// The rewound child fails again, which counts as the first attempt of a new budget.
		WorkflowInstanceId rewoundParent = instance with { ExecutionId = rewound.NewExecution!.NewExecutionId };
		WorkflowCheckpointRequest delayed = await RunSingleBatchAsync(NextTurn(rewound, ChildFailed(2, rewoundParent)), definition, ct).ConfigureAwait(true);

		Assert.DoesNotContain(delayed.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);

		WorkflowCheckpointRequest next = await RunSingleBatchAsync(NextTurn(delayed, [.. delayed.TimerMessages]), definition, ct).ConfigureAwait(true);

		Assert.Equal("child-1:attempt-3", Assert.Single(next.WorkflowMessages).Instance.InstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_SuspendedInstanceClaimedWithATerminate_TerminatesInsteadOfRewinding()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = SuspendedAfterAFailedStep(instance),
			NewMessages =
			[
				new WorkflowMessage { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } },
				new WorkflowMessage { Event = new ExecutionTerminatedRecord { EventId = -1, Input = "stop" }, Instance = instance },
			],
		};
		ScriptedWorkflowDefinition definition = new(async (context, _) => await context.ScheduleStep<string>("A", null).ConfigureAwait(true));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(workItem, definition, ct).ConfigureAwait(true);

		Assert.Null(request.NewExecution);
		Assert.Equal(WorkflowStatus.Terminated, Assert.Single(request.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>()).Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_AfterAHandledFailure_RunsOnlyTheLaterFailureAgain()
	{
		ScriptedWorkflowDefinition definition = CompensatedThen("B");
		WorkflowCheckpointRequest failed = await RunTurnsAsync(definition, [Fails(0)], [Succeeds(1)], [Fails(2)]).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, failed.ReplayState.Status);

		(WorkflowCheckpointRequest rewound, WorkflowCheckpointRequest again) = await RewindAndRunAsync(failed, definition).ConfigureAwait(true);

		Assert.Contains(rewound.NewExecution!.SeedState.Events, e => e is StepFailedRecord { TaskScheduledId: 0 });
		Assert.DoesNotContain(again.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
		StepScheduledRecord scheduled = Assert.IsType<StepScheduledRecord>(Assert.Single(again.StepMessages).Event);
		Assert.Equal("B", scheduled.Name);
		Assert.Equal(2, scheduled.EventId);

		WorkflowCheckpointRequest done = await RunSingleBatchAsync(NextTurn(again, CompletedStep(again)), definition, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, done.ReplayState.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_AFailureCompensatedAndRethrown_IsKeptAndFailsTheSameWay()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			try
			{
				return await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			}
			catch (StepFailedException)
			{
				await context.ScheduleStep<string>("Undo", null).ConfigureAwait(true);
				throw;
			}
		});
		WorkflowCheckpointRequest failed = await RunTurnsAsync(definition, [Fails(0)], [Succeeds(1)]).ConfigureAwait(true);
		ExecutionCompletedRecord first = Assert.Single(failed.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>());

		(_, WorkflowCheckpointRequest again) = await RewindAndRunAsync(failed, definition).ConfigureAwait(true);

		Assert.Empty(again.StepMessages);
		ExecutionCompletedRecord second = Assert.Single(again.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>());
		Assert.Equal(WorkflowStatus.Failed, second.Status);
		Assert.Equal(first.Result, second.Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_AFailureHandledInOneBranch_RunsOnlyTheOtherBranchAgain()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			async Task<string> HandledAsync()
			{
				try
				{
					return await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
				}
				catch (StepFailedException)
				{
					return await context.ScheduleStep<string>("Undo", null).ConfigureAwait(true);
				}
			}

			Task<string> handled = HandledAsync();
			Task<string> other = context.ScheduleStep<string>("B", null);
			await Task.WhenAll(handled, other).ConfigureAwait(true);
			return "done";
		});
		WorkflowCheckpointRequest failed = await RunTurnsAsync(definition, [Fails(0)], [Succeeds(2)], [Fails(1)]).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, failed.ReplayState.Status);

		(_, WorkflowCheckpointRequest again) = await RewindAndRunAsync(failed, definition).ConfigureAwait(true);

		Assert.DoesNotContain(again.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
		Assert.Equal("B", Assert.IsType<StepScheduledRecord>(Assert.Single(again.StepMessages).Event).Name);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_FailuresTheWorkflowHandledTogether_AreBothKept()
	{
		// Only the second failure resumes the workflow, but what it then does needs the first one too.
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			Task<string> a = context.ScheduleStep<string>("A", null);
			Task<string> b = context.ScheduleStep<string>("B", null);
			try
			{
				await Task.WhenAll(a, b).ConfigureAwait(true);
			}
			catch (StepFailedException)
			{
				await context.ScheduleStep<string>("Undo", null).ConfigureAwait(true);
			}

			return await context.ScheduleStep<string>("Last", null).ConfigureAwait(true);
		});
		WorkflowCheckpointRequest failed = await RunTurnsAsync(definition, [Fails(0), Fails(1)], [Succeeds(2)], [Fails(3)]).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, failed.ReplayState.Status);

		(_, WorkflowCheckpointRequest again) = await RewindAndRunAsync(failed, definition).ConfigureAwait(true);

		Assert.DoesNotContain(again.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
		Assert.Equal("Last", Assert.IsType<StepScheduledRecord>(Assert.Single(again.StepMessages).Event).Name);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_ABranchThatWentOnWhileTheOtherFailed_RunsTheFailureAgain(bool failsFirst)
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			async Task<string> ChainAsync()
			{
				await context.ScheduleStep<string>("B", null).ConfigureAwait(true);
				return await context.ScheduleStep<string>("B2", null).ConfigureAwait(true);
			}

			Task<string> a = context.ScheduleStep<string>("A", null);
			Task<string> chain = ChainAsync();
			await Task.WhenAll(a, chain).ConfigureAwait(true);
			return "done";
		});
		WorkflowCheckpointRequest failed = await RunTurnsAsync(
			definition,
			[failsFirst ? Fails(0) : Succeeds(1)],
			[failsFirst ? Succeeds(1) : Fails(0)],
			[Succeeds(2)]).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, failed.ReplayState.Status);

		(_, WorkflowCheckpointRequest again) = await RewindAndRunAsync(failed, definition).ConfigureAwait(true);

		Assert.DoesNotContain(again.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
		StepScheduledRecord scheduled = Assert.IsType<StepScheduledRecord>(Assert.Single(again.StepMessages).Event);
		Assert.Equal("A", scheduled.Name);
		Assert.Equal(0, scheduled.EventId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_ARetriedCallTheWorkflowHandled_IsNotCalledAgain()
	{
		StepRetryPolicy retry = new(TimeSpan.FromSeconds(1), maxAttempts: 2);
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			try
			{
				await context.RetryAsync(retry, () => context.ScheduleStep<string>("A", null)).ConfigureAwait(true);
			}
			catch (StepFailedException)
			{
				await context.ScheduleStep<string>("Undo", null).ConfigureAwait(true);
			}

			return await context.ScheduleStep<string>("B", null).ConfigureAwait(true);
		});
		WorkflowCheckpointRequest waiting = await RunTurnsAsync(definition, [Fails(0)]).ConfigureAwait(true);
		WorkflowCheckpointRequest second = await RunSingleBatchAsync(NextTurn(waiting, [.. waiting.TimerMessages]), definition, TestContext.Current.CancellationToken).ConfigureAwait(true);
		WorkflowCheckpointRequest undoing = await RunSingleBatchAsync(NextTurn(second, Fails(2)), definition, TestContext.Current.CancellationToken).ConfigureAwait(true);
		WorkflowCheckpointRequest last = await RunSingleBatchAsync(NextTurn(undoing, Succeeds(3)), definition, TestContext.Current.CancellationToken).ConfigureAwait(true);
		WorkflowCheckpointRequest failed = await RunSingleBatchAsync(NextTurn(last, Fails(4)), definition, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, failed.ReplayState.Status);

		(_, WorkflowCheckpointRequest again) = await RewindAndRunAsync(failed, definition).ConfigureAwait(true);

		Assert.DoesNotContain(again.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
		Assert.Equal("B", Assert.IsType<StepScheduledRecord>(Assert.Single(again.StepMessages).Event).Name);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_AHandledSubWorkflowFailure_DoesNotRewindTheChild()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			try
			{
				await context.CreateSubWorkflow<string>("Child", null, "child-1", null).ConfigureAwait(true);
			}
			catch (SubWorkflowFailedException)
			{
				// Carried on without it.
			}

			return await context.ScheduleStep<string>("B", null).ConfigureAwait(true);
		});
		WorkflowMessage childFailed = new() { Event = new SubWorkflowFailedRecord { EventId = -1, TaskScheduledId = 0, Reason = "boom" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } };
		WorkflowCheckpointRequest failed = await RunTurnsAsync(definition, [childFailed], [Fails(1)]).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, failed.ReplayState.Status);

		(WorkflowCheckpointRequest rewound, WorkflowCheckpointRequest again) = await RewindAndRunAsync(failed, definition).ConfigureAwait(true);

		Assert.Equal("inst-1", Assert.Single(rewound.WorkflowMessages).Instance.InstanceId);
		Assert.Equal("B", Assert.IsType<StepScheduledRecord>(Assert.Single(again.StepMessages).Event).Name);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_AHistoryTheWorkflowNoLongerReplays_KeepsTheFailuresWorkFollowed()
	{
		WorkflowCheckpointRequest failed = await RunTurnsAsync(CompensatedThen("B"), [Fails(0)], [Succeeds(1)], [Fails(2)]).ConfigureAwait(true);
		CapturingLogger logger = new();

		// The code changed what runs last, so the history as it stands no longer replays.
		(_, WorkflowCheckpointRequest again) = await RewindAndRunAsync(failed, CompensatedThen("Replacement"), logger).ConfigureAwait(true);

		Assert.Contains(logger.Entries, e => e.EventId.Id == 1212);
		Assert.DoesNotContain(again.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
		Assert.Equal("Replacement", Assert.IsType<StepScheduledRecord>(Assert.Single(again.StepMessages).Event).Name);
	}

	/// <summary>Builds a workflow that runs <c>A</c>, compensates with <c>Undo</c> if it fails, and then runs <paramref name="last"/>.</summary>
	private static ScriptedWorkflowDefinition CompensatedThen(string last)
		=> new(async (context, _) =>
		{
			try
			{
				await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			}
			catch (StepFailedException)
			{
				await context.ScheduleStep<string>("Undo", null).ConfigureAwait(true);
			}

			return await context.ScheduleStep<string>(last, null).ConfigureAwait(true);
		});

	/// <summary>Starts <c>inst-1</c> and delivers each of <paramref name="turns"/> to it in a turn of its own.</summary>
	private static async Task<WorkflowCheckpointRequest> RunTurnsAsync(WorkflowDefinition definition, params WorkflowMessage[][] turns)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowCheckpointRequest latest = await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct).ConfigureAwait(false);
		foreach (WorkflowMessage[] messages in turns)
		{
			latest = await RunSingleBatchAsync(NextTurn(latest, messages), definition, ct).ConfigureAwait(false);
		}

		return latest;
	}

	/// <summary>Rewinds a failed <c>inst-1</c> and runs the first turn of the new execution.</summary>
	private static async Task<(WorkflowCheckpointRequest Rewound, WorkflowCheckpointRequest Again)> RewindAndRunAsync(WorkflowCheckpointRequest failed, WorkflowDefinition definition, ILogger? logger = null)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowMessage rewind = new() { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } };
		WorkflowCheckpointRequest rewound = await RunSingleBatchAsync(NextTurn(failed, rewind), definition, ct, logger: logger).ConfigureAwait(false);
		WorkflowCheckpointRequest again = await RunSingleBatchAsync(NextTurn(rewound, [.. rewound.WorkflowMessages]), definition, ct).ConfigureAwait(false);

		return (rewound, again);
	}

	/// <summary>Builds the failure of task <paramref name="taskId"/> of <c>inst-1</c>.</summary>
	private static WorkflowMessage Fails(int taskId)
		=> new() { Event = new StepFailedRecord { EventId = -1, TaskScheduledId = taskId, Reason = "boom" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } };

	/// <summary>Builds the completion of task <paramref name="taskId"/> of <c>inst-1</c>.</summary>
	private static WorkflowMessage Succeeds(int taskId)
		=> new() { Event = new StepCompletedRecord { EventId = -1, TaskScheduledId = taskId, Result = "\"ok\"" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } };

	/// <summary>Builds the history of an instance suspended after its one step failed.</summary>
	private static WorkflowReplayState SuspendedAfterAFailedStep(WorkflowInstanceId instance)
		=> new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance },
			new StepScheduledRecord { EventId = 0, Name = "A" },
			new ExecutionSuspendedRecord { EventId = -1, Reason = "paused" },
			new StepFailedRecord { EventId = -1, TaskScheduledId = 0, Reason = "boom" },
		]);

	/// <summary>Builds the failure of the one step <paramref name="request"/> queued.</summary>
	private static WorkflowMessage FailedStep(WorkflowCheckpointRequest request)
	{
		WorkflowMessage work = Assert.Single(request.StepMessages);
		return new() { Event = new StepFailedRecord { EventId = -1, TaskScheduledId = work.Event.EventId, Reason = "boom" }, Instance = work.Instance };
	}

	/// <summary>Builds the failure of every step <paramref name="request"/> queued.</summary>
	private static WorkflowMessage[] FailedSteps(WorkflowCheckpointRequest request)
		=> [.. request.StepMessages.Select(work => new WorkflowMessage { Event = new StepFailedRecord { EventId = -1, TaskScheduledId = work.Event.EventId, Reason = "boom" }, Instance = work.Instance })];

	/// <summary>Copies a delay timer as a worker without attempt numbers recorded it; any other event is returned as it is.</summary>
	private static WorkflowEvent WithoutRetryAttempt(WorkflowEvent recorded)
		=> recorded is TimerCreatedRecord timer
			? new TimerCreatedRecord { EventId = timer.EventId, FireAt = timer.FireAt, Timestamp = timer.Timestamp }
			: recorded;

	/// <summary>Builds the completion of the one step <paramref name="request"/> queued.</summary>
	private static WorkflowMessage CompletedStep(WorkflowCheckpointRequest request)
	{
		WorkflowMessage work = Assert.Single(request.StepMessages);
		return new() { Event = new StepCompletedRecord { EventId = -1, TaskScheduledId = work.Event.EventId, Result = "\"ok\"" }, Instance = work.Instance };
	}

	/// <summary>Builds what a store hands out for a failed <c>inst-1</c> once it is rewound: what was already waiting, then the rewind.</summary>
	private static WorkflowWorkItem FailedInstanceRewindWorkItem(WorkflowReplayState failedState, params WorkflowMessage[] waiting)
		=> new()
		{
			InstanceId = "inst-1",
			ReplayState = failedState,
			NewMessages = [.. waiting, new WorkflowMessage { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } }],
		};

	/// <summary>Describes one kind of wait at task id zero: the history that opened it, what ends it, and the code awaiting it.</summary>
	private static (WorkflowEvent Recorded, WorkflowEvent Arrived, Func<WorkflowRunContext, Task<string>> Wait) OutstandingWait(WorkflowEventType arrival)
		=> arrival switch
		{
			WorkflowEventType.StepCompleted => (
				new StepScheduledRecord { EventId = 0, Name = "A" },
				new StepCompletedRecord { EventId = -1, TaskScheduledId = 0, Result = "\"ok\"" },
				context => context.ScheduleStep<string>("A", null)),
			WorkflowEventType.SubWorkflowCompleted => (
				new SubWorkflowCreatedRecord { EventId = 0, Name = "Child", InstanceId = "child-1" },
				new SubWorkflowCompletedRecord { EventId = -1, TaskScheduledId = 0, Result = "\"ok\"" },
				context => context.CreateSubWorkflow<string>("Child", null, "child-1", null)),
			WorkflowEventType.EntityCallCompleted => (
				new EntityCallScheduledRecord { EventId = 0, InstanceId = "@counter@a", Name = "get" },
				new EntityCallCompletedRecord { EventId = -1, TaskScheduledId = 0, Result = "\"ok\"" },
				context => context.CallEntity<string>("@counter@a", "get", null)),
			WorkflowEventType.EntityLockGranted => (
				new EntityLockRequestedRecord { EventId = 0, LockSet = ["@counter@a"], ReplyToInstanceId = "inst-1", TaskScheduledId = 0 },
				new EntityLockGrantedRecord { EventId = -1, TaskScheduledId = 0 },
				async context =>
				{
					IAsyncDisposable section = await context.LockEntities(["@counter@a"]).ConfigureAwait(true);
					await section.DisposeAsync().ConfigureAwait(true);
					return "ok";
				}),
			WorkflowEventType.EventRaised => (
				new TurnCompletedRecord { EventId = -1 },
				new EventRaisedRecord { EventId = -1, Name = "go", Input = "\"ok\"" },
				context => context.ReceiveEvent<string>("go")),
			_ => throw new ArgumentOutOfRangeException(nameof(arrival), arrival, "No wait is described for this event type."),
		};

	/// <summary>Builds the work item a store hands out once <paramref name="request"/> is checkpointed and <paramref name="messages"/> arrive.</summary>
	private static WorkflowWorkItem NextTurn(WorkflowCheckpointRequest request, params WorkflowMessage[] messages)
		=> new()
		{
			InstanceId = request.WorkItem.InstanceId,
			ReplayState = new WorkflowReplayState(request.NewExecution?.SeedState.Events ?? request.ReplayState.Events),
			NewMessages = [.. messages],
		};

	private static Task<WorkflowWorkItem?> StubFetch(TimeSpan timeout, CancellationToken cancellationToken) => Task.FromResult<WorkflowWorkItem?>(null);

	private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => now;
	}

	private sealed class SlowCheckpointRecorder(TimeSpan holdOpenFor)
	{
		private readonly TaskCompletionSource _completed = new();

		public List<WorkflowCheckpointRequest> Requests { get; } = [];

		public Task Completed => _completed.Task;

		public async Task Handle(WorkflowCheckpointRequest request)
		{
			Requests.Add(request);
			await Task.Delay(holdOpenFor).ConfigureAwait(false);
			_completed.TrySetResult();
		}
	}

	private static Task StubCheckpoint(WorkflowCheckpointRequest request) => Task.CompletedTask;

	private static Func<TimeSpan, CancellationToken, Task<WorkflowWorkItem?>> FetchOnce(WorkflowWorkItem item)
	{
		int served = 0;
		return (_, _) => Task.FromResult(Interlocked.Exchange(ref served, 1) == 0 ? item : null);
	}

	private static RegisteredInstanceCatalog<WorkflowDefinition> CatalogFor(WorkflowDefinition definition)
	{
		RegisteredInstanceCatalog<WorkflowDefinition> catalog = new();
		catalog.Add(new InstanceFactory<WorkflowDefinition>("TestWorkflow", version: null, _ => definition));
		return catalog;
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Use_MiddlewareWrapsTheWorkflowBody_AndObservesTheDefinitionAndReplayState()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));

		bool ranBeforeBody = false;
		bool sawActionsAfterBody = false;
		WorkflowDefinition? observedDefinition = null;
		WorkflowReplayState? observedState = null;

		CheckpointRecorder recorder = new();
		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow")), recorder.Handle, CatalogFor(definition));
		dispatcher.Use(async (context, next) =>
		{
			observedDefinition = context.GetProperty<WorkflowDefinition>();
			observedState = context.GetProperty<WorkflowReplayState>();
			ranBeforeBody = context.GetProperty<IReadOnlyList<WorkflowAction>>() is null;

			await next().ConfigureAwait(false);

			// The terminal stage stashes the actions, so they are only visible on the way back out.
			sawActionsAfterBody = context.GetProperty<IReadOnlyList<WorkflowAction>>() is not null;
		});

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		_ = await recorder.FirstRequest.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.True(ranBeforeBody);
		Assert.True(sawActionsAfterBody);
		Assert.Same(definition, observedDefinition);
		Assert.NotNull(observedState);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Use_WithScopeFactory_ExposesScopedProviderToMiddleware()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();

		IServiceProvider? observed = null;
		CheckpointRecorder recorder = new();
		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow")), recorder.Handle, CatalogFor(definition))
		{
			ServiceScopeFactory = provider.GetRequiredService<IServiceScopeFactory>(),
		};
		dispatcher.Use((context, next) =>
		{
			observed = context.GetProperty<IServiceProvider>();
			return next();
		});

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		_ = await recorder.FirstRequest.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.NotNull(observed);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Use_WithoutScopeFactory_LeavesProviderUnset()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));

		bool middlewareRan = false;
		IServiceProvider? observed = null;
		CheckpointRecorder recorder = new();
		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow")), recorder.Handle, CatalogFor(definition));
		dispatcher.Use((context, next) =>
		{
			middlewareRan = true;
			observed = context.GetProperty<IServiceProvider>();
			return next();
		});

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		_ = await recorder.FirstRequest.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.True(middlewareRan);
		Assert.Null(observed);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Use_ChainedContinueAsNew_InvokesMiddlewareOncePerGeneration_NotOncePerBatch()
	{
		// The batch still checkpoints exactly once, but a continue-as-new runs a genuinely new
		// generation with its own definition instance and replay state. Middleware that ran only once per batch
		// would under-report every generation after the first.
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowDefinition definition = new((context, input) =>
		{
			if (input is null)
			{
				context.ContinueAsNew("carried-input");
			}

			return Task.FromResult<string?>("done");
		});

		int middlewareInvocations = 0;
		CheckpointRecorder recorder = new();
		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow")), recorder.Handle, CatalogFor(definition));
		dispatcher.Use(async (_, next) =>
		{
			Interlocked.Increment(ref middlewareInvocations);
			await next().ConfigureAwait(false);
		});

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		_ = await recorder.FirstRequest.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.Single(recorder.Requests);
		Assert.Equal(2, middlewareInvocations);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Use_MiddlewareShortCircuits_WorkflowBodyNeverRuns_ButTheBatchStillCheckpoints()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		bool bodyRan = false;
		ScriptedWorkflowDefinition definition = new((_, _) =>
		{
			bodyRan = true;
			return Task.FromResult<string?>("done");
		});

		CheckpointRecorder recorder = new();
		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow")), recorder.Handle, CatalogFor(definition));
		dispatcher.Use((_, _) => Task.CompletedTask);

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowCheckpointRequest request = await recorder.FirstRequest.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.False(bodyRan);

		// No actions, so no completion is invented for a turn that never happened — but the batch is still
		// checkpointed, so its messages are consumed exactly once rather than redelivered forever.
		Assert.DoesNotContain(request.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
		Assert.Null(request.NewExecution);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_NewInstanceCompletes_LogsTurnStartedAndCompleted_UnderACorrelationScope()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		CapturingLogger logger = new();
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));
		WorkflowWorkItem workItem = NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow");

		await RunSingleBatchAsync(workItem, definition, ct, logger: logger).ConfigureAwait(true);

		Assert.Contains(logger.Entries, e => e.EventId.Id == 1202 && e.Message.Contains("TestWorkflow", StringComparison.Ordinal));
		Assert.Contains(logger.Entries, e => e.EventId.Id == 1203 && e.Message.Contains("completed", StringComparison.Ordinal));

		// Every entry above was written while the scope DispatchScope pushes was active — the whole point of
		// pushing {InstanceId, ExecutionId} once per batch rather than threading the ids through every call site.
		// A brand-new instance's claim carries no confirmed ExecutionId of its own yet (that only exists inside
		// the ExecutionStarted record its NewMessages carry), so the scope's value is whatever the work item
		// itself reports — asserted against that field directly rather than the "exec-1" the history event uses.
		IReadOnlyDictionary<string, object?> scope = Assert.Single(logger.Scopes);
		Assert.Equal("inst-1", scope["InstanceId"]);
		Assert.Equal(workItem.ExecutionId, scope["ExecutionId"]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_WorkflowBodyThrows_LogsTurnFailed()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		CapturingLogger logger = new();

		// Task.FromException, not a synchronous throw: the executor only converts an already-faulted body Task
		// into a Failed completion (WorkflowReplayExecutor.Execute's IsFaulted branch) — a throw that escapes
		// Execute() synchronously instead propagates out of the dispatcher entirely and is never checkpointed.
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromException<string?>(new InvalidOperationException("boom")));

		await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct, logger: logger).ConfigureAwait(true);

		Assert.Contains(logger.Entries, e => e.EventId.Id == 1204 && e.Level == LogLevel.Warning);
		Assert.Contains(logger.Entries, e => e.EventId.Id == 1203 && e.Message.Contains("failed", StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_CorruptedHistory_LogsBatchDiscarded()
	{
		// Same DR-1 scenario as CorruptedHistory_AcksWithEmptyCheckpointRatherThanThrowing — the workflow body
		// never runs, so this is the only path that can reach WorkflowBatchDiscarded rather than a turn outcome.
		CancellationToken ct = TestContext.Current.CancellationToken;
		CapturingLogger logger = new();
		WorkflowReplayState corrupted = new([new StepCompletedRecord { EventId = 0, TaskScheduledId = 0 }]);
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = corrupted,
			NewMessages = [new WorkflowMessage { Event = new StepCompletedRecord { EventId = -1, TaskScheduledId = 0 }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } }],
		};
		ScriptedWorkflowDefinition definition = new((_, _) => throw new InvalidOperationException("must not run"));

		await RunSingleBatchAsync(workItem, definition, ct, logger: logger).ConfigureAwait(true);

		Assert.Contains(logger.Entries, e => e.EventId.Id == 1205);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_RewindAtTerminalInstance_LogsTurnRewound()
	{
		// Same scenario as RewindAloneAtTerminalInstance_IsNotDropped — a rewind's own branch checkpoints and
		// returns before the per-generation loop, so it needs its own log assertion rather than sharing 1203/1204.
		CancellationToken ct = TestContext.Current.CancellationToken;
		CapturingLogger logger = new();
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowReplayState terminalState = new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance },
			new ExecutionCompletedRecord { EventId = 1, Status = WorkflowStatus.Completed, Result = "\"done\"" },
		]);
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = terminalState,
			NewMessages = [new WorkflowMessage { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = instance }],
		};
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("re-completed"));

		await RunSingleBatchAsync(workItem, definition, ct, logger: logger).ConfigureAwait(true);

		Assert.Contains(logger.Entries, e => e.EventId.Id == 1206 && e.Message.Contains("TestWorkflow", StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_GetStatusThrows_TurnStillCheckpoints()
	{
		// A throwing custom-status hook is a workflow-author bug in an optional, non-deterministic callback -- it
		// must not fail the whole turn the way an unhandled exception from the body itself would.
		CancellationToken ct = TestContext.Current.CancellationToken;
		CapturingLogger logger = new();
		ScriptedWorkflowDefinition definition = new(
			(_, _) => Task.FromResult<string?>("done"),
			getStatus: () => throw new InvalidOperationException("status hook boom"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct, logger: logger).ConfigureAwait(true);

		Assert.Null(request.CustomStatus);
		Assert.Contains(logger.Entries, e => e.EventId.Id == 1207 && e.Level == LogLevel.Warning);
	}

	private static WorkflowMessage StartedMessage(WorkflowInstanceId instance, string? input = null)
		=> new() { Event = new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Input = input, Instance = instance }, Instance = instance };

	// A client-raised event addresses the instance only: it carries no execution id.
	private static WorkflowMessage RaisedMessage(string name)
		=> new() { Event = new EventRaisedRecord { EventId = -1, Name = name }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } };

	// The first batch of an instance nobody has checkpointed yet: a replay state with no history, the messages in claim order.
	private static WorkflowWorkItem ClaimedBatch(params WorkflowMessage[] claim)
		=> new()
		{
			InstanceId = "inst-1",
			ReplayState = new WorkflowReplayState(),
			NewMessages = claim,
			ConsumedMessageIds = [.. claim.Select((_, index) => "m-" + (index + 1).ToString(CultureInfo.InvariantCulture))],
		};

	// The first records the batch added to the history, by kind (an event also by name), so the order reads at a glance.
	private static IReadOnlyList<string> HistoryHead(WorkflowCheckpointRequest request, int count)
		=> [.. request.ReplayState.NewEvents.Take(count).Select(e => e is EventRaisedRecord raised ? "EventRaised:" + raised.Name : e.EventType.ToString())];

	private static WorkflowWorkItem NewInstanceWorkItem(string instanceId, string executionId, string workflowName, string? input = null, ParentWorkflowInfo? parent = null)
	{
		WorkflowInstanceId instance = new() { InstanceId = instanceId, ExecutionId = executionId };
		return new WorkflowWorkItem
		{
			InstanceId = instanceId,
			ReplayState = new WorkflowReplayState(),
			NewMessages =
			[
				new WorkflowMessage
				{
					Event = new ExecutionStartedRecord { EventId = -1, Name = workflowName, Input = input, Instance = instance, Parent = parent },
					Instance = instance,
				},
			],
		};
	}

	private static async Task<WorkflowCheckpointRequest> RunSingleBatchAsync(WorkflowWorkItem workItem, WorkflowDefinition definition, CancellationToken cancellationToken, CheckpointRecorder? recorder = null, ILogger? logger = null, TimeProvider? timeProvider = null)
	{
		recorder ??= new CheckpointRecorder();
		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(workItem), recorder.Handle, CatalogFor(definition))
		{
			Logger = logger ?? NullLogger.Instance,
			TimeProvider = timeProvider ?? TimeProvider.System,
		};

		await dispatcher.StartAsync(cancellationToken).ConfigureAwait(false);
		WorkflowCheckpointRequest request = await recorder.FirstRequest.WaitAsync(_assertionTimeout, cancellationToken).ConfigureAwait(false);
		await dispatcher.StopAsync(forced: true, cancellationToken).ConfigureAwait(false);

		return request;
	}

	/// <summary>Captures every log entry and correlation scope a dispatcher writes, for assertion in the logging tests above.</summary>
	/// <remarks>
	/// Both collections snapshot under lock on read, not just on write — a "forced" stop returns once its
	/// checkpoint is recorded but does not guarantee every last background write (e.g. a renewal-loop shutdown
	/// log) has landed yet, so a test enumerating the live list right after can otherwise race a still-in-flight
	/// <see cref="Log{TState}"/> call.
	/// </remarks>
	private sealed class CapturingLogger : ILogger
	{
		private readonly List<(EventId EventId, LogLevel Level, string Message)> _entries = [];
		private readonly List<IReadOnlyDictionary<string, object?>> _scopes = [];

		public IReadOnlyList<(EventId EventId, LogLevel Level, string Message)> Entries
		{
			get
			{
				lock (_entries)
				{
					return [.. _entries];
				}
			}
		}

		public IReadOnlyList<IReadOnlyDictionary<string, object?>> Scopes
		{
			get
			{
				lock (_scopes)
				{
					return [.. _scopes];
				}
			}
		}

		public IDisposable? BeginScope<TState>(TState state) where TState : notnull
		{
			if (state is IReadOnlyDictionary<string, object?> scope)
			{
				lock (_scopes)
				{
					_scopes.Add(scope);
				}
			}

			return null;
		}

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			ArgumentNullException.ThrowIfNull(formatter);
			lock (_entries)
			{
				_entries.Add((eventId, logLevel, formatter(state, exception)));
			}
		}
	}

	private sealed class CheckpointRecorder
	{
		private readonly TaskCompletionSource<WorkflowCheckpointRequest> _first = new();
		private readonly object _gate = new();

		public List<WorkflowCheckpointRequest> Requests { get; } = [];

		public Task<WorkflowCheckpointRequest> FirstRequest => _first.Task;

		public Task Handle(WorkflowCheckpointRequest request)
		{
			lock (_gate)
			{
				Requests.Add(request);
			}

			_first.TrySetResult(request);
			return Task.CompletedTask;
		}
	}

	private sealed class ScriptedWorkflowDefinition(Func<WorkflowRunContext, string?, Task<string?>> execute, Func<string?>? getStatus = null) : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);

		public override string? GetStatus() => getStatus is null ? base.GetStatus() : getStatus();
	}
}
