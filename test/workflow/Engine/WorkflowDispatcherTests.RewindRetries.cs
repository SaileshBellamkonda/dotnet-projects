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
}
