// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves the <see cref="WorkflowRunContext.ScheduleStep{TResult}(string, string?, StepScheduleOptions, object?[])"/>
/// overload: <see cref="StepScheduleOptions.AttemptTimeout"/> carries onto the pending action (and only that
/// overload — the options-less one never sets it), and <see cref="StepScheduleOptions.AbandonToken"/> ends the
/// local wait without ever withdrawing the step itself.
/// </summary>
public sealed class StepScheduleOptionsTests
{
	private static readonly WorkflowInstanceId _instance = new() { InstanceId = "i-1", ExecutionId = "e-1" };

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ScheduleStep_WithOptions_CarriesAttemptTimeoutOntoThePendingAction()
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		_ = context.ScheduleStep<string>("A", null, new StepScheduleOptions { AttemptTimeout = TimeSpan.FromMinutes(2) });

		ScheduleStepAction action = Assert.IsType<ScheduleStepAction>(Assert.Single(context.PendingActions));
		Assert.Equal(TimeSpan.FromMinutes(2), action.AttemptTimeout);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ScheduleStep_WithoutOptions_LeavesAttemptTimeoutNull()
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		_ = context.ScheduleStep<string>("A", null);

		ScheduleStepAction action = Assert.IsType<ScheduleStepAction>(Assert.Single(context.PendingActions));
		Assert.Null(action.AttemptTimeout);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ScheduleStep_NullOptions_Throws()
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		// ScheduleStep is itself async, so validation is captured in the returned task's fault state rather than
		// thrown synchronously to the caller -- the same as the pre-existing options-less overload's own name check.
		Task<string> schedule = context.ScheduleStep<string>("A", null, options: null!);

		Assert.True(schedule.IsFaulted);
		Assert.IsType<ArgumentNullException>(schedule.Exception!.InnerException);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ScheduleStep_AbandonTokenCanceled_CancelsTheLocalWaitButKeepsThePendingAction()
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());
		using CancellationTokenSource cts = new();

		Task<string> schedule = context.ScheduleStep<string>("A", null, new StepScheduleOptions { AbandonToken = cts.Token });
		cts.Cancel();

		Assert.True(schedule.IsCanceled);

		// Unlike a timer's same-turn withdrawal, the step itself is never pulled back -- it still gets dispatched
		// on checkpoint, and its eventual reply is simply discarded once nothing is waiting for it.
		Assert.IsType<ScheduleStepAction>(Assert.Single(context.PendingActions));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ScheduleStep_AbandonTokenCanceled_LaterCompletionIsIgnored()
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());
		using CancellationTokenSource cts = new();

		Task<string> schedule = context.ScheduleStep<string>("A", null, new StepScheduleOptions { AbandonToken = cts.Token });
		cts.Cancel();

		// The step's own completion, once dispatched and answered, must not throw for lack of an awaiter.
		context.HandleStepCompletedEvent(new StepCompletedRecord { EventId = -1, TaskScheduledId = 0, Result = "\"late\"" });

		Assert.True(schedule.IsCanceled);
	}
}
