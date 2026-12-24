// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Text;
using System.Text;

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <inheritdoc cref="IWorkflowEntityStore"/>
internal sealed partial class InMemoryWorkflowStore : IWorkflowEntityStore
{
	/// <inheritdoc/>
	public async Task<WorkflowEntityMetadata?> GetEntityAsync(string instanceId, bool includeState, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		return await ExecuteAsync((hub, _) =>
			FindEntity(hub, instanceId) is { } entity && entity.Status.Exists ? ToMetadata(entity, includeState) : null,
			cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<WorkflowEntityQueryResult> QueryEntitiesAsync(WorkflowEntityQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);

		return await ExecuteAsync((hub, _) => QueryEntities(hub, query), cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<EntityBacklogMessageEnvelope>> ListEntityBacklogAsync(string instanceId, int limit, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		return await ExecuteAsync<IReadOnlyList<EntityBacklogMessageEnvelope>>((hub, _) =>
			hub.Inboxes.TryGetValue(instanceId, out List<InMemoryMessage>? inbox)
				? [.. inbox
					.OrderBy(message => message.AvailableAt)
					.ThenBy(message => message.CreatedAt)
					.ThenBy(message => message.Sequence)
					.Take(Math.Clamp(limit, 1, MAX_PAGE_SIZE))
					.Select(message => new EntityBacklogMessageEnvelope
					{
						MessageId = message.Id.ToString(),
						Payload = message.Payload,
						AvailableAt = message.AvailableAt,
						CreatedAt = message.CreatedAt,
					})]
				: [], cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Under a name restriction an entity is reported only when every execution its instance holds is allowed, not the
	/// current one alone, because removing the entity removes them all.
	/// </remarks>
	public async Task<EntityCleanupResult> ListEntitiesForCleanupAsync(EntityCleanupRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return await ExecuteAsync((hub, now) => ListEntitiesForCleanup(hub, request, now), cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Under a name restriction a named entity is deleted only when every execution its instance holds is allowed, not
	/// the current one alone, because the deletion removes them all.
	/// </remarks>
	public async Task<EntityCleanupApplyResult> ApplyEntityCleanupAsync(EntityCleanupApplyRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.InstanceIds, nameof(request));

		return await ExecuteAsync((hub, now) => ApplyEntityCleanup(hub, request, now), cancellationToken).ConfigureAwait(false);
	}

	// An entity instance with its current execution and what that execution's status says.
	private static EntityRecord? FindEntity(InMemoryHub hub, string instanceId)
		=> hub.Instances.TryGetValue(instanceId, out InMemoryInstance? instance)
			&& instance.IsEntity
			&& hub.FindExecution(instanceId, instance.CurrentExecutionId) is { } execution
				? new EntityRecord(instance, execution, InMemoryEntityStatus.Read(execution.CustomStatus))
				: null;

	// Every entity instance the patterns allow, whether or not the entity exists, in the order of the ids.
	private static IEnumerable<EntityRecord> Entities(InMemoryHub hub, IReadOnlyList<string>? patterns)
	{
		foreach (string instanceId in hub.Instances.Keys.Order(StringComparer.Ordinal))
		{
			if (FindEntity(hub, instanceId) is { } entity && IsAllowed(patterns, entity.Execution))
			{
				yield return entity;
			}
		}
	}

	// The entities a cleanup may report and remove. Removing one removes every run of it, so under a restriction each
	// of its runs has to be allowed, as for a purge.
	private static IEnumerable<EntityRecord> CleanupCandidates(InMemoryHub hub, IReadOnlyList<string>? patterns)
		=> Entities(hub, patterns)
			.Where(entity => hub.Executions[entity.Instance.InstanceId].Values.All(execution => IsAllowed(patterns, execution)));

	// The entities a query and a count select. Paging is the query's own.
	private static IEnumerable<EntityRecord> Matching(InMemoryHub hub, WorkflowEntityQuery query)
		=> Entities(hub, query.AllowedNamePatterns)
			.Where(entity => entity.Status.Exists
				&& (query.InstanceIdStartsWith is null || entity.Instance.InstanceId.StartsWith(query.InstanceIdStartsWith, StringComparison.Ordinal))
				&& (query.LockedOnly is not { } locked || (entity.Status.LockedBy is not null) == locked));

	private static WorkflowEntityMetadata ToMetadata(EntityRecord entity, bool includeState) => new()
	{
		InstanceId = entity.Instance.InstanceId,
		LastModifiedTime = entity.Execution.LastUpdatedAt,
		State = includeState ? entity.Execution.Input : null,
		LockedBy = entity.Status.LockedBy,
		BacklogQueueSize = entity.Status.BacklogQueueSize,
	};

	private static WorkflowEntityQueryResult QueryEntities(InMemoryHub hub, WorkflowEntityQuery query)
	{
		string? after = DecodeEntityContinuationToken(query.ContinuationToken);
		int pageSize = Math.Min(query.PageSize > 0 ? query.PageSize : DEFAULT_PAGE_SIZE, MAX_PAGE_SIZE);

		List<WorkflowEntityMetadata> page = [.. Matching(hub, query)
			.Where(entity => after is null || string.CompareOrdinal(entity.Instance.InstanceId, after) > 0)
			.Take(pageSize)
			.Select(entity => ToMetadata(entity, query.IncludeState))];

		return new WorkflowEntityQueryResult
		{
			Entities = page,
			ContinuationToken = page.Count == pageSize ? Base64Url.EncodeToString(Encoding.UTF8.GetBytes(page[^1].InstanceId)) : null,
		};
	}

	// The token is the id of the last entity of the page, encoded so that nobody takes it for something to build.
	private static string? DecodeEntityContinuationToken(string? token)
	{
		if (string.IsNullOrEmpty(token))
		{
			return null;
		}

		try
		{
			return Encoding.UTF8.GetString(Base64Url.DecodeFromChars(token));
		}
		catch (FormatException exception)
		{
			throw new WorkflowStoreException("The entity continuation token is not valid.", exception);
		}
	}

	private static EntityCleanupResult ListEntitiesForCleanup(InMemoryHub hub, EntityCleanupRequest request, DateTime now)
	{
		List<string> orphanedLocks = [];
		List<string> empty = [];
		HashSet<string> stepping = InstancesWithSteps(hub);
		foreach (EntityRecord entity in CleanupCandidates(hub, request.AllowedNamePatterns))
		{
			// A locked entity is never an empty one, so each candidate has one category.
			if (request.ReleaseOrphanedLocks && entity.Status.LockedBy is not null)
			{
				orphanedLocks.Add(entity.Instance.InstanceId);
			}
			else if (request.RemoveEmptyEntities && IsEmpty(hub, entity, stepping, request.EmptyEntityIdleWindow, now))
			{
				empty.Add(entity.Instance.InstanceId);
			}
		}

		return new EntityCleanupResult { InstanceIdsWithOrphanedLocks = orphanedLocks, EmptyEntityInstanceIds = empty };
	}

	private static EntityCleanupApplyResult ApplyEntityCleanup(InMemoryHub hub, EntityCleanupApplyRequest request, DateTime now)
	{
		if (request.Limit < 0)
		{
			throw new WorkflowStoreException("The limit of a cleanup must not be negative.");
		}

		HashSet<string> named = new(request.InstanceIds, StringComparer.Ordinal);
		HashSet<string> stepping = InstancesWithSteps(hub);

		// What qualifies is decided again here, so that nothing an earlier scan reported is taken on trust.
		List<string> deleted = [.. CleanupCandidates(hub, request.AllowedNamePatterns)
			.Where(entity => named.Contains(entity.Instance.InstanceId)
				&& entity.Instance.LockToken is null
				&& IsEmpty(hub, entity, stepping, request.EmptyEntityIdleWindow, now))
			.Take(request.Limit ?? int.MaxValue)
			.Select(entity => entity.Instance.InstanceId)];

		RemoveInstances(hub, [.. deleted]);
		return new EntityCleanupApplyResult { DeletedInstanceIds = deleted };
	}

	private static HashSet<string> InstancesWithSteps(InMemoryHub hub)
		=> [.. hub.StepMessages.Values.Select(step => step.InstanceId)];

	// Nothing may still be of use: a status nothing can read, a lock, a backlog, a waiting message or a scheduled step
	// each keep the entity.
	private static bool IsEmpty(InMemoryHub hub, EntityRecord entity, HashSet<string> stepping, TimeSpan? idleWindow, DateTime now)
		=> entity.Status is { IsReadable: true, Exists: false, LockedBy: null, HasBacklog: false }
			&& !hub.Inboxes.ContainsKey(entity.Instance.InstanceId)
			&& !stepping.Contains(entity.Instance.InstanceId)
			&& (idleWindow is not { } window || now - entity.Execution.LastUpdatedAt >= window);

	private readonly record struct EntityRecord(InMemoryInstance Instance, InMemoryExecution Execution, InMemoryEntityStatus Status);
}
