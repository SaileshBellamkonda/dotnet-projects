// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DataSources;

namespace GoldBull.Workflow.Ui.Dashboards;

/// <summary>What each query sends to the API and what it makes of the answer.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public type.")]
public sealed class WorkflowQueryTests
{
	private const string COUNTS = """{"countsByStatus":{"Completed":7,"Failed":2},"total":9}""";
	private const string RANGE = "createdTimeFrom=2026-03-09T12%3A00%3A00.0000000%2B00%3A00&createdTimeTo=2026-03-10T12%3A00%3A00.0000000%2B00%3A00";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	[Trait("Case", "TC-SOURCE-004")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Counts_SendTheFiltersAndTheCreatedRange()
	{
		using FakeApi api = new FakeApi().Answer("/v1/api/orders/workflows/counts", COUNTS);

		DataResult result = await api.CreateSource().QueryAsync(
			Queries.Of("instances.byStatus", Queries.Name("Order"), Queries.Status("Failed", "Completed"), Queries.Tag("team:pay")), Token).ConfigureAwait(true);

		Assert.Equal($"/v1/api/orders/workflows/counts?namePrefix=Order&runtimeStatus=Failed&runtimeStatus=Completed&tag=team%3Apay&{RANGE}", Assert.Single(api.Requests));
		Assert.Equal(["status", "count"], result.Columns.Select(static column => column.Name));
		Assert.Equal([("Failed", 2L), ("Completed", 7L)], result.Rows.Select(static row => (row.Values[0].GetText(), row.Values[1].GetInteger())));
		Assert.Equal(Queries.Now, result.AsOf);
	}

	[Fact]
	[Trait("Case", "TC-SOURCE-004")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CountsOfOpenStatusesOnly_AreNotLimitedToTheRange()
	{
		using FakeApi api = new FakeApi().Answer("/v1/api/orders/workflows/counts", """{"countsByStatus":{"Running":3},"total":3}""");

		DataResult result = await api.CreateSource().QueryAsync(Queries.Of("instances.byStatus", Queries.Status("Running", "Suspended")), Token).ConfigureAwait(true);

		Assert.Equal("/v1/api/orders/workflows/counts?runtimeStatus=Running&runtimeStatus=Suspended", Assert.Single(api.Requests));
		Assert.Equal([("Running", 3L), ("Suspended", 0L)], result.Rows.Select(static row => (row.Values[0].GetText(), row.Values[1].GetInteger())));
	}

	[Fact]
	[Trait("Case", "TC-SOURCE-004")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CountsWithoutARange_GetOne()
	{
		using FakeApi api = new FakeApi().Answer("/v1/api/orders/workflows/counts", COUNTS);

		_ = await api.CreateSource().QueryAsync(Queries.Of("instances.byStatus") with { TimeRange = null }, Token).ConfigureAwait(true);

		Assert.Contains(RANGE, Assert.Single(api.Requests), StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-SOURCE-004")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheTrend_SendsTheRangeAndABucket_AndReturnsTheChosenMeasures()
	{
		using FakeApi api = new FakeApi().Answer(
			"/v1/api/orders/workflows/counts/trend",
			"""{"buckets":[{"start":"2026-03-09T12:00:00+00:00","created":4,"completedByStatus":{"Completed":3,"Failed":1}}]}""");

		DataResult result = await api.CreateSource().QueryAsync(
			Queries.Of("instances.trend", Queries.Tag("team:pay")) with { Bucket = TimeSpan.FromHours(1), Measures = ["created", "failed"] }, Token).ConfigureAwait(true);

		Assert.Equal(
			"/v1/api/orders/workflows/counts/trend?from=2026-03-09T12%3A00%3A00.0000000%2B00%3A00&to=2026-03-10T12%3A00%3A00.0000000%2B00%3A00&bucket=01%3A00%3A00&tag=team%3Apay",
			Assert.Single(api.Requests));
		Assert.Equal(["time", "created", "failed"], result.Columns.Select(static column => column.Name));
		DataRow row = Assert.Single(result.Rows);
		Assert.Equal((Queries.Now.AddDays(-1), 4L, 1L), (row.Values[0].GetInstant(), row.Values[1].GetInteger(), row.Values[2].GetInteger()));
	}

	[Theory]
	[Trait("Case", "TC-SOURCE-004")]
	[InlineData(1, null, "00%3A24%3A00")]
	[InlineData(30, 1, "01%3A26%3A24")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheTrendBucket_IsChosenSoThatTheRangeFitsTheLimit(int days, int? seconds, string expected)
	{
		using FakeApi api = new FakeApi().Answer("/v1/api/orders/workflows/counts/trend", """{"buckets":[]}""");
		DataQuery query = Queries.Of("instances.trend") with
		{
			TimeRange = new(Queries.Now.AddDays(-days), Queries.Now),
			Bucket = seconds is null ? null : TimeSpan.FromSeconds(seconds.Value),
		};

		_ = await api.CreateSource().QueryAsync(query, Token).ConfigureAwait(true);

		Assert.Contains("bucket=" + expected, Assert.Single(api.Requests), StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-SOURCE-008")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheList_AsksForNoMoreThanTheLimit_AndSaysWhenThereIsMore()
	{
		using FakeApi api = new FakeApi().Answer("/v1/api/orders/workflows", Queries.Page(Queries.Instance, "next"));

		DataResult result = await api.CreateSource().QueryAsync(
			Queries.Of("instances.list", Queries.Status("Completed")) with { Limit = 500, Sort = new("created", Descending: false) }, Token).ConfigureAwait(true);

		Assert.Equal($"/v1/api/orders/workflows?runtimeStatus=Completed&{RANGE.Replace("createdTimeTo", "createdTimeTo", StringComparison.Ordinal)}&pageSize=50&sort=createdAsc", Assert.Single(api.Requests));
		Assert.True(result.IsTruncated);
		DataRow row = Assert.Single(result.Rows);
		Assert.Equal("o-1", row.Values[0].GetText());
		Assert.Equal(TimeSpan.FromMinutes(5), row.Values[result.Columns.Select(static column => column.Name).ToList().IndexOf("duration")].GetDuration());
	}

	[Fact]
	[Trait("Case", "TC-SOURCE-006")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NoPayloadOfAnInstance_ReachesTheResult()
	{
		using FakeApi api = new FakeApi().Answer("/v1/api/orders/workflows", Queries.Page(Queries.Instance));

		DataResult result = await api.CreateSource().QueryAsync(Queries.Of("instances.list"), Token).ConfigureAwait(true);

		Assert.False(result.IsTruncated);
		Assert.DoesNotContain(
			Assert.Single(result.Rows).Values,
			static value => value.Type == DataValueType.Text && value.GetText().Contains("SECRET", StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-SOURCE-004")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RecentRuns_AreAskedForOneNamedWorkflow()
	{
		using FakeApi api = new FakeApi().Answer(
			"/v1/api/orders/runs",
			"""{"name":"Order","runs":[{"instanceId":"o-1","executionId":"e-1","version":"2","status":"Running","createdTime":"2026-03-10T10:00:00+00:00","steps":[]}]}""");

		DataResult result = await api.CreateSource().QueryAsync(
			Queries.Of("runs.recent", Queries.Name("Order", DataFilterOperator.Equals)) with { Limit = 10 }, Token).ConfigureAwait(true);

		Assert.Equal("/v1/api/orders/runs?name=Order&limit=10", Assert.Single(api.Requests));
		DataRow row = Assert.Single(result.Rows);
		Assert.Equal(DataValueType.Empty, row.Values[^1].Type);
	}

	[Fact]
	[Trait("Case", "TC-SOURCE-004")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Workers_AreListedWithTheirState()
	{
		using FakeApi api = new FakeApi().Answer(
			"/v1/api/orders/workers",
			"""[{"workerId":"w-1","heartbeatInterval":"00:00:10","registeredAt":"2026-03-10T09:00:00+00:00","lastHeartbeatAt":"2026-03-10T11:59:00+00:00","isStale":false,"definitions":[]}]""");

		DataResult result = await api.CreateSource().QueryAsync(Queries.Of("workers"), Token).ConfigureAwait(true);

		Assert.Equal("/v1/api/orders/workers", Assert.Single(api.Requests));
		Assert.Equal("w-1", Assert.Single(result.Rows).Values[0].GetText());
	}

	public static TheoryData<string, DataQuery, DataStatus> Undeclared { get; } = new()
	{
		{ "dataset", Queries.Of("approvals"), DataStatus.NotFound },
		{ "filter field", Queries.Of("workers", Queries.Tag("a:b")), DataStatus.Failed },
		{ "operator", Queries.Of("instances.byStatus", Queries.Name("Order", DataFilterOperator.Equals)), DataStatus.Failed },
		{ "value", Queries.Of("instances.byStatus", Queries.Status("Lost")), DataStatus.Failed },
		{ "two names", Queries.Of("instances.byStatus", Queries.Name("a"), Queries.Name("b")), DataStatus.Failed },
		{ "no name", Queries.Of("runs.recent"), DataStatus.Failed },
		{ "hub", Queries.Of("workers") with { Scope = ".." }, DataStatus.NotFound },
		{ "hub with a path", Queries.Of("workers") with { Scope = "a/b" }, DataStatus.NotFound },
	};

	[Theory]
	[MemberData(nameof(Undeclared))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WhatTheSourceDoesNotDeclare_IsNotSent(string what, DataQuery query, DataStatus expected)
	{
		using FakeApi api = new();

		DataResult result = await api.CreateSource().QueryAsync(query, Token).ConfigureAwait(true);

		Assert.True(result.Status == expected, $"{what}: {result.Status}");
		Assert.Empty(api.Requests);
	}
}
