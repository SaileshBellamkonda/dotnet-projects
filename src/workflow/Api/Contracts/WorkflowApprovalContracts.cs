// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Contracts;

/// <summary>One approval as this API reports it.</summary>
/// <remarks>Mapped from <see cref="WorkflowApproval"/> into one flat shape, so the published contract is not the engine's model.</remarks>
internal sealed record WorkflowApprovalResponse
{
	/// <summary>Gets the approval's identifier, which a decision names.</summary>
	public required string ApprovalId { get; init; }

	/// <summary>Gets the instance that asked.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the execution that asked. A decision is only good for this one.</summary>
	public required string ExecutionId { get; init; }

	/// <summary>Gets the event id of the request in that execution's history.</summary>
	public required int TaskScheduledId { get; init; }

	/// <summary>Gets the group asked to decide.</summary>
	public required string GroupName { get; init; }

	/// <summary>Gets everything an approver needs to decide.</summary>
	public required string Description { get; init; }

	/// <summary>Gets when the approval was asked for.</summary>
	public required DateTime RequestedAt { get; init; }

	/// <summary>Gets when the approval expires.</summary>
	public required DateTime ExpiresAt { get; init; }

	/// <summary>Gets where the approval stands.</summary>
	public required WorkflowApprovalStatus Status { get; init; }

	/// <summary>Gets the reason given with the decision, when one was.</summary>
	public string? Reason { get; init; }

	/// <summary>Gets who decided, when somebody was named.</summary>
	public string? DecidedBy { get; init; }

	/// <summary>Gets when the approval stopped being pending.</summary>
	public DateTime? CompletedAt { get; init; }

	/// <summary>Maps a stored approval onto this API's shape.</summary>
	/// <param name="approval">The approval to map.</param>
	/// <returns>The mapped response.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="approval"/> is <see langword="null"/>.</exception>
	public static WorkflowApprovalResponse From(WorkflowApproval approval)
	{
		ArgumentNullException.ThrowIfNull(approval);

		return new WorkflowApprovalResponse
		{
			ApprovalId = approval.Request.ApprovalId,
			InstanceId = approval.Request.InstanceId,
			ExecutionId = approval.Request.ExecutionId,
			TaskScheduledId = approval.Request.TaskScheduledId,
			GroupName = approval.Request.GroupName,
			Description = approval.Request.Description,
			RequestedAt = approval.Request.RequestedAt,
			ExpiresAt = approval.Request.ExpiresAt,
			Status = approval.Status,
			Reason = approval.Reason,
			DecidedBy = approval.DecidedBy,
			CompletedAt = approval.CompletedAt,
		};
	}
}

/// <summary>A page of approvals, oldest request first.</summary>
internal sealed record WorkflowApprovalPageResponse
{
	/// <summary>Gets this page's approvals.</summary>
	public required IReadOnlyList<WorkflowApprovalResponse> Approvals { get; init; }

	/// <summary>Gets the token that fetches the next page, or <see langword="null"/> at the end.</summary>
	public string? ContinuationToken { get; init; }
}

/// <summary>A decision on an approval.</summary>
internal sealed record DecideApprovalRequest
{
	/// <summary>Gets the decision: <c>Approve</c> or <c>Deny</c>.</summary>
	/// <remarks>Optional on the wire only so that a missing one is refused rather than read as <see cref="ApprovalDecision.TimeOut"/>.</remarks>
	public ApprovalDecision? Decision { get; init; }

	/// <summary>Gets why. Required to deny.</summary>
	public string? Reason { get; init; }
}
