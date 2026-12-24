// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// A notice about an approval that waits to be delivered to a gate, and its lease.
/// </summary>
internal sealed class InMemoryApprovalNotice
{
	/// <summary>Gets the id of the notice.</summary>
	internal required Guid Id { get; init; }

	/// <summary>Gets the place of the notice in the order the hub queued things in.</summary>
	internal required long Sequence { get; init; }

	/// <summary>Gets the approval the notice is about.</summary>
	internal required string ApprovalId { get; init; }

	/// <summary>Gets what the gate has to be told.</summary>
	internal required WorkflowApprovalNoticeKind Kind { get; init; }

	/// <summary>Gets or sets when the notice can be claimed.</summary>
	internal required DateTime VisibleAt { get; set; }

	/// <summary>Gets or sets the token of the lease, or <see langword="null"/> when nobody holds the notice.</summary>
	internal Guid? LockToken { get; set; }

	/// <summary>Gets or sets the number of claims.</summary>
	internal int DequeueCount { get; set; }
}
