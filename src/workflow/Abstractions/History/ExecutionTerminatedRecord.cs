// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that a workflow instance was terminated by an explicit termination request.
/// </summary>
public sealed class ExecutionTerminatedRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.ExecutionTerminated;

	/// <summary>Gets the caller-supplied termination reason/payload, or <see langword="null"/> if none was supplied.</summary>
	public string? Input { get; init; }
}
