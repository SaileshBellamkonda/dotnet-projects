// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// What a store did with a decision offered for an approval.
/// </summary>
/// <remarks>
/// Serialized by name. <see cref="NotFound"/> is first so that a default value never reads as accepted. Only
/// <see cref="Accepted"/> changes anything or sends anything to the workflow.
/// </remarks>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WorkflowApprovalResolveResult
{
	/// <summary>No approval has this id: it was never opened, or its instance has been purged.</summary>
	NotFound,

	/// <summary>The decision was recorded and queued to the workflow.</summary>
	/// <remarks>The workflow can still discard it, by withdrawing the approval or being terminated before it applies it.</remarks>
	Accepted,

	/// <summary>The approval no longer waits for a decision: it was decided, or closed because it was withdrawn or its execution ended or was replaced.</summary>
	AlreadyResolved,

	/// <summary>The approval's expiry has passed: the engine ends it as timed out, and refuses a decision made after that.</summary>
	Expired,

	/// <summary>This decision is not one an approval accepts from outside: <see cref="ApprovalDecision.TimeOut"/>, which only the engine's own timeout records.</summary>
	NotAllowed,
}
