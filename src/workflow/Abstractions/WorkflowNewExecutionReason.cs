// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Identifies why a <see cref="WorkflowCheckpointRequest"/> carries a <see cref="WorkflowNewExecution"/>.
/// </summary>
/// <remarks>
/// The workflow dispatcher is the only producer of all of them: continue-as-new (a normal execution-lifecycle
/// transition, minted from <c>CompleteWorkflowAction.Status</c> being
/// <see cref="WorkflowStatus.ContinuedAsNew"/>), and rewind and a run again from a task (operator-initiated recovery
/// actions, minted from a <see cref="History.ExecutionRewoundRecord"/> or a
/// <see cref="History.ExecutionRerunRecord"/>) are structurally the same shape at the checkpoint boundary — each
/// mints a fresh execution id and hands its full history as the new execution's seed — but a storage provider may
/// reasonably want to distinguish them for auditing/UX purposes, so this is threaded through rather than erased.
/// </remarks>
public enum WorkflowNewExecutionReason
{
	/// <summary>The prior execution called <c>WorkflowRunContext.ContinueAsNew</c>.</summary>
	ContinueAsNew,

	/// <summary>The prior execution was rewound to an earlier point in its history.</summary>
	Rewind,

	/// <summary>The prior execution was run again from one of its tasks.</summary>
	Rerun,
}
