// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// A task an execution ran that is run again when it is run again from a task.
/// </summary>
public sealed record WorkflowRerunTask
{
	/// <summary>Gets the sequence number, in the history run again, of the record that scheduled the task.</summary>
	public required long SequenceNumber { get; init; }

	/// <summary>Gets the task's id.</summary>
	public required int TaskId { get; init; }

	/// <summary>Gets the kind of record that scheduled the task.</summary>
	public required WorkflowEventType Kind { get; init; }

	/// <summary>Gets the step or sub-workflow name, the entity operation name, or the approving group's name.</summary>
	public required string Name { get; init; }
}
