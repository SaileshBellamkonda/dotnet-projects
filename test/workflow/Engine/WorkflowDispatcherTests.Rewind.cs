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
}
