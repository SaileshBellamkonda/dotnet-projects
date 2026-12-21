// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Selects the instances a purge deletes.
/// </summary>
/// <remarks>
/// Purging is destructive and unrecoverable, so the filter is deliberately narrow: a required creation-time
/// floor and an explicit status list. Only a finished instance can be purged: the PostgreSQL store never deletes one
/// that is running, pending or suspended, and ignores such a status in the list. Another store may not guard this, so
/// a caller names terminal statuses.
/// <para>
/// <strong>An empty status list is not "none", it is "no status filter"</strong>, and so purges every finished
/// instance in the time range. The list is <c>required</c> to force the choice to be made rather than defaulted into.
/// The REST bulk-purge route (<c>POST /workflows/purge</c>) additionally rejects a filter whose
/// <see cref="RuntimeStatus"/> is empty or names a non-terminal status, because a caller reaching it typically cannot
/// see what "no filter" resolves to.
/// </para>
/// <para>
/// <see cref="InstanceIds"/> is the other way round: an empty list names no instance, so the purge deletes none.
/// </para>
/// </remarks>
public sealed record WorkflowPurgeFilter
{
	/// <summary>Gets the earliest creation time to purge, inclusive.</summary>
	public required DateTime CreatedTimeFrom { get; init; }

	/// <summary>Gets the latest creation time to purge, inclusive, or <see langword="null"/> for no upper bound.</summary>
	public DateTime? CreatedTimeTo { get; init; }

	/// <summary>Gets the latest completion time to purge, inclusive, or <see langword="null"/> for no bound.</summary>
	/// <remarks>
	/// Bounds how long ago an instance finished, which the creation times do not: a long-running instance can be old and have
	/// finished only now. The time is that of the instance's current execution; one that records none counts from its last update.
	/// Retention bounds this one.
	/// </remarks>
	public DateTime? CompletedTimeTo { get; init; }

	/// <summary>Gets the statuses to purge.</summary>
	public required IReadOnlyList<WorkflowStatus> RuntimeStatus { get; init; }

	/// <summary>Gets the specific instances to purge, or <see langword="null"/> to purge by the other predicates alone.</summary>
	/// <remarks>
	/// <strong>The only predicate that identifies an instance rather than describing one.</strong> Without it the
	/// narrowest expressible purge is a time window, and a window pinned to one instance's creation instant still
	/// matches anything else created at that moment — a bulk start, a coarse timestamp, an import. Deleting a
	/// different instance than the caller named is silent: the count comes back as expected and the target survives.
	/// <para>
	/// Additive, and intersected with the other predicates rather than replacing them. A caller purging by id
	/// normally wants no time bound and passes <see cref="DateTime.UnixEpoch"/> for <see cref="CreatedTimeFrom"/>
	/// — UTC-kinded, unlike <c>DateTime.MinValue</c>, whose <see cref="DateTimeKind.Unspecified"/> a provider may
	/// resolve against the session time zone rather than as an absolute instant;
	/// supplying both is what makes "delete this instance, but only if it is already terminal" expressible.
	/// </para>
	/// <para>
	/// An empty list matches nothing: only <see langword="null"/> leaves the ids out of the filter. The REST bulk-purge
	/// route refuses an empty list.
	/// </para>
	/// </remarks>
	public IReadOnlyList<string>? InstanceIds { get; init; }

	/// <summary>Gets the maximum number of instances to delete in one call, or <see langword="null"/> for no cap.</summary>
	/// <remarks>
	/// Bounding a purge keeps one call from holding a long transaction over a large backlog; a caller drains the
	/// remainder by repeating until <see cref="WorkflowPurgeResult.DeletedInstanceCount"/> comes back below the cap.
	/// </remarks>
	public int? Limit { get; init; }

	/// <summary>Gets the name patterns the purge is limited to, or <see langword="null"/> for no restriction.</summary>
	/// <remarks>
	/// The patterns are read as <see cref="WorkflowNamePatterns"/> describes, and an empty list selects nothing.
	/// An instance is deleted only when every one of its executions is allowed.
	/// Only the server sets this, from what the caller may see. It is not part of the JSON form, so a request body cannot.
	/// A store applies it only if it implements <see cref="IWorkflowNameFilteringStore"/>.
	/// </remarks>
	[JsonIgnore]
	public IReadOnlyList<string>? AllowedNamePatterns { get; init; }
}
