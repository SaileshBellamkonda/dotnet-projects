// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DataSources;

namespace GoldBull.Workflow.Ui.Dashboards;

/// <summary>The queries and answers the tests use.</summary>
internal static class Queries
{
	public static DateTimeOffset Now { get; } = new(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);

	public static DataQuery Of(string dataset, params DataFilter[] filters) => new()
	{
		Dataset = dataset,
		Scope = "orders",
		TimeRange = new(Now.AddDays(-1), Now),
		Filters = filters,
	};

	public static DataFilter Name(string value, DataFilterOperator comparison = DataFilterOperator.StartsWith) => new("name", comparison, [value]);

	public static DataFilter Status(params string[] values) => new("status", DataFilterOperator.In, values);

	public static DataFilter Tag(string value) => new("tag", DataFilterOperator.Equals, [value]);

	public const string Instance = """
		{"instanceId":"o-1","executionId":"e-1","name":"Order","version":"2","status":"Completed","customStatus":"SECRET",
		 "input":"SECRET","output":"SECRET","failureDetails":{"errorType":"SECRET","errorMessage":"SECRET","isNonRetriable":false,"category":"SECRET"},"tags":{"team":"SECRET"},
		 "createdTime":"2026-03-10T10:00:00+00:00","lastUpdatedTime":"2026-03-10T10:05:00+00:00","completedTime":"2026-03-10T10:05:00+00:00"}
		""";

	public static string Page(string instances, string? token = null)
		=> $$"""{"instances":[{{instances}}],"continuationToken":{{(token is null ? "null" : $"\"{token}\"")}}}""";
}
