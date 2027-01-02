// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Ui.DashboardHost.Client;

/// <summary>Invented orders of the last three days, as one example of a data source that needs no other product.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "The host registers it too, for the server render mode.")]
public sealed class SampleDataSource : IDataSource
{
	private const string SOURCE_ID = "sample";
	private const int ORDERS = 180;
	private const int MAXIMUM_ROWS = 200;

	private static readonly string[] _statuses = ["Completed", "Completed", "Running", "Completed", "Failed", "Completed", "Pending"];
	private static readonly string[] _customers = ["Contoso", "Fabrikam", "Northwind Traders", "Tailspin Toys", "A customer with a very long name that has to wrap somewhere", "<b>Markup</b> & Sons"];

	private static readonly DataField _status = new() { Name = "status", Title = "Status", Type = DataValueType.Text, Role = DataFieldRole.Dimension };
	private static readonly DataField _count = new() { Name = "count", Title = "Orders", Type = DataValueType.Integer, Role = DataFieldRole.Measure };
	private static readonly DataField _hour = new() { Name = "hour", Title = "Hour", Type = DataValueType.Instant, Role = DataFieldRole.Time };

	private static readonly DataField[] _orderFields =
	[
		new() { Name = "id", Title = "Order", Type = DataValueType.Text, Role = DataFieldRole.Dimension },
		new() { Name = "customer", Title = "Customer", Type = DataValueType.Text, Role = DataFieldRole.Dimension },
		_status,
		new() { Name = "amount", Title = "Amount", Type = DataValueType.Number, Role = DataFieldRole.Measure },
		new() { Name = "placed", Title = "Placed", Type = DataValueType.Instant, Role = DataFieldRole.Time },
	];

	private readonly TimeProvider _time;

	/// <summary>Initializes the source.</summary>
	/// <param name="time">The clock the orders are placed against; the system clock when <see langword="null"/>.</param>
	public SampleDataSource(TimeProvider? time = null) => _time = time ?? TimeProvider.System;

	/// <inheritdoc/>
	public string Id => SOURCE_ID;

	/// <inheritdoc/>
	public string DisplayName => "Sample orders";

	/// <inheritdoc/>
	public ValueTask<IReadOnlyList<DataScope>> ListScopesAsync(CancellationToken cancellationToken = default)
		=> ValueTask.FromResult<IReadOnlyList<DataScope>>([]);

	/// <inheritdoc/>
	public ValueTask<DataCatalog> GetCatalogAsync(string? scope, CancellationToken cancellationToken = default)
		=> ValueTask.FromResult(new DataCatalog
		{
			Datasets =
			[
				Dataset("total", "Number of orders", DataShape.Scalar, [_count]),
				Dataset("by-status", "Orders by status", DataShape.Categories, [_status, _count]),
				Dataset("per-hour", "Orders per hour", DataShape.Series, [_hour, _status, _count]),
				Dataset("orders", "Orders", DataShape.Table, _orderFields),
			],
			Templates = [new DataTemplate("order-overview", "Order overview", Overview())],
		});

	/// <inheritdoc/>
	public ValueTask<DataResult> QueryAsync(DataQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);

		DateTimeOffset now = _time.GetUtcNow();
		List<Order> orders = [.. Orders(now).Where(order => Matches(order, query))];
		int limit = Math.Clamp(query.Limit ?? MAXIMUM_ROWS, 1, MAXIMUM_ROWS);

		(IReadOnlyList<DataField> Columns, IEnumerable<DataRow> Rows)? answer = query.Dataset switch
		{
			"total" => ([_count], [new DataRow([DataValue.FromInteger(orders.Count)])]),
			"by-status" => ([_status, _count], orders
				.GroupBy(static order => order.Status, StringComparer.Ordinal)
				.OrderBy(static group => group.Key, StringComparer.Ordinal)
				.Select(static group => new DataRow([DataValue.FromText(group.Key), DataValue.FromInteger(group.Count())]))),
			"per-hour" => ([_hour, _status, _count], PerHour(orders)),
			"orders" => (_orderFields, orders.OrderByDescending(static order => order.Placed).Select(Row)),
			_ => null,
		};

		if (answer is not { } found)
		{
			return ValueTask.FromResult(DataResult.Failure(DataStatus.NotFound, now));
		}

