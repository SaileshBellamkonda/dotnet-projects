// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DataSources;

namespace GoldBull.Workflow.Ui.Dashboards;

/// <summary>
/// Runs the queries of one user. No call asks for hidden instances or entities, and a result is built from the listed
/// metadata only, so that payloads, custom status, failure details and tags never leave this class.
/// </summary>
/// <param name="client">The client that carries the user's credential.</param>
/// <param name="links">Builds the address of a row.</param>
/// <param name="time">Says when the data was read.</param>
internal sealed class WorkflowQueries(IWorkflowApiClient client, WorkflowLinks links, TimeProvider time)
{
	private const int DEFAULT_BUCKETS = 60;

	private static readonly TimeSpan _defaultRange = TimeSpan.FromDays(1);

	/// <summary>Says whether a query asks only for what its dataset declares.</summary>
	public static bool IsDeclared(DataQuery query, DatasetDescriptor dataset)
	{
		HashSet<string> seen = new(StringComparer.Ordinal);
		foreach (DataFilter filter in query.Filters)
		{
			DataFilterDescriptor? offered = dataset.Filters.FirstOrDefault(candidate => string.Equals(candidate.Field, filter.Field, StringComparison.Ordinal));
			if (offered is null
				|| !offered.Operators.Contains(filter.Operator)
				|| filter.Values.Count == 0
				|| (filter.Operator != DataFilterOperator.In && filter.Values.Count != 1)
				|| (offered.AllowedValues.Count > 0 && filter.Values.Any(value => !offered.AllowedValues.Contains(value, StringComparer.Ordinal)))
				// The API narrows by every tag given; of the other filters it takes one.
				|| (!seen.Add(filter.Field) && filter.Field != WorkflowDatasets.TAG))
			{
				return false;
			}
		}

		return dataset.Filters.All(filter => !filter.IsRequired || seen.Contains(filter.Field))
			&& query.GroupBy.All(name => dataset.GroupBy.Contains(name, StringComparer.Ordinal))
			&& query.Measures.All(name => dataset.Measures.Contains(name, StringComparer.Ordinal));
	}

	public Task<DataResult> RunAsync(string hub, DataQuery query, DatasetDescriptor dataset, CancellationToken cancellationToken) => dataset.Id switch
	{
		WorkflowDatasets.BY_STATUS => CountAsync(hub, query, dataset, cancellationToken),
		WorkflowDatasets.TREND => TrendAsync(hub, query, dataset, cancellationToken),
		WorkflowDatasets.LIST => ListAsync(hub, query, dataset, cancellationToken),
		WorkflowDatasets.RUNS => RunsAsync(hub, query, dataset, cancellationToken),
		_ => WorkersAsync(hub, dataset, cancellationToken),
	};

	private async Task<DataResult> CountAsync(string hub, DataQuery query, DatasetDescriptor dataset, CancellationToken cancellationToken)
	{
		string[]? statuses = Values(query, WorkflowDatasets.STATUS);

		// What is still open is counted whenever it started: an old instance that is stuck is the one that matters.
		bool open = statuses is not null && statuses.All(status => WorkflowDatasets.OpenStatuses.Contains(status, StringComparer.Ordinal));
		(DateTimeOffset from, DateTimeOffset to) = Range(query);

		ApiRead<WorkflowCountsResponse> read = await WorkflowResultStatus.ReadAsync(
			() => client.CountWorkflowsAsync(
				hub,
				namePrefix: Value(query, WorkflowDatasets.NAME),
				runtimeStatus: statuses,
				tag: Values(query, WorkflowDatasets.TAG),
				createdTimeFrom: open ? null : from,
				createdTimeTo: open ? null : to,
				cancellationToken: cancellationToken),
			cancellationToken).ConfigureAwait(false);

		if (read.Content is not { } counts)
		{
			return Failure(read.Status, read.RetryAfter);
		}

		IEnumerable<string> shown = statuses?.Distinct(StringComparer.Ordinal)
			?? WorkflowDatasets.Statuses.Where(counts.CountsByStatus.ContainsKey);
		IEnumerable<(string Status, long Count)> rows = shown.Select(status => (status, counts.CountsByStatus.GetValueOrDefault(status)));

		if (query.Sort is { Field: "count" } sort)
		{
			rows = sort.Descending ? rows.OrderByDescending(static row => row.Count) : rows.OrderBy(static row => row.Count);
		}

		return Success(dataset.Fields, [.. rows.Select(row => new DataRow([DataValue.FromText(row.Status), DataValue.FromInteger(row.Count)], links.Status(hub, row.Status)))]);
	}

