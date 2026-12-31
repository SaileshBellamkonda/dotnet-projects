// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards.Ui.Tests;

internal sealed class FakeDataSource : IDataSource
{
	private readonly Lock _gate = new();
	private readonly List<DataQuery> _queries = [];

	public string Id => "demo";

	public string DisplayName => "Demo";

	public List<DataScope> Scopes { get; } = [];

	public List<DataTemplate> Templates { get; } = [];

	public TimeSpan Floor { get; set; } = TimeSpan.FromSeconds(30);

	public DataStatus CatalogStatus { get; set; } = DataStatus.Ok;

	public Func<DataQuery, DataResult> Handler { get; set; } = static _ => Fixtures.ByStatus(("Running", 2), ("Failed", 1));

	public IReadOnlyList<DataQuery> Queries
	{
		get
		{
			lock (_gate)
			{
				return [.. _queries];
			}
		}
	}

	public ValueTask<IReadOnlyList<DataScope>> ListScopesAsync(CancellationToken cancellationToken = default) => new(Scopes);

	public ValueTask<DataCatalog> GetCatalogAsync(string? scope, CancellationToken cancellationToken = default) => new(new DataCatalog
	{
		Status = CatalogStatus,
		Templates = Templates,
		Datasets =
		[
			Dataset("byStatus", DataShape.Categories, Fixtures.Dimension("status"), Fixtures.Measure("count")) with
			{
				Filters = [new DataFilterDescriptor { Field = "status", Title = "Status", Operators = [DataFilterOperator.Equals], AllowedValues = ["Running", "Failed"] }],
			},
			Dataset("trend", DataShape.Series, Fixtures.Time("time"), Fixtures.Measure("created"), Fixtures.Measure("failed")),
			Dataset("list", DataShape.Table, Fixtures.Dimension("name"), Fixtures.Time("started")) with
			{
				Filters = [new DataFilterDescriptor { Field = "name", Title = "Name", Operators = [DataFilterOperator.Equals, DataFilterOperator.StartsWith] }],
			},
		],
	});

	public ValueTask<DataResult> QueryAsync(DataQuery query, CancellationToken cancellationToken = default)
	{
		lock (_gate)
		{
			_queries.Add(query);
		}

		return new(Handler(query));
	}

	private DatasetDescriptor Dataset(string id, DataShape shape, params DataField[] fields)
		=> new() { Id = id, Title = id, Shape = shape, Fields = fields, MaximumRows = 100, MinimumRefreshInterval = Floor };
}