		List<DataRow> rows = [.. found.Rows];

		// A series is a whole or nothing: cutting it off would draw a wrong line.
		bool truncated = query.Dataset == "orders" && rows.Count > limit;

		return ValueTask.FromResult(DataResult.Success(found.Columns, truncated ? rows[..limit] : rows, now, truncated));
	}

	// Every hour of every status that occurs, so that an hour without orders reads as zero and not as unknown.
	private static IEnumerable<DataRow> PerHour(List<Order> orders)
	{
		if (orders.Count == 0)
		{
			yield break;
		}

		Dictionary<(DateTimeOffset, string), int> counts = orders.GroupBy(static order => (HourOf(order.Placed), order.Status))
			.ToDictionary(static group => group.Key, static group => group.Count());
		string[] statuses = [.. orders.Select(static order => order.Status).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
		DateTimeOffset last = HourOf(orders.Max(static order => order.Placed));

		for (DateTimeOffset hour = HourOf(orders.Min(static order => order.Placed)); hour <= last; hour = hour.AddHours(1))
		{
			foreach (string status in statuses)
			{
				yield return new DataRow([DataValue.FromInstant(hour), DataValue.FromText(status), DataValue.FromInteger(counts.GetValueOrDefault((hour, status)))]);
			}
		}
	}

	private static DatasetDescriptor Dataset(string id, string title, DataShape shape, IReadOnlyList<DataField> fields) => new()
	{
		Id = id,
		Title = title,
		Shape = shape,
		Fields = fields,
		Filters = [new() { Field = _status.Name, Title = _status.Title, Operators = [DataFilterOperator.Equals, DataFilterOperator.In], AllowedValues = [.. _statuses.Distinct(StringComparer.Ordinal)] }],
		MaximumRows = MAXIMUM_ROWS,
		MinimumRefreshInterval = TimeSpan.FromSeconds(30),
	};

	private static IEnumerable<Order> Orders(DateTimeOffset now)
		=> Enumerable.Range(0, ORDERS).Select(index => new Order(
			string.Create(CultureInfo.InvariantCulture, $"SO-{1000 + index}"),
			_customers[index % _customers.Length],
			_statuses[index * 5 % _statuses.Length],
			20 + (index * 37 % 480) + 0.5,
			now.AddMinutes(-((index * 23) + 1))));

	private static bool Matches(Order order, DataQuery query)
		=> (query.TimeRange is not { } range || (order.Placed >= range.From && order.Placed <= range.To))
			&& query.Filters.All(filter => filter.Field != _status.Name || filter.Values.Contains(order.Status, StringComparer.Ordinal));

	private static DateTimeOffset HourOf(DateTimeOffset instant) => new(instant.Year, instant.Month, instant.Day, instant.Hour, 0, 0, instant.Offset);

	private static DataRow Row(Order order) => new(
	[
		DataValue.FromText(order.Id),
		DataValue.FromText(order.Customer),
		DataValue.FromText(order.Status),
		DataValue.FromNumber(order.Amount),
		DataValue.FromInstant(order.Placed),
	]);

	private static string Overview() => DashboardDefinitionJson.Serialize(new DashboardDefinition
	{
		SchemaVersion = DashboardDefinition.CURRENT_SCHEMA_VERSION,
		Title = "Order overview",
		Description = "Invented orders of the last three days.",
		TimeRange = new() { Last = "P3D" },
		RefreshSeconds = 60,
		Widgets =
		[
			Widget("total", DashboardWidgetKinds.STAT, "Orders", "total", 3),
			Widget("status", DashboardWidgetKinds.BAR, "By status", "by-status", 9),
			Widget("trend", DashboardWidgetKinds.TIME_SERIES, "Orders per hour", "per-hour", 12),
			Widget("list", DashboardWidgetKinds.TABLE, "Latest orders", "orders", 12),
		],
	});

	private static DashboardWidget Widget(string id, string kind, string title, string dataset, int width)
		=> new() { Id = id, Kind = kind, Title = title, Width = width, Data = new() { Source = SOURCE_ID, Dataset = dataset } };

	private sealed record Order(string Id, string Customer, string Status, double Amount, DateTimeOffset Placed);
}
