// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <inheritdoc cref="IWorkflowInsightsStore"/>
internal sealed partial class InMemoryWorkflowStore : IWorkflowInsightsStore
{
	// One more than a page a host shows, so that it can ask whether anything follows.
	private const int MAX_HISTORY_PAGE_SIZE = 1001;

	/// <inheritdoc/>
	public async Task<long> CountEntitiesAsync(WorkflowEntityQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);

		return await ExecuteAsync((hub, _) => (long)Matching(hub, query).Count(), cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<WorkflowTrendBucket>> GetTrendAsync(WorkflowTrendQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(query.Bucket, TimeSpan.Zero, nameof(query));

		return await ExecuteAsync((hub, _) => GetTrend(hub, query), cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<WorkflowHistoryEnvelope>> GetHistoryPageAsync(
		string instanceId, string executionId, long? afterSequence, int? pageSize, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(executionId);
		if (pageSize is { } size)
		{
			ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size, nameof(pageSize));
		}

		int limit = pageSize is { } requested ? Math.Min(requested, MAX_HISTORY_PAGE_SIZE) : int.MaxValue;
		return await ExecuteAsync<IReadOnlyList<WorkflowHistoryEnvelope>>((hub, _) =>
			hub.FindExecution(instanceId, executionId) is not null && hub.History.TryGetValue((instanceId, executionId), out SortedList<long, string>? history)
				? [.. history
					.Where(entry => afterSequence is null || entry.Key > afterSequence)
					.Take(limit)
					.Select(entry => new WorkflowHistoryEnvelope { SequenceNumber = entry.Key, Payload = entry.Value })]
				: [], cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<WorkflowSnapshot>> GetRecentRunsAsync(string name, int count, CancellationToken cancellationToken = default)
		=> GetRecentRunsAsync(name, count, includeHidden: false, cancellationToken);

	/// <inheritdoc/>
	public async Task<IReadOnlyList<WorkflowSnapshot>> GetRecentRunsAsync(string name, int count, bool includeHidden, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);

		return await ExecuteAsync<IReadOnlyList<WorkflowSnapshot>>((hub, _) =>
			[.. CurrentRuns(hub)
				.Where(run => run.Execution.Name == name && (includeHidden || !run.Execution.IsHidden))
				.OrderByDescending(run => run.Execution.CreatedAt)
				.ThenByDescending(run => run.Execution.InstanceId, StringComparer.Ordinal)
				.Take(Math.Min(count, MAX_PAGE_SIZE))
				.Select(run => ToSummary(run.Execution))],
			cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<WorkflowQueryResult> QueryChildWorkflowsAsync(
		string parentInstanceId, IReadOnlyList<string> parentExecutionIds, int pageSize, string? continuationToken, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(parentInstanceId);
		ArgumentNullException.ThrowIfNull(parentExecutionIds);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
		if (parentExecutionIds.Count == 0)
		{
			throw new ArgumentException("At least one parent execution is required.", nameof(parentExecutionIds));
		}

		return await ExecuteAsync(
			(hub, _) => QueryChildWorkflows(hub, parentInstanceId, parentExecutionIds, Math.Min(pageSize, MAX_PAGE_SIZE), continuationToken),
			cancellationToken).ConfigureAwait(false);
	}

	// The current execution of every instance, entities included.
	private static IEnumerable<(InMemoryInstance Instance, InMemoryExecution Execution)> Current(InMemoryHub hub)
	{
		foreach (InMemoryInstance instance in hub.Instances.Values)
		{
			if (hub.FindExecution(instance.InstanceId, instance.CurrentExecutionId) is { } execution)
			{
				yield return (instance, execution);
			}
		}
	}

	// A durable entity is never a run of a workflow.
	private static IEnumerable<(InMemoryInstance Instance, InMemoryExecution Execution)> CurrentRuns(InMemoryHub hub)
		=> Current(hub).Where(current => !current.Instance.IsEntity);

	private static IReadOnlyList<WorkflowTrendBucket> GetTrend(InMemoryHub hub, WorkflowTrendQuery query)
	{
		DateTime from = AsUtc(query.TimeFrom);
		DateTime to = AsUtc(query.TimeTo);
		SortedDictionary<DateTime, (long Created, Dictionary<WorkflowStatus, long> Completed)> buckets = [];

		// The start of the interval a time falls in, or null for a time outside the range.
		DateTime? IntervalOf(DateTime? time)
			=> time is { } at && at >= from && at < to ? at.AddTicks(-((at - from).Ticks % query.Bucket.Ticks)) : null;

		(long Created, Dictionary<WorkflowStatus, long> Completed) Tally(DateTime start)
			=> buckets.TryGetValue(start, out (long Created, Dictionary<WorkflowStatus, long> Completed) tally) ? tally : (0, []);

		foreach ((InMemoryInstance _, InMemoryExecution execution) in CurrentRuns(hub))
		{
			if (!IsCounted(execution, query))
			{
				continue;
			}

			if (IntervalOf(execution.CreatedAt) is { } createdIn)
			{
				(long created, Dictionary<WorkflowStatus, long> completed) = Tally(createdIn);
				buckets[createdIn] = (created + 1, completed);
			}

			if (IntervalOf(execution.CompletedTime) is { } completedIn)
			{
				(long created, Dictionary<WorkflowStatus, long> completed) = Tally(completedIn);
				completed[execution.Status] = completed.GetValueOrDefault(execution.Status) + 1;
				buckets[completedIn] = (created, completed);
			}
		}

		return [.. buckets.Select(bucket => new WorkflowTrendBucket
		{
			Start = bucket.Key,
			Created = bucket.Value.Created,
			CompletedByStatus = bucket.Value.Completed,
		})];
	}

	// A trend restricts by the name of the workflow alone, as the PostgreSQL store does: it counts no entity.
	private static bool IsCounted(InMemoryExecution execution, WorkflowTrendQuery query)
		=> (query.IncludeHidden || !execution.IsHidden)
			&& (query.NamePrefix is null || execution.Name.StartsWith(query.NamePrefix, StringComparison.Ordinal))
			&& (query.Tags is null || query.Tags.All(tag => execution.Tags.TryGetValue(tag.Key, out string? value) && value == tag.Value))
			&& (query.AllowedNamePatterns is not { } patterns || WorkflowNamePatterns.IsAllowed(patterns, execution.Name));

	private static WorkflowQueryResult QueryChildWorkflows(
		InMemoryHub hub, string parentInstanceId, IReadOnlyList<string> parentExecutionIds, int pageSize, string? continuationToken)
	{
		ContinuationTokenPayload? cursor = DecodeContinuationToken(continuationToken);
		if (cursor is { Descending: true })
		{
			throw new ContinuationTokenMismatchException("The continuation token was issued for another list. Start again without a token.");
		}

		IEnumerable<(InMemoryInstance Instance, InMemoryExecution Execution)> children = Current(hub)
			.Where(current => current.Execution.ParentInstanceId == parentInstanceId
				&& parentExecutionIds.Contains(current.Execution.ParentExecutionId, StringComparer.Ordinal));
		if (cursor is { } after)
		{
			children = children.Where(child => ComparePosition(child.Execution, after.ExecutionCreatedAt, after.InstanceId, after.ExecutionId) > 0);
		}

		List<(InMemoryInstance Instance, InMemoryExecution Execution)> ordered = [.. children];
		ordered.Sort((left, right) => ComparePosition(left.Execution, right.Execution.CreatedAt, right.Execution.InstanceId, right.Execution.ExecutionId));
		List<(InMemoryInstance Instance, InMemoryExecution Execution)> page = ordered.Count > pageSize ? ordered[..pageSize] : ordered;

		return new WorkflowQueryResult
		{
			// Whether a child is hidden is a matter of the instance, which a child that has not run yet has too.
			Instances = [.. page.Select(child => ToSummary(child.Execution) with { IsHidden = child.Instance.IsHidden })],
			ContinuationToken = page.Count == pageSize
				? EncodeContinuationToken(new(page[^1].Execution.CreatedAt, page[^1].Execution.InstanceId, page[^1].Execution.ExecutionId, Descending: false))
				: null,
		};
	}
}
