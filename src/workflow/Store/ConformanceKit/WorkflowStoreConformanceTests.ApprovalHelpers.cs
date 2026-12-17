// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

public abstract partial class WorkflowStoreConformanceTests
{
	/// <summary>Gets the store's approval facet, or skips the test for a store without one.</summary>
	private IWorkflowApprovalStore RequireApprovalStore()
	{
		Assert.SkipWhen(Store is not IWorkflowApprovalStore, "The store does not implement IWorkflowApprovalStore.");
		return (IWorkflowApprovalStore)Store;
	}

	private static WorkflowApprovalRequest BuildApproval(
		string instanceId,
		string executionId,
		TimeSpan? lifetime = null,
		string groupName = APPROVAL_GROUP)
	{
		// Whole milliseconds, which every provider's timestamp type keeps, so a request reads back equal.
		DateTime now = DateTime.UtcNow;
		DateTime requestedAt = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMillisecond));
		return new WorkflowApprovalRequest
		{
			ApprovalId = Guid.NewGuid().ToString("N"),
			InstanceId = instanceId,
			ExecutionId = executionId,
			TaskScheduledId = 0,
			GroupName = groupName,
			Description = "Conformance approval",
			RequestedAt = requestedAt,
			ExpiresAt = requestedAt + (lifetime ?? _approvalLifetime),
		};
	}

	private static WorkflowStoreApprovalOpening BuildOpening(WorkflowApprovalRequest approval) => new()
	{
		Approval = approval,
		TimeoutMessage = new WorkflowOutboundMessage
		{
			TargetInstanceId = approval.InstanceId,
			Payload = $$"""{"eventType":"ApprovalResolved","decision":"TimeOut","approvalId":"{{approval.ApprovalId}}"}""",
			AvailableAt = approval.ExpiresAt,
		},
	};

	private static WorkflowStoreApprovalResolution BuildResolution(WorkflowApprovalRequest approval, ApprovalDecision decision, string? reason = null) => new()
	{
		ApprovalId = approval.ApprovalId,
		Result = new ApprovalResult(decision, reason),
		DecidedBy = APPROVAL_DECIDER,
		Message = new WorkflowOutboundMessage
		{
			TargetInstanceId = approval.InstanceId,
			Payload = $$"""{"eventType":"ApprovalResolved","approvalId":"{{approval.ApprovalId}}"}""",
		},
	};

	private static async Task ResolveAcceptedAsync(IWorkflowApprovalStore approvals, WorkflowApprovalRequest approval, ApprovalDecision decision)
		=> Assert.Equal(
			WorkflowApprovalResolveResult.Accepted,
			await approvals.ResolveApprovalAsync(BuildResolution(approval, decision), TestContext.Current.CancellationToken).ConfigureAwait(false));

	private static async Task<IReadOnlyList<string>> QueryIdsAsync(IWorkflowApprovalStore approvals, WorkflowApprovalQuery query)
	{
		WorkflowApprovalQueryResult page = await approvals.QueryApprovalsAsync(query, TestContext.Current.CancellationToken).ConfigureAwait(false);
		return [.. page.Approvals.Select(approval => approval.Request.ApprovalId)];
	}

	/// <summary>Creates an instance and opens one approval in the checkpoint of its first turn.</summary>
	private async Task<OpenedApproval> OpenApprovalAsync(
		TimeSpan? lifetime = null,
		string groupName = APPROVAL_GROUP)
	{
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowApprovalRequest approval = BuildApproval(instanceId, executionId, lifetime, groupName);
		await CheckpointNextTurnAsync(instanceId, executionId, executionCreatedAt, new WorkflowStoreApprovalChanges { Opened = [BuildOpening(approval)], Closed = [] }).ConfigureAwait(false);
		return new OpenedApproval(instanceId, executionId, executionCreatedAt, approval);
	}

	private Task PokeAsync(string instanceId)
		=> Store.SendMessagesAsync([new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EventRaised"}""" }], TestContext.Current.CancellationToken);

	private async Task<WorkflowClaim> ClaimInstanceAsync(string instanceId)
	{
		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, _workWait, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(claim);
		Assert.Equal(instanceId, claim.InstanceId);
		return claim;
	}

	/// <summary>Claims what is waiting for the instance and checkpoints it away.</summary>
	private async Task CheckpointNextTurnAsync(
		string instanceId,
		string executionId,
		DateTime executionCreatedAt,
		WorkflowStoreApprovalChanges? approvals = null,
		WorkflowStatus status = WorkflowStatus.Running)
	{
		WorkflowClaim claim = await ClaimInstanceAsync(instanceId).ConfigureAwait(false);

		await Store.CheckpointWorkflowAsync(
			BuildCheckpoint(
				instanceId, executionId, executionCreatedAt, claim.LockToken,
				consumedMessageIds: [.. claim.Messages.Select(message => message.MessageId)],
				status: status) with
			{
				Approvals = approvals,
			},
			TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private sealed record OpenedApproval(string InstanceId, string ExecutionId, DateTime ExecutionCreatedAt, WorkflowApprovalRequest Request);
}
