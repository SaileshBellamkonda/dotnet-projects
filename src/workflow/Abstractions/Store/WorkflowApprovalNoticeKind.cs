// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// What a gate has to be told about an approval.
/// </summary>
/// <remarks>Serialized by name.</remarks>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WorkflowApprovalNoticeKind
{
	/// <summary>The approval was opened and waits for a decision: <see cref="IWorkflowApprovalGate.OpenAsync"/>.</summary>
	Opened,

	/// <summary>The approval no longer needs a decision: <see cref="IWorkflowApprovalGate.CloseAsync"/>.</summary>
	Closed,
}
