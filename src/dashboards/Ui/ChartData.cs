// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DataSources;

namespace GoldBull.Dashboards.Ui;

// One value per category of the axis; null where the answer has none.
internal sealed record ChartSeries(string Name, IReadOnlyList<double?> Values);

// What a chart shows, whether drawn or listed as a table.
internal sealed record ChartData(string AxisTitle, bool IsStatusAxis, IReadOnlyList<DataValue> Categories, IReadOnlyList<ChartSeries> Series)
{
	// A series per value of a second dimension, or else one per measure.
	public static ChartData From(string kind, DataResult result)
	{
		IReadOnlyList<DataField> columns = result.Columns;
		int[] indexes = [.. Enumerable.Range(0, columns.Count)];
		int axis = indexes.FirstOrDefault(index => kind == DashboardWidgetKinds.TIME_SERIES
			? columns[index].Type == DataValueType.Instant
			: columns[index].Role != DataFieldRole.Measure);
		int[] measures = [.. indexes.Where(index => index != axis && columns[index].Type is DataValueType.Integer or DataValueType.Number or DataValueType.Duration)];
		int split = indexes.Where(index => index != axis && columns[index].Role == DataFieldRole.Dimension).DefaultIfEmpty(-1).First();

		if (columns.Count == 0 || measures.Length == 0)
		{
			return new ChartData(string.Empty, false, [], []);
		}

		List<DataValue> categories = [.. result.Rows.Select(row => row.Values[axis]).Distinct()];

		if (columns[axis].Type == DataValueType.Instant)
		{
			categories = [.. categories.OrderBy(static value => value.Type == DataValueType.Instant ? value.GetInstant() : DateTimeOffset.MinValue)];
		}

		List<ChartSeries> series = split < 0
			? [.. measures.Select(measure => SeriesOf(columns[measure].Title, result.Rows, categories, axis, measure))]
			: [.. result.Rows.Select(row => CellText.Of(row.Values[split])).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
				.Select(name => SeriesOf(name, result.Rows.Where(row => string.Equals(CellText.Of(row.Values[split]), name, StringComparison.Ordinal)), categories, axis, measures[0]))];

		bool statusAxis = string.Equals(columns[axis].Name, "status", StringComparison.OrdinalIgnoreCase);

		return new ChartData(columns[axis].Title, statusAxis, categories, series);
	}

	private static ChartSeries SeriesOf(string name, IEnumerable<DataRow> rows, List<DataValue> categories, int axis, int measure)
	{
		double?[] values = new double?[categories.Count];

		foreach (DataRow row in rows)
		{
			DataValue value = row.Values[measure];

			if (value.Type != DataValueType.Empty)
			{
				int index = categories.IndexOf(row.Values[axis]);
				values[index] = (values[index] ?? 0) + Number(value);
			}
		}

		return new ChartSeries(name, values);
	}

	private static double Number(DataValue value) => value.Type switch
	{
		DataValueType.Integer => value.GetInteger(),
		DataValueType.Number => value.GetNumber(),
		_ => value.GetDuration().TotalSeconds,
	};
}
