// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves running a finished execution again from one of its tasks: what <see cref="WorkflowDispatcher"/> keeps, what it
/// runs again, what it refuses, and that the history it creates replays through to completion.
/// </summary>
/// <remarks>
/// Every test drives the dispatcher turn by turn, each turn replaying exactly the history the one before checkpointed.
/// </remarks>
public sealed class RerunTests
{
	private const string INSTANCE_ID = "inst-1";

	private static readonly TimeSpan _assertionTimeout = TimeSpan.FromSeconds(30);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AStepInASequence_RunsItAndTheLaterOnesAgain_AndKeepsTheEarlierResults()
	{
		ScriptedWorkflowDefinition definition = Sequence();
		WorkflowCheckpointRequest finished = await RunSequenceAsync(definition).ConfigureAwait(true);
		string originalExecutionId = ExecutionIdOf(finished);

		WorkflowCheckpointRequest rerun = await RerunAsync(finished, definition, SequenceOfStep(finished, "B")).ConfigureAwait(true);

		Assert.Equal(WorkflowNewExecutionReason.Rerun, rerun.NewExecution!.Reason);
		StepScheduledRecord b = Assert.IsType<StepScheduledRecord>(Assert.Single(rerun.StepMessages).Event);
		Assert.Equal(("B", 1), (b.Name, b.EventId));
		Assert.Equal(JsonPayloadSerializer.Default.Serialize(new object?[] { "a1" }), b.Input);
		Assert.Single(HistoryOf(rerun).OfType<StepCompletedRecord>());

		ExecutionStartedRecord started = HistoryOf(rerun).OfType<ExecutionStartedRecord>().Single();
		Assert.NotEqual(originalExecutionId, started.Instance!.ExecutionId);
		Assert.Equal(originalExecutionId, started.GuidSeed);
		Assert.Equal([originalExecutionId], started.RerunFromExecutionIds);
		Assert.Null(started.RewoundFromExecutionIds);

		WorkflowCheckpointRequest afterB = await DeliverAsync(rerun, definition, StepDone(1, "b2")).ConfigureAwait(true);
		Assert.Equal(["C"], StepNames(afterB));
		WorkflowCheckpointRequest completed = await DeliverAsync(afterB, definition, StepDone(2, "c2")).ConfigureAwait(true);

		Assert.Equal("a1b2c2", CompletionOf(completed).Result);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunningAgain_KeepsWhetherTheInstanceIsHiddenOnTheNewStart(bool isHidden)
	{
		ScriptedWorkflowDefinition definition = Sequence();
		WorkflowCheckpointRequest finished = await RunSequenceAsync(definition, isHidden).ConfigureAwait(true);

		WorkflowCheckpointRequest rerun = await RerunAsync(finished, definition, SequenceOfStep(finished, "B")).ConfigureAwait(true);

		Assert.Equal(isHidden, HistoryOf(rerun).OfType<ExecutionStartedRecord>().Single().IsHidden);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnExecutionAlreadyRunAgain_CanBeRunAgain()
	{
		ScriptedWorkflowDefinition definition = Sequence();
		WorkflowCheckpointRequest finished = await RunSequenceAsync(definition).ConfigureAwait(true);
		WorkflowCheckpointRequest first = await RerunAsync(finished, definition, SequenceOfStep(finished, "B")).ConfigureAwait(true);
		WorkflowCheckpointRequest afterB = await DeliverAsync(first, definition, StepDone(1, "b2")).ConfigureAwait(true);
		WorkflowCheckpointRequest completed = await DeliverAsync(afterB, definition, StepDone(2, "c2")).ConfigureAwait(true);

		WorkflowCheckpointRequest second = await RerunAsync(completed, definition, SequenceOfStep(completed, "C")).ConfigureAwait(true);

		Assert.Equal(["C"], StepNames(second));
		Assert.Equal([ExecutionIdOf(finished), ExecutionIdOf(completed)], HistoryOf(second).OfType<ExecutionStartedRecord>().Single().RerunFromExecutionIds);
		WorkflowCheckpointRequest done = await DeliverAsync(second, definition, StepDone(2, "c3")).ConfigureAwait(true);
		Assert.Equal("a1b2c3", CompletionOf(done).Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunningAgain_PublishesWhatTheNewExecutionsFirstTurnWaitsFor()
	{
		ScriptedWorkflowDefinition definition = new(async (context, input) =>
		{
			_ = context.ReceiveEvent<string>("cancel");
			return await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
		});
		WorkflowCheckpointRequest started = await StartAsync(definition).ConfigureAwait(true);
		WorkflowCheckpointRequest finished = await DeliverAsync(started, definition, StepDone(0, "a1")).ConfigureAwait(true);
		Assert.NotNull(finished.PendingEvents);
		Assert.Empty(finished.PendingEvents);

		WorkflowCheckpointRequest rerun = await RerunAsync(finished, definition, SequenceOfStep(finished, "A")).ConfigureAwait(true);

		Assert.Equal(["cancel"], rerun.PendingEvents);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Plan_ListsTheTasksThatRunAgain()
	{
		WorkflowCheckpointRequest finished = await RunSequenceAsync(Sequence()).ConfigureAwait(true);

		WorkflowRerunPlan plan = WorkflowRerunPlanner.Plan([.. HistoryOf(finished)], SequenceOfStep(finished, "B"), DateTime.UtcNow);

		Assert.Null(plan.Refusal);
		Assert.Equal(
			[(SequenceOfStep(finished, "B"), "B"), (SequenceOfStep(finished, "C"), "C")],
			plan.TasksToRun.Select(task => (task.SequenceNumber, task.Name)));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task OneOfTwoParallelSteps_IsRunAgain_AndItsSiblingKeepsItsResultWhicheverFinishedFirst(bool pickedFinishedFirst)
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			Task<string> a = context.ScheduleStep<string>("A", null);
			Task<string> b = context.ScheduleStep<string>("B", null);
			string[] both = await Task.WhenAll(a, b).ConfigureAwait(true);
			return await context.ScheduleStep<string>("C", null, both[0] + both[1]).ConfigureAwait(true);
		});
		WorkflowEvent first = pickedFinishedFirst ? StepDone(0, "a1") : StepDone(1, "b1");
		WorkflowEvent second = pickedFinishedFirst ? StepDone(1, "b1") : StepDone(0, "a1");
		WorkflowCheckpointRequest turn = await StartAsync(definition).ConfigureAwait(true);
		turn = await DeliverAsync(turn, definition, first).ConfigureAwait(true);
		turn = await DeliverAsync(turn, definition, second).ConfigureAwait(true);
		WorkflowCheckpointRequest finished = await DeliverAsync(turn, definition, StepDone(2, "c1")).ConfigureAwait(true);

		WorkflowCheckpointRequest rerun = await RerunAsync(finished, definition, SequenceOfStep(finished, "A")).ConfigureAwait(true);

		Assert.Equal(["A"], StepNames(rerun));
		WorkflowCheckpointRequest afterA = await DeliverAsync(rerun, definition, StepDone(0, "a2")).ConfigureAwait(true);
		StepScheduledRecord c = Assert.IsType<StepScheduledRecord>(Assert.Single(afterA.StepMessages).Event);
		Assert.Equal(JsonPayloadSerializer.Default.Serialize(new object?[] { "a2b1" }), c.Input);
		WorkflowCheckpointRequest completed = await DeliverAsync(afterA, definition, StepDone(2, "c2")).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Completed, completed.ReplayState.Status);
		Assert.Equal("c2", CompletionOf(completed).Result);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ParallelBranches_ReplayAndKeepTheirTaskIds_WhicheverAdvancedFirst(bool pickedBranchAdvancedFirst)
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			async Task<string> Branch(string first, string second)
			{
				string result = await context.ScheduleStep<string>(first, null).ConfigureAwait(true);
				return await context.ScheduleStep<string>(second, null, result).ConfigureAwait(true);
			}

			string[] both = await Task.WhenAll(Branch("A", "A2"), Branch("B", "B2")).ConfigureAwait(true);
			return both[0] + both[1];
		});
		WorkflowCheckpointRequest turn = await StartAsync(definition).ConfigureAwait(true);
		turn = await DeliverAsync(turn, definition, StepDone(pickedBranchAdvancedFirst ? 0 : 1, "r")).ConfigureAwait(true);
		turn = await DeliverAsync(turn, definition, StepDone(pickedBranchAdvancedFirst ? 1 : 0, "r")).ConfigureAwait(true);
		turn = await DeliverAsync(turn, definition, StepDone(2, "r2")).ConfigureAwait(true);
		WorkflowCheckpointRequest finished = await DeliverAsync(turn, definition, StepDone(3, "r3")).ConfigureAwait(true);
		Assert.Equal(pickedBranchAdvancedFirst ? "r2r3" : "r3r2", CompletionOf(finished).Result);

		WorkflowCheckpointRequest rerun = await RerunAsync(finished, definition, SequenceOfStep(finished, "A2")).ConfigureAwait(true);

		// The other branch's second step runs again only if it was asked for in a later turn than the picked one.
		if (pickedBranchAdvancedFirst)
		{
			Assert.Equal([("A2", 2), ("B2", 3)], rerun.StepMessages.Select(static message => (((StepScheduledRecord)message.Event).Name, message.Event.EventId)).Order());
			turn = await DeliverAsync(rerun, definition, StepDone(2, "x2")).ConfigureAwait(true);
			turn = await DeliverAsync(turn, definition, StepDone(3, "x3")).ConfigureAwait(true);
			Assert.Equal("x2x3", CompletionOf(turn).Result);
		}
		else
		{
			Assert.Equal(["A2"], StepNames(rerun));
			turn = await DeliverAsync(rerun, definition, StepDone(3, "x3")).ConfigureAwait(true);
			Assert.Equal("x3r2", CompletionOf(turn).Result);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ATerminatedExecution_RunsTheStepStillOutstandingAgainToo()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			Task<string> a = context.ScheduleStep<string>("A", null);
			Task<string> b = context.ScheduleStep<string>("B", null);
			string[] both = await Task.WhenAll(a, b).ConfigureAwait(true);
			return both[0] + both[1];
		});
		WorkflowCheckpointRequest turn = await StartAsync(definition).ConfigureAwait(true);
		turn = await DeliverAsync(turn, definition, StepDone(1, "b1")).ConfigureAwait(true);
		WorkflowCheckpointRequest terminated = await DeliverAsync(turn, definition, new ExecutionTerminatedRecord { EventId = -1, Input = "stop" }).ConfigureAwait(true);