	private async Task<DataResult> TrendAsync(string hub, DataQuery query, DatasetDescriptor dataset, CancellationToken cancellationToken)
	{
		(DateTimeOffset from, DateTimeOffset to) = Range(query);
		double range = (to - from).TotalSeconds;
		double requested = query.Bucket?.TotalSeconds ?? Math.Ceiling(range / DEFAULT_BUCKETS);
		TimeSpan bucket = TimeSpan.FromSeconds(Math.Max(1, Math.Max(Math.Ceiling(requested), Math.Ceiling(range / WorkflowDatasets.MAXIMUM_BUCKETS))));

		ApiRead<WorkflowTrendResponse> read = await WorkflowResultStatus.ReadAsync(
			() => client.GetWorkflowTrendAsync(
				hub,
				from,
				to,
				bucket,
				namePrefix: Value(query, WorkflowDatasets.NAME),
				tag: Values(query, WorkflowDatasets.TAG),
				cancellationToken: cancellationToken),
			cancellationToken).ConfigureAwait(false);

		if (read.Content is not { } trend)
		{
			return Failure(read.Status, read.RetryAfter);
		}

		string[] measures = query.Measures.Count > 0 ? [.. query.Measures] : ["created", "completed", "failed"];

		return Success(
			[dataset.Fields[0], .. measures.Select(measure => dataset.Fields.First(field => field.Name == measure))],
			[.. trend.Buckets.Select(point => new DataRow([DataValue.FromInstant(point.Start), .. measures.Select(measure => DataValue.FromInteger(Measure(point, measure)))]))]);
	}

	private async Task<DataResult> ListAsync(string hub, DataQuery query, DatasetDescriptor dataset, CancellationToken cancellationToken)
	{
		(DateTimeOffset from, DateTimeOffset to) = Range(query);
		string? sort = query.Sort is { Field: "created" } order ? (order.Descending ? "createdDesc" : "createdAsc") : null;

		ApiRead<WorkflowPageResponse> read = await WorkflowResultStatus.ReadAsync(
			() => client.ListWorkflowsAsync(
				hub,
				namePrefix: Value(query, WorkflowDatasets.NAME),
				runtimeStatus: Values(query, WorkflowDatasets.STATUS),
				tag: Values(query, WorkflowDatasets.TAG),
				createdTimeFrom: from,
				createdTimeTo: to,
				pageSize: Rows(query),
				sort: sort,
				cancellationToken: cancellationToken),
			cancellationToken).ConfigureAwait(false);

		if (read.Content is not { } page)
		{
			return Failure(read.Status, read.RetryAfter);
		}

		// One page only: the rest is reported as cut off, never read and added up here.
		return Success(
			dataset.Fields,
			[.. page.Instances.Take(Rows(query)).Select(instance => new DataRow(
				[
					DataValue.FromText(instance.InstanceId),
					DataValue.FromText(instance.Name),
					Text(instance.Version),
					DataValue.FromText(instance.Status),
					DataValue.FromInstant(instance.CreatedTime),
					DataValue.FromInstant(instance.LastUpdatedTime),
					Instant(instance.CompletedTime),
					Elapsed(instance.ScheduledStartTime ?? instance.CreatedTime, instance.CompletedTime),
					Text(instance.ParentInstanceId),
				],
				links.Instance(hub, instance.InstanceId, instance.ExecutionId)))],
			page.ContinuationToken is not null);
	}

