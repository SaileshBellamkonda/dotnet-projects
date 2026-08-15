// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// A consumer's hook into approvals: told when one is opened, and when it no longer needs a decision.
/// </summary>
/// <remarks>
/// The store is where an approval lives. A gate carries it somewhere else — a notification, a ticket, the consumer's
/// own screen. Delivery is at least once, so an implementation must be idempotent for an approval id.
/// </remarks>
public interface IWorkflowApprovalGate
{
	/// <summary>Handles an approval that was opened.</summary>
	/// <param name="approval">The approval now waiting for a decision.</param>
	/// <param name="cancellationToken">A token to observe while handling it.</param>
	/// <returns>A task that completes once the gate has taken the approval over.</returns>
	/// <remarks>Cancellation leaves the delivery unacknowledged, so it is made again.</remarks>
	Task OpenAsync(WorkflowApprovalRequest approval, CancellationToken cancellationToken = default);

	/// <summary>Handles an approval that was decided, expired, withdrawn, or left behind by its execution.</summary>
	/// <param name="approval">The approval that no longer needs a decision, with the final <see cref="WorkflowApproval.Status"/> and <see cref="WorkflowApproval.Reason"/> it was closed with.</param>
	/// <param name="cancellationToken">A token to observe while handling it.</param>
	/// <returns>A task that completes once the gate has dropped the approval.</returns>
	/// <remarks>
	/// The engine alone times an approval out, and when it does, the status is <see cref="WorkflowApprovalStatus.TimedOut"/>:
	/// an approval service that keeps its own pending request should cancel it here, as it should for
	/// <see cref="WorkflowApprovalStatus.Closed"/>, an approval the workflow withdrew or whose execution ended. An approval
	/// decided through the store, <see cref="WorkflowApprovalStatus.Approved"/> or <see cref="WorkflowApprovalStatus.Denied"/>,
	/// may already be settled in the service, so closing it there must not fail. Cancellation of this call leaves the
	/// delivery unacknowledged, so it is made again.
	/// </remarks>
	Task CloseAsync(WorkflowApproval approval, CancellationToken cancellationToken = default);
}
