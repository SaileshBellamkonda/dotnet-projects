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
}
