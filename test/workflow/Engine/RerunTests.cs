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
public sealed partial class RerunTests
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
}
