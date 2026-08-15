// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// A decision offered for an approval, with the message that carries it to the workflow.
/// </summary>
public sealed record WorkflowStoreApprovalResolution
{
	/// <summary>Gets the approval being decided.</summary>
	public required string ApprovalId { get; init; }

	/// <summary>Gets the decision and its reason, to be recorded with the approval.</summary>
	/// <remarks><see cref="ApprovalResult"/> refuses a <see cref="ApprovalDecision.Deny"/> without a reason, so none reaches a store.</remarks>
	public required ApprovalResult Result { get; init; }

	/// <summary>Gets who decided, or <see langword="null"/> if the resolver named nobody.</summary>
	public string? DecidedBy { get; init; }

	/// <summary>Gets the message to queue when, and only when, the decision is accepted.</summary>
	/// <remarks>
	/// Opaque to the store, like every queued message. It is addressed to the execution that asked, which the resolver
	/// takes from <see cref="WorkflowApproval.Request"/>.
	/// </remarks>
	public required WorkflowOutboundMessage Message { get; init; }
}
