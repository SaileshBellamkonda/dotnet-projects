// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// A leased step message, and the lease that makes running it exclusive.
/// </summary>
/// <remarks>
/// Leased per message rather than per instance, unlike <see cref="WorkflowClaim"/>: steps of the same workflow
/// are independent and run concurrently, whereas a workflow's own messages must be applied as one batch to keep
/// replay deterministic.
/// </remarks>
public sealed record StepClaim
{
	/// <summary>Gets the store-assigned identifier of the claimed message.</summary>
	public required string MessageId { get; init; }

	/// <summary>Gets the instance that scheduled this step.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the execution that scheduled this step.</summary>
	public required string ExecutionId { get; init; }

	/// <summary>Gets the lease token proving ownership of this claim.</summary>
	public required string LockToken { get; init; }

	/// <summary>Gets the instant the lease expires unless renewed.</summary>
	public required DateTime LockedUntil { get; init; }

	/// <summary>Gets how many times this message has been claimed.</summary>
	/// <remarks>
	/// A successful <see cref="IWorkflowStore.CompleteStepAsync"/> deletes the claimed message outright, so this
	/// counter never needs an explicit reset the way <see cref="WorkflowClaim.DequeueCount"/> does — a step's
	/// claim only ever survives to be re-claimed after an abandon. Zero on a provider that does not track it; a
	/// caller must not infer "never claimed before" from zero alone.
	/// </remarks>
	public int DequeueCount { get; init; }

	/// <summary>Gets the serialized scheduling message, opaque to the store.</summary>
	public required string Payload { get; init; }
}
