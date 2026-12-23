// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Reads and decides the approvals workflows are waiting for, from outside the engine.
/// </summary>
/// <remarks>
/// <see cref="WorkflowClient"/> implements it over a store that keeps approvals (<see cref="IWorkflowApprovalStore"/>).
/// It checks nothing about who is asking: whoever calls it is responsible for letting only the members of an
/// approval's group decide it.
/// </remarks>
public interface IWorkflowApprovalClient
{
	/// <summary>Gets one approval.</summary>
	/// <param name="approvalId">The approval to read.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the approval, or <see langword="null"/> if there is none with this id.</returns>
	/// <remarks>Cancellation ends the read and changes nothing.</remarks>
	Task<WorkflowApproval?> GetApprovalAsync(string approvalId, CancellationToken cancellationToken = default);

	/// <summary>Queries approvals, oldest request first.</summary>
	/// <param name="query">The filters and paging to apply.</param>
	/// <param name="cancellationToken">A token to observe while querying.</param>
	/// <returns>A task completing with one page of results.</returns>
	/// <remarks>
	/// Cancellation ends the query and changes nothing. The API puts the workflow names a restricted caller may see in
	/// <see cref="WorkflowApprovalQuery.AllowedNamePatterns"/> and does not check the names of the approvals it gets
	/// back: an implementation that replaces the default one must apply the patterns, as <see cref="WorkflowClient"/>
	/// does by handing them to a store that implements <see cref="IWorkflowNameFilteringStore"/>, or it shows a
	/// restricted caller every approval.
	/// </remarks>
	Task<WorkflowApprovalQueryResult> QueryApprovalsAsync(WorkflowApprovalQuery query, CancellationToken cancellationToken = default);

	/// <summary>Decides an approval.</summary>
	/// <param name="approvalId">The approval to decide.</param>
	/// <param name="result">The decision, and the reason, which a <see cref="ApprovalDecision.Deny"/> requires.</param>
	/// <param name="decidedBy">Who decided, or <see langword="null"/> to name nobody.</param>
	/// <param name="cancellationToken">A token to observe while deciding.</param>
	/// <returns>A task completing with what became of the decision; only <see cref="WorkflowApprovalResolveResult.Accepted"/> reaches the workflow.</returns>
	/// <remarks>
	/// Compare-and-set: of any number of decisions offered for one approval, at most one is accepted. The reason and the
	/// decider are recorded in the instance's history, which anyone allowed to read the instance can see: put no secret
	/// in them. Cancellation may come after the decision was recorded: read the approval to find out.
	/// </remarks>
	Task<WorkflowApprovalResolveResult> ResolveApprovalAsync(string approvalId, ApprovalResult result, string? decidedBy = null, CancellationToken cancellationToken = default);
}
