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
}