	private async Task<DataResult> RunsAsync(string hub, DataQuery query, DatasetDescriptor dataset, CancellationToken cancellationToken)
	{
		ApiRead<WorkflowRunsResponse> read = await WorkflowResultStatus.ReadAsync(
			() => client.ListWorkflowRunsAsync(hub, Value(query, WorkflowDatasets.NAME)!, Rows(query), cancellationToken: cancellationToken),
			cancellationToken).ConfigureAwait(false);

		if (read.Content is not { } runs)
		{
			return Failure(read.Status, read.RetryAfter);
		}

		return Success(
			dataset.Fields,
			[.. runs.Runs.Take(Rows(query)).Select(run => new DataRow(
				[
					DataValue.FromText(run.InstanceId),
					Text(run.Version),
					DataValue.FromText(run.Status),
					DataValue.FromInstant(run.CreatedTime),
					Instant(run.CompletedTime),
					Elapsed(run.CreatedTime, run.CompletedTime),
				],
				links.Instance(hub, run.InstanceId, run.ExecutionId)))]);
	}

	private async Task<DataResult> WorkersAsync(string hub, DatasetDescriptor dataset, CancellationToken cancellationToken)
	{
		ApiRead<IReadOnlyList<WorkerResponse>> read = await WorkflowResultStatus.ReadAsync(
			() => client.ListWorkersAsync(hub, cancellationToken),
			cancellationToken).ConfigureAwait(false);

		if (read.Content is not { } workers)
		{
			return Failure(read.Status, read.RetryAfter);
		}

		return Success(
			dataset.Fields,
			[.. workers.Take(WorkflowDatasets.MAXIMUM_ROWS).Select(worker => new DataRow(
				[
					DataValue.FromText(worker.WorkerId),
					DataValue.FromInstant(worker.RegisteredAt),
					DataValue.FromInstant(worker.LastHeartbeatAt),
					DataValue.FromBoolean(worker.IsStale),
					DataValue.FromInteger(worker.Definitions.Count),
				],
				links.Workers(hub)))],
			workers.Count > WorkflowDatasets.MAXIMUM_ROWS);
	}

	private static string[]? Values(DataQuery query, string field)
	{
		string[] values = [.. query.Filters.Where(filter => filter.Field == field).SelectMany(static filter => filter.Values)];

		return values.Length == 0 ? null : values;
	}

	private static string? Value(DataQuery query, string field) => Values(query, field)?[0];

	private static int Rows(DataQuery query) => Math.Clamp(query.Limit ?? WorkflowDatasets.MAXIMUM_ROWS, 1, WorkflowDatasets.MAXIMUM_ROWS);

	private (DateTimeOffset From, DateTimeOffset To) Range(DataQuery query)
	{
		if (query.TimeRange is { } range)
		{
			return (range.From, range.To);
		}

		DateTimeOffset now = time.GetUtcNow();

		return (now - _defaultRange, now);
	}

	private static long Measure(WorkflowTrendBucketResponse point, string measure) => measure switch
	{
		"created" => point.Created,
		"completed" => point.CompletedByStatus.GetValueOrDefault("Completed"),
		"failed" => point.CompletedByStatus.GetValueOrDefault("Failed"),
		"canceled" => point.CompletedByStatus.GetValueOrDefault("Canceled"),
		_ => point.CompletedByStatus.GetValueOrDefault("Terminated"),
	};

	private static DataValue Text(string? value) => value is null ? DataValue.Empty : DataValue.FromText(value);

	private static DataValue Instant(DateTimeOffset? value) => value is { } instant ? DataValue.FromInstant(instant) : DataValue.Empty;

	private static DataValue Elapsed(DateTimeOffset start, DateTimeOffset? end)
		=> end is { } finished ? DataValue.FromDuration(finished > start ? finished - start : TimeSpan.Zero) : DataValue.Empty;

	private DataResult Success(IReadOnlyList<DataField> columns, IReadOnlyList<DataRow> rows, bool isTruncated = false)
		=> DataResult.Success(columns, rows, time.GetUtcNow(), isTruncated);

	private DataResult Failure(DataStatus status, TimeSpan? retryAfter) => DataResult.Failure(status, time.GetUtcNow(), retryAfter);
}
