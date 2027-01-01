// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Dashboards.Ui.Tests;

internal static class Fixtures
{
	public static readonly DateTimeOffset Now = new(2026, 7, 1, 12, 0, 10, TimeSpan.Zero);

	public static DataField Dimension(string name) => new() { Name = name, Title = name, Type = DataValueType.Text, Role = DataFieldRole.Dimension };

	public static DataField Measure(string name) => new() { Name = name, Title = name, Type = DataValueType.Integer, Role = DataFieldRole.Measure };

	public static DataField Time(string name) => new() { Name = name, Title = name, Type = DataValueType.Instant, Role = DataFieldRole.Time };

	public static DataValue Text(string value) => DataValue.FromText(value);

	public static DataValue Count(long value) => DataValue.FromInteger(value);

	public static DataValue At(int hour) => DataValue.FromInstant(new DateTimeOffset(2026, 7, 1, hour, 0, 0, TimeSpan.Zero));

	public static DataResult Result(IReadOnlyList<DataField> columns, params IReadOnlyList<DataValue>[] rows)
		=> DataResult.Success(columns, [.. rows.Select(static row => new DataRow(row))], Now);

	public static DataResult ByStatus(params (string Status, long Count)[] rows)
		=> Result([Dimension("status"), Measure("count")], [.. rows.Select(static row => (IReadOnlyList<DataValue>)[Text(row.Status), Count(row.Count)])]);

	public static DashboardWidget Widget(string id, string kind, string dataset = "byStatus", int width = 12) => new()
	{
		Id = id,
		Kind = kind,
		Title = "Title " + id,
		Width = width,
		Data = new DashboardWidgetData { Source = "demo", Dataset = dataset },
	};

	public static DashboardWidget Text(string id, string title, string text) => new()
	{
		Id = id,
		Kind = DashboardWidgetKinds.TEXT,
		Title = title,
		Options = new Dictionary<string, JsonElement>(StringComparer.Ordinal) { ["text"] = JsonSerializer.SerializeToElement(text) },
	};

	public static DashboardDefinition Definition(params DashboardWidget[] widgets)
		=> new() { SchemaVersion = DashboardDefinition.CURRENT_SCHEMA_VERSION, Title = "Operations", Widgets = widgets };

	public static DashboardSummary Summary(Guid id, string name, bool isOwner = true, bool isFavorite = false)
		=> new(id, name, "About " + name, 1, isOwner, isOwner ? DashboardPermission.Edit : DashboardPermission.View, isFavorite, false, Now, "someone");
}
