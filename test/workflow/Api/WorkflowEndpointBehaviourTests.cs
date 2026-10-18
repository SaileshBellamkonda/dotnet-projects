// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using EntityCleanupApplyResponse = GoldBull.Workflow.Api.Contracts.EntityCleanupApplyResponse;

using Microsoft.AspNetCore.Mvc.Testing;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves what the endpoints actually do, against a store whose answers the test controls.
/// </summary>
/// <remarks>
/// The gates elsewhere prove an endpoint is mapped, named and protected. None of them prove it returns the right
/// thing.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowEndpointBehaviourTests
{
	private static readonly string[] _cleanupInstanceIds = ["@e@1", "@e@2"];
	private static readonly string[] _noInstanceIds = [];
	private static readonly string[] _blankInstanceIds = [" "];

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

	[Theory]
	[InlineData("")]
	[InlineData("?includeHidden=false")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetWorkflow_AHiddenInstance_IsReturnedByItsId(string queryString)
	{
		FakeWorkflowStore store = new() { Snapshot = SampleSnapshot() with { IsHidden = true } };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri($"/v1/api/default/workflows/i{queryString}", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		using JsonDocument document = JsonDocument.Parse(
			await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.True(document.RootElement.GetProperty("isHidden").GetBoolean());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetWorkflowHistory_UnknownExecution_Is404_NotAnEmptyList()
	{
		// An empty history means either "no such execution" or "nothing recorded yet". Answering 200-with-empty for
		// both makes a typo indistinguishable from a healthy young instance.
		FakeWorkflowStore store = new() { History = [], Snapshot = null };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri("/v1/api/default/workflows/nope/executions/nope/history", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetWorkflowHistory_RealExecutionWithNoEventsYet_Is200WithAnEmptyList()
	{
		// The other side of the same coin, and the reason the check had to be an existence question rather than a
		// count: this case must NOT 404.
		FakeWorkflowStore store = new() { History = [], Snapshot = SampleSnapshot() };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri("/v1/api/default/workflows/i/executions/e/history", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetWorkflowHistory_UnparseablePayload_StillReturnsTheEvent()
	{
		// The store treats payloads as opaque, so this endpoint cannot promise they are JSON. Dropping the event
		// would put a silent hole in a history whose whole value is being complete and ordered.
		FakeWorkflowStore store = new()
		{
			Snapshot = SampleSnapshot(),
			History =
			[
				new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = "not json at all" },
				new WorkflowHistoryEnvelope { SequenceNumber = 1, Payload = """{"eventType":"TimerFired","eventId":7}""" },
			],
		};

		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		JsonElement[]? events = await client
			.GetFromJsonAsync<JsonElement[]>(new Uri("/v1/api/default/workflows/i/executions/e/history", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.NotNull(events);
		Assert.Equal(2, events.Length);
		Assert.Equal(0, events[0].GetProperty("sequenceNumber").GetInt64());
		Assert.False(events[0].TryGetProperty("eventType", out _), "The unparseable event should carry no discriminator.");
		Assert.Equal("TimerFired", events[1].GetProperty("eventType").GetString());
	}

	[Theory]
	[InlineData("na%40me")]
	[InlineData("%20")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_InvalidName_Is400_NotAnUnhandled500(string encodedName)
	{
		// EntityInstanceId.Format throws on an embedded '@'. Unhandled, a bad request read as a server fault.
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri($"/v1/api/default/entities/{encodedName}/k", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_LeadingAtIsOptional_ButOnlyOne()
	{
		// "@foo" and "foo" address the same entity; "@@foo" is a DIFFERENT one whose name is "@foo" -- which Format
		// rejects. TrimStart would have aliased all three together.
		FakeWorkflowStore store = new() { Entity = new WorkflowEntityMetadata { InstanceId = "@counter@k", LastModifiedTime = DateTime.UtcNow } };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage plain = await client.GetAsync(new Uri("/v1/api/default/entities/counter/k", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, plain.StatusCode);
		Assert.Equal("@counter@k", store.LastEntityInstanceId);

		using HttpResponseMessage prefixed = await client.GetAsync(new Uri("/v1/api/default/entities/%40counter/k", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, prefixed.StatusCode);
		Assert.Equal("@counter@k", store.LastEntityInstanceId);

		using HttpResponseMessage doubled = await client.GetAsync(new Uri("/v1/api/default/entities/%40%40counter/k", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.BadRequest, doubled.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeSingleInstance_TargetsByInstanceId_NotByATimeWindow()
	{
		// A time window with no instance-id predicate could delete a DIFFERENT instance created at the same moment
		// while reporting success -- and an empty status list means "no status filter", so it would purge a running
		// one too. The filter must name the instance.
		FakeWorkflowStore store = new() { Snapshot = SampleSnapshot(), PurgeCount = 1 };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.DeleteAsync(new Uri("/v1/api/default/workflows/target-1", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.NotNull(store.LastPurgeFilter);
		Assert.Equal(["target-1"], store.LastPurgeFilter.InstanceIds);

		// An EMPTY status list would reach SQL as NULL, which the procedure reads as "no status filter" -- so it
		// would purge a RUNNING instance and destroy the history its next turn replays from. The set must be named.
		Assert.NotEmpty(store.LastPurgeFilter.RuntimeStatus);
		Assert.DoesNotContain(WorkflowStatus.Running, store.LastPurgeFilter.RuntimeStatus);
		Assert.DoesNotContain(WorkflowStatus.Pending, store.LastPurgeFilter.RuntimeStatus);
		Assert.DoesNotContain(WorkflowStatus.Suspended, store.LastPurgeFilter.RuntimeStatus);

		// Kind matters: Npgsql infers the wire type from it, and an Unspecified floor is cast using the session
		// time zone rather than treated as an explicit UTC instant.
		Assert.Equal(DateTimeKind.Utc, store.LastPurgeFilter.CreatedTimeFrom.Kind);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeSingleInstance_ThatMatchedNothing_Is404()
	{
		// For a single named instance, "deleted nothing" can only mean it was not there.
		FakeWorkflowStore store = new() { Snapshot = null, PurgeCount = 0 };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.DeleteAsync(new Uri("/v1/api/default/workflows/missing", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeSingleInstance_StillRunning_Is409_NotAMisleading404()
	{
		// Zero deleted has two meanings once the status filter is honoured: never existed, or spared because it is
		// alive. Reporting 404 for both would read as "already gone" for an instance that is very much running.
		FakeWorkflowStore store = new() { Snapshot = SampleSnapshot(), PurgeCount = 0 };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.DeleteAsync(new Uri("/v1/api/default/workflows/alive", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

		// The status must NOT be named. This endpoint requires the purge policy, not the read policy, so reporting
		// it would let a purge-only caller read instance state through DELETE.
		string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.DoesNotContain("Running", body, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeByFilter_EmptyStatusList_Is400_AndNeverReachesTheStore()
	{
		// An empty RuntimeStatus reaches SQL as NULL, which the procedure reads as "no status filter" -- so an
		// empty list here would purge RUNNING instances. The store must never even see the request.
		FakeWorkflowStore store = new() { PurgeCount = 999 };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.PostAsJsonAsync(
				new Uri("/v1/api/default/workflows/purge", UriKind.Relative),
				new { createdTimeFrom = DateTime.UnixEpoch, runtimeStatus = Array.Empty<string>() },
				TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastPurgeFilter);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeByFilter_EmptyInstanceIdList_Is400_AndNeverReachesTheStore()
	{
		// A caller that purges "the selected ids" with nothing selected asked for nothing, not for every match.
		FakeWorkflowStore store = new() { PurgeCount = 999 };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		string[] terminalStatuses = ["Completed"];
		using HttpResponseMessage response = await client
			.PostAsJsonAsync(
				new Uri("/v1/api/default/workflows/purge", UriKind.Relative),
				new { createdTimeFrom = DateTime.UnixEpoch, runtimeStatus = terminalStatuses, instanceIds = Array.Empty<string>() },
				TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastPurgeFilter);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeByFilter_NullStatusList_Is400()
	{
		FakeWorkflowStore store = new() { PurgeCount = 999 };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.PostAsJsonAsync(
				new Uri("/v1/api/default/workflows/purge", UriKind.Relative),
				new { createdTimeFrom = DateTime.UnixEpoch },
				TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastPurgeFilter);
	}

	[Theory]
	[InlineData("Running")]
	[InlineData("Pending")]
	[InlineData("Suspended")]
	[InlineData("ContinuedAsNew")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeByFilter_NonTerminalStatus_Is400(string status)
	{
		FakeWorkflowStore store = new() { PurgeCount = 999 };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.PostAsJsonAsync(
				new Uri("/v1/api/default/workflows/purge", UriKind.Relative),
				new { createdTimeFrom = DateTime.UnixEpoch, runtimeStatus = new[] { status } },
				TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastPurgeFilter);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeByFilter_TerminalStatusesOnly_ReachesTheStore()
	{
		FakeWorkflowStore store = new() { PurgeCount = 3 };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		string[] terminalStatuses = ["Completed", "Failed"];
		using HttpResponseMessage response = await client
			.PostAsJsonAsync(
				new Uri("/v1/api/default/workflows/purge", UriKind.Relative),
				new { createdTimeFrom = DateTime.UnixEpoch, runtimeStatus = terminalStatuses },
				TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.NotNull(store.LastPurgeFilter);
		Assert.Equal([WorkflowStatus.Completed, WorkflowStatus.Failed], store.LastPurgeFilter.RuntimeStatus);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeByFilter_NegativeLimit_Is400()
	{
		FakeWorkflowStore store = new() { PurgeCount = 999 };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		string[] terminalStatuses = ["Completed"];
		using HttpResponseMessage response = await client
			.PostAsJsonAsync(
				new Uri("/v1/api/default/workflows/purge", UriKind.Relative),
				new { createdTimeFrom = DateTime.UnixEpoch, runtimeStatus = terminalStatuses, limit = -1 },
				TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastPurgeFilter);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetWorkflow_MapsAwayTheLegacyPropertyNames()
	{
		// WorkflowSnapshot pins Status as "orchestrationStatus" and CustomStatus as plain "status", so the two read
		// as each other's. This asserts the API's own names reach the wire instead.
		FakeWorkflowStore store = new() { Snapshot = SampleSnapshot() };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		JsonElement body = await client
			.GetFromJsonAsync<JsonElement>(new Uri("/v1/api/default/workflows/i", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal("Running", body.GetProperty("status").GetString());
		Assert.Equal("custom", body.GetProperty("customStatus").GetString());
		Assert.Equal("i", body.GetProperty("instanceId").GetString());
		Assert.False(body.TryGetProperty("orchestrationStatus", out _), "The legacy name must not reach the wire.");
		Assert.False(body.TryGetProperty("orchestrationInstance", out _), "The legacy name must not reach the wire.");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_KeyContainingASlash_Is400NamingTheKey_AndReadsNothing()
	{
		// The route's key is a catch-all so that a slash reaches the handler and is refused with a reason, not lost as
		// a 404 that looks like "no such entity".
		FakeWorkflowStore store = new() { Entity = new WorkflowEntityMetadata { InstanceId = "@counter@a/b", LastModifiedTime = DateTime.UtcNow } };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri("/v1/api/default/entities/counter/a/b", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Contains("entityKey", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true), StringComparison.Ordinal);
		Assert.Null(store.LastEntityInstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_KeyOfLettersColonsAndAtSigns_IsAddressable()
	{
		FakeWorkflowStore store = new() { Entity = new WorkflowEntityMetadata { InstanceId = "@counter@tenant:4@2", LastModifiedTime = DateTime.UtcNow } };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri("/v1/api/default/entities/counter/tenant:4@2", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal("@counter@tenant:4@2", store.LastEntityInstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntityBacklog_ReachesItsOwnHandler_NotGetEntityMisreadingBacklogAsTheKey()
	{
		// The routing-precedence claim this route depends on: "/entities/{entityName}/backlog/{*entityKey}" and
		// "/entities/{entityName}/{*entityKey}" genuinely overlap in shape (both GET) — a request for
		// ".../counter/backlog/k" could just as easily be read as GetEntity with entityKey="backlog/k". Proven,
		// not assumed: this asserts the store's entity-read path (Entity/LastEntityInstanceId) was NOT exercised,
		// while the backlog path was.
		FakeWorkflowStore store = new()
		{
			Entity = new WorkflowEntityMetadata { InstanceId = "@counter@k", LastModifiedTime = DateTime.UtcNow },
			Backlog = [new EntityBacklogMessageEnvelope { MessageId = "m1", Payload = "{}", AvailableAt = DateTimeOffset.UtcNow, CreatedAt = DateTimeOffset.UtcNow }],
		};
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		JsonElement body = await client
			.GetFromJsonAsync<JsonElement>(new Uri("/v1/api/default/entities/counter/backlog/k", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(JsonValueKind.Array, body.ValueKind);
		Assert.Single(body.EnumerateArray());
		Assert.Equal("m1", body[0].GetProperty("messageId").GetString());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntityBacklog_UnknownEntity_Is404()
	{
		// A never-existed entity gets a 404, not an always-200-empty-array that cannot distinguish "nothing
		// pending" from "no such entity".
		FakeWorkflowStore store = new() { Entity = null };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri("/v1/api/default/entities/counter/backlog/missing", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntityBacklog_MessagesWithAnEventTypeDiscriminator_SurfaceIt()
	{
		FakeWorkflowStore store = new()
		{
			Entity = new WorkflowEntityMetadata { InstanceId = "@counter@k", LastModifiedTime = DateTime.UtcNow },
			Backlog =
			[
				new EntityBacklogMessageEnvelope
				{
					MessageId = "m1",
					Payload = """{"eventType":"EntityCallScheduled","name":"add"}""",
					AvailableAt = DateTimeOffset.UtcNow,
					CreatedAt = DateTimeOffset.UtcNow,
				},
			],
		};
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		JsonElement body = await client
			.GetFromJsonAsync<JsonElement>(new Uri("/v1/api/default/entities/counter/backlog/k", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal("EntityCallScheduled", body[0].GetProperty("eventType").GetString());
		Assert.Equal("add", body[0].GetProperty("raw").GetProperty("name").GetString());
	}

	[Theory]
	[InlineData("na%40me")]
	[InlineData("%20")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntityBacklog_InvalidName_Is400_NotAnUnhandled500(string encodedName)
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri($"/v1/api/default/entities/{encodedName}/backlog/k", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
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

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_NonPositiveLimit_Is400()
	{
		// A destructive call gets a validated Limit, not whatever a caller happens to send. The ids are named, so it is
		// the limit that is refused.
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/cleanup/apply", UriKind.Relative), new { instanceIds = _cleanupInstanceIds, limit = 0 }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastApplyEntityCleanupRequest);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_InstanceIds_ReachTheStore_AndTheFeatureIsReported()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/cleanup/apply", UriKind.Relative), new { instanceIds = _cleanupInstanceIds }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		using HttpResponseMessage entrypoint = await client.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		using JsonDocument document = JsonDocument.Parse(
			await entrypoint.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(["@e@1", "@e@2"], store.LastApplyEntityCleanupRequest!.InstanceIds);
		Assert.True(document.RootElement.GetProperty("features").GetProperty("entity.cleanupByIds").GetBoolean());
		Assert.Equal("entity.cleanupByIds", GoldBull.Workflow.Api.Client.WorkflowApiFeatureNames.ENTITY_CLEANUP_BY_ID);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Entrypoint_ReportsHiddenInstances_UnderTheNameTheClientLooksUp()
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(new FakeWorkflowStore());
		using HttpClient client = host.CreateClient();

		using JsonDocument document = JsonDocument.Parse(
			await client.GetStringAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true));

		Assert.True(document.RootElement.GetProperty("features").GetProperty("workflow.hidden").GetBoolean());
		Assert.Equal("workflow.hidden", GoldBull.Workflow.Api.Client.WorkflowApiFeatureNames.WORKFLOW_HIDDEN);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_AnEmptyInstanceId_Is400()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/cleanup/apply", UriKind.Relative), new { instanceIds = _blankInstanceIds }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastApplyEntityCleanupRequest);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_NoBody_Is400_AndDeletesNothing()
	{
		// An absent body used to mean "delete every empty entity, no idle window, no cap". It means nothing now: the ids a
		// caller reviewed are required, so one that sends nothing is refused rather than guessed for.
		FakeWorkflowStore store = new() { EmptyEntities = ["@e@1", "@e@2"] };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.PostAsync(new Uri("/v1/api/default/entities/cleanup/apply", UriKind.Relative), null, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
		Assert.Equal(0, store.ApplyEntityCleanupCalls);
		Assert.Equal(["@e@1", "@e@2"], store.EmptyEntities);
	}

	[Theory]
	[InlineData("{}")]
	[InlineData("""{"limit":5,"emptyEntityIdleWindow":"01:00:00"}""")]
	[InlineData("""{"instanceIds":null}""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_WithoutTheIdList_Is400_AndDeletesNothing(string body)
	{
		// The shapes that used to widen to "every entity that matches": no property at all, only the optional ones, and the
		// property named as null.
		FakeWorkflowStore store = new() { EmptyEntities = ["@e@1", "@e@2"] };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();
		using StringContent content = new(body, Encoding.UTF8, "application/json");

		using HttpResponseMessage response = await client
			.PostAsync(new Uri("/v1/api/default/entities/cleanup/apply", UriKind.Relative), content, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
		Assert.Equal(0, store.ApplyEntityCleanupCalls);
		Assert.Equal(["@e@1", "@e@2"], store.EmptyEntities);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_AnEmptyIdList_Is400_AndDeletesNothing()
	{
		// An empty list used to be a valid way to ask for nothing. It is refused now: a caller with nothing reviewed has
		// nothing to apply, and the refusal says so instead of answering 200 with an empty list.
		FakeWorkflowStore store = new() { EmptyEntities = ["@e@1", "@e@2"] };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/cleanup/apply", UriKind.Relative), new { instanceIds = _noInstanceIds }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
		Assert.Equal(0, store.ApplyEntityCleanupCalls);
		Assert.Equal(["@e@1", "@e@2"], store.EmptyEntities);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_WithIds_DeletesOnlyThoseNamed_AndAnotherMatchSurvives()
	{
		// Three entities match the cleanup predicate and two are named: the third matches just the same and must survive.
		FakeWorkflowStore store = new() { EmptyEntities = ["@e@1", "@e@2", "@e@3"] };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/cleanup/apply", UriKind.Relative), new { instanceIds = _cleanupInstanceIds }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		EntityCleanupApplyResponse? body = await response.Content
			.ReadFromJsonAsync<EntityCleanupApplyResponse>(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		Assert.Equal(["@e@1", "@e@2"], body!.DeletedInstanceIds);
		Assert.Equal(["@e@3"], store.EmptyEntities);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_AnIdThatNoLongerMatches_IsNotReportedDeleted()
	{
		// The store re-checks what it is named, and the answer says which were deleted, not which were asked for.
		FakeWorkflowStore store = new() { EmptyEntities = ["@e@2"] };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/cleanup/apply", UriKind.Relative), new { instanceIds = _cleanupInstanceIds, limit = 5 }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		EntityCleanupApplyResponse? body = await response.Content
			.ReadFromJsonAsync<EntityCleanupApplyResponse>(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(["@e@2"], body!.DeletedInstanceIds);
		Assert.Empty(store.EmptyEntities);
		Assert.Equal(5, store.LastApplyEntityCleanupRequest!.Limit);
	}

	[Theory]
	[InlineData("""{"name":"Sample"}""")]
	[InlineData("""{"name":"Sample","isHidden":false}""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflow_ThatAsksForNothingExtra_PassesNoOptions(string body)
	{
		FakeWorkflowClient started = await StartAsync(body).ConfigureAwait(true);

		Assert.Null(started.LastStart!.Value.Options);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflow_ThatOnlyAsksToBeHidden_ReachesTheClientAsHidden()
	{
		FakeWorkflowClient started = await StartAsync("""{"name":"Sample","isHidden":true}""").ConfigureAwait(true);

		StartWorkflowOptions options = Assert.IsType<StartWorkflowOptions>(started.LastStart!.Value.Options);
		Assert.True(options.IsHidden);
		Assert.Null(options.Tags);
		Assert.Null(options.StartAt);
		Assert.Null(options.ReuseIfStatus);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflow_WithTagsAndHidden_CarriesBoth()
	{
		FakeWorkflowClient started = await StartAsync("""{"name":"Sample","tags":{"env":"prod"},"isHidden":true}""").ConfigureAwait(true);

		StartWorkflowOptions options = Assert.IsType<StartWorkflowOptions>(started.LastStart!.Value.Options);
		Assert.True(options.IsHidden);
		Assert.Equal("prod", options.Tags!["env"]);
	}

	private static async Task<FakeWorkflowClient> StartAsync(string body)
	{
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(new FakeWorkflowStore(), client);
		using HttpClient http = host.CreateClient();
		using StringContent content = new(body, Encoding.UTF8, "application/json");

		using HttpResponseMessage response = await http
			.PostAsync(new Uri("/v1/api/default/workflows", UriKind.Relative), content, TestContext.Current.CancellationToken)
			.ConfigureAwait(false);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		return client;
	}

	private static WorkflowSnapshot SampleSnapshot() => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = "i", ExecutionId = "e" },
		Name = "Sample",
		Status = WorkflowStatus.Running,
		CustomStatus = "custom",
		CreatedTime = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
		LastUpdatedTime = new DateTime(2026, 1, 2, 3, 4, 6, DateTimeKind.Utc),
	};
}
