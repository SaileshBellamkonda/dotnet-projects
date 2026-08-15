// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Reads durable-entity state.
/// </summary>
/// <remarks>
/// Entity work items are routed away from the workflow dispatcher onto their own claim pool; the entity
/// dispatcher owns the state format itself, so this contract only reads it. Read-only apart from one narrow, atomic
/// exception: entity state is written by the entity dispatcher through the ordinary checkpoint path, so nothing
/// here mutates it — but <see cref="ApplyEntityCleanupAsync"/> deletes entities directly, the same way
/// <see cref="IWorkflowStateStore.PurgeInstancesAsync"/> deletes ordinary workflow instances, because there is
/// no dispatcher turn to route a "delete yourself" instruction through for an entity with no state left.
/// </remarks>
public interface IWorkflowEntityStore
{
	/// <summary>Gets one entity.</summary>
	/// <param name="instanceId">The entity to read.</param>
	/// <param name="includeState"><see langword="true"/> to include the entity's serialized state; otherwise <see langword="false"/>.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the entity, or <see langword="null"/> if no such entity exists.</returns>
	Task<WorkflowEntityMetadata?> GetEntityAsync(string instanceId, bool includeState, CancellationToken cancellationToken = default);

	/// <summary>Queries entities.</summary>
	/// <param name="query">The filters and paging to apply.</param>
	/// <param name="cancellationToken">A token to observe while querying.</param>
	/// <returns>A task completing with one page of results.</returns>
	Task<WorkflowEntityQueryResult> QueryEntitiesAsync(WorkflowEntityQuery query, CancellationToken cancellationToken = default);

	/// <summary>Lists the raw messages queued against one entity instance, oldest first.</summary>
	/// <param name="instanceId">The entity the messages are addressed to.</param>
	/// <param name="limit">The maximum number of messages to return.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the queued messages found, in delivery order.</returns>
	/// <remarks>A peek, not a claim — nothing here is dequeued, locked, or otherwise consumed.</remarks>
	Task<IReadOnlyList<EntityBacklogMessageEnvelope>> ListEntityBacklogAsync(string instanceId, int limit, CancellationToken cancellationToken = default);

	/// <summary>Reports which entities are candidates for cleanup.</summary>
	/// <param name="request">Which kinds of candidate to look for.</param>
	/// <param name="cancellationToken">A token to observe while scanning.</param>
	/// <returns>A task completing with the candidates found.</returns>
	/// <remarks>Reports only — see <see cref="EntityCleanupRequest"/> for why nothing is cleaned up as a side effect.</remarks>
	Task<EntityCleanupResult> ListEntitiesForCleanupAsync(EntityCleanupRequest request, CancellationToken cancellationToken = default);

	/// <summary>Deletes the entities the request names that currently match an empty-entity cleanup filter.</summary>
	/// <param name="request">Which empty entities to delete; it always names them.</param>
	/// <param name="cancellationToken">A token to observe while deleting.</param>
	/// <returns>A task completing with the entities actually deleted.</returns>
	/// <remarks>
	/// Re-derives candidates and deletes them in the same store call, so an id list from an earlier
	/// <see cref="ListEntitiesForCleanupAsync"/> scan (<see cref="EntityCleanupApplyRequest.InstanceIds"/>) is never
	/// trusted: time may have passed and a message may have arrived for a formerly-empty entity in that gap, so each
	/// named entity is checked again and the list only narrows what is deleted. Unrecoverable, like
	/// <see cref="IWorkflowStateStore.PurgeInstancesAsync"/>. Locks are out of scope — see
	/// <see cref="EntityCleanupApplyRequest"/>.
	/// </remarks>
	Task<EntityCleanupApplyResult> ApplyEntityCleanupAsync(EntityCleanupApplyRequest request, CancellationToken cancellationToken = default);
}
