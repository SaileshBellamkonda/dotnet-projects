// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// A durable entity as a query returns it.
/// </summary>
/// <remarks>The entity dispatcher in the engine gives this shape its meaning; the store only reads it back.</remarks>
public sealed record WorkflowEntityMetadata
{
	/// <summary>Gets the entity's instance id.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets when the entity's state last changed.</summary>
	public required DateTime LastModifiedTime { get; init; }

	/// <summary>Gets the entity's serialized state, or <see langword="null"/> when the query did not ask for it.</summary>
	/// <remarks><see langword="null"/> is ambiguous by design here: it means either "not requested" or "no state", and callers that need to tell them apart must consult the query they issued.</remarks>
	public string? State { get; init; }

	/// <summary>Gets the instance id holding the entity's critical section, or <see langword="null"/> when unlocked.</summary>
	public string? LockedBy { get; init; }

	/// <summary>Gets the number of operations still waiting to be applied.</summary>
	public int BacklogQueueSize { get; init; }
}
