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

	/// <summary>Gets a value indicating whether the step waits for room under its limit or its tenant's running cap, or for a start time under a rate.</summary>
	/// <remarks><see langword="false"/> for a step that is running or ready, and always for a store without step limits.</remarks>
	public bool IsWaiting { get; init; }

	/// <summary>Gets the name of the limit the step runs under, or <see langword="null"/> when it names none.</summary>
	public string? LimitName { get; init; }

	/// <summary>Gets the fairness key of the step, or <see langword="null"/> when it has none.</summary>
	/// <remarks>It is stored and shown in clear text, also when payload encryption is on, so it must hold no personal data or secret. The empty string reads as <see langword="null"/>.</remarks>
	public string? FairnessKey { get; init => field = string.IsNullOrEmpty(value) ? null : value; }
}
