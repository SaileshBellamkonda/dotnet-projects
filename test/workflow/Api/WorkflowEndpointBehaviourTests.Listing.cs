// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using EntityCleanupApplyResponse = GoldBull.Workflow.Api.Contracts.EntityCleanupApplyResponse;

using Microsoft.AspNetCore.Mvc.Testing;

namespace GoldBull.Workflow.Api;

public sealed partial class WorkflowEndpointBehaviourTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListWorkflows_ClampsAnAbusivePageSize()
	{
		// An unbounded page size lets one request ask the store for every row it holds.
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri("/v1/api/default/workflows?pageSize=2147483647", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.NotNull(store.LastQuery);
		Assert.Equal(1000, store.LastQuery.PageSize);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListWorkflows_NoPageSize_UsesTheDefaultRatherThanZero()
	{
		// The vacuity guard for the clamp above: a handler that sent 0 or int.MaxValue unchanged would also satisfy
		// "not the caller's value".
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		_ = await client.GetAsync(new Uri("/v1/api/default/workflows", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(100, store.LastQuery!.PageSize);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListWorkflows_RepeatedTagParameters_BuildTheFilterDictionary()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri("/v1/api/default/workflows?tag=env:prod&tag=team:payments", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(
			new Dictionary<string, string>(StringComparer.Ordinal) { ["env"] = "prod", ["team"] = "payments" },
			store.LastQuery!.Tags);
	}

	[Theory]
	[InlineData("envprod")]
	[InlineData(":prod")]
	[InlineData("env:")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListWorkflows_AMalformedTagParameter_Is400(string malformedTag)
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri($"/v1/api/default/workflows?tag={Uri.EscapeDataString(malformedTag)}", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastQuery);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CountWorkflows_AMalformedTagParameter_Is400()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri("/v1/api/default/workflows/counts?tag=envprod", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastCountQuery);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CountWorkflows_ATagParameter_ForwardsTheFilter()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri("/v1/api/default/workflows/counts?tag=env:prod", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(new Dictionary<string, string>(StringComparer.Ordinal) { ["env"] = "prod" }, store.LastCountQuery!.Tags);
	}

	[Theory]
	[InlineData("", true)]
	[InlineData("&includeEntities=false", true)]
	[InlineData("&includeEntities=true", false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListWorkflows_LeavesEntitiesOutUnlessAskedFor_FromThePageAndItsTotal(string parameter, bool excluded)
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri($"/v1/api/default/workflows?includeTotal=true{parameter}", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(excluded, store.LastQuery!.ExcludeEntities);
		Assert.Equal(excluded, store.LastCountQuery!.ExcludeEntities);
	}

	[Theory]
	[InlineData("", true)]
	[InlineData("?includeEntities=false", true)]
	[InlineData("?includeEntities=true", false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CountWorkflows_LeavesEntitiesOutUnlessAskedFor(string queryString, bool excluded)
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri($"/v1/api/default/workflows/counts{queryString}", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(excluded, store.LastCountQuery!.ExcludeEntities);
	}

	[Theory]
	[InlineData("", false)]
	[InlineData("&includeHidden=false", false)]
	[InlineData("&includeHidden=true", true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListWorkflows_LeavesHiddenInstancesOutUnlessAskedFor_FromThePageAndItsTotal(string parameter, bool included)
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri($"/v1/api/default/workflows?includeTotal=true{parameter}", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(included, store.LastQuery!.IncludeHidden);
		Assert.Equal(included, store.LastCountQuery!.IncludeHidden);
	}

	[Theory]
	[InlineData("", false)]
	[InlineData("?includeHidden=false", false)]
	[InlineData("?includeHidden=true", true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CountWorkflows_LeavesHiddenInstancesOutUnlessAskedFor(string queryString, bool included)
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri($"/v1/api/default/workflows/counts{queryString}", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(included, store.LastCountQuery!.IncludeHidden);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListWorkflows_ReportsWhetherEachRowIsHidden()
	{
		FakeWorkflowStore store = new()
		{
			QueryResult = new WorkflowQueryResult { Instances = [SampleSnapshot() with { IsHidden = true }, SampleSnapshot()] },
		};
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		string json = await client
			.GetStringAsync(new Uri("/v1/api/default/workflows?includeHidden=true", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		using JsonDocument document = JsonDocument.Parse(json);
		Assert.Equal([true, false], document.RootElement.GetProperty("instances").EnumerateArray().Select(static row => row.GetProperty("isHidden").GetBoolean()));
	}

	[Theory]
	[InlineData("workflows")]
	[InlineData("workflows/counts")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListAndCounts_ForwardBothCompletedTimeBounds(string route)
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(
				new Uri($"/v1/api/default/{route}?completedTimeFrom=2026-01-02T03:04:05Z&completedTimeTo=2026-01-03T03:04:05Z", UriKind.Relative),
				TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		WorkflowQuery asked = (route == "workflows" ? store.LastQuery : store.LastCountQuery)!;
		Assert.Equal(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), asked.CompletedTimeFrom!.Value.ToUniversalTime());
		Assert.Equal(new DateTime(2026, 1, 3, 3, 4, 5, DateTimeKind.Utc), asked.CompletedTimeTo!.Value.ToUniversalTime());
	}

	[Theory]
	[InlineData("", false)]
	[InlineData("?sort=createdAsc", false)]
	[InlineData("?sort=createdDesc", true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListWorkflows_Sort_ForwardsTheDirection_AndDefaultsToOldestFirst(string queryString, bool descending)
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri($"/v1/api/default/workflows{queryString}", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(descending, store.LastQuery!.SortDescending);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListWorkflows_AnUnknownSort_Is400_AndNeverReachesTheStore()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri("/v1/api/default/workflows?sort=newest", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastQuery);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListWorkflows_ATokenFromTheOtherSortOrder_Is400()
	{
		FakeWorkflowStore store = new() { QueryException = new ContinuationTokenMismatchException("The token belongs to the other order.") };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri("/v1/api/default/workflows?continuationToken=t", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListWorkflows_ReportsTheScheduledStartAndTheParentLinkage()
	{
		WorkflowSnapshot child = SampleSnapshot() with
		{
			ScheduledStartTime = new DateTime(2026, 1, 2, 4, 0, 0, DateTimeKind.Utc),
			Parent = new ParentWorkflowInfo
			{
				Instance = new WorkflowInstanceId { InstanceId = "parent-i", ExecutionId = "parent-e" },
				TaskScheduleId = 3,
			},
		};
		FakeWorkflowStore store = new() { QueryResult = new WorkflowQueryResult { Instances = [child] } };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		string json = await client
			.GetStringAsync(new Uri("/v1/api/default/workflows", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		using JsonDocument document = JsonDocument.Parse(json);
		JsonElement row = document.RootElement.GetProperty("instances")[0];
		Assert.Equal("parent-i", row.GetProperty("parentInstanceId").GetString());
		Assert.Equal("parent-e", row.GetProperty("parentExecutionId").GetString());
		Assert.Equal(new DateTime(2026, 1, 2, 4, 0, 0, DateTimeKind.Utc), row.GetProperty("scheduledStartTime").GetDateTime().ToUniversalTime());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CountWorkflows_PassesTheCallersFilterThrough()
	{
		// The count exists to accompany a query, so it has to honour the same predicates. A count built from a
		// different filter would show totals that contradict the table beneath them.
		FakeWorkflowStore store = new() { Counts = new Dictionary<WorkflowStatus, long> { [WorkflowStatus.Completed] = 2, [WorkflowStatus.Failed] = 1 } };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		JsonElement body = await client
			.GetFromJsonAsync<JsonElement>(new Uri("/v1/api/default/workflows/counts?namePrefix=orders", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal("orders", store.LastCountQuery!.NamePrefix);
		Assert.Equal(3, body.GetProperty("total").GetInt64());
		Assert.Equal(2, body.GetProperty("countsByStatus").GetProperty("Completed").GetInt64());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListWorkflows_IncludeTotal_EmitsTheHeaderForTheSameFilter()
	{
		// The header describes the caller's own filter, which is what makes it a scalar and therefore header-shaped.
		// It must be built from the SAME query object as the page, or it would describe a different result set.
		FakeWorkflowStore store = new() { Counts = new Dictionary<WorkflowStatus, long> { [WorkflowStatus.Completed] = 7 } };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri("/v1/api/default/workflows?namePrefix=orders&includeTotal=true", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal("7", Assert.Single(response.Headers.GetValues("X-Total-Count")));
		Assert.Equal("orders", store.LastCountQuery!.NamePrefix);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListWorkflows_WithoutIncludeTotal_DoesNotPayForTheCount()
	{
		// Opt-in on purpose. The query is keyset paginated precisely to avoid an aggregate per page; emitting the
		// header unconditionally would make every page walk pay for a number most callers never read.
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri("/v1/api/default/workflows", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.False(response.Headers.Contains("X-Total-Count"));
		Assert.Null(store.LastCountQuery);
	}
}
