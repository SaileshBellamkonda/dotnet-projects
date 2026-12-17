// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class RerunTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApprovalsAtAndAfterThePoint_AreAskedAgain_AndEarlierOnesKeepTheirDecision()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			ApprovalResult first = await context.RequestApproval("first", "please", TimeSpan.FromHours(1)).ConfigureAwait(true);
			string step = await context.ScheduleStep<string>("S", null).ConfigureAwait(true);
			ApprovalResult second = await context.RequestApproval("second", "please", TimeSpan.FromHours(1)).ConfigureAwait(true);
			return $"{first.Decision}{step}{second.Decision}";
		});
		WorkflowCheckpointRequest turn = await StartAsync(definition).ConfigureAwait(true);
		string firstId = Assert.Single(turn.OpenedApprovals).ApprovalId;
		turn = await DeliverAsync(turn, definition, Decided(0, firstId)).ConfigureAwait(true);
		turn = await DeliverAsync(turn, definition, StepDone(1, "s1")).ConfigureAwait(true);
		string secondId = Assert.Single(turn.OpenedApprovals).ApprovalId;
		WorkflowCheckpointRequest finished = await DeliverAsync(turn, definition, Decided(2, secondId)).ConfigureAwait(true);

		// From the step: the first decision stands, the later approval is asked again.
		WorkflowCheckpointRequest fromStep = await RerunAsync(finished, definition, SequenceOfStep(finished, "S")).ConfigureAwait(true);

		Assert.Empty(fromStep.OpenedApprovals);
		turn = await DeliverAsync(fromStep, definition, StepDone(1, "s2")).ConfigureAwait(true);
		string again = Assert.Single(turn.OpenedApprovals).ApprovalId;
		Assert.NotEqual(secondId, again);
		WorkflowCheckpointRequest completed = await DeliverAsync(turn, definition, Decided(2, again)).ConfigureAwait(true);
		Assert.Equal("Approves2Approve", CompletionOf(completed).Result);

		// From the first approval: it is asked again itself, and nothing after it runs until it is decided.
		WorkflowCheckpointRequest fromApproval = await RerunAsync(finished, definition, SequenceOf(finished, static recorded => recorded is ApprovalRequestedRecord { GroupName: "first" })).ConfigureAwait(true);

		Assert.NotEqual(firstId, Assert.Single(fromApproval.OpenedApprovals).ApprovalId);
		Assert.Empty(fromApproval.StepMessages);
		Assert.DoesNotContain(HistoryOf(fromApproval), recorded => recorded is ApprovalResolvedRecord);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnEventConsumedAfterThePoint_IsDeliveredAgain()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			string signal = await context.ReceiveEvent<string>("go").ConfigureAwait(true);
			return await context.ScheduleStep<string>("B", null, signal).ConfigureAwait(true);
		});
		WorkflowCheckpointRequest turn = await StartAsync(definition).ConfigureAwait(true);
		turn = await DeliverAsync(turn, definition, StepDone(0, "a1")).ConfigureAwait(true);
		turn = await DeliverAsync(turn, definition, new EventRaisedRecord { EventId = -1, Name = "go", Input = "\"v\"" }).ConfigureAwait(true);
		WorkflowCheckpointRequest finished = await DeliverAsync(turn, definition, StepDone(1, "b1")).ConfigureAwait(true);

		WorkflowCheckpointRequest rerun = await RerunAsync(finished, definition, SequenceOfStep(finished, "A")).ConfigureAwait(true);

		Assert.Equal(["A"], StepNames(rerun));
		WorkflowCheckpointRequest afterA = await DeliverAsync(rerun, definition, StepDone(0, "a2")).ConfigureAwait(true);
		StepScheduledRecord b = Assert.IsType<StepScheduledRecord>(Assert.Single(afterA.StepMessages).Event);
		Assert.Equal(JsonPayloadSerializer.Default.Serialize(new object?[] { "v" }), b.Input);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CriticalSections_AreTakenAgainWhenAfterThePoint_AndAPointInsideOneIsRefused()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			IAsyncDisposable section = await context.LockEntities(["@counter@a"]).ConfigureAwait(true);
			await context.ScheduleStep<string>("B", null).ConfigureAwait(true);
			await section.DisposeAsync().ConfigureAwait(true);
			return await context.ScheduleStep<string>("C", null).ConfigureAwait(true);
		});
		WorkflowCheckpointRequest turn = await StartAsync(definition).ConfigureAwait(true);
		turn = await DeliverAsync(turn, definition, StepDone(0, "a1")).ConfigureAwait(true);
		turn = await DeliverAsync(turn, definition, new EntityLockGrantedRecord { EventId = -1, TaskScheduledId = 1 }).ConfigureAwait(true);
		turn = await DeliverAsync(turn, definition, StepDone(2, "b1")).ConfigureAwait(true);
		WorkflowCheckpointRequest finished = await DeliverAsync(turn, definition, StepDone(4, "c1")).ConfigureAwait(true);
		CapturingLogger logger = new();

		WorkflowCheckpointRequest inside = await RerunAsync(finished, definition, SequenceOfStep(finished, "B"), logger: logger).ConfigureAwait(true);

		AssertRefused(inside, logger, WorkflowRerunRefusal.CriticalSectionOpen);

		WorkflowCheckpointRequest before = await RerunAsync(finished, definition, SequenceOfStep(finished, "A")).ConfigureAwait(true);

		Assert.Equal(["A"], StepNames(before));
		Assert.Empty(before.WorkflowMessages);
		turn = await DeliverAsync(before, definition, StepDone(0, "a2")).ConfigureAwait(true);
		Assert.IsType<EntityLockRequestedRecord>(Assert.Single(turn.WorkflowMessages).Event);
		turn = await DeliverAsync(turn, definition, new EntityLockGrantedRecord { EventId = -1, TaskScheduledId = 1 }).ConfigureAwait(true);
		turn = await DeliverAsync(turn, definition, StepDone(2, "b2")).ConfigureAwait(true);
		Assert.IsType<EntityLockReleasedRecord>(Assert.Single(turn.WorkflowMessages).Event);
		turn = await DeliverAsync(turn, definition, StepDone(4, "c2")).ConfigureAwait(true);
		Assert.Equal("c2", CompletionOf(turn).Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ALockTakenAfterThePointAndNeverLeft_IsReleased()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			IAsyncDisposable section = await context.LockEntities(["@counter@a"]).ConfigureAwait(true);
			await context.ScheduleStep<string>("B", null).ConfigureAwait(true);
			await section.DisposeAsync().ConfigureAwait(true);
			return "done";
		});
		WorkflowCheckpointRequest turn = await StartAsync(definition).ConfigureAwait(true);
		turn = await DeliverAsync(turn, definition, StepDone(0, "a1")).ConfigureAwait(true);
		turn = await DeliverAsync(turn, definition, new EntityLockGrantedRecord { EventId = -1, TaskScheduledId = 1 }).ConfigureAwait(true);
		WorkflowCheckpointRequest terminated = await DeliverAsync(turn, definition, new ExecutionTerminatedRecord { EventId = -1, Input = "stop" }).ConfigureAwait(true);

		WorkflowCheckpointRequest rerun = await RerunAsync(terminated, definition, SequenceOfStep(terminated, "A")).ConfigureAwait(true);

		WorkflowMessage release = Assert.Single(rerun.WorkflowMessages);
		Assert.Equal("@counter@a", release.Instance.InstanceId);
		Assert.Equal(INSTANCE_ID, Assert.IsType<EntityLockReleasedRecord>(release.Event).LockedBy);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ASubWorkflowAfterThePoint_GetsANewInstance_AndOneTheWorkflowNamedIsRefused()
	{
		static ScriptedWorkflowDefinition Parent(string? childId) => new(async (context, _) =>
		{
			await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			return await context.CreateSubWorkflow<string>("Child", null, childId, null).ConfigureAwait(true);
		});
		static async Task<WorkflowCheckpointRequest> RunAsync(ScriptedWorkflowDefinition definition)
		{
			WorkflowCheckpointRequest turn = await StartAsync(definition).ConfigureAwait(true);
			turn = await DeliverAsync(turn, definition, StepDone(0, "a1")).ConfigureAwait(true);
			return await DeliverAsync(turn, definition, new SubWorkflowCompletedRecord { EventId = -1, TaskScheduledId = 1, Result = "\"child1\"" }).ConfigureAwait(true);
		}

		ScriptedWorkflowDefinition assigned = Parent(childId: null);
		WorkflowCheckpointRequest finished = await RunAsync(assigned).ConfigureAwait(true);
		WorkflowCheckpointRequest rerun = await RerunAsync(finished, assigned, SequenceOfStep(finished, "A")).ConfigureAwait(true);
		WorkflowCheckpointRequest afterA = await DeliverAsync(rerun, assigned, StepDone(0, "a2")).ConfigureAwait(true);

		Assert.Equal($"{ExecutionIdOf(rerun)}:1", Assert.Single(afterA.WorkflowMessages).Instance.InstanceId);
		WorkflowCheckpointRequest completed = await DeliverAsync(afterA, assigned, new SubWorkflowCompletedRecord { EventId = -1, TaskScheduledId = 1, Result = "\"child2\"" }).ConfigureAwait(true);
		Assert.Equal("child2", CompletionOf(completed).Result);

		ScriptedWorkflowDefinition named = Parent(childId: "child-of-mine");
		WorkflowCheckpointRequest finishedNamed = await RunAsync(named).ConfigureAwait(true);
		CapturingLogger logger = new();

		WorkflowCheckpointRequest refused = await RerunAsync(finishedNamed, named, SequenceOfStep(finishedNamed, "A"), logger: logger).ConfigureAwait(true);

		AssertRefused(refused, logger, WorkflowRerunRefusal.SubWorkflowInstanceIdChosen);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task APendingTimer_IsSetAgainForTheTimeItHadLeft()
	{
		FixedTimeProvider started = new(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
		FixedTimeProvider later = new(new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero));
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			Task<string> wait = context.CreateTimer(context.CurrentUtcDateTime.AddHours(1), "waited");
			Task<string> a = context.ScheduleStep<string>("A", null);
			await Task.WhenAll(wait, a).ConfigureAwait(true);
			return "done";
		});
		WorkflowCheckpointRequest turn = await StartAsync(definition, started).ConfigureAwait(true);
		turn = await DeliverAsync(turn, definition, StepDone(1, "a1")).ConfigureAwait(true);
		WorkflowCheckpointRequest finished = await DeliverAsync(turn, definition, new TimerFiredRecord { EventId = -1, TimerId = 0, FireAt = started.GetUtcNow().UtcDateTime.AddHours(1) }).ConfigureAwait(true);

		WorkflowCheckpointRequest rerun = await RerunAsync(finished, definition, SequenceOfStep(finished, "A"), timeProvider: later).ConfigureAwait(true);

		TimerFiredRecord armed = Assert.IsType<TimerFiredRecord>(Assert.Single(rerun.TimerMessages).Event);
		Assert.Equal((0, later.GetUtcNow().UtcDateTime.AddHours(1)), (armed.TimerId, armed.FireAt));
		turn = await DeliverAsync(rerun, definition, StepDone(1, "a2")).ConfigureAwait(true);
		turn = await DeliverAsync(turn, definition, armed).ConfigureAwait(true);
		Assert.Equal("done", CompletionOf(turn).Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task APassedExecutionDeadline_IsRefused()
	{
		FixedTimeProvider started = new(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
		FixedTimeProvider later = new(new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero));
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			context.SetDeadline(context.CurrentUtcDateTime.AddHours(1));
			return await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
		});
		WorkflowCheckpointRequest turn = await StartAsync(definition, started).ConfigureAwait(true);
		WorkflowCheckpointRequest finished = await DeliverAsync(turn, definition, StepDone(1, "a1")).ConfigureAwait(true);
		CapturingLogger logger = new();

		WorkflowCheckpointRequest refused = await RerunAsync(finished, definition, SequenceOfStep(finished, "A"), timeProvider: later, logger: logger).ConfigureAwait(true);

		AssertRefused(refused, logger, WorkflowRerunRefusal.DeadlinePassed);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PinnedVersionsAndNewGuids_AreTheOnesTheKeptHistoryRecorded()
	{
		string current = "1";
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			string version = context.GetVersion("change", current);
			string first = context.NewGuid().ToString("N");
			await context.ScheduleStep<string>("A", null, version, first).ConfigureAwait(true);
			string second = context.NewGuid().ToString("N");
			await context.ScheduleStep<string>("B", null, version, second).ConfigureAwait(true);
			return version;
		});
		WorkflowCheckpointRequest turn = await StartAsync(definition).ConfigureAwait(true);
		turn = await DeliverAsync(turn, definition, StepDone(1, "a1")).ConfigureAwait(true);
		StepScheduledRecord originalB = Assert.IsType<StepScheduledRecord>(Assert.Single(turn.StepMessages).Event);
		WorkflowCheckpointRequest finished = await DeliverAsync(turn, definition, StepDone(2, "b1")).ConfigureAwait(true);
		current = "2";

		WorkflowCheckpointRequest rerun = await RerunAsync(finished, definition, SequenceOfStep(finished, "B")).ConfigureAwait(true);

		Assert.Equal(originalB.Input, Assert.IsType<StepScheduledRecord>(Assert.Single(rerun.StepMessages).Event).Input);
		WorkflowCheckpointRequest completed = await DeliverAsync(rerun, definition, StepDone(2, "b2")).ConfigureAwait(true);
		Assert.Equal("1", CompletionOf(completed).Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task APickedRetryAttempt_StartsTheRetryBudgetAgain()
	{
		StepRetryPolicy retry = new(TimeSpan.FromSeconds(1), maxAttempts: 2);
		ScriptedWorkflowDefinition definition = new((context, _) => context.RetryAsync(retry, () => context.ScheduleStep<string>("A", null)));
		WorkflowCheckpointRequest turn = await StartAsync(definition).ConfigureAwait(true);
		WorkflowCheckpointRequest waiting = await DeliverAsync(turn, definition, StepFailed(0)).ConfigureAwait(true);
		turn = await DeliverAsync(waiting, definition, [.. waiting.TimerMessages.Select(static message => message.Event)]).ConfigureAwait(true);
		WorkflowCheckpointRequest failed = await DeliverAsync(turn, definition, StepFailed(2)).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, failed.ReplayState.Status);

		WorkflowCheckpointRequest rerun = await RerunAsync(failed, definition, SequenceOf(failed, static recorded => recorded is StepScheduledRecord { EventId: 2 })).ConfigureAwait(true);

		Assert.Equal(1, Assert.IsType<StepScheduledRecord>(Assert.Single(rerun.StepMessages).Event).Attempt);
		WorkflowCheckpointRequest delayed = await DeliverAsync(rerun, definition, StepFailed(2)).ConfigureAwait(true);
		Assert.Single(delayed.TimerMessages);
		turn = await DeliverAsync(delayed, definition, [.. delayed.TimerMessages.Select(static message => message.Event)]).ConfigureAwait(true);
		Assert.Equal(2, Assert.IsType<StepScheduledRecord>(Assert.Single(turn.StepMessages).Event).Attempt);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AWorkflowThatNoLongerAsksForThePickedTask_IsRefused()
	{
		WorkflowCheckpointRequest finished = await RunSequenceAsync(Sequence()).ConfigureAwait(true);
		ScriptedWorkflowDefinition changed = new(async (context, _) =>
		{
			string a = await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			return await context.ScheduleStep<string>("Other", null, a).ConfigureAwait(true);
		});
		CapturingLogger logger = new();

		WorkflowCheckpointRequest refused = await RerunAsync(finished, changed, SequenceOfStep(finished, "B"), logger: logger).ConfigureAwait(true);

		AssertRefused(refused, logger, WorkflowRerunRefusal.NotReplayable);
	}
}
