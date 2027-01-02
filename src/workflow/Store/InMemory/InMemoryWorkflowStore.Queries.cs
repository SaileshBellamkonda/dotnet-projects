// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Text;
using System.Text.Json;

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <content>Queries, counts and purge.</content>
internal sealed partial class InMemoryWorkflowStore
{
	/// <summary>The page size of a query that names none.</summary>
	private const int DEFAULT_PAGE_SIZE = 100;

	/// <summary>The most executions or log entries one page holds, as for the functions of the PostgreSQL store.</summary>
	private const int MAX_PAGE_SIZE = 1000;

	/// <inheritdoc />
	/// <remarks>Like the PostgreSQL store, it returns summary fields only and ignores <see cref="WorkflowQuery.FetchInputsAndOutputs"/>.</remarks>
	public async Task<WorkflowQueryResult> QueryAsync(WorkflowQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);

		return await ExecuteAsync((hub, _) => Query(hub, query), cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<WorkflowCountResult> CountAsync(WorkflowQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);

		return await ExecuteAsync((hub, _) => new WorkflowCountResult
		{
			CountsByStatus = Matching(hub, query)
				.GroupBy(execution => execution.Status)
				.ToDictionary(group => group.Key, group => (long)group.Count()),
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<WorkflowPurgeResult> PurgeInstancesAsync(WorkflowPurgeFilter filter, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(filter);

		return await ExecuteAsync((hub, now) =>
		{
			WorkflowPurgeResult result = Purge(hub, filter);
			AdmitWaiting(hub, now);
			return result;
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Reads one page, ordered by creation time, instance id and execution id.</summary>
	private static WorkflowQueryResult Query(InMemoryHub hub, WorkflowQuery query)
	{
		ContinuationTokenPayload? cursor = DecodeContinuationToken(query.ContinuationToken);
		if (cursor is { } issued && issued.Descending != query.SortDescending)
		{
			throw new ContinuationTokenMismatchException(
				"The continuation token was issued for the other sort order. Repeat the order that produced it, or start again without a token.");
		}

		int direction = query.SortDescending ? -1 : 1;
		int pageSize = Math.Min(query.PageSize > 0 ? query.PageSize : DEFAULT_PAGE_SIZE, MAX_PAGE_SIZE);

		IEnumerable<InMemoryExecution> matching = Matching(hub, query);
		if (cursor is { } after)
		{
			matching = matching.Where(execution => direction * ComparePosition(execution, after.ExecutionCreatedAt, after.InstanceId, after.ExecutionId) > 0);
		}

		List<InMemoryExecution> ordered = [.. matching];
		ordered.Sort((left, right) => direction * ComparePosition(left, right.CreatedAt, right.InstanceId, right.ExecutionId));
		List<InMemoryExecution> page = ordered.Count > pageSize ? ordered[..pageSize] : ordered;

		return new WorkflowQueryResult
		{
			Instances = [.. page.Select(ToSummary)],

			// A full page does not prove there is another, only that the end has not been seen.
			ContinuationToken = page.Count == pageSize
				? EncodeContinuationToken(new(page[^1].CreatedAt, page[^1].InstanceId, page[^1].ExecutionId, query.SortDescending))
				: null,
		};
	}

	/// <summary>Gets the executions a query or a count selects: every filter of the query, without its paging.</summary>
	private static IEnumerable<InMemoryExecution> Matching(InMemoryHub hub, WorkflowQuery query)
	{
		foreach (InMemoryInstance instance in hub.Instances.Values)
		{
			if (!hub.Executions.TryGetValue(instance.InstanceId, out Dictionary<string, InMemoryExecution>? executions))
			{
				continue;
			}

			foreach (InMemoryExecution execution in executions.Values)
			{
				if ((query.IncludePreviousExecutions || execution.ExecutionId == instance.CurrentExecutionId) && Matches(execution, query))
				{
					yield return execution;
				}
			}
		}
	}

	private static bool Matches(InMemoryExecution execution, WorkflowQuery query)
	{
		DateTime? createdFrom = AsUtc(query.CreatedTimeFrom);
		DateTime? createdTo = AsUtc(query.CreatedTimeTo);
		DateTime? completedFrom = AsUtc(query.CompletedTimeFrom);
		DateTime? completedTo = AsUtc(query.CompletedTimeTo);

		// A bound on the completion time leaves out whatever has none: a comparison with null is false.
		return (query.NamePrefix is null || execution.Name.StartsWith(query.NamePrefix, StringComparison.Ordinal))
			&& (query.InstanceIdPrefix is null || execution.InstanceId.StartsWith(query.InstanceIdPrefix, StringComparison.Ordinal))
			&& (query.RuntimeStatus is not { Count: > 0 } statuses || statuses.Contains(execution.Status))
			&& (createdFrom is null || execution.CreatedAt >= createdFrom)
			&& (createdTo is null || execution.CreatedAt < createdTo)
			&& (completedFrom is null || execution.CompletedTime >= completedFrom)
			&& (completedTo is null || execution.CompletedTime < completedTo)
			&& (query.Tags is null || query.Tags.All(tag => execution.Tags.TryGetValue(tag.Key, out string? value) && value == tag.Value))
			&& (!query.ExcludeEntities || !InMemoryInstance.IsEntityId(execution.InstanceId))
			&& (query.IncludeHidden || !execution.IsHidden)
			&& IsAllowed(query.AllowedNamePatterns, execution);
	}

	/// <summary>Tells whether a name restriction allows an execution. No list is no restriction.</summary>
	private static bool IsAllowed(IReadOnlyList<string>? patterns, InMemoryExecution execution)
		=> patterns is null || WorkflowNamePatterns.IsExecutionAllowed(patterns, execution.Name, execution.InstanceId);

	/// <summary>Compares where an execution stands in the order of a query with another place in it.</summary>
	private static int ComparePosition(InMemoryExecution execution, DateTime createdAt, string instanceId, string executionId)
	{
		int result = execution.CreatedAt.CompareTo(createdAt);
		if (result == 0)
		{
			result = string.CompareOrdinal(execution.InstanceId, instanceId);
		}

		return result != 0 ? result : string.CompareOrdinal(execution.ExecutionId, executionId);
	}

	private static string EncodeContinuationToken(ContinuationTokenPayload payload)
		=> Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(payload, InMemoryJsonSerializerContext.Default.ContinuationTokenPayload));

	/// <summary>Reads a continuation token, which arrives from outside and may be anything.</summary>
	/// <returns>The place it stands for, or <see langword="null"/> for the first page.</returns>
	/// <exception cref="WorkflowStoreException">The token is not one this store issued.</exception>
	private static ContinuationTokenPayload? DecodeContinuationToken(string? token)
	{
		const string invalid = "The workflow continuation token is not valid.";

		if (string.IsNullOrEmpty(token))
		{
			return null;
		}

		try
		{
			ContinuationTokenPayload payload = JsonSerializer.Deserialize(Base64Url.DecodeFromChars(token), InMemoryJsonSerializerContext.Default.ContinuationTokenPayload);

			// Well-formed JSON of another shape leaves the ids unset, which would quietly serve the first page again.
			return string.IsNullOrEmpty(payload.InstanceId) || string.IsNullOrEmpty(payload.ExecutionId)
				? throw new WorkflowStoreException(invalid)
				: payload;
		}
		catch (Exception exception) when (exception is FormatException or JsonException)
		{
			throw new WorkflowStoreException(invalid, exception);
		}
	}

	/// <summary>Deletes the finished instances a filter selects, with everything they own.</summary>
	/// <exception cref="WorkflowStoreException">The limit is negative.</exception>
	private static WorkflowPurgeResult Purge(InMemoryHub hub, WorkflowPurgeFilter filter)
	{
		if (filter.Limit < 0)
		{
			throw new WorkflowStoreException("The limit of a purge must not be negative.");
		}

		IEnumerable<InMemoryInstance> candidates = hub.Instances.Values.Where(instance => CanPurge(hub, instance, filter));

		// Over a time range the oldest go first. Named instances go in the order of their ids.
		candidates = filter.InstanceIds is { } named
			? candidates.Where(instance => named.Contains(instance.InstanceId, StringComparer.Ordinal)).OrderBy(instance => instance.InstanceId, StringComparer.Ordinal)
			: candidates.OrderBy(instance => instance.CurrentExecutionCreatedAt);

		HashSet<string> purged = [.. candidates.Take(filter.Limit ?? int.MaxValue).Select(instance => instance.InstanceId)];

		RemoveInstances(hub, purged);
		return new WorkflowPurgeResult(purged.Count);
	}

	/// <summary>Removes instances and everything the hub holds for them.</summary>
	private static void RemoveInstances(InMemoryHub hub, HashSet<string> instanceIds)
	{
		RemoveWorkOf(hub, instanceIds);
		foreach (string instanceId in instanceIds)
		{
			hub.Executions.Remove(instanceId);
			hub.Instances.Remove(instanceId);
		}
	}

	/// <summary>
	/// Tells whether a purge may delete an instance. Only a finished one that nobody holds and that waits for nothing
	/// can go, whatever statuses the filter names.
	/// </summary>
	private static bool CanPurge(InMemoryHub hub, InMemoryInstance instance, WorkflowPurgeFilter filter)
	{
		if (!(IsTerminal(instance.Status) || instance.Status == WorkflowStatus.ContinuedAsNew)
			|| (filter.RuntimeStatus is { Count: > 0 } statuses && !statuses.Contains(instance.Status))
			|| instance.VisibleAt is not null
			|| instance.LockToken is not null
			|| instance.CurrentExecutionCreatedAt < AsUtc(filter.CreatedTimeFrom)
			|| instance.CurrentExecutionCreatedAt > AsUtc(filter.CreatedTimeTo))
		{
			return false;
		}

		if (AsUtc(filter.CompletedTimeTo) is { } completedTo
			&& !(hub.FindExecution(instance.InstanceId, instance.CurrentExecutionId) is { } current
				&& (current.CompletedTime ?? current.LastUpdatedAt) <= completedTo))
		{
			return false;
		}

		// A restricted caller may delete an instance only when it may see every run of it.
		return filter.AllowedNamePatterns is not { } patterns
			|| WorkflowNamePatterns.IsUnrestricted(patterns)
			|| (hub.Executions.TryGetValue(instance.InstanceId, out Dictionary<string, InMemoryExecution>? executions)
				&& executions.Values.All(execution => IsAllowed(patterns, execution)));
	}
}
