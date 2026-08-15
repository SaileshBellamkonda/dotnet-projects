// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// The approvals one checkpoint opens and closes.
/// </summary>
public sealed record WorkflowStoreApprovalChanges
{
	/// <summary>Gets the approvals to open.</summary>
	/// <remarks>Keyed on the approval id: applying the same checkpoint twice must open nothing new.</remarks>
	public required IReadOnlyList<WorkflowStoreApprovalOpening> Opened { get; init; }

	/// <summary>Gets the ids of the approvals to close without a decision.</summary>
	/// <remarks>An id with no pending approval is ignored, so closing is idempotent.</remarks>
	public required IReadOnlyList<string> Closed { get; init; }
}
