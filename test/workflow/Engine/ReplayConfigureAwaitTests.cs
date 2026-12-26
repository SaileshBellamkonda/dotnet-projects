// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Pins where a workflow body resumes after an await on the replay context, which is why workflow code must keep the
/// context. A task completes on the replay thread while the replay synchronization context is current, and .NET runs a
/// continuation there only when the await captured that context; otherwise it goes to the thread pool.
/// </summary>
public sealed class ReplayConfigureAwaitTests
{
	private static readonly WorkflowInstanceId _instance = new() { InstanceId = "resume-instance", ExecutionId = "resume-execution" };

	/// <summary>
	/// An await of an unfinished step resumes on the replay thread, so the next step is part of the turn, only when it
	/// continues on the context.
	/// </summary>
	/// <param name="continueOnCapturedContext">The value passed to <c>ConfigureAwait</c>.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Await_OfAnUnfinishedStep_StaysOnTheReplayThreadOnlyWithTheContext(bool continueOnCapturedContext)
	{
		// Run continuations of the test itself asynchronously, so awaiting the signal never changes the thread measured.
		TaskCompletionSource<int> resumed = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ScriptedDefinition definition = new(async context =>
		{
			await context.ScheduleStep<string>("A", null).ConfigureAwait(continueOnCapturedContext);
			resumed.TrySetResult(Environment.CurrentManagedThreadId);
			await context.ScheduleStep<string>("B", null).ConfigureAwait(true);
			return "done";
		});
		WorkflowReplayExecutor executor = new(
			new WorkflowReplayState(
			[
				new TurnStartedRecord { EventId = -1 },
				new ExecutionStartedRecord { EventId = -1, Instance = _instance },
				new StepScheduledRecord { EventId = 0, Name = "A" },
				new StepCompletedRecord { EventId = 1, TaskScheduledId = 0, Result = "\"a\"" },
			]),
			definition);

		// A thread of its own, so it is never the pool thread a detached continuation lands on.
		int replayThread = 0;
		bool scheduledInTheTurn = false;
		Thread replay = new(() =>
		{
			replayThread = Environment.CurrentManagedThreadId;
			IReadOnlyList<WorkflowAction> actions = executor.Execute();
			scheduledInTheTurn = continueOnCapturedContext && actions.OfType<ScheduleStepAction>().Any(action => action.Name == "B");
		});
		replay.Start();
		replay.Join();

		int resumedThread = await resumed.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(continueOnCapturedContext, resumedThread == replayThread);
		Assert.Equal(continueOnCapturedContext, scheduledInTheTurn);
		GC.KeepAlive(replay);
	}

	private sealed class ScriptedDefinition(Func<WorkflowRunContext, Task<string>> execute) : WorkflowDefinition
	{
		public override async Task<string?> Execute(WorkflowRunContext context, string? input) => await execute(context).ConfigureAwait(true);
	}
}
