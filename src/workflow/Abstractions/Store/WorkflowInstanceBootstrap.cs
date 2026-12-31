// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// The instance record a store must create on the fly when a message arrives for a workflow that does not exist
/// yet.
/// </summary>
/// <remarks>
/// Carried on <see cref="WorkflowOutboundMessage"/> for two cases: a message that starts a sub-workflow, and a
/// signal to a durable entity, which creates the entity if it is absent (an event raised at an entity id from a
/// client, or a signal sent from inside a workflow). The send and the creation of the instance have to be one
/// atomic act, because a message queued against an instance row that was never written would be unclaimable
/// forever — the failure this shape exists to prevent. When <see langword="null"/>, the target instance is
/// expected to already exist.
/// </remarks>
public sealed record WorkflowInstanceBootstrap
{
	/// <summary>Gets the execution id to create the target instance's first execution under.</summary>
	public required string ExecutionId { get; init; }

	/// <summary>Gets the creation timestamp to stamp on that execution.</summary>
	public required DateTime ExecutionCreatedAt { get; init; }

	/// <summary>Gets the registered name the target workflow runs under.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the registered version the target workflow runs under.</summary>
	public required string Version { get; init; }

	/// <summary>Gets a value indicating whether the target instance is created hidden.</summary>
	/// <remarks>
	/// A hidden instance is left out of lists, counts, trends and recent runs unless the read asks for hidden instances
	/// (<see cref="WorkflowQuery.IncludeHidden"/>), and is always returned by its id and among the children of its parent.
	/// A target that already exists keeps the flag it has.
	/// </remarks>
	public bool IsHidden { get; init; }

	/// <summary>Gets the parent workflow that creates the target instance, or <see langword="null"/> when it has none.</summary>
	/// <remarks>
	/// Set on the bootstrap of a sub-workflow start, so the child reports its parent and is listed among the children of
	/// that parent from the moment it is created, before its first turn. It is <see langword="null"/> for an entity
	/// bootstrap. A target that already exists keeps the parent it has.
	/// </remarks>
	public ParentWorkflowInfo? Parent { get; init; }

	/// <summary>Gets the fairness key the target instance is created with, or <see langword="null"/> when it has none.</summary>
	/// <remarks>A store keeps it with the instance and returns it on <see cref="WorkflowSnapshot.FairnessKey"/>. A target that already exists keeps the key it has. It is stored and shown in clear text, also when payload encryption is on, so it must hold no personal data or secret. The empty string reads as <see langword="null"/>.</remarks>
	public string? FairnessKey { get; init => field = string.IsNullOrEmpty(value) ? null : value; }
}
