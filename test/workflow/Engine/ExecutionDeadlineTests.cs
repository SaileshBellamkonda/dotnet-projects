// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves the workflow-level execution deadline: <see cref="WorkflowRunContext.SetDeadline"/> fails the execution
/// with <see cref="ExecutionDeadlineExceededException"/> the instant its timer fires, independently of whatever
/// the body is doing or blocked on; calling it again retargets which fired timer ends the execution; a firing
/// that loses a race against an already-recorded terminal completion is a no-op; a mismatched
/// <see cref="TimerCreatedRecord.IsExecutionDeadline"/> on replay is caught as non-determinism; and
/// <see cref="StartWorkflowOptions.Deadline"/> auto-applies via <see cref="ExecutionStartedRecord.Deadline"/>.
/// </summary>
public sealed class ExecutionDeadlineTests
{
	private static readonly WorkflowInstanceId _instance = new() { InstanceId = "i-1", ExecutionId = "e-1" };
	private static readonly DateTime _deadline = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_DeadlineFiresWhileBlockedOnAnUnrelatedNoTimeoutReceiveEvent_FailsWithExecutionDeadlineExceededException()
	{
		// No-timeout ReceiveEvent creates no CreateTimerAction of its own -- the deadline timer is the only
		// pending action driving progress here, proving the mechanism does not piggyback on the receive-timeout
		// race.
		WorkflowReplayState state = StartedState(
			new TimerCreatedRecord { EventId = 0, FireAt = _deadline, IsExecutionDeadline = true },
			new TimerFiredRecord { EventId = -1, TimerId = 0, FireAt = _deadline });

		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			context.SetDeadline(_deadline);
			return await context.ReceiveEvent<string>("never-arrives").ConfigureAwait(true);
		});

		WorkflowReplayExecutor executor = new(state, definition);
		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		Assert.Equal(WorkflowStatus.Failed, completion.Status);
		Assert.Contains(_deadline.ToString("O"), completion.Result, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_SetDeadlineCalledTwice_OnlyTheLatestIsHonored()
	{
		DateTime supersededDeadline = _deadline;
		DateTime latestDeadline = _deadline.AddDays(1);

		WorkflowReplayState state = StartedState(
			new TimerCreatedRecord { EventId = 0, FireAt = supersededDeadline, IsExecutionDeadline = true },
			new TimerCreatedRecord { EventId = 1, FireAt = latestDeadline, IsExecutionDeadline = true },
			// The superseded timer still fires -- it was already checkpointed -- but no longer matches
			// _deadlineTimerId, so it must be a no-op rather than ending the execution early.
			new TimerFiredRecord { EventId = -1, TimerId = 0, FireAt = supersededDeadline },
			new TimerFiredRecord { EventId = -1, TimerId = 1, FireAt = latestDeadline });

		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			context.SetDeadline(supersededDeadline);
			context.SetDeadline(latestDeadline);
			return await context.ReceiveEvent<string>("never-arrives").ConfigureAwait(true);
		});

		WorkflowReplayExecutor executor = new(state, definition);
		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		Assert.Equal(WorkflowStatus.Failed, completion.Status);
		Assert.Contains(latestDeadline.ToString("O"), completion.Result, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_DeadlineFiresAfterAnAlreadyRecordedTermination_IsANoOp()
	{
		// Mirrors HandleExecutionTerminatedEvent's own idempotency precedent: a terminal completion already
		// recorded earlier in the same batch makes a later-arriving deadline firing a safe no-op, not a second,
		// conflicting completion.
		WorkflowReplayState state = StartedState(
			new TimerCreatedRecord { EventId = 0, FireAt = _deadline, IsExecutionDeadline = true },
			new ExecutionTerminatedRecord { EventId = -1, Input = "terminated early" },
			new TimerFiredRecord { EventId = -1, TimerId = 0, FireAt = _deadline });

		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			context.SetDeadline(_deadline);
			return await context.ReceiveEvent<string>("never-arrives").ConfigureAwait(true);
		});

		WorkflowReplayExecutor executor = new(state, definition);
		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		Assert.Equal(WorkflowStatus.Terminated, completion.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void HandleTimerCreatedEvent_IsExecutionDeadlineMismatch_ThrowsNonDeterministicWorkflowException()
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());
		context.SetDeadline(_deadline);

		Assert.Throws<NonDeterministicWorkflowException>(() =>
			context.HandleTimerCreatedEvent(new TimerCreatedRecord { EventId = 0, FireAt = _deadline, IsExecutionDeadline = false }));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_ExecutionStartedRecordHasADeadline_AutomaticallySetsItAndFailsWhenItFires()
	{
		// A realistic two-turn history: turn 1 auto-sets the deadline from ExecutionStartedRecord.Deadline and
		// checkpoints its CreateTimerAction; turn 2 replays that same auto-invocation (reconciled away as a
		// repeat of the already-persisted TimerCreatedRecord) and then observes the timer fire.
		WorkflowReplayState state = new(
		[
			new TurnStartedRecord { EventId = -1 },
			new ExecutionStartedRecord { EventId = -1, Instance = _instance, Deadline = _deadline },
			new TimerCreatedRecord { EventId = 0, FireAt = _deadline, IsExecutionDeadline = true },
			new TurnStartedRecord { EventId = -1 },
			new TimerFiredRecord { EventId = -1, TimerId = 0, FireAt = _deadline },
		]);

		ScriptedWorkflowDefinition definition = new(async (context, _) =>
			await context.ReceiveEvent<string>("never-arrives").ConfigureAwait(true));

		WorkflowReplayExecutor executor = new(state, definition);
		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		Assert.Equal(WorkflowStatus.Failed, completion.Status);
		Assert.Contains(_deadline.ToString("O"), completion.Result, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_UnflaggedDeadlineRecordedTwice_StaysRejectedBeforeTheBodyGoesFurther()
	{
		// A history that already failed on the missing flag: the failing turn recorded the deadline and the step a
		// second time. Accepting the first record would let the body ask for "B" before the second one is rejected.
		WorkflowReplayState state = StartedState(
			new TimerCreatedRecord { EventId = 0, FireAt = _deadline },
			new StepScheduledRecord { EventId = 1, Name = "A" },
			new StepCompletedRecord { EventId = -1, TaskScheduledId = 1, Result = "\"ok\"" },
			new TimerCreatedRecord { EventId = 0, FireAt = _deadline },
			new StepScheduledRecord { EventId = 1, Name = "A" });

		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			context.SetDeadline(_deadline);
			await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			return await context.ScheduleStep<string>("B", null).ConfigureAwait(true);
		});

		IReadOnlyList<WorkflowAction> actions = new WorkflowReplayExecutor(state, definition).Execute();

		Assert.DoesNotContain(actions.OfType<ScheduleStepAction>(), step => step.Name == "B");
		Assert.True(Assert.Single(actions.OfType<CompleteWorkflowAction>()).FailureDetails!.IsCausedBy<NonDeterministicWorkflowException>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_PlainTimerForAnotherInstantWhereADeadlineIsNowSet_IsNonDeterministic()
	{
		WorkflowReplayState state = StartedState(new TimerCreatedRecord { EventId = 0, FireAt = _deadline.AddDays(1) });

		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			context.SetDeadline(_deadline);
			return await context.ReceiveEvent<string>("never-arrives").ConfigureAwait(true);
		});

		IReadOnlyList<WorkflowAction> actions = new WorkflowReplayExecutor(state, definition).Execute();

		Assert.True(Assert.Single(actions.OfType<CompleteWorkflowAction>()).FailureDetails!.IsCausedBy<NonDeterministicWorkflowException>());
	}

	private static WorkflowReplayState StartedState(params WorkflowEvent[] additionalPastEvents)
	{
		List<WorkflowEvent> events =
		[
			new TurnStartedRecord { EventId = -1 },
			new ExecutionStartedRecord { EventId = -1, Instance = _instance },
			.. additionalPastEvents,
		];

		return new WorkflowReplayState(events);
	}

	private sealed class ScriptedWorkflowDefinition(Func<WorkflowRunContext, string?, Task<string?>> execute) : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);
	}
}
