// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves how a replay answers a step call under the reserved prefix: from the result recorded under its task id, by
/// computing one where history has neither a result nor a task there, and by failing the run everywhere else.
/// </summary>
public sealed class GlobalStepReplayTests
{
	private static readonly WorkflowInstanceId _instance = new() { InstanceId = "global-instance", ExecutionId = "global-execution" };
	private static readonly DateTime _firstTurn = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
	private static readonly DateTime _secondTurn = new(2026, 1, 3, 3, 4, 5, DateTimeKind.Utc);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AFirstCall_ComputesAResultAndAsksForNoWork()
	{
		(CompleteWorkflowAction completion, IReadOnlyList<GlobalStepResult> results) = Complete(State(), ReturnsTheCall("n"));

		GlobalStepResult result = Assert.Single(results);
		Assert.Equal((0, WorkflowGlobalSteps.HASH, "n"), (result.TaskId, result.Step, result.Name));
		Assert.Equal(WorkflowStatus.Completed, completion.Status);
		Assert.Equal(result.Result, completion.Result);

		// The completion took the next task id, so the call took one.
		Assert.Equal(1, completion.Id);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AReplay_ReturnsTheRecordedValue_NotARecomputedOne()
	{
		WorkflowReplayState state = State(Turn(_firstTurn, Entry(0, "n", "altered")), Started());

		(CompleteWorkflowAction completion, IReadOnlyList<GlobalStepResult> results) = Complete(state, ReturnsTheCall("n"));

		Assert.Equal("altered", completion.Result);
		Assert.Empty(results);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ACallWithNoResultDuringReplay_ComputesWithTheReplayedTurnsTime()
	{
		// The first turn's record holds no result, and the call is reached again while that turn replays.
		WorkflowReplayState state = new(
		[
			Turn(_firstTurn),
			Started(),
			Turn(_secondTurn),
		]);

		(_, IReadOnlyList<GlobalStepResult> replayed) = Complete(state, ReturnsTheCall("n"));
		(_, IReadOnlyList<GlobalStepResult> atTheFirstTime) = Complete(new WorkflowReplayState([Turn(_firstTurn), Started()]), ReturnsTheCall("n"));
		(_, IReadOnlyList<GlobalStepResult> atTheSecondTime) = Complete(new WorkflowReplayState([Turn(_secondTurn), Started()]), ReturnsTheCall("n"));

		Assert.Equal(Assert.Single(atTheFirstTime).Result, Assert.Single(replayed).Result);
		Assert.NotEqual(Assert.Single(atTheSecondTime).Result, Assert.Single(replayed).Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ACallWhereNoRecordHoldsTheId_Computes_WhileALaterTaskStays()
	{
		// History holds task 1 and nothing under id 0, as after a rewind that removed the step there.
		WorkflowReplayState state = State(new StepScheduledRecord { EventId = 1, Name = "B" }, new StepCompletedRecord { EventId = -1, TaskScheduledId = 1, Result = "\"b\"" });
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			string value = await Call(context, "n").ConfigureAwait(true);
			await context.ScheduleStep<string>("B", null).ConfigureAwait(true);
			return value;
		});

		(CompleteWorkflowAction completion, IReadOnlyList<GlobalStepResult> results) = Complete(state, definition);

		Assert.Equal(WorkflowStatus.Completed, completion.Status);
		Assert.Equal(0, Assert.Single(results).TaskId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ACallAtAnIdARecordedTaskHolds_FailsTheRun()
	{
		WorkflowReplayState state = State(new StepScheduledRecord { EventId = 0, Name = "A" });

		AssertDiverged(state, ReturnsTheCall("n"), "task id 0", WorkflowGlobalSteps.HASH, "'n'");
	}

	[Theory]
	[InlineData("other")]
	[InlineData("N")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ACallOfAnotherName_FailsTheRun(string recordedName)
	{
		WorkflowReplayState state = State(Turn(_firstTurn, Entry(0, recordedName, "value")), Started());

		AssertDiverged(state, ReturnsTheCall("n"), "task id 0", WorkflowGlobalSteps.HASH, $"'{recordedName}'");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ACallWhoseIdHoldsAnotherGlobalStepsResult_FailsTheRun()
	{
		WorkflowReplayState state = State(Turn(_firstTurn, new GlobalStepResult { TaskId = 0, Step = "$global/Other", Name = "n", Result = "value" }), Started());

		AssertDiverged(state, ReturnsTheCall("n"), "task id 0", "$global/Other");
	}

	[Theory]
	[InlineData("step")]
	[InlineData("timer")]
	[InlineData("sub-workflow")]
	[InlineData("receive")]
	[InlineData("send")]
	[InlineData("entity")]
	[InlineData("lock")]
	[InlineData("approval")]
	[InlineData("version")]
	[InlineData("deadline")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnotherKindOfCallAtAnIdThatHoldsAResult_FailsTheRunAndAsksForNothing(string kind)
	{
		WorkflowReplayState state = State(Turn(_firstTurn, Entry(0, "n", "value")), Started());
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			await AskForAsync(context, kind).ConfigureAwait(true);
			return "done";
		});

		AssertDiverged(state, definition, "task id 0", WorkflowGlobalSteps.HASH, "'n'");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheReleaseOfAnEntityLockAtAnIdThatHoldsAResult_FailsTheRun()
	{
		WorkflowReplayState state = State(
			Turn(_firstTurn, Entry(1, "n", "value")),
			Started(),
			new EntityLockRequestedRecord { EventId = 0, LockSet = ["@counter@one"], ReplyToInstanceId = "global-instance", ReplyToExecutionId = "global-execution", TaskScheduledId = 0 },
			new EntityLockGrantedRecord { EventId = -1, TaskScheduledId = 0 });
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			IAsyncDisposable held = await context.LockEntities(["@counter@one"]).ConfigureAwait(true);
			await held.DisposeAsync().ConfigureAwait(true);
			return "done";
		});

		AssertDiverged(state, definition, "task id 1", "the release of an entity lock", "'n'");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheWithdrawalOfAnApprovalAtAnIdThatHoldsAResult_FailsTheRun()
	{
		WorkflowReplayState state = State(
			Turn(_firstTurn, Entry(1, "n", "value")),
			Started(),
			new ApprovalRequestedRecord { EventId = 0, ApprovalId = "approval", GroupName = "group", Description = "description", Timeout = TimeSpan.FromHours(1), ExpiresAt = _secondTurn },
			new EventRaisedRecord { EventId = -1, Name = "withdraw" });
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			using CancellationTokenSource withdraw = new();
			Task<ApprovalResult> approval = context.RequestApproval("group", "description", TimeSpan.FromHours(1), withdraw.Token);
			await context.ReceiveEvent<string>("withdraw", null, CancellationToken.None).ConfigureAwait(true);
#pragma warning disable CA1849, VSTHRD103 // Workflow code cancels synchronously: CancelAsync would leave the replay's thread.
			withdraw.Cancel();
#pragma warning restore CA1849, VSTHRD103
			return approval.IsCanceled ? "withdrawn" : "open";
		});

		(IReadOnlyList<WorkflowAction> actions, _) = Run(state, definition);

		CompleteWorkflowAction completion = Assert.Single(actions.OfType<CompleteWorkflowAction>());
		Assert.Equal(WorkflowStatus.Failed, completion.Status);
		Assert.Contains("the withdrawal of an approval", completion.FailureDetails!.ErrorMessage, StringComparison.Ordinal);
		Assert.DoesNotContain(actions, action => action is CancelApprovalAction);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AVersionCallThatTakesItsIdAgain_FailsTheRunWhereAResultHoldsThatId()
	{
		WorkflowReplayState state = State(
			Turn(_firstTurn, Entry(0, "n", "value")),
			Started(),
			new VersionRecordedRecord { EventId = 0, VersionKey = "key", Value = "v1", ConsumesTaskId = true });
		ScriptedWorkflowDefinition definition = new((context, _) => Task.FromResult<string?>(context.GetVersion("key", "v2")));

		AssertDiverged(state, definition, "task id 0", "version 'key'");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AMismatch_CannotBeCaughtByTheWorkflow()
	{
		WorkflowReplayState state = State(new StepScheduledRecord { EventId = 0, Name = "A" });
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
#pragma warning disable CA1031 // The point of the test is that nothing the workflow catches hides the failure.
			try
			{
				return await Call(context, "n").ConfigureAwait(true);
			}
			catch (Exception)
			{
				return "swallowed";
			}
#pragma warning restore CA1031
		});

		AssertDiverged(state, definition, "task id 0");
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AMismatchedCallThatLosesARace_StillFailsTheRun(bool againstACompletedTask, bool continuesAsNew)
	{
		WorkflowReplayState state = State(
			new StepScheduledRecord { EventId = 0, Name = "A" },
			new TimerCreatedRecord { EventId = 1, FireAt = _secondTurn },
			new TimerFiredRecord { EventId = -1, TimerId = 1, FireAt = _secondTurn });
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			Task<string> call = Call(context, "n");
			await Task.WhenAny(call, againstACompletedTask ? Task.CompletedTask : context.CreateTimer(_secondTurn, true, CancellationToken.None)).ConfigureAwait(true);

			if (continuesAsNew)
			{
				context.ContinueAsNew(null);
			}

			return "done";
		});

		(IReadOnlyList<WorkflowAction> actions, WorkflowReplayExecutor executor) = Run(state, definition);

		CompleteWorkflowAction completion = Assert.Single(actions.OfType<CompleteWorkflowAction>());
		Assert.Equal(WorkflowStatus.Failed, completion.Status);
		Assert.Equal(typeof(NonDeterministicWorkflowException).FullName, completion.FailureDetails!.ErrorType);
		Assert.Contains("called global step '$global/Hash' (call 'n') at task id 0", completion.FailureDetails.ErrorMessage, StringComparison.Ordinal);
		Assert.Empty(executor.NewGlobalResults);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AMismatch_DoesNotAskAgainForWorkHistoryAlreadyRecords()
	{
		// The mismatch is found before replay reaches the record that confirms the step.
		WorkflowReplayState state = State(Turn(_firstTurn, Entry(1, "other", "value")), Started(), new StepScheduledRecord { EventId = 0, Name = "A" });
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			Task<string> step = context.ScheduleStep<string>("A", null);
			await Call(context, "n").ConfigureAwait(true);
			return await step.ConfigureAwait(true);
		});

		(IReadOnlyList<WorkflowAction> actions, _) = Run(state, definition);

		Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARewindAnalysisWhoseOnlyDivergenceIsAGlobalClash_TreatsTheFailureAsHandled()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			Task<string> first = context.ScheduleStep<string>("A", null);
			await context.ScheduleStep<string>("B", null).ConfigureAwait(true);
			await Call(context, first.IsFaulted ? "failed" : "succeeded").ConfigureAwait(true);
			await context.ScheduleStep<string>("C", null).ConfigureAwait(true);
			return "done";
		});
		WorkflowEvent[] history =
		[
			Turn(_firstTurn),
			Started(),
			new StepScheduledRecord { EventId = 0, Name = "A" },
			new StepScheduledRecord { EventId = 1, Name = "B" },
			Turn(_secondTurn, Entry(2, "failed", "value")),
			new StepFailedRecord { EventId = -1, TaskScheduledId = 0, Reason = "boom" },
			new StepCompletedRecord { EventId = -1, TaskScheduledId = 1, Result = "\"b\"" },
			new StepScheduledRecord { EventId = 3, Name = "C" },
		];