		WorkflowCheckpointRequest rerun = await RerunAsync(terminated, definition, SequenceOfStep(terminated, "B")).ConfigureAwait(true);

		Assert.Equal(["A", "B"], StepNames(rerun).Order(StringComparer.Ordinal));
		turn = await DeliverAsync(rerun, definition, StepDone(0, "a2")).ConfigureAwait(true);
		turn = await DeliverAsync(turn, definition, StepDone(1, "b2")).ConfigureAwait(true);
		Assert.Equal("a2b2", CompletionOf(turn).Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AResultThatReachedTheFinishedExecutionLate_IsKept()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			Task<string> a = context.ScheduleStep<string>("A", null);
			Task<string> b = context.ScheduleStep<string>("B", null);
			string[] both = await Task.WhenAll(a, b).ConfigureAwait(true);
			return both[0] + both[1];
		});
		WorkflowCheckpointRequest turn = await StartAsync(definition).ConfigureAwait(true);
		WorkflowCheckpointRequest terminated = await DeliverAsync(turn, definition, new ExecutionTerminatedRecord { EventId = -1, Input = "stop" }).ConfigureAwait(true);

		// Picked from the first turn, so it is not the terminating one; A's result arrived after the termination.
		WorkflowCheckpointRequest rerun = await RerunAsync(terminated, definition, SequenceOfStep(terminated, "B"), StepDone(0, "a-late")).ConfigureAwait(true);

		Assert.Equal(["B"], StepNames(rerun));
		WorkflowCheckpointRequest completed = await DeliverAsync(rerun, definition, StepDone(1, "b2")).ConfigureAwait(true);
		Assert.Equal("a-lateb2", CompletionOf(completed).Result);
	}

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

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ATaskRecordedByTheTurnThatEndedTheExecution_IsRefused()
	{
		ScriptedWorkflowDefinition definition = Sequence();
		WorkflowInstanceId instance = new() { InstanceId = INSTANCE_ID, ExecutionId = "exec-1" };
		WorkflowCheckpointRequest terminated = await DispatchAsync(
			new WorkflowWorkItem
			{
				InstanceId = INSTANCE_ID,
				ReplayState = new WorkflowReplayState(),
				NewMessages =
				[
					new WorkflowMessage { Event = new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance }, Instance = instance },
					new WorkflowMessage { Event = new ExecutionTerminatedRecord { EventId = -1, Input = "stop" }, Instance = instance },
				],
			},
			definition).ConfigureAwait(true);
		CapturingLogger logger = new();

		WorkflowCheckpointRequest refused = await RerunAsync(terminated, definition, SequenceOfStep(terminated, "A"), logger: logger).ConfigureAwait(true);

		AssertRefused(refused, logger, WorkflowRerunRefusal.StartedInFinalTurn);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARunningExecution_IgnoresTheRequest()
	{
		ScriptedWorkflowDefinition definition = Sequence();
		WorkflowCheckpointRequest running = await StartAsync(definition).ConfigureAwait(true);
		CapturingLogger logger = new();

		WorkflowCheckpointRequest ignored = await RerunAsync(running, definition, SequenceOfStep(running, "A"), logger: logger).ConfigureAwait(true);

		AssertRefused(ignored, logger, WorkflowRerunRefusal.NotFinished);
		Assert.DoesNotContain(HistoryOf(ignored), recorded => recorded is ExecutionRerunRecord);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARequestForAnEarlierExecution_IsRefused_AndWritesNothing()
	{
		ScriptedWorkflowDefinition definition = Sequence();
		WorkflowCheckpointRequest finished = await RunSequenceAsync(definition).ConfigureAwait(true);
		CapturingLogger logger = new();
		WorkflowMessage stale = new()
		{
			Event = new ExecutionRerunRecord { EventId = -1, FromSequenceNumber = SequenceOfStep(finished, "B"), ExpectedExecutionId = "gone" },
			Instance = new WorkflowInstanceId { InstanceId = INSTANCE_ID },
		};

		WorkflowCheckpointRequest refused = await DispatchAsync(NextTurn(finished, stale), definition, logger: logger).ConfigureAwait(true);

		AssertRefused(refused, logger, WorkflowRerunRefusal.StaleExecution);
		Assert.Empty(refused.ReplayState.Events);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARefusedRequestClaimedWithAnotherMessage_KeepsWhatTheFinishedExecutionPublished()
	{
		ScriptedWorkflowDefinition definition = Sequence();
		WorkflowCheckpointRequest finished = await RunSequenceAsync(definition).ConfigureAwait(true);
		CapturingLogger logger = new();

		// Picking a record that is not a task is refused, and the event claimed with the request still has to be recorded.
		WorkflowCheckpointRequest refused = await RerunAsync(
			finished,
			definition,
			sequenceNumber: SequenceOf(finished, static recorded => recorded is ExecutionStartedRecord),
			claimedWith: new EventRaisedRecord { EventId = -1, Name = "note" },
			logger: logger).ConfigureAwait(true);
		ScriptedWorkflowStore store = new();
		await new WorkflowStoreBinding(store).CheckpointAsync(refused, TestContext.Current.CancellationToken).ConfigureAwait(true);
		WorkflowStoreCheckpoint written = await store.CheckpointFor(INSTANCE_ID).ConfigureAwait(true);

		AssertRefused(refused, logger, WorkflowRerunRefusal.NotATask);
		Assert.NotEmpty(written.NewHistoryEvents);

		// No state at all: publishing one would replace the finished execution's custom status with none.
		Assert.Null(written.State);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunningAgain_KeepsTheGlobalResultsOfThePickedTurn_BeforeAndAfterThePickedStep()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			string before = await context.HashAsync("before").ConfigureAwait(true);
			Task<string> a = context.ScheduleStep<string>("A", null, before);
			string after = await context.HashAsync("after").ConfigureAwait(true);
			await a.ConfigureAwait(true);
			await context.ScheduleStep<string>("B", null, after).ConfigureAwait(true);
			return before + "|" + after;
		});
		WorkflowCheckpointRequest original = await StartAsync(definition);
		WorkflowCheckpointRequest finished = await DeliverAsync(await DeliverAsync(original, definition, StepDone(1, "a1")), definition, StepDone(3, "b1"));

		WorkflowCheckpointRequest again = await RerunAsync(finished, definition, SequenceOfStep(finished, "A"));

		Assert.Equal(["A"], StepNames(again));
		Assert.Equal(Assert.IsType<StepScheduledRecord>(Assert.Single(original.StepMessages).Event).Input, Assert.IsType<StepScheduledRecord>(Assert.Single(again.StepMessages).Event).Input);
		Assert.Null(HistoryOf(again).OfType<TurnStartedRecord>().Last().GlobalResults);
		WorkflowCheckpointRequest done = await DeliverAsync(await DeliverAsync(again, definition, StepDone(1, "a2")), definition, StepDone(3, "b2"));
		Assert.Equal(CompletionOf(finished).Result, CompletionOf(done).Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunningAgain_ComputesAGlobalResultOfALaterTurnAgain()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			string later = await context.HashAsync("later").ConfigureAwait(true);
			await context.ScheduleStep<string>("B", null, later).ConfigureAwait(true);
			return later;
		});
		WorkflowCheckpointRequest finished = await DeliverAsync(await DeliverAsync(await StartAsync(definition), definition, StepDone(0, "a1")), definition, StepDone(2, "b1"));

		WorkflowCheckpointRequest again = await RerunAsync(finished, definition, SequenceOfStep(finished, "A"));

		Assert.Empty(HistoryOf(again).OfType<TurnStartedRecord>().SelectMany(static turn => turn.GlobalResults ?? []));
		WorkflowCheckpointRequest done = await DeliverAsync(await DeliverAsync(again, definition, StepDone(0, "a2")), definition, StepDone(2, "b2"));
		Assert.NotEqual(CompletionOf(finished).Result, CompletionOf(done).Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunningAgainFromBeforeTheTurnThatHoldsALateResult_ComputesItAgain()
	{
		ScriptedWorkflowDefinition before = new(async (context, _) => await context.ScheduleStep<string>("A", null).ConfigureAwait(true));
		ScriptedWorkflowDefinition after = new(async (context, _) =>
		{
			Task<string> a = context.ScheduleStep<string>("A", null);
			string late = await context.HashAsync("late").ConfigureAwait(true);
			await a.ConfigureAwait(true);
			return late;
		});
		WorkflowCheckpointRequest finished = await DeliverAsync(await StartAsync(before), after, StepDone(0, "a1"));
		string original = Assert.Single(HistoryOf(finished).OfType<TurnStartedRecord>().SelectMany(static turn => turn.GlobalResults ?? [])).Result;

		WorkflowCheckpointRequest again = await RerunAsync(finished, after, SequenceOfStep(finished, "A"));

		GlobalStepResult computed = Assert.Single(HistoryOf(again).OfType<TurnStartedRecord>().SelectMany(static turn => turn.GlobalResults ?? []));
		Assert.NotEqual(original, computed.Result);
	}

	private static ScriptedWorkflowDefinition Sequence() => new(async (context, _) =>
	{
		string a = await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
		string b = await context.ScheduleStep<string>("B", null, a).ConfigureAwait(true);
		string c = await context.ScheduleStep<string>("C", null, b).ConfigureAwait(true);
		return a + b + c;
	});

	private static async Task<WorkflowCheckpointRequest> RunSequenceAsync(ScriptedWorkflowDefinition definition, bool isHidden = false)
	{
		WorkflowCheckpointRequest turn = await StartAsync(definition, isHidden: isHidden).ConfigureAwait(true);
		turn = await DeliverAsync(turn, definition, StepDone(0, "a1")).ConfigureAwait(true);
		turn = await DeliverAsync(turn, definition, StepDone(1, "b1")).ConfigureAwait(true);
		return await DeliverAsync(turn, definition, StepDone(2, "c1")).ConfigureAwait(true);
	}

	private static StepCompletedRecord StepDone(int taskId, string result)
		=> new() { EventId = -1, TaskScheduledId = taskId, Result = JsonPayloadSerializer.Default.Serialize(result) };

	private static StepFailedRecord StepFailed(int taskId) => new() { EventId = -1, TaskScheduledId = taskId, Reason = "boom" };

	private static ApprovalResolvedRecord Decided(int taskId, string approvalId)
		=> new() { EventId = -1, TaskScheduledId = taskId, ApprovalId = approvalId, Decision = ApprovalDecision.Approve };

	private static Task<WorkflowCheckpointRequest> StartAsync(WorkflowDefinition definition, TimeProvider? timeProvider = null, bool isHidden = false)
	{
		WorkflowInstanceId instance = new() { InstanceId = INSTANCE_ID, ExecutionId = "exec-1" };
		return DispatchAsync(
			new WorkflowWorkItem
			{
				InstanceId = INSTANCE_ID,
				ReplayState = new WorkflowReplayState(),
				NewMessages = [new WorkflowMessage { Event = new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance, IsHidden = isHidden }, Instance = instance }],
			},
			definition,
			timeProvider);
	}

	private static Task<WorkflowCheckpointRequest> DeliverAsync(WorkflowCheckpointRequest previous, WorkflowDefinition definition, params WorkflowEvent[] events)
	{
		WorkflowInstanceId instance = new() { InstanceId = INSTANCE_ID, ExecutionId = ExecutionIdOf(previous) };
		return DispatchAsync(NextTurn(previous, [.. events.Select(delivered => new WorkflowMessage { Event = delivered, Instance = instance })]), definition);
	}

	private static Task<WorkflowCheckpointRequest> RerunAsync(
		WorkflowCheckpointRequest finished,
		WorkflowDefinition definition,
		long sequenceNumber,
		WorkflowEvent? claimedWith = null,
		TimeProvider? timeProvider = null,
		ILogger? logger = null)
	{
		string executionId = ExecutionIdOf(finished);
		List<WorkflowMessage> messages =
		[
			new WorkflowMessage
			{
				Event = new ExecutionRerunRecord { EventId = -1, FromSequenceNumber = sequenceNumber, ExpectedExecutionId = executionId, Reason = "again" },
				Instance = new WorkflowInstanceId { InstanceId = INSTANCE_ID },
			},
		];
		if (claimedWith is not null)
		{
			messages.Add(new WorkflowMessage { Event = claimedWith, Instance = new WorkflowInstanceId { InstanceId = INSTANCE_ID, ExecutionId = executionId } });
		}

		return DispatchAsync(NextTurn(finished, [.. messages]), definition, timeProvider, logger);
	}

	private static WorkflowWorkItem NextTurn(WorkflowCheckpointRequest previous, params WorkflowMessage[] messages)
		=> new()
		{
			InstanceId = INSTANCE_ID,
			ReplayState = new WorkflowReplayState(HistoryOf(previous)),
			NewMessages = [.. messages],
		};

	private static async Task<WorkflowCheckpointRequest> DispatchAsync(WorkflowWorkItem workItem, WorkflowDefinition definition, TimeProvider? timeProvider = null, ILogger? logger = null)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		RegisteredInstanceCatalog<WorkflowDefinition> catalog = new();
		catalog.Add(new InstanceFactory<WorkflowDefinition>("TestWorkflow", version: null, _ => definition));
		TaskCompletionSource<WorkflowCheckpointRequest> checkpointed = new();
		int served = 0;

		using WorkflowDispatcher dispatcher = new(
			"dispatcher",
			(_, _) => Task.FromResult(Interlocked.Exchange(ref served, 1) == 0 ? workItem : null),
			request =>
			{
				checkpointed.TrySetResult(request);
				return Task.CompletedTask;
			},
			catalog)
		{
			TimeProvider = timeProvider ?? TimeProvider.System,
			Logger = logger ?? new CapturingLogger(),
		};

		await dispatcher.StartAsync(cancellationToken).ConfigureAwait(true);
		WorkflowCheckpointRequest result = await checkpointed.Task.WaitAsync(_assertionTimeout, cancellationToken).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, cancellationToken).ConfigureAwait(true);
		return result;
	}

	private static IReadOnlyList<WorkflowEvent> HistoryOf(WorkflowCheckpointRequest request)
		=> request.NewExecution?.SeedState.Events ?? request.ReplayState.Events;

	private static string ExecutionIdOf(WorkflowCheckpointRequest request)
		=> HistoryOf(request).OfType<ExecutionStartedRecord>().Single().Instance!.ExecutionId!;

	private static ExecutionCompletedRecord CompletionOf(WorkflowCheckpointRequest request)
		=> HistoryOf(request).OfType<ExecutionCompletedRecord>().Single();

	private static IEnumerable<string> StepNames(WorkflowCheckpointRequest request)
		=> request.StepMessages.Select(static message => Assert.IsType<StepScheduledRecord>(message.Event).Name);

	private static long SequenceOf(WorkflowCheckpointRequest request, Func<WorkflowEvent, bool> match)
	{
		List<WorkflowEvent> history = [.. HistoryOf(request)];
		int index = history.FindIndex(recorded => match(recorded));
		Assert.True(index >= 0, "The history records no such event.");
		return index;
	}

	private static long SequenceOfStep(WorkflowCheckpointRequest request, string name)
		=> SequenceOf(request, recorded => recorded is StepScheduledRecord step && string.Equals(step.Name, name, StringComparison.Ordinal));

	private static void AssertRefused(WorkflowCheckpointRequest request, CapturingLogger logger, WorkflowRerunRefusal refusal)
	{
		Assert.Null(request.NewExecution);
		Assert.Empty(request.StepMessages);
		Assert.Empty(request.TimerMessages);
		Assert.Empty(request.WorkflowMessages);
		Assert.Contains(logger.Messages(1211), message => message.Contains($": {refusal}.", StringComparison.Ordinal));
	}

	private sealed class ScriptedWorkflowDefinition(Func<WorkflowRunContext, string?, Task<string?>> execute) : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);
	}

	private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => now;
	}

	private sealed class CapturingLogger : ILogger
	{
		private readonly List<(int EventId, string Message)> _entries = [];

		public IReadOnlyList<string> Messages(int eventId)
		{
			lock (_entries)
			{
				return [.. _entries.Where(entry => entry.EventId == eventId).Select(entry => entry.Message)];
			}
		}

		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			ArgumentNullException.ThrowIfNull(formatter);
			lock (_entries)
			{
				_entries.Add((eventId.Id, formatter(state, exception)));
			}
		}
	}
}
