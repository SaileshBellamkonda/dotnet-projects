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
public sealed partial class WorkflowDispatcherTests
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

	private static Task<WorkflowWorkItem?> StubFetch(TimeSpan timeout, CancellationToken cancellationToken) => Task.FromResult<WorkflowWorkItem?>(null);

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
}
