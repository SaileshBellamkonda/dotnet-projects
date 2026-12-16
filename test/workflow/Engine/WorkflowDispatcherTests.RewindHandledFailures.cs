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
	public async Task Rewind_AfterAHandledFailure_RunsOnlyTheLaterFailureAgain()
	{
		ScriptedWorkflowDefinition definition = CompensatedThen("B");
		WorkflowCheckpointRequest failed = await RunTurnsAsync(definition, [Fails(0)], [Succeeds(1)], [Fails(2)]).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, failed.ReplayState.Status);

		(WorkflowCheckpointRequest rewound, WorkflowCheckpointRequest again) = await RewindAndRunAsync(failed, definition).ConfigureAwait(true);

		Assert.Contains(rewound.NewExecution!.SeedState.Events, e => e is StepFailedRecord { TaskScheduledId: 0 });
		Assert.DoesNotContain(again.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
		StepScheduledRecord scheduled = Assert.IsType<StepScheduledRecord>(Assert.Single(again.StepMessages).Event);
		Assert.Equal("B", scheduled.Name);
		Assert.Equal(2, scheduled.EventId);

		WorkflowCheckpointRequest done = await RunSingleBatchAsync(NextTurn(again, CompletedStep(again)), definition, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, done.ReplayState.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_AFailureCompensatedAndRethrown_IsKeptAndFailsTheSameWay()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			try
			{
				return await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			}
			catch (StepFailedException)
			{
				await context.ScheduleStep<string>("Undo", null).ConfigureAwait(true);
				throw;
			}
		});
		WorkflowCheckpointRequest failed = await RunTurnsAsync(definition, [Fails(0)], [Succeeds(1)]).ConfigureAwait(true);
		ExecutionCompletedRecord first = Assert.Single(failed.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>());

		(_, WorkflowCheckpointRequest again) = await RewindAndRunAsync(failed, definition).ConfigureAwait(true);

		Assert.Empty(again.StepMessages);
		ExecutionCompletedRecord second = Assert.Single(again.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>());
		Assert.Equal(WorkflowStatus.Failed, second.Status);
		Assert.Equal(first.Result, second.Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_AFailureHandledInOneBranch_RunsOnlyTheOtherBranchAgain()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			async Task<string> HandledAsync()
			{
				try
				{
					return await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
				}
				catch (StepFailedException)
				{
					return await context.ScheduleStep<string>("Undo", null).ConfigureAwait(true);
				}
			}

			Task<string> handled = HandledAsync();
			Task<string> other = context.ScheduleStep<string>("B", null);
			await Task.WhenAll(handled, other).ConfigureAwait(true);
			return "done";
		});
		WorkflowCheckpointRequest failed = await RunTurnsAsync(definition, [Fails(0)], [Succeeds(2)], [Fails(1)]).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, failed.ReplayState.Status);

		(_, WorkflowCheckpointRequest again) = await RewindAndRunAsync(failed, definition).ConfigureAwait(true);

		Assert.DoesNotContain(again.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
		Assert.Equal("B", Assert.IsType<StepScheduledRecord>(Assert.Single(again.StepMessages).Event).Name);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_FailuresTheWorkflowHandledTogether_AreBothKept()
	{
		// Only the second failure resumes the workflow, but what it then does needs the first one too.
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			Task<string> a = context.ScheduleStep<string>("A", null);
			Task<string> b = context.ScheduleStep<string>("B", null);
			try
			{
				await Task.WhenAll(a, b).ConfigureAwait(true);
			}
			catch (StepFailedException)
			{
				await context.ScheduleStep<string>("Undo", null).ConfigureAwait(true);
			}

			return await context.ScheduleStep<string>("Last", null).ConfigureAwait(true);
		});
		WorkflowCheckpointRequest failed = await RunTurnsAsync(definition, [Fails(0), Fails(1)], [Succeeds(2)], [Fails(3)]).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, failed.ReplayState.Status);

		(_, WorkflowCheckpointRequest again) = await RewindAndRunAsync(failed, definition).ConfigureAwait(true);

		Assert.DoesNotContain(again.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
		Assert.Equal("Last", Assert.IsType<StepScheduledRecord>(Assert.Single(again.StepMessages).Event).Name);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_ABranchThatWentOnWhileTheOtherFailed_RunsTheFailureAgain(bool failsFirst)
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			async Task<string> ChainAsync()
			{
				await context.ScheduleStep<string>("B", null).ConfigureAwait(true);
				return await context.ScheduleStep<string>("B2", null).ConfigureAwait(true);
			}

			Task<string> a = context.ScheduleStep<string>("A", null);
			Task<string> chain = ChainAsync();
			await Task.WhenAll(a, chain).ConfigureAwait(true);
			return "done";
		});
		WorkflowCheckpointRequest failed = await RunTurnsAsync(
			definition,
			[failsFirst ? Fails(0) : Succeeds(1)],
			[failsFirst ? Succeeds(1) : Fails(0)],
			[Succeeds(2)]).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, failed.ReplayState.Status);

		(_, WorkflowCheckpointRequest again) = await RewindAndRunAsync(failed, definition).ConfigureAwait(true);

		Assert.DoesNotContain(again.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
		StepScheduledRecord scheduled = Assert.IsType<StepScheduledRecord>(Assert.Single(again.StepMessages).Event);
		Assert.Equal("A", scheduled.Name);
		Assert.Equal(0, scheduled.EventId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_ARetriedCallTheWorkflowHandled_IsNotCalledAgain()
	{
		StepRetryPolicy retry = new(TimeSpan.FromSeconds(1), maxAttempts: 2);
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			try
			{
				await context.RetryAsync(retry, () => context.ScheduleStep<string>("A", null)).ConfigureAwait(true);
			}
			catch (StepFailedException)
			{
				await context.ScheduleStep<string>("Undo", null).ConfigureAwait(true);
			}

			return await context.ScheduleStep<string>("B", null).ConfigureAwait(true);
		});
		WorkflowCheckpointRequest waiting = await RunTurnsAsync(definition, [Fails(0)]).ConfigureAwait(true);
		WorkflowCheckpointRequest second = await RunSingleBatchAsync(NextTurn(waiting, [.. waiting.TimerMessages]), definition, TestContext.Current.CancellationToken).ConfigureAwait(true);
		WorkflowCheckpointRequest undoing = await RunSingleBatchAsync(NextTurn(second, Fails(2)), definition, TestContext.Current.CancellationToken).ConfigureAwait(true);
		WorkflowCheckpointRequest last = await RunSingleBatchAsync(NextTurn(undoing, Succeeds(3)), definition, TestContext.Current.CancellationToken).ConfigureAwait(true);
		WorkflowCheckpointRequest failed = await RunSingleBatchAsync(NextTurn(last, Fails(4)), definition, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, failed.ReplayState.Status);

		(_, WorkflowCheckpointRequest again) = await RewindAndRunAsync(failed, definition).ConfigureAwait(true);

		Assert.DoesNotContain(again.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
		Assert.Equal("B", Assert.IsType<StepScheduledRecord>(Assert.Single(again.StepMessages).Event).Name);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_AHandledSubWorkflowFailure_DoesNotRewindTheChild()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			try
			{
				await context.CreateSubWorkflow<string>("Child", null, "child-1", null).ConfigureAwait(true);
			}
			catch (SubWorkflowFailedException)
			{
				// Carried on without it.
			}

			return await context.ScheduleStep<string>("B", null).ConfigureAwait(true);
		});
		WorkflowMessage childFailed = new() { Event = new SubWorkflowFailedRecord { EventId = -1, TaskScheduledId = 0, Reason = "boom" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } };
		WorkflowCheckpointRequest failed = await RunTurnsAsync(definition, [childFailed], [Fails(1)]).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, failed.ReplayState.Status);

		(WorkflowCheckpointRequest rewound, WorkflowCheckpointRequest again) = await RewindAndRunAsync(failed, definition).ConfigureAwait(true);

		Assert.Equal("inst-1", Assert.Single(rewound.WorkflowMessages).Instance.InstanceId);
		Assert.Equal("B", Assert.IsType<StepScheduledRecord>(Assert.Single(again.StepMessages).Event).Name);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_AHistoryTheWorkflowNoLongerReplays_KeepsTheFailuresWorkFollowed()
	{
		WorkflowCheckpointRequest failed = await RunTurnsAsync(CompensatedThen("B"), [Fails(0)], [Succeeds(1)], [Fails(2)]).ConfigureAwait(true);
		CapturingLogger logger = new();

		// The code changed what runs last, so the history as it stands no longer replays.
		(_, WorkflowCheckpointRequest again) = await RewindAndRunAsync(failed, CompensatedThen("Replacement"), logger).ConfigureAwait(true);

		Assert.Contains(logger.Entries, e => e.EventId.Id == 1212);
		Assert.DoesNotContain(again.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
		Assert.Equal("Replacement", Assert.IsType<StepScheduledRecord>(Assert.Single(again.StepMessages).Event).Name);
	}
}
