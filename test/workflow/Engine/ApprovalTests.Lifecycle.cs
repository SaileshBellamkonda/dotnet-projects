// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class ApprovalTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TokenCanceledInALaterTurn_RecordsTheWithdrawalAndClosesTheApproval()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			using CancellationTokenSource withdraw = new();
			Task<ApprovalResult> approval = context.RequestApproval(GROUP, DESCRIPTION, _oneHour, withdraw.Token);
			await context.ReceiveEvent<string>("withdraw").ConfigureAwait(true);
			Cancel(withdraw);
			await context.ScheduleStep<string>("After", null).ConfigureAwait(true);
			return approval.IsCanceled ? "withdrawn" : "still open";
		});
		WorkflowCheckpointRequest requested = await RunAsync(Start(), definition).ConfigureAwait(true);
		WorkflowApprovalRequest opened = Assert.Single(requested.OpenedApprovals);

		WorkflowCheckpointRequest withdrawn = await RunAsync(NextTurn(requested, To(new EventRaisedRecord { EventId = -1, Name = "withdraw" })), definition).ConfigureAwait(true);

		ApprovalCanceledRecord canceled = Assert.Single(withdrawn.ReplayState.NewEvents.OfType<ApprovalCanceledRecord>());
		Assert.Equal(1, canceled.EventId);
		Assert.Equal(0, canceled.TaskScheduledId);
		Assert.Equal(opened.ApprovalId, canceled.ApprovalId);
		Assert.Equal([opened.ApprovalId], withdrawn.ClosedApprovalIds);
		Assert.Equal(2, Assert.Single(withdrawn.StepMessages).Event.EventId);

		// Replaying the withdrawal has to reproduce it at the same sequence number, or this turn fails.
		WorkflowCheckpointRequest completed = await RunAsync(NextTurn(withdrawn, To(new StepCompletedRecord { EventId = -1, TaskScheduledId = 2 })), definition).ConfigureAwait(true);

		ExecutionCompletedRecord completion = Assert.Single(completed.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>());
		Assert.Equal(WorkflowStatus.Completed, completion.Status);
		Assert.Equal("withdrawn", completion.Result);
		Assert.Empty(completed.ClosedApprovalIds);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TokenCanceledBeforeTheRequestIsRecorded_OpensNothing(bool canceledBeforeAsking)
	{
		ScriptedWorkflowDefinition definition = new(async (context, input) =>
		{
			using CancellationTokenSource withdraw = new();
			if (canceledBeforeAsking)
			{
				Cancel(withdraw);
			}

			_ = context.RequestApproval(GROUP, DESCRIPTION, _oneHour, withdraw.Token);
			Cancel(withdraw);
			await context.ScheduleStep<string>("After", null).ConfigureAwait(true);
			return "done";
		});

		WorkflowCheckpointRequest request = await RunAsync(Start(), definition).ConfigureAwait(true);

		Assert.Empty(request.OpenedApprovals);
		Assert.Empty(request.ClosedApprovalIds);
		Assert.DoesNotContain(request.ReplayState.NewEvents, e => e is ApprovalRequestedRecord or ApprovalCanceledRecord);

		// The withdrawn request still took its sequence number, as every replay of this body does.
		Assert.Equal(1, Assert.Single(request.StepMessages).Event.EventId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Suspend_KeepsTheApprovalOpenAndAppliesTheDecisionOnResume()
	{
		ScriptedWorkflowDefinition definition = WaitingWorkflow();
		WorkflowCheckpointRequest requested = await RunAsync(Start(), definition).ConfigureAwait(true);
		WorkflowApprovalRequest approval = Assert.Single(requested.OpenedApprovals);

		WorkflowCheckpointRequest suspended = await RunAsync(NextTurn(requested, To(new ExecutionSuspendedRecord { EventId = -1, Reason = "pause" })), definition).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Suspended, suspended.ReplayState.Status);
		Assert.Empty(suspended.ClosedApprovalIds);

		WorkflowCheckpointRequest decided = await RunAsync(NextTurn(suspended, Decide(approval, ApprovalDecision.Approve)), definition).ConfigureAwait(true);

		Assert.DoesNotContain(decided.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);

		WorkflowCheckpointRequest resumed = await RunAsync(NextTurn(decided, To(new ExecutionResumedRecord { EventId = -1, Reason = "go" })), definition).ConfigureAwait(true);

		Assert.Equal(nameof(ApprovalDecision.Approve), Assert.Single(resumed.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>()).Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Terminate_ClosesTheOpenApproval()
	{
		ScriptedWorkflowDefinition definition = WaitingWorkflow();
		WorkflowCheckpointRequest requested = await RunAsync(Start(), definition).ConfigureAwait(true);
		WorkflowApprovalRequest approval = Assert.Single(requested.OpenedApprovals);

		WorkflowCheckpointRequest terminated = await RunAsync(NextTurn(requested, To(new ExecutionTerminatedRecord { EventId = -1, Input = "stop" })), definition).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Terminated, terminated.ReplayState.Status);
		Assert.Equal([approval.ApprovalId], terminated.ClosedApprovalIds);
		Assert.Empty(terminated.OpenedApprovals);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ExecutionEndingInTheBatchThatAsked_NeverOpensTheApproval()
	{
		WorkflowWorkItem workItem = Start();
		workItem.NewMessages.Add(To(new ExecutionTerminatedRecord { EventId = -1, Input = "stop" }));

		WorkflowCheckpointRequest request = await RunAsync(workItem, WaitingWorkflow()).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Terminated, request.ReplayState.Status);
		Assert.Single(request.ReplayState.NewEvents.OfType<ApprovalRequestedRecord>());
		Assert.Empty(request.OpenedApprovals);
		Assert.Empty(request.ClosedApprovalIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NonDeterministicFailure_ClosesTheOpenApproval()
	{
		ScriptedWorkflowDefinition changed = new(async (context, _) => (await context.RequestApproval("security", DESCRIPTION, _oneHour).ConfigureAwait(true)).Reason);
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = new WorkflowReplayState([Started(), Requested("approval-1")]),
			NewMessages = [To(new EventRaisedRecord { EventId = -1, Name = "poke" })],
		};

		WorkflowCheckpointRequest request = await RunAsync(workItem, changed).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Failed, request.ReplayState.Status);
		Assert.Equal(["approval-1"], request.ClosedApprovalIds);
		Assert.Empty(request.OpenedApprovals);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PoisonedWorkItem_ClosesTheOpenApproval()
	{
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = new WorkflowReplayState([Started(), Requested("approval-1")]),
			NewMessages = [To(new EventRaisedRecord { EventId = -1, Name = "poke" })],
			DequeueCount = 10,
		};

		WorkflowCheckpointRequest request = await RunAsync(workItem, WaitingWorkflow(), configure: dispatcher => dispatcher.Use((_, _) => Task.FromException(new InvalidOperationException("boom")))).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Failed, request.ReplayState.Status);
		Assert.Equal(["approval-1"], request.ClosedApprovalIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ContinueAsNew_WaitsForAnOpenApprovalAsItWaitsForATimer()
	{
		ScriptedWorkflowDefinition definition = new((context, input) =>
		{
			if (input is null)
			{
				_ = context.RequestApproval(GROUP, DESCRIPTION, _oneHour);
				context.ContinueAsNew("next");
			}

			return Task.FromResult<string?>("done");
		});
		WorkflowCheckpointRequest requested = await RunAsync(Start(), definition).ConfigureAwait(true);

		Assert.Null(requested.NewExecution);

		WorkflowApprovalRequest approval = Assert.Single(requested.OpenedApprovals);
		WorkflowCheckpointRequest decided = await RunAsync(NextTurn(requested, Decide(approval, ApprovalDecision.Approve)), definition).ConfigureAwait(true);

		Assert.Equal(WorkflowNewExecutionReason.ContinueAsNew, decided.NewExecution!.Reason);
		Assert.Empty(decided.ClosedApprovalIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ContinueAsNew_AfterWithdrawingTheApproval_ClosesItWithTheTransition()
	{
		ScriptedWorkflowDefinition definition = new(async (context, input) =>
		{
			if (input is null)
			{
				using CancellationTokenSource withdraw = new();
				_ = context.RequestApproval(GROUP, DESCRIPTION, _oneHour, withdraw.Token);
				await context.ReceiveEvent<string>("go").ConfigureAwait(true);
				Cancel(withdraw);
				context.ContinueAsNew("next");
			}

			return "done";
		});
		WorkflowCheckpointRequest requested = await RunAsync(Start(), definition).ConfigureAwait(true);
		WorkflowApprovalRequest approval = Assert.Single(requested.OpenedApprovals);

		WorkflowCheckpointRequest continued = await RunAsync(NextTurn(requested, To(new EventRaisedRecord { EventId = -1, Name = "go" })), definition).ConfigureAwait(true);

		Assert.Equal(WorkflowNewExecutionReason.ContinueAsNew, continued.NewExecution!.Reason);
		Assert.Equal([approval.ApprovalId], continued.ClosedApprovalIds);
		Assert.Empty(continued.OpenedApprovals);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ContinueAsNew_AnApprovalAskedByTheNextGeneration_IsAddressedToIt()
	{
		ScriptedWorkflowDefinition definition = new(async (context, input) =>
		{
			if (input is null)
			{
				context.ContinueAsNew("next");
				return null;
			}

			return (await context.RequestApproval(GROUP, DESCRIPTION, _oneHour).ConfigureAwait(true)).Reason;
		});

		WorkflowCheckpointRequest request = await RunAsync(Start(), definition).ConfigureAwait(true);

		Assert.Equal(request.NewExecution!.NewExecutionId, Assert.Single(request.OpenedApprovals).ExecutionId);
		Assert.Single(request.NewExecution.SeedState.NewEvents.OfType<ApprovalRequestedRecord>());
		Assert.Empty(request.ClosedApprovalIds);
	}
}
