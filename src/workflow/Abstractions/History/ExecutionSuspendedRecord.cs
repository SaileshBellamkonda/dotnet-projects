// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that a workflow instance's execution was suspended.
/// </summary>
public sealed class ExecutionSuspendedRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.ExecutionSuspended;

	/// <summary>Gets the caller-supplied suspension reason, or <see langword="null"/> if none was supplied.</summary>
	public string? Reason { get; init; }
}
