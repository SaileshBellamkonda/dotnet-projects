// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// A leased approval notice, and the lease that makes delivering it exclusive.
/// </summary>
public sealed record WorkflowApprovalNoticeClaim
{
	/// <summary>Gets the store-assigned identifier of the notice.</summary>
	public required string NoticeId { get; init; }

	/// <summary>Gets what the gate has to be told.</summary>
	public required WorkflowApprovalNoticeKind Kind { get; init; }

	/// <summary>Gets the approval the notice is about, as it stands when the notice is claimed.</summary>
	/// <remarks>
	/// An approval never returns to <see cref="WorkflowApprovalStatus.Pending"/>, so for a
	/// <see cref="WorkflowApprovalNoticeKind.Closed"/> notice this is the final state, including how it ended.
	/// </remarks>
	public required WorkflowApproval Approval { get; init; }

	/// <summary>Gets the lease token proving ownership of this claim.</summary>
	public required string LockToken { get; init; }

	/// <summary>Gets the UTC instant the lease expires.</summary>
	public required DateTime LockedUntil { get; init; }

	/// <summary>Gets how many times this notice has been claimed, this claim included.</summary>
	public required int DequeueCount { get; init; }
}
