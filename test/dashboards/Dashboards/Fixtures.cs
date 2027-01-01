// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>The data catalog and definitions the engine tests work with.</summary>
internal static class Fixtures
{
	public static readonly DateTimeOffset Now = new(2026, 1, 2, 3, 4, 35, TimeSpan.Zero);

	private static readonly DataField _status = new() { Name = "status", Title = "Status", Type = DataValueType.Text, Role = DataFieldRole.Dimension };

	public static DataCatalog Catalog { get; } = new()
	{
		Datasets =
		[
			new()
			{
				Id = "list",
				Title = "Instances",
				Shape = DataShape.Table,
				Fields = [_status],
				Filters =
				[
					new() { Field = "status", Title = "Status", Operators = [DataFilterOperator.Equals, DataFilterOperator.In], AllowedValues = ["Failed", "Running"] },
					new() { Field = "name", Title = "Name", Operators = [DataFilterOperator.StartsWith] },
				],
				GroupBy = ["status"],
				Measures = ["count"],
				MaximumRows = 100,
				MaximumTimeRange = TimeSpan.FromDays(30),
				MinimumRefreshInterval = TimeSpan.FromSeconds(60),
			},
			new()
			{
				Id = "runs",
				Title = "Runs",
				Shape = DataShape.Categories,
				Fields = [_status],
				Filters = [new() { Field = "name", Title = "Name", Operators = [DataFilterOperator.Equals], IsRequired = true }],
				MaximumRows = 20,
				MinimumRefreshInterval = TimeSpan.FromSeconds(30),
			},
		],
	};

	public static DataCatalog? CatalogFor(string source, string? scope) => source == "workflow" ? Catalog : null;

	public static DashboardDefinition Definition(params DashboardWidget[] widgets)
		=> new() { SchemaVersion = 1, Title = "Orders", RefreshSeconds = 60, Widgets = widgets };

	public static DashboardWidget Widget(string id = "w1", string dataset = "list", params DashboardFilter[] filters)
		=> new() { Id = id, Kind = DashboardWidgetKinds.TABLE, Data = new() { Source = "workflow", Dataset = dataset, Filters = filters } };

	public static DashboardFilter Filter(string field, string comparison, params string[] values)
		=> new() { Field = field, Operator = comparison, Values = values };
}
