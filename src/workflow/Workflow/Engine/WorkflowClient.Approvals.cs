// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowClient
{
	/// <inheritdoc/>
	/// <exception cref="ArgumentException"><paramref name="approvalId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <exception cref="NotSupportedException">The store does not implement <see cref="IWorkflowApprovalStore"/>.</exception>
	public async Task<WorkflowApproval?> GetApprovalAsync(string approvalId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(approvalId);

		return await RequireApprovalStore().GetApprovalAsync(approvalId, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="query"/> is <see langword="null"/>.</exception>
	/// <exception cref="NotSupportedException">The store does not implement <see cref="IWorkflowApprovalStore"/>.</exception>
	public async Task<WorkflowApprovalQueryResult> QueryApprovalsAsync(WorkflowApprovalQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);

		return await RequireApprovalStore().QueryApprovalsAsync(query, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentException"><paramref name="approvalId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="result"/> is <see langword="null"/>.</exception>
	/// <exception cref="NotSupportedException">The store does not implement <see cref="IWorkflowApprovalStore"/>.</exception>
	public async Task<WorkflowApprovalResolveResult> ResolveApprovalAsync(string approvalId, ApprovalResult result, string? decidedBy = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(approvalId);
		ArgumentNullException.ThrowIfNull(result);

		IWorkflowApprovalStore approvals = RequireApprovalStore();

		// Read only to address the decision, which nothing about the approval's state can change. Whether it is still
		// accepted is the store's compare-and-set, below.
		WorkflowApproval? approval = await approvals.GetApprovalAsync(approvalId, cancellationToken).ConfigureAwait(false);
		if (approval is null)
		{
			return WorkflowApprovalResolveResult.NotFound;
		}

		// Pinned to the execution that asked, unlike the other messages this client sends: a decision is only good for that one.
		WorkflowInstanceId target = new() { InstanceId = approval.Request.InstanceId, ExecutionId = approval.Request.ExecutionId };
		ApprovalResolvedRecord resolved = new()
		{
			EventId = -1,
			TaskScheduledId = approval.Request.TaskScheduledId,
			ApprovalId = approvalId,
			Decision = result.Decision,
			Reason = result.Reason,
			DecidedBy = decidedBy,
			Timestamp = TimeProvider.GetUtcNow().UtcDateTime,
		};

		return await approvals.ResolveApprovalAsync(
			new WorkflowStoreApprovalResolution
			{
				ApprovalId = approvalId,
				Result = result,
				DecidedBy = decidedBy,
				Message = new WorkflowOutboundMessage { TargetInstanceId = target.InstanceId, Payload = Envelope(resolved, target) },
			},
			cancellationToken).ConfigureAwait(false);
	}

	private IWorkflowApprovalStore RequireApprovalStore()
		=> _store as IWorkflowApprovalStore
			?? throw new NotSupportedException($"The workflow store '{_store.GetType().Name}' keeps no approvals: it does not implement {nameof(IWorkflowApprovalStore)}.");
}
