// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>One step message the queue holds, as <see cref="IWorkflowStepQueueStore"/> reads it.</summary>
public sealed record WorkflowStepQueueEntry
{
	/// <summary>Gets the execution that scheduled the step.</summary>
	public required string ExecutionId { get; init; }

	/// <summary>Gets a value indicating whether a worker holds an unexpired lease on the message, and so is running the step.</summary>
	/// <remarks>
	/// <see langword="false"/> for a message no worker has claimed, one whose lease expired, and one abandoned and held
	/// back before another attempt.
	/// </remarks>
	public required bool IsRunning { get; init; }

	/// <summary>Gets the serialized scheduling message, opaque to the store: what <see cref="StepClaim.Payload"/> carries.</summary>
	public required string Payload { get; init; }
}
