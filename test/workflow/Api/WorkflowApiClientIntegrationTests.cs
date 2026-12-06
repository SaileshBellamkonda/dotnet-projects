// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Mvc.Testing;

using Refit;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Drives the real, hand-written Refit client against the hosted API, not just the raw <see cref="HttpClient"/>
/// every other test in this directory uses.
/// </summary>
/// <remarks>
/// <see cref="ClientContractParityTests"/> only reflects over <see cref="IWorkflowApiClient"/>'s Refit attributes;
/// it never invokes the client. That leaves the actual serialization contract unverified end to end — a
/// <c>RefitSettings</c> mismatch between the client and the API's own JSON options would pass every other test
/// here and still deserialize into empty objects at runtime. This class builds the client with
/// <see cref="WorkflowApiClientFactory"/>, which shares its settings with <c>AddWorkflowApiClient</c>, and points
/// it at <see cref="WorkflowApiFactory"/>'s in-memory host.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowApiClientIntegrationTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflowAsync_ReturnsTheStartedInstanceIdentity()
	{
		FakeWorkflowClient fakeClient = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithClient(fakeClient);
		IWorkflowApiClient client = CreateClient(host);

		ApiResponse<StartWorkflowResponse> response = await client
			.StartWorkflowAsync("default", new StartWorkflowRequest { Name = "Sample", InstanceId = "i-1" }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);
		Assert.NotNull(response.Content);
		Assert.Equal("i-1", response.Content.InstanceId);
		Assert.Equal("e-1", response.Content.ExecutionId);
		Assert.Contains("start:i-1:<null>:<no-options>", fakeClient.Calls);
	}

	[Theory]
	[InlineData(null, false)]
	[InlineData(false, false)]
	[InlineData(true, true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task IncludeHidden_ReachesTheStore_FromEveryReadThatTakesIt(bool? includeHidden, bool included)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		IWorkflowApiClient client = CreateClient(host);
		DateTimeOffset from = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

		ApiResponse<WorkflowPageResponse> list = await client
			.ListWorkflowsAsync("default", includeHidden: includeHidden, cancellationToken: ct)
			.ConfigureAwait(true);
		ApiResponse<WorkflowCountsResponse> counts = await client
			.CountWorkflowsAsync("default", includeHidden: includeHidden, cancellationToken: ct)
			.ConfigureAwait(true);
		ApiResponse<WorkflowTrendResponse> trend = await client
			.GetWorkflowTrendAsync("default", from, from.AddHours(1), TimeSpan.FromHours(1), includeHidden: includeHidden, cancellationToken: ct)
			.ConfigureAwait(true);
		ApiResponse<WorkflowRunsResponse> runs = await client
			.ListWorkflowRunsAsync("default", "Sample", includeHidden: includeHidden, cancellationToken: ct)
			.ConfigureAwait(true);

		Assert.True(list.IsSuccessStatusCode, (list.Error as ApiException)?.Content);
		Assert.True(counts.IsSuccessStatusCode, (counts.Error as ApiException)?.Content);
		Assert.True(trend.IsSuccessStatusCode, (trend.Error as ApiException)?.Content);
		Assert.True(runs.IsSuccessStatusCode, (runs.Error as ApiException)?.Content);
		Assert.Equal(included, store.LastQuery!.IncludeHidden);
		Assert.Equal(included, store.LastCountQuery!.IncludeHidden);
		Assert.Equal(included, store.LastTrendQuery!.IncludeHidden);
		Assert.Equal(included, store.LastRecentRunsIncludeHidden);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflowAsync_Hidden_ReachesTheHostsClientAsHidden_AndTheHostReportsTheFeature()
	{
		FakeWorkflowClient fakeClient = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(new FakeWorkflowStore(), fakeClient);
		IWorkflowApiClient client = CreateClient(host);

		ApiResponse<StartWorkflowResponse> response = await client
			.StartWorkflowAsync("default", new StartWorkflowRequest { Name = "Sample", IsHidden = true }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		ApiResponse<EntrypointResponse> entrypoint = await client
			.GetEntrypointAsync("default", TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);
		Assert.True(fakeClient.LastStart!.Value.Options!.IsHidden);
		Assert.True(entrypoint.IsSuccessStatusCode, (entrypoint.Error as ApiException)?.Content);
		Assert.True(entrypoint.Content!.Features["workflow.hidden"]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetWorkflowAsync_ReturnsTheConfiguredSnapshot()
	{
		FakeWorkflowStore store = new() { Snapshot = SampleSnapshot() };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		IWorkflowApiClient client = CreateClient(host);

		ApiResponse<WorkflowInstanceResponse> response = await client
			.GetWorkflowAsync("default", "i", TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);
		Assert.NotNull(response.Content);
		Assert.Equal("i", response.Content.InstanceId);
		Assert.Equal("Running", response.Content.Status);
		Assert.Equal("custom", response.Content.CustomStatus);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetWorkflowAsync_UnknownInstance_TheRealClientSurfacesA404()
	{
		// The doc's own stated risk: a client/server drift shows up as a runtime 404, not a build failure. This
		// proves the real Refit-wrapped ApiResponse<T> reports that 404 rather than throwing or deserializing junk.
		FakeWorkflowStore store = new() { Snapshot = null };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		IWorkflowApiClient client = CreateClient(host);

		ApiResponse<WorkflowInstanceResponse> response = await client
			.GetWorkflowAsync("default", "missing", TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.False(response.IsSuccessStatusCode);
		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListWorkflowsAsync_ReturnsThePageTheStoreAnswered()
	{
		FakeWorkflowStore store = new() { QueryResult = new WorkflowQueryResult { Instances = [SampleSnapshot()], ContinuationToken = "next" } };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		IWorkflowApiClient client = CreateClient(host);

		ApiResponse<WorkflowPageResponse> response = await client
			.ListWorkflowsAsync("default", pageSize: 10, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);
		Assert.NotNull(response.Content);
		Assert.Single(response.Content.Instances);
		Assert.Equal("i", response.Content.Instances[0].InstanceId);
		Assert.Equal("next", response.Content.ContinuationToken);
		Assert.Equal(10, store.LastQuery!.PageSize);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListWorkflowsAsync_WithRuntimeStatusAndTag_ForwardsBothAsRepeatedQueryParameters()
	{
		FakeWorkflowStore store = new() { QueryResult = new WorkflowQueryResult { Instances = [SampleSnapshot()] } };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		IWorkflowApiClient client = CreateClient(host);

		ApiResponse<WorkflowPageResponse> response = await client
			.ListWorkflowsAsync(
				"default",
				runtimeStatus: ["Running", "Failed"],
				tag: ["env:prod", "team:payments"],
				cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);
		Assert.Equal([WorkflowStatus.Running, WorkflowStatus.Failed], store.LastQuery!.RuntimeStatus);
		Assert.Equal(
			new Dictionary<string, string>(StringComparer.Ordinal) { ["env"] = "prod", ["team"] = "payments" },
			store.LastQuery.Tags);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CountWorkflowsAsync_WithRuntimeStatusAndTag_ForwardsBothAsRepeatedQueryParameters()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		IWorkflowApiClient client = CreateClient(host);

		ApiResponse<WorkflowCountsResponse> response = await client
			.CountWorkflowsAsync("default", runtimeStatus: ["Running"], tag: ["env:prod"], cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);
		Assert.Equal([WorkflowStatus.Running], store.LastCountQuery!.RuntimeStatus);
		Assert.Equal(new Dictionary<string, string>(StringComparer.Ordinal) { ["env"] = "prod" }, store.LastCountQuery.Tags);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListAndCountWorkflowsAsync_WithIncludeEntities_ForwardItToTheServer()
	{
		// The server leaves entities out by default, so a parameter the client misspelled would be silently ignored and
		// read as "excluded" -- only asking for them proves it arrives.
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		IWorkflowApiClient client = CreateClient(host);

		ApiResponse<WorkflowPageResponse> page = await client
			.ListWorkflowsAsync("default", includeEntities: true, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		ApiResponse<WorkflowCountsResponse> counts = await client
			.CountWorkflowsAsync("default", includeEntities: true, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.True(page.IsSuccessStatusCode, (page.Error as ApiException)?.Content);
		Assert.True(counts.IsSuccessStatusCode, (counts.Error as ApiException)?.Content);
		Assert.False(store.LastQuery!.ExcludeEntities);
		Assert.False(store.LastCountQuery!.ExcludeEntities);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWorkflowAsync_WithTagsStartAtAndReuseIfStatus_ForwardsThemToTheClient()
	{
		FakeWorkflowClient fakeClient = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithClient(fakeClient);
		IWorkflowApiClient client = CreateClient(host);

		ApiResponse<StartWorkflowResponse> response = await client.StartWorkflowAsync(
			"default",
			new StartWorkflowRequest
			{
				Name = "Sample",
				InstanceId = "i-1",
				Tags = new Dictionary<string, string> { ["env"] = "prod" },
				StartAt = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero),
				ReuseIfStatus = "Failed",
			},
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);
		Assert.Equal(
			"start:i-1:<null>:tags=1:startAt=2026-06-01T00:00:00.0000000Z:reuseIfStatus=Failed",
			Assert.Single(fakeClient.Calls));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetWorkflowHistoryAsync_ReturnsTheConfiguredEvents_OldestFirst()
	{
		FakeWorkflowStore store = new()
		{
			Snapshot = SampleSnapshot(),
			History =
			[
				new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = """{"eventType":"ExecutionStarted","eventId":-1}""" },
				new WorkflowHistoryEnvelope { SequenceNumber = 1, Payload = """{"eventType":"TimerFired","eventId":7}""" },
			],
		};
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		IWorkflowApiClient client = CreateClient(host);

		ApiResponse<IReadOnlyList<WorkflowHistoryEventResponse>> response = await client
			.GetWorkflowHistoryAsync("default", "i", "e", TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);
		Assert.NotNull(response.Content);
		Assert.Equal(2, response.Content.Count);
		Assert.Equal("ExecutionStarted", response.Content[0].EventType);
		Assert.Equal("TimerFired", response.Content[1].EventType);
		Assert.Equal(7, response.Content[1].EventId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListWorkflowsAsync_CompletedTimeBoundsAndSort_ReachTheStore()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		IWorkflowApiClient client = CreateClient(host);

		ApiResponse<WorkflowPageResponse> response = await client
			.ListWorkflowsAsync(
				"default",
				completedTimeFrom: new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
				completedTimeTo: new DateTimeOffset(2026, 1, 3, 3, 4, 5, TimeSpan.Zero),
				sort: "createdDesc",
				cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);
		Assert.Equal(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), store.LastQuery!.CompletedTimeFrom!.Value.ToUniversalTime());
		Assert.Equal(new DateTime(2026, 1, 3, 3, 4, 5, DateTimeKind.Utc), store.LastQuery.CompletedTimeTo!.Value.ToUniversalTime());
		Assert.True(store.LastQuery.SortDescending);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetWorkflowTrendAsync_SendsTheRangeAndIntervalUnderTheirWireNames()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		IWorkflowApiClient client = CreateClient(host);

		ApiResponse<WorkflowTrendResponse> response = await client
			.GetWorkflowTrendAsync(
				"default",
				new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
				new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero),
				TimeSpan.FromHours(6),
				cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);
		Assert.Equal(4, response.Content!.Buckets.Count);
		Assert.Equal(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), store.LastTrendQuery!.TimeFrom);
		Assert.Equal(new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc), store.LastTrendQuery.TimeTo);
		Assert.Equal(TimeSpan.FromHours(6), store.LastTrendQuery.Bucket);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TimeParameters_KeepTheirFractionOfASecond()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		IWorkflowApiClient client = CreateClient(host);

		// Whole microseconds, the finest a trend bound keeps, and an offset whose plus sign must survive the query string.
		DateTimeOffset from = new DateTimeOffset(2026, 1, 2, 5, 4, 5, TimeSpan.FromHours(2)).AddTicks(1_234_560);
		DateTimeOffset to = from.AddHours(1);

		ApiResponse<WorkflowPageResponse> list = await client
			.ListWorkflowsAsync(
				"default",
				createdTimeFrom: from,
				createdTimeTo: to,
				completedTimeFrom: from,
				completedTimeTo: to,
				cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		ApiResponse<WorkflowCountsResponse> counts = await client
			.CountWorkflowsAsync(
				"default",
				createdTimeFrom: from,
				createdTimeTo: to,
				completedTimeFrom: from,
				completedTimeTo: to,
				cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		ApiResponse<WorkflowTrendResponse> trend = await client
			.GetWorkflowTrendAsync("default", from, to, TimeSpan.FromMinutes(30), cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.True(list.IsSuccessStatusCode, (list.Error as ApiException)?.Content);
		Assert.True(counts.IsSuccessStatusCode, (counts.Error as ApiException)?.Content);
		Assert.True(trend.IsSuccessStatusCode, (trend.Error as ApiException)?.Content);

		foreach (WorkflowQuery query in new[] { store.LastQuery!, store.LastCountQuery! })
		{
			Assert.Equal(from.UtcDateTime, query.CreatedTimeFrom!.Value.ToUniversalTime());
			Assert.Equal(to.UtcDateTime, query.CreatedTimeTo!.Value.ToUniversalTime());
			Assert.Equal(from.UtcDateTime, query.CompletedTimeFrom!.Value.ToUniversalTime());
			Assert.Equal(to.UtcDateTime, query.CompletedTimeTo!.Value.ToUniversalTime());
		}

		Assert.Equal(from.UtcDateTime, store.LastTrendQuery!.TimeFrom);
		Assert.Equal(to.UtcDateTime, store.LastTrendQuery.TimeTo);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task HistoryPageAndEventAsync_ReturnASummaryPage_ThenTheEventInFull()
	{
		FakeWorkflowStore store = new()
		{
			History =
			[
				new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = """{"eventType":"StepScheduled","eventId":0,"name":"Charge","input":"in"}""" },
				new WorkflowHistoryEnvelope { SequenceNumber = 1, Payload = """{"eventType":"TurnCompleted","eventId":-1}""" },
			],
		};
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		IWorkflowApiClient client = CreateClient(host);

		ApiResponse<IReadOnlyList<WorkflowHistoryEventResponse>> page = await client
			.GetWorkflowHistoryPageAsync("default", "i", "e", pageSize: 1, summary: true, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		ApiResponse<WorkflowHistoryEventResponse> full = await client
			.GetWorkflowHistoryEventAsync("default", "i", "e", 0, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.True(page.IsSuccessStatusCode, (page.Error as ApiException)?.Content);
		WorkflowHistoryEventResponse summary = Assert.Single(page.Content!);
		Assert.Equal("in", summary.PayloadPreview);
		Assert.Equal(2L, summary.PayloadSize);
		Assert.Equal("0", Assert.Single(page.Headers!.GetValues("X-Next-Sequence")));

		Assert.True(full.IsSuccessStatusCode, (full.Error as ApiException)?.Content);
		Assert.Equal("in", full.Content!.Raw!.Value.GetProperty("input").GetString());
		Assert.Null(full.Content.PayloadPreview);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FailureAndParent_ReachTheSingleReadAndTheExecutions_ButNotTheList()
	{
		WorkflowSnapshot failed = SampleSnapshot() with
		{
			Status = WorkflowStatus.Failed,
			Parent = new ParentWorkflowInfo { Instance = new WorkflowInstanceId { InstanceId = "parent", ExecutionId = "parent-execution" }, TaskScheduleId = 3 },
			FailureDetails = new FailureDetails(
				"System.InvalidOperationException",
				"the order could not be charged",
				stackTrace: "at Charge()",
				innerFailure: new FailureDetails("System.TimeoutException", "the gateway did not answer"),
				isNonRetriable: true,
				properties: new Dictionary<string, string>(StringComparer.Ordinal) { ["Step"] = "Charge" },
				category: FailureCategory.CallerOrConfig),
		};
		FakeWorkflowStore store = new()
		{
			Snapshot = failed,
			Executions = [failed],
			QueryResult = new WorkflowQueryResult { Instances = [failed] },
		};
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		IWorkflowApiClient client = CreateClient(host);

		ApiResponse<WorkflowInstanceResponse> single = await client.GetWorkflowAsync("default", "i", TestContext.Current.CancellationToken).ConfigureAwait(true);
		ApiResponse<IReadOnlyList<WorkflowInstanceResponse>> executions = await client.ListWorkflowExecutionsAsync("default", "i", TestContext.Current.CancellationToken).ConfigureAwait(true);
		ApiResponse<WorkflowPageResponse> list = await client.ListWorkflowsAsync("default", cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(single.IsSuccessStatusCode, (single.Error as ApiException)?.Content);
		Assert.True(executions.IsSuccessStatusCode, (executions.Error as ApiException)?.Content);
		Assert.True(list.IsSuccessStatusCode, (list.Error as ApiException)?.Content);

		foreach (WorkflowInstanceResponse instance in new[] { single.Content!, Assert.Single(executions.Content!) })
		{
			Assert.Equal("parent", instance.ParentInstanceId);
			Assert.Equal("parent-execution", instance.ParentExecutionId);

			WorkflowFailureResponse failure = Assert.IsType<WorkflowFailureResponse>(instance.FailureDetails);
			Assert.Equal("System.InvalidOperationException", failure.ErrorType);
			Assert.Equal("the order could not be charged", failure.ErrorMessage);
			Assert.Equal("at Charge()", failure.StackTrace);
			Assert.True(failure.IsNonRetriable);
			Assert.Equal("CallerOrConfig", failure.Category);
			Assert.Equal("Charge", failure.Properties!["Step"]);

			// An unknown category is written too, although the engine's own type leaves it off the wire.
			WorkflowFailureResponse inner = Assert.IsType<WorkflowFailureResponse>(failure.InnerFailure);
			Assert.Equal("System.TimeoutException", inner.ErrorType);
			Assert.Equal("Unknown", inner.Category);
			Assert.False(inner.IsNonRetriable);
			Assert.Null(inner.InnerFailure);
		}

		WorkflowInstanceResponse row = Assert.Single(list.Content!.Instances);
		Assert.Equal("parent", row.ParentInstanceId);
		Assert.Null(row.FailureDetails);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeWorkflowsAsync_SendsEveryPartOfTheFilter()
	{
		FakeWorkflowStore store = new() { PurgeCount = 2 };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		IWorkflowApiClient client = CreateClient(host);
		DateTimeOffset from = new(2026, 1, 2, 5, 4, 5, TimeSpan.FromHours(2));
		DateTimeOffset to = from.AddDays(1);

		ApiResponse<PurgeResponse> response = await client.PurgeWorkflowsAsync(
			"default",
			new PurgeWorkflowsRequest
			{
				CreatedTimeFrom = from,
				CreatedTimeTo = to,
				CompletedTimeTo = to,
				RuntimeStatus = ["Completed", "Failed"],
				InstanceIds = ["a", "b"],
				Limit = 10,
			},
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);
		Assert.Equal(2, response.Content!.DeletedInstanceCount);

		WorkflowPurgeFilter filter = store.LastPurgeFilter!;
		Assert.Equal(from.UtcDateTime, filter.CreatedTimeFrom.ToUniversalTime());
		Assert.Equal(to.UtcDateTime, filter.CreatedTimeTo!.Value.ToUniversalTime());
		Assert.Equal(to.UtcDateTime, filter.CompletedTimeTo!.Value.ToUniversalTime());
		Assert.Equal([WorkflowStatus.Completed, WorkflowStatus.Failed], filter.RuntimeStatus);
		Assert.Equal(["a", "b"], filter.InstanceIds);
		Assert.Equal(10, filter.Limit);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeWorkflowsAsync_WithARunningStatus_IsRefused()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		IWorkflowApiClient client = CreateClient(host);

		ApiResponse<PurgeResponse> response = await client.PurgeWorkflowsAsync(
			"default",
			new PurgeWorkflowsRequest { CreatedTimeFrom = DateTimeOffset.UnixEpoch, RuntimeStatus = ["Running"] },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastPurgeFilter);
	}

	/// <summary>Builds the client the way a host with its own <see cref="HttpClient"/> does, bound to the in-memory test host.</summary>
	private static IWorkflowApiClient CreateClient(WebApplicationFactory<Program> host)
		=> WorkflowApiClientFactory.Create(host.CreateClient());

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
