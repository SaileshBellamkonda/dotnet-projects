// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Identifies the execution a new one continues from, so a store can verify it is superseding the execution the
/// caller believed it was.
/// </summary>
/// <remarks>
/// Both fields are the check, not just the id: a store matches on execution id <em>and</em> creation timestamp
/// before transitioning. Matching on the id alone let a stale continue-as-new silently supersede an execution
/// that had already been replaced — a real defect that has since been fixed.
/// </remarks>
public sealed record PriorWorkflowExecution
{
	/// <summary>Gets the execution id being continued from.</summary>
	public required string ExecutionId { get; init; }

	/// <summary>Gets that execution's creation timestamp, which must match for the transition to be accepted.</summary>
	public required DateTime ExecutionCreatedAt { get; init; }
}
