// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Asks a store to delete the entities it names that currently match the empty-entity cleanup predicate.
/// </summary>
/// <remarks>
/// Unlike <see cref="EntityCleanupRequest"/>, this does exactly one thing — there is no boolean to opt in or out
/// of, because a caller that set a hypothetical <c>ReleaseOrphanedLocks</c> flag here could believe locks get
/// released; they never will. The request's mere existence means "delete the named empty entities."
/// <para>
/// It always names them (<see cref="InstanceIds"/> is required): a request without the list, which would mean "every entity
/// that matches," does not exist, so no caller can delete entities it never reviewed by leaving something out.
/// </para>
/// </remarks>
public sealed record EntityCleanupApplyRequest
{
	/// <summary>Gets how long an empty entity must have been idle before it is deleted, or <see langword="null"/> to apply no minimum.</summary>
	/// <remarks><see langword="null"/> deletes every empty entity regardless of how recently it changed — it is not a request for a provider-chosen default.</remarks>
	public TimeSpan? EmptyEntityIdleWindow { get; init; }

	/// <summary>Gets the maximum number of entities to delete in this call, or <see langword="null"/> for unbounded.</summary>
	public int? Limit { get; init; }

	/// <summary>Gets the only entities that may be deleted.</summary>
	/// <remarks>
	/// It narrows and never widens: an entity it names is deleted only if it still qualifies when the call is made, and one
	/// it does not name is never deleted, however it qualifies. An empty list deletes nothing. A caller applying what it
	/// reviewed names exactly those entities, since <see cref="Limit"/> alone bounds how many are deleted, not which.
	/// There is no value that means "every entity that qualifies": a store given <see langword="null"/> here refuses the
	/// request instead of deleting.
	/// </remarks>
	public required IReadOnlyList<string> InstanceIds { get; init; }

	/// <summary>Gets the name patterns the deletion is limited to, or <see langword="null"/> for no restriction.</summary>
	/// <remarks>
	/// The patterns are read as <see cref="WorkflowNamePatterns"/> describes, and an empty list selects nothing.
	/// Removing an entity removes every execution of its instance, so an entity is deleted only when every execution of
	/// its instance is allowed.
	/// It narrows <see cref="InstanceIds"/> further: a named entity that is not allowed is not deleted.
	/// Only the server sets this, from what the caller may see. It is not part of the JSON form, so a request body cannot.
	/// A store applies it only if it implements <see cref="IWorkflowNameFilteringStore"/>.
	/// </remarks>
	[JsonIgnore]
	public IReadOnlyList<string>? AllowedNamePatterns { get; init; }
}
