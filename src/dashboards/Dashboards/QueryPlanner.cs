// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using System.Text.Json;

namespace GoldBull.Dashboards;

/// <summary>Turns the widgets of a dashboard into the queries one refresh makes: each distinct one once, within the limits.</summary>
public sealed class QueryPlanner
{
	private const int MAXIMUM_TABLE_ROWS = 50;

	private readonly DefinitionValidator _validator;

	/// <summary>Initializes a new instance of the <see cref="QueryPlanner"/> class.</summary>
	/// <param name="validator">Checks each widget against the viewer's catalog.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="validator"/> is <see langword="null"/>.</exception>
	public QueryPlanner(DefinitionValidator validator)
	{
		ArgumentNullException.ThrowIfNull(validator);
		_validator = validator;
	}

	/// <summary>Plans one refresh of a definition that passed <see cref="DefinitionValidator.Validate"/>.</summary>
	/// <param name="definition">The definition.</param>
	/// <param name="catalogs">The catalog of a source and scope for the current user, or <see langword="null"/> when the source is not available.</param>
	/// <param name="pickedScope">The scope the viewer picked, for widgets that name none.</param>
	/// <param name="now">The current time.</param>
	/// <returns>The plan.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="definition"/> or <paramref name="catalogs"/> is <see langword="null"/>.</exception>
	public QueryPlan Plan(DashboardDefinition definition, Func<string, string?, DataCatalog?> catalogs, string? pickedScope, DateTimeOffset now)
	{
		ArgumentNullException.ThrowIfNull(definition);
		ArgumentNullException.ThrowIfNull(catalogs);

		OrderedDictionary<string, PlannedQuery> queries = new(StringComparer.Ordinal);
		Dictionary<string, IReadOnlyList<string>> rejected = new(StringComparer.Ordinal);

		foreach (DashboardWidget widget in definition.Widgets)
		{
			if (widget.Data is not { } data || !DefinitionValidator.IsKnownKind(widget.Kind) || widget.Kind == DashboardWidgetKinds.Text)
			{
				continue;
			}

			string? scope = data.Scope ?? pickedScope;

			if (catalogs(data.Source, scope) is not { Status: DataStatus.Ok } catalog)
			{
				rejected[widget.Id] = ["The data source is not available."];
				continue;
			}

			IReadOnlyList<string> problems = _validator.ValidateWidget(definition, widget, catalog);

			if (problems.Count > 0)
			{
				rejected[widget.Id] = problems;
				continue;
			}

			DatasetDescriptor dataset = catalog.Datasets.First(candidate => string.Equals(candidate.Id, data.Dataset, StringComparison.Ordinal));
			TimeSpan requested = TimeSpan.FromSeconds(definition.RefreshSeconds);
			TimeSpan interval = requested > dataset.MinimumRefreshInterval ? requested : dataset.MinimumRefreshInterval;
			DataQuery query = Query(definition, data, dataset, scope, now, interval);
			string key = Key(data.Source, query);

			queries[key] = queries.TryGetValue(key, out PlannedQuery? planned)
				? planned with { WidgetIds = [.. planned.WidgetIds, widget.Id] }
				: new PlannedQuery(key, data.Source, query, interval, [widget.Id]);
		}

		return new QueryPlan([.. queries.Values], rejected);
	}

	// Rounding the end down to the interval lets refreshes within one interval share a key.
	private static DataQuery Query(DashboardDefinition definition, DashboardWidgetData data, DatasetDescriptor dataset, string? scope, DateTimeOffset now, TimeSpan interval)
	{
		long step = Math.Max(interval.Ticks, TimeSpan.TicksPerSecond);
		DateTimeOffset end = new(now.UtcTicks - (now.UtcTicks % step), TimeSpan.Zero);
		_ = DefinitionValidator.TryDuration(definition.TimeRange.Last, out TimeSpan range);
		int rows = dataset.Shape == DataShape.Table ? Math.Min(dataset.MaximumRows, MAXIMUM_TABLE_ROWS) : dataset.MaximumRows;

		return new DataQuery
		{
			Dataset = data.Dataset,
			Scope = scope,
			TimeRange = new DataTimeRange(end - range, end),
			Filters = [.. data.Filters.Select(Normalize).OrderBy(static filter => filter.Field, StringComparer.Ordinal).ThenBy(static filter => filter.Operator).ThenBy(static filter => string.Join('\u001f', filter.Values), StringComparer.Ordinal)],
			GroupBy = data.GroupBy ?? [],
			Measures = data.Measures ?? [],
			Sort = data.Sort is { } sort ? new DataSort(sort.Field, sort.Descending) : null,
			Limit = Math.Min(data.Limit ?? rows, rows),
			Bucket = data.Bucket is { } bucket && DefinitionValidator.TryDuration(bucket, out TimeSpan width) ? width : null,
		};
	}

	private static DataFilter Normalize(DashboardFilter filter)
	{
		_ = DefinitionValidator.TryOperator(filter.Operator, out DataFilterOperator comparison);

		return new DataFilter(filter.Field, comparison, [.. filter.Values.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)]);
	}

	// JSON, so that no value can pass for a separator.
	private static string Key(string source, DataQuery query)
	{
		ArrayBufferWriter<byte> buffer = new();

		using (Utf8JsonWriter writer = new(buffer))
		{
			writer.WriteStartArray();
			writer.WriteStringValue(source);
			writer.WriteStringValue(query.Dataset);
			writer.WriteStringValue(query.Scope);
			writer.WriteNumberValue(query.TimeRange!.From.UtcTicks);
			writer.WriteNumberValue(query.TimeRange.To.UtcTicks);

			foreach (DataFilter filter in query.Filters)
			{
				writer.WriteStartArray();
				writer.WriteStringValue(filter.Field);
				writer.WriteNumberValue((int)filter.Operator);

				foreach (string value in filter.Values)
				{
					writer.WriteStringValue(value);
				}

				writer.WriteEndArray();
			}

			foreach (IReadOnlyList<string> names in new[] { query.GroupBy, query.Measures })
			{
				writer.WriteStartArray();

				foreach (string name in names)
				{
					writer.WriteStringValue(name);
				}

				writer.WriteEndArray();
			}

			writer.WriteStringValue(query.Sort?.Field);
			writer.WriteBooleanValue(query.Sort?.Descending ?? false);
			writer.WriteNumberValue(query.Limit ?? 0);
			writer.WriteNumberValue(query.Bucket?.Ticks ?? 0);
			writer.WriteEndArray();
		}

		return Encoding.UTF8.GetString(buffer.WrittenSpan);
	}
}
