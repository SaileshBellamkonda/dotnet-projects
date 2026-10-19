// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves what the in-memory approval store refuses that the conformance kit cannot check against it: the kit runs on whole
/// stores, and this one keeps only approvals.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryWorkflowApprovalStoreTests
{
	[Fact]
	public async Task ADecisionAddressedToAnotherInstance_IsNotAllowedAndChangesNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		InMemoryWorkflowApprovalStore store = new();
		DateTime requestedAt = DateTime.UtcNow;
		WorkflowApprovalRequest approval = new()
		{
			ApprovalId = "approval-1",
			InstanceId = "inst-1",
			ExecutionId = "exec-1",
			TaskScheduledId = 0,
			GroupName = "operations",
			Description = "Restart the core router",
			RequestedAt = requestedAt,
			ExpiresAt = requestedAt.AddHours(1),
		};
		store.ApplyCheckpoint(new WorkflowStoreCheckpoint
		{
			InstanceId = approval.InstanceId,
			ExecutionId = approval.ExecutionId,
			ExecutionCreatedAt = requestedAt,
			LockToken = "token",
			NewHistoryEvents = [],
			ConsumedMessageIds = [],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [],
			Approvals = new WorkflowStoreApprovalChanges
			{
				Opened = [new WorkflowStoreApprovalOpening { Approval = approval, TimeoutMessage = new WorkflowOutboundMessage { TargetInstanceId = approval.InstanceId, Payload = "timeout", AvailableAt = approval.ExpiresAt } }],
				Closed = [],
			},
		});

		WorkflowApprovalResolveResult result = await store.ResolveApprovalAsync(
			new WorkflowStoreApprovalResolution
			{
				ApprovalId = approval.ApprovalId,
				Result = new ApprovalResult(ApprovalDecision.Approve, null),
				Message = new WorkflowOutboundMessage { TargetInstanceId = "inst-2", Payload = "decision" },
			},
			ct).ConfigureAwait(true);

		Assert.Equal(WorkflowApprovalResolveResult.NotAllowed, result);
		Assert.Equal(WorkflowApprovalStatus.Pending, (await store.GetApprovalAsync(approval.ApprovalId, ct).ConfigureAwait(true))!.Status);
		Assert.Empty(store.TakeDueMessages());
	}
}
