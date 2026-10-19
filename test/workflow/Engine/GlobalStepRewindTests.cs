// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves which global step results a rewind keeps, and what a call added by changed code meets after one.
/// </summary>
/// <remarks>
/// A rewind that removes a failure, or revives a failed execution, drops the results above the highest task id history
/// records a task under: no recorded task can have received them.
/// </remarks>
public sealed class GlobalStepRewindTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AValueComputedWhileHandlingTheFailure_DoesNotReachTheSuccessPath()
	{
		using GlobalStepHarness harness = new();
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			try
			{
				await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			}
			catch (StepFailedException)
			{
				await context.HashAsync("n").ConfigureAwait(true);
				throw;
			}

			return await context.HashAsync("n").ConfigureAwait(true);
		});
		WorkflowCheckpointRequest failed = await FailAsync(harness, definition, taskId: 0);
		string whileHandling = Assert.Single(GlobalStepHarness.ResultsOf(failed)).Result;

		WorkflowCheckpointRequest rewound = await harness.RewindAsync(failed, definition);

		Assert.Empty(GlobalStepHarness.ResultsOf(rewound));

		// The dropped entry goes from a copy: the failed execution's own records keep it.
		Assert.Single(rewound.ReplayState.Events.OfType<TurnStartedRecord>().SelectMany(static turn => turn.GlobalResults ?? []));

		WorkflowCheckpointRequest done = await SucceedAsync(harness, rewound, definition, taskId: 0);
		Assert.NotEqual(whileHandling, GlobalStepHarness.CompletionOf(done).Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AValueComputedBeforeTheFailedStep_IsKept_AndTheStepGetsTheSameInput()
	{
		using GlobalStepHarness harness = new();
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			string key = await context.HashAsync("key").ConfigureAwait(true);
			await context.ScheduleStep<string>("A", null, key).ConfigureAwait(true);
			return key;
		});
		WorkflowCheckpointRequest started = await harness.StartAsync(definition);
		WorkflowCheckpointRequest failed = await harness.DeliverAsync(started, definition, GlobalStepHarness.StepFailed(1));

		WorkflowCheckpointRequest rewound = await harness.RewindAsync(failed, definition);
		WorkflowCheckpointRequest again = await harness.ContinueAsync(rewound, definition);

		Assert.Equal(InputOfTheOnlyStep(started), InputOfTheOnlyStep(again));
		Assert.Single(harness.Counted);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AValueACompensationFollowed_IsKept()
	{
		using GlobalStepHarness harness = new();
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			try
			{
				return await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			}
			catch (StepFailedException)
			{
				string key = await context.HashAsync("undo").ConfigureAwait(true);
				await context.ScheduleStep<string>("Compensate", null, key).ConfigureAwait(true);
				throw;
			}
		});
		WorkflowCheckpointRequest failed = await harness.DeliverAsync(await FailAsync(harness, definition, taskId: 0), definition, GlobalStepHarness.StepDone(2, "undone"));
		Assert.Equal(WorkflowStatus.Failed, GlobalStepHarness.CompletionOf(failed).Status);

		WorkflowCheckpointRequest rewound = await harness.RewindAsync(failed, definition);

		Assert.Equal(GlobalStepHarness.ResultsOf(failed), GlobalStepHarness.ResultsOf(rewound));
		Assert.Single(GlobalStepHarness.ResultsOf(rewound));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AParallelBranchsValue_IsKeptOnlyWhenARecordedTaskFollowsIt(bool followed)
	{
		using GlobalStepHarness harness = new();
		ScriptedWorkflowDefinition definition = new(async (context, input) =>
		{
			Task<string> a = context.ScheduleStep<string>("A", null);
			string value = await context.HashAsync("branch").ConfigureAwait(true);
			if (followed)
			{
				_ = context.ScheduleStep<string>("B", null, value);
			}

			await a.ConfigureAwait(true);
			return value;
		});
		WorkflowCheckpointRequest failed = followed
			? await harness.DeliverAsync(await FailAsync(harness, definition, taskId: 0), definition, GlobalStepHarness.StepDone(2, "b"))
			: await FailAsync(harness, definition, taskId: 0);

		WorkflowCheckpointRequest rewound = await harness.RewindAsync(failed, definition);

		Assert.Equal(followed ? 1 : 0, GlobalStepHarness.ResultsOf(rewound).Count);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ASuspendedRunWithNothingRemoved_KeepsEveryValue()
	{
		using GlobalStepHarness harness = new();
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			Task<string> a = context.ScheduleStep<string>("A", null);
			string value = await context.HashAsync("n").ConfigureAwait(true);
			await a.ConfigureAwait(true);
			return value;
		});
		WorkflowCheckpointRequest suspended = await harness.DeliverAsync(await harness.StartAsync(definition), definition, new ExecutionSuspendedRecord { EventId = -1 });

		WorkflowCheckpointRequest rewound = await harness.RewindAsync(suspended, definition);

		Assert.NotNull(rewound.NewExecution);
		Assert.Single(GlobalStepHarness.ResultsOf(rewound));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AValueComputedWhileHandlingATimedOutApproval_DoesNotSurviveItBeingAskedAgain()
	{
		using GlobalStepHarness harness = new();
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			ApprovalResult result = await context.RequestApproval("group", "description", TimeSpan.FromHours(1)).ConfigureAwait(true);
			return result.Decision == ApprovalDecision.TimeOut ? await context.HashAsync("n").ConfigureAwait(true) : "approved";
		});
		WorkflowCheckpointRequest started = await harness.StartAsync(definition);
		string approvalId = GlobalStepHarness.HistoryOf(started).OfType<ApprovalRequestedRecord>().Single().ApprovalId;
		WorkflowCheckpointRequest completed = await harness.DeliverAsync(started, definition, new ApprovalResolvedRecord { EventId = -1, TaskScheduledId = 0, ApprovalId = approvalId, Decision = ApprovalDecision.TimeOut });
		Assert.Single(GlobalStepHarness.ResultsOf(completed));

		WorkflowCheckpointRequest rewound = await harness.RewindAsync(completed, definition);

		Assert.Empty(GlobalStepHarness.ResultsOf(rewound));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ASecondRewind_KeepsALateValueATaskFollowed()
	{
		using GlobalStepHarness harness = new();
		ScriptedWorkflowDefinition before = new(async (context, _) => await context.ScheduleStep<string>("A", null).ConfigureAwait(true));
		WorkflowCheckpointRequest rewound = await harness.RewindAsync(await FailAsync(harness, before, taskId: 0), before);

		ScriptedWorkflowDefinition after = new(async (context, _) =>
		{
			string value = await context.HashAsync("late").ConfigureAwait(true);
			await context.ScheduleStep<string>("A", null, value).ConfigureAwait(true);
			return value;
		});
		WorkflowCheckpointRequest again = await harness.ContinueAsync(rewound, after);
		string stored = Assert.Single(GlobalStepHarness.ResultsOf(again)).Result;
		WorkflowCheckpointRequest failedAgain = await harness.DeliverAsync(again, after, GlobalStepHarness.StepFailed(1));

		WorkflowCheckpointRequest rewoundAgain = await harness.RewindAsync(failedAgain, after);

		Assert.Equal(stored, Assert.Single(GlobalStepHarness.ResultsOf(rewoundAgain)).Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ChangedCode_MayAddACallAfterTheFailedStep()
	{
		using GlobalStepHarness harness = new();
		ScriptedWorkflowDefinition before = new(async (context, _) => await context.ScheduleStep<string>("A", null).ConfigureAwait(true));
		ScriptedWorkflowDefinition after = new(async (context, _) =>
		{
			Task<string> a = context.ScheduleStep<string>("A", null);
			string value = await context.HashAsync("added").ConfigureAwait(true);
			await a.ConfigureAwait(true);
			return value;
		});

		await AssertCompletesAfterRewindAsync(harness, before, after, failedTaskId: 0, retriedTaskId: 0);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ChangedCode_MayAddACallBeforeTheFailedStep_WhereAHandlersValueWas()
	{
		using GlobalStepHarness harness = new();
		ScriptedWorkflowDefinition before = new(async (context, _) =>
		{
			try
			{
				return await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			}
			catch (StepFailedException)
			{
				await context.HashAsync("handler").ConfigureAwait(true);
				throw;
			}
		});
		ScriptedWorkflowDefinition after = new(async (context, _) =>
		{
			string value = await context.HashAsync("added").ConfigureAwait(true);
			await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			return value;
		});

		await AssertCompletesAfterRewindAsync(harness, before, after, failedTaskId: 0, retriedTaskId: 1);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ChangedCode_MayReplaceTheFailedStepWithACall_WhileALaterParallelTaskStaysRecorded()
	{
		using GlobalStepHarness harness = new();
		ScriptedWorkflowDefinition before = new(async (context, _) =>
		{
			Task<string> a = context.ScheduleStep<string>("A", null);
			Task<string> b = context.ScheduleStep<string>("B", null);
			return await a.ConfigureAwait(true) + await b.ConfigureAwait(true);
		});
		ScriptedWorkflowDefinition after = new(async (context, _) =>
		{
			string value = await context.HashAsync("instead").ConfigureAwait(true);
			await context.ScheduleStep<string>("B", null).ConfigureAwait(true);
			await context.ScheduleStep<string>("C", null).ConfigureAwait(true);
			return value;
		});

		// The failure ends the run only once the parallel task has finished.
		WorkflowCheckpointRequest failed = await harness.DeliverAsync(await FailAsync(harness, before, taskId: 0), before, GlobalStepHarness.StepDone(1, "b"));
		WorkflowCheckpointRequest rewound = await harness.RewindAsync(failed, before);

		WorkflowCheckpointRequest again = await harness.ContinueAsync(rewound, after);
		string stored = Assert.Single(GlobalStepHarness.ResultsOf(again)).Result;
		WorkflowCheckpointRequest done = await harness.DeliverAsync(again, after, GlobalStepHarness.StepDone(2, "c"));

		Assert.Equal(stored, GlobalStepHarness.CompletionOf(done).Result);
		Assert.Equal(WorkflowStatus.Completed, GlobalStepHarness.CompletionOf(done).Status);
		Assert.Single(harness.Counted);
	}

	[Theory]
	[InlineData("P")]
	[InlineData("timer")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ChangedCode_ThatAddsACallBeforeAKeptTask_Fails(string kept)
	{
		using GlobalStepHarness harness = new();
		bool isTimer = string.Equals(kept, "timer", StringComparison.Ordinal);
		ScriptedWorkflowDefinition before = new(async (context, input) =>
		{
			if (isTimer)
			{
				_ = context.CreateTimer(context.CurrentUtcDateTime.AddDays(1), true, CancellationToken.None);
			}
			else
			{
				_ = context.ScheduleStep<string>(kept, null);
			}

			return await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
		});
		ScriptedWorkflowDefinition after = new(async (context, _) =>
		{
			await context.HashAsync("added").ConfigureAwait(true);
			return await before.Execute(context, null).ConfigureAwait(true);
		});
		WorkflowCheckpointRequest rewound = await harness.RewindAsync(await FailAsync(harness, before, taskId: 1), before);

		WorkflowCheckpointRequest again = await harness.ContinueAsync(rewound, after);

		AssertNonDeterministic(again);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ChangedCode_ThatAddsACallOfAnotherNameBeforeAKeptValue_Fails()
	{
		using GlobalStepHarness harness = new();
		ScriptedWorkflowDefinition before = Keyed();
		ScriptedWorkflowDefinition after = new(async (context, _) =>
		{
			await context.HashAsync("other").ConfigureAwait(true);
			return await before.Execute(context, null).ConfigureAwait(true);
		});
		WorkflowCheckpointRequest rewound = await harness.RewindAsync(await FailAsync(harness, before, taskId: 1), before);

		WorkflowCheckpointRequest again = await harness.ContinueAsync(rewound, after);

		AssertNonDeterministic(again);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ChangedCode_ThatAddsACallOfTheSameName_TakesTheKeptValue_AndTheOldCallComputesAnew()
	{
		using GlobalStepHarness harness = new();
		ScriptedWorkflowDefinition before = Keyed();
		ScriptedWorkflowDefinition after = new(async (context, _) =>
		{
			string added = await context.HashAsync("key").ConfigureAwait(true);
			string old = await context.HashAsync("key").ConfigureAwait(true);
			await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			return added + "|" + old;
		});
		WorkflowCheckpointRequest failed = await FailAsync(harness, before, taskId: 1);
		string kept = Assert.Single(GlobalStepHarness.ResultsOf(failed)).Result;
		WorkflowCheckpointRequest rewound = await harness.RewindAsync(failed, before);

		WorkflowCheckpointRequest done = await SucceedAsync(harness, rewound, after, taskId: 2);

		string[] values = GlobalStepHarness.CompletionOf(done).Result!.Split('|');
		Assert.Equal(kept, values[0]);
		Assert.NotEqual(kept, values[1]);
	}

	private static ScriptedWorkflowDefinition Keyed() => new(async (context, _) =>
	{
		string key = await context.HashAsync("key").ConfigureAwait(true);
		await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
		return key;
	});

	private static async Task<WorkflowCheckpointRequest> FailAsync(GlobalStepHarness harness, WorkflowDefinition definition, int taskId)
		=> await harness.DeliverAsync(await harness.StartAsync(definition).ConfigureAwait(true), definition, GlobalStepHarness.StepFailed(taskId)).ConfigureAwait(true);

	private static async Task<WorkflowCheckpointRequest> SucceedAsync(GlobalStepHarness harness, WorkflowCheckpointRequest rewound, WorkflowDefinition definition, int taskId)
		=> await harness.DeliverAsync(await harness.ContinueAsync(rewound, definition).ConfigureAwait(true), definition, GlobalStepHarness.StepDone(taskId, "a")).ConfigureAwait(true);

	/// <summary>Fails a run, rewinds it onto changed code, and proves the added call is computed once and then returned.</summary>
	private static async Task AssertCompletesAfterRewindAsync(GlobalStepHarness harness, WorkflowDefinition before, WorkflowDefinition after, int failedTaskId, int retriedTaskId)
	{
		WorkflowCheckpointRequest rewound = await harness.RewindAsync(await FailAsync(harness, before, failedTaskId).ConfigureAwait(true), before).ConfigureAwait(true);
		int counted = harness.Counted.Count;

		WorkflowCheckpointRequest again = await harness.ContinueAsync(rewound, after).ConfigureAwait(true);
		string stored = Assert.Single(GlobalStepHarness.ResultsOf(again)).Result;
		Assert.Equal(counted + 1, harness.Counted.Count);
		WorkflowCheckpointRequest done = await harness.DeliverAsync(again, after, GlobalStepHarness.StepDone(retriedTaskId, "a")).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, GlobalStepHarness.CompletionOf(done).Status);
		Assert.Equal(stored, GlobalStepHarness.CompletionOf(done).Result);
		Assert.Equal(counted + 1, harness.Counted.Count);
	}

	private static void AssertNonDeterministic(WorkflowCheckpointRequest turn)
	{
		ExecutionCompletedRecord completion = GlobalStepHarness.CompletionOf(turn);
		Assert.Equal(WorkflowStatus.Failed, completion.Status);
		Assert.Equal(typeof(NonDeterministicWorkflowException).FullName, completion.FailureDetails!.ErrorType);
		Assert.Contains("global step", completion.FailureDetails.ErrorMessage, StringComparison.Ordinal);
	}

	private static string? InputOfTheOnlyStep(WorkflowCheckpointRequest turn)
		=> Assert.IsType<StepScheduledRecord>(Assert.Single(turn.StepMessages).Event).Input;
}
