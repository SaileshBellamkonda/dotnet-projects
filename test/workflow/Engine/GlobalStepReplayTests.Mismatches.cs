// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class GlobalStepReplayTests
{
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
}