		HashSet<int>? stopping = await RewindFailureAnalysis.FindStoppingAsync(
			history,
			[0],
			RewindFailureAnalysis.FindFollowedByWork(history, [0]),
			replayed =>
			{
				ReplayTrace trace = new();
				new WorkflowReplayExecutor(new WorkflowReplayState(replayed), definition) { Trace = trace }.Execute();
				return Task.FromResult(trace);
			},
			TestContext.Current.CancellationToken);

		Assert.Empty(stopping!);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("too long")]
	[InlineData("unpaired")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnInvalidName_ThrowsAndTakesNoTaskId(string? name)
	{
		// Built here, because a test case argument cannot carry half of a surrogate pair.
		string? actual = name switch
		{
			"too long" => new string('n', 129),
			"unpaired" => new string('\ud800', 1),
			_ => name,
		};
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			await Assert.ThrowsAnyAsync<ArgumentException>(() => Call(context, actual!)).ConfigureAwait(true);
			return await Call(context, new string('n', 128)).ConfigureAwait(true);
		});

		(CompleteWorkflowAction completion, IReadOnlyList<GlobalStepResult> results) = Complete(State(), definition);

		Assert.Equal(WorkflowStatus.Completed, completion.Status);
		Assert.Equal(0, Assert.Single(results).TaskId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ACaughtRefusedInput_ReplaysWithoutDivergence()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			try
			{
				await context.ScheduleStep<string>(WorkflowGlobalSteps.HASH, null, "n", 9007199254740993L).ConfigureAwait(true);
			}
			catch (ArgumentException)
			{
				await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			}

			return "done";
		});
		WorkflowReplayState state = State(new StepScheduledRecord { EventId = 0, Name = "A" }, new StepCompletedRecord { EventId = -1, TaskScheduledId = 0, Result = "\"a\"" });

		(CompleteWorkflowAction completion, IReadOnlyList<GlobalStepResult> results) = Complete(state, definition);

		Assert.Equal(WorkflowStatus.Completed, completion.Status);
		Assert.Empty(results);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ACanceledCall_TakesNoTaskId()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			StepScheduleOptions canceled = new() { AbandonToken = new CancellationToken(canceled: true) };
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => context.ScheduleStep<string>(WorkflowGlobalSteps.HASH, null, canceled, "n", null)).ConfigureAwait(true);
			return await Call(context, "n").ConfigureAwait(true);
		});

		(_, IReadOnlyList<GlobalStepResult> results) = Complete(State(), definition);

		Assert.Equal(0, Assert.Single(results).TaskId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ACallReachedAtAResume_ComputesOnceAndIsReturnedAfterwards()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			string value = await Call(context, "n").ConfigureAwait(true);
			await context.ScheduleStep<string>("B", null).ConfigureAwait(true);
			return value;
		});
		List<WorkflowEvent> history =
		[
			Turn(_firstTurn),
			Started(),
			new StepScheduledRecord { EventId = 0, Name = "A" },
			Turn(_firstTurn),
			new ExecutionSuspendedRecord { EventId = -1 },
			Turn(_firstTurn),
			new StepCompletedRecord { EventId = -1, TaskScheduledId = 0, Result = "\"a\"" },
		];

		(_, WorkflowReplayExecutor suspended) = Run(new WorkflowReplayState(history), definition);
		Assert.Empty(suspended.NewGlobalResults);

		TurnStartedRecord resume = Turn(_secondTurn);
		history.AddRange([resume, new ExecutionResumedRecord { EventId = -1 }]);
		(IReadOnlyList<WorkflowAction> actions, WorkflowReplayExecutor resumed) = Run(new WorkflowReplayState(history), definition);
		GlobalStepResult computed = Assert.Single(resumed.NewGlobalResults);
		Assert.Equal("B", Assert.IsType<ScheduleStepAction>(Assert.Single(actions)).Name);

		// The next turn finds the result on the record of the turn that computed it.
		resume.GlobalResults = [computed];
		history.AddRange([new StepScheduledRecord { EventId = 2, Name = "B" }, Turn(_secondTurn), new StepCompletedRecord { EventId = -1, TaskScheduledId = 2, Result = "\"b\"" }]);
		(CompleteWorkflowAction completion, IReadOnlyList<GlobalStepResult> results) = Complete(new WorkflowReplayState(history), definition);
		Assert.Equal(computed.Result, completion.Result);
		Assert.Empty(results);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ATerminatedRun_ReplaysItsRecordedResultsAndTerminates()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			string value = await Call(context, "n").ConfigureAwait(true);
			await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			return value;
		});
		WorkflowReplayState state = State(
			Turn(_firstTurn, Entry(0, "n", "value")),
			Started(),
			new StepScheduledRecord { EventId = 1, Name = "A" },
			new ExecutionTerminatedRecord { EventId = -1, Input = "stop" });

		(CompleteWorkflowAction completion, IReadOnlyList<GlobalStepResult> results) = Complete(state, definition);

		Assert.Equal(WorkflowStatus.Terminated, completion.Status);
		Assert.Empty(results);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnUnknownGlobalStep_FailsTheRun()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) => await context.ScheduleStep<string>("$global/Nope", null, "n", null).ConfigureAwait(true));

		AssertDiverged(State(), definition, "task id 0", "$global/Nope");
	}

	[Theory]
	[InlineData(10_000, WorkflowStatus.Completed)]
	[InlineData(10_001, WorkflowStatus.Failed)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ATurn_ComputesNoMoreThanTenThousandResults(int calls, WorkflowStatus expected)
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			for (int index = 0; index < calls; index++)
			{
				await Call(context, "n").ConfigureAwait(true);
			}

			return "done";
		});

		(CompleteWorkflowAction completion, IReadOnlyList<GlobalStepResult> results) = Complete(State(), definition);

		Assert.Equal(expected, completion.Status);
		Assert.Equal(expected == WorkflowStatus.Completed ? calls : 0, results.Count);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ADivergedTurn_ExposesNoResults()
	{
		// The call computes, and the replay then disagrees with history about the step after it.
		WorkflowReplayState state = State(new StepScheduledRecord { EventId = 1, Name = "Recorded" });
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			await Call(context, "n").ConfigureAwait(true);
			return await context.ScheduleStep<string>("Changed", null).ConfigureAwait(true);
		});

		(IReadOnlyList<WorkflowAction> actions, WorkflowReplayExecutor executor) = Run(state, definition);

		Assert.Contains(actions, action => action is CompleteWorkflowAction { Status: WorkflowStatus.Failed });
		Assert.Empty(executor.NewGlobalResults);
	}

	private static Task<string> Call(WorkflowRunContext context, string name)
		=> context.ScheduleStep<string>(WorkflowGlobalSteps.HASH, null, name, null);

	private static ScriptedWorkflowDefinition ReturnsTheCall(string name)
		=> new(async (context, _) => await Call(context, name).ConfigureAwait(true));

	private static async Task AskForAsync(WorkflowRunContext context, string kind)
	{
		switch (kind)
		{
			case "step":
				await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
				break;
			case "timer":
				await context.CreateTimer(_secondTurn, true, CancellationToken.None).ConfigureAwait(true);
				break;
			case "sub-workflow":
				await context.CreateSubWorkflow<string>("Child", null, null, null).ConfigureAwait(true);
				break;
			case "receive":
				await context.ReceiveEvent<string>("E", TimeSpan.FromHours(1), CancellationToken.None).ConfigureAwait(true);
				break;
			case "send":
				context.SendEvent("target", "E", null);
				break;
			case "entity":
				await context.CallEntity<string>("@counter@one", "add", 1).ConfigureAwait(true);
				break;
			case "lock":
				await context.LockEntities(["@counter@one"]).ConfigureAwait(true);
				break;
			case "approval":
				await context.RequestApproval("group", "description", TimeSpan.FromHours(1), CancellationToken.None).ConfigureAwait(true);
				break;
			case "version":
				context.GetVersion("key", "v1");
				break;
			default:
				context.SetDeadline(_secondTurn);
				break;
		}
	}

	private static void AssertDiverged(WorkflowReplayState state, ScriptedWorkflowDefinition definition, params string[] messageParts)
	{
		ReplayTrace trace = new();
		WorkflowReplayExecutor executor = new(state, definition) { Trace = trace };

		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		Assert.Equal(WorkflowStatus.Failed, completion.Status);
		Assert.Equal(typeof(NonDeterministicWorkflowException).FullName, completion.FailureDetails!.ErrorType);
		Assert.All(messageParts, part => Assert.Contains(part, completion.FailureDetails.ErrorMessage, StringComparison.Ordinal));
		Assert.True(trace.Diverged);
		Assert.Empty(executor.NewGlobalResults);
	}

	private static (IReadOnlyList<WorkflowAction> Actions, WorkflowReplayExecutor Executor) Run(WorkflowReplayState state, WorkflowDefinition definition)
	{
		WorkflowReplayExecutor executor = new(state, definition);
		return (executor.Execute(), executor);
	}

	/// <summary>Runs a turn that is expected to end the execution.</summary>
	private static (CompleteWorkflowAction Completion, IReadOnlyList<GlobalStepResult> Results) Complete(WorkflowReplayState state, WorkflowDefinition definition)
	{
		(IReadOnlyList<WorkflowAction> actions, WorkflowReplayExecutor executor) = Run(state, definition);
		return (Assert.Single(actions.OfType<CompleteWorkflowAction>()), executor.NewGlobalResults);
	}

	private static TurnStartedRecord Turn(DateTime at, params GlobalStepResult[] results)
		=> new() { EventId = -1, Timestamp = at, GlobalResults = results.Length == 0 ? null : results };

	private static ExecutionStartedRecord Started() => new() { EventId = -1, Instance = _instance };

	private static GlobalStepResult Entry(int taskId, string name, string result)
		=> new() { TaskId = taskId, Step = WorkflowGlobalSteps.HASH, Name = name, Result = result };

	/// <summary>A history of a started execution: the first turn's record and the start, then <paramref name="events"/>.</summary>
	private static WorkflowReplayState State(params WorkflowEvent[] events)
		=> events is [TurnStartedRecord, ExecutionStartedRecord, ..]
			? new WorkflowReplayState(events)
			: new WorkflowReplayState([Turn(_firstTurn), Started(), .. events]);

	private sealed class ScriptedWorkflowDefinition(Func<WorkflowRunContext, string?, Task<string?>> execute) : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);

		public override void HandleExternalEvent(WorkflowRunContext context, string name, string? input)
		{
		}
	}
}
