// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// One approval a checkpoint opens, with the timeout the engine queues for it.
/// </summary>
public sealed record WorkflowStoreApprovalOpening
{
	/// <summary>Gets the approval to open.</summary>
	public required WorkflowApprovalRequest Approval { get; init; }

	/// <summary>Gets the message that answers the approval as timed out.</summary>
	/// <remarks>
	/// Invisible until the approval expires. A store queues it in the same transaction that opens the approval, and
	/// removes it when the approval is decided or closed. Every approval has one: the engine alone ends an approval
	/// nobody decided.
	/// </remarks>
	public required WorkflowOutboundMessage TimeoutMessage { get; init; }
}
