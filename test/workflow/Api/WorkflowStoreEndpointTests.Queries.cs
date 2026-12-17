// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using GoldBull.Workflow.Api.Contracts;
using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

public sealed partial class WorkflowStoreEndpointTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetWorkflowState_ReturnsTheSnapshot()
	{
		WorkflowSnapshot snapshot = NewSnapshot();
		FakeWorkflowStore store = new() { Snapshot = snapshot };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(
			new Uri("/v1/api/default/store/state/inst-1", UriKind.Relative),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		WorkflowSnapshot? body = await response.Content.ReadFromJsonAsync<WorkflowSnapshot>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal("Greeter", body!.Name);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetWorkflowState_UnknownInstance_Is404()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(
			new Uri("/v1/api/default/store/state/no-such-instance", UriKind.Relative),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetAllExecutionStates_ReturnsTheExecutions()
	{
		FakeWorkflowStore store = new() { Executions = [NewSnapshot()] };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(
			new Uri("/v1/api/default/store/state/inst-1/executions", UriKind.Relative),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		IReadOnlyList<WorkflowSnapshot>? body = await response.Content.ReadFromJsonAsync<IReadOnlyList<WorkflowSnapshot>>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Single(body!);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetHistoryEvents_ReturnsTheEvents()
	{
		FakeWorkflowStore store = new() { History = [new WorkflowHistoryEnvelope { SequenceNumber = 1, Payload = "{}" }] };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(
			new Uri("/v1/api/default/store/state/inst-1/executions/exec-1/history", UriKind.Relative),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		IReadOnlyList<WorkflowHistoryEnvelope>? body = await response.Content.ReadFromJsonAsync<IReadOnlyList<WorkflowHistoryEnvelope>>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Single(body!);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetStepQueue_ReturnsTheQueuedMessages()
	{
		WorkflowStepQueueEntry entry = new() { ExecutionId = "exec-1", IsRunning = true, Payload = "{}" };
		FakeStepQueueWorkflowStore store = new() { StepQueue = [entry] };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(
			new Uri("/v1/api/default/store/state/inst-1/steps", UriKind.Relative),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		IReadOnlyList<WorkflowStepQueueEntry>? body = await response.Content.ReadFromJsonAsync<IReadOnlyList<WorkflowStepQueueEntry>>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(entry, Assert.Single(body!));
		Assert.Equal("inst-1", store.LastStepQueueInstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetStepQueue_OnAStoreThatCannotReadIt_Is501()
	{
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(new FakeWorkflowStore());
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(
			new Uri("/v1/api/default/store/state/inst-1/steps", UriKind.Relative),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryWorkflows_ReturnsTheResultAndHonoursFullPredicateFidelity()
	{
		FakeWorkflowStore store = new() { QueryResult = new WorkflowQueryResult { Instances = [NewSnapshot()] } };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		WorkflowQuery query = new()
		{
			RuntimeStatus = [WorkflowStatus.Running],
			Tags = new Dictionary<string, string>(StringComparer.Ordinal) { ["team"] = "platform" },
		};

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/query", UriKind.Relative),
			query,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		WorkflowQueryResult? body = await response.Content.ReadFromJsonAsync<WorkflowQueryResult>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Single(body!.Instances);

		// Proves the predicate the control-plane's query route cannot express (Tags) really reaches the store.
		Assert.NotNull(store.LastQuery);
		Assert.Equal("platform", store.LastQuery.Tags?["team"]);
		Assert.Equal(WorkflowStatus.Running, Assert.Single(store.LastQuery.RuntimeStatus!));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryWorkflows_ATokenFromTheOtherSortOrder_Is400()
	{
		// A 500 would reach a remote store client as a transient failure, and it would retry a request that can never succeed.
		FakeWorkflowStore store = new() { QueryException = new ContinuationTokenMismatchException("The token belongs to the other order.") };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/query", UriKind.Relative),
			new WorkflowQuery { SortDescending = true, ContinuationToken = "t" },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.True(store.LastQuery!.SortDescending);

		// The type is what the HTTP store provider matches, so this 400 stays distinct from every other.
		using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal("urn:goldbull:workflow:continuation-token-mismatch", problem.RootElement.GetProperty("type").GetString());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryWorkflows_ClampsAnAbusivePageSize()
	{
		// The store plane has no upper bound of its own on WorkflowQuery.PageSize -- an unbounded page size lets
		// one request ask the store for every row it has, same rationale as the control plane's own list route.
		FakeWorkflowStore store = new() { QueryResult = new WorkflowQueryResult { Instances = [] } };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		_ = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/query", UriKind.Relative),
			new WorkflowQuery { PageSize = int.MaxValue },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.NotNull(store.LastQuery);
		Assert.Equal(1000, store.LastQuery.PageSize);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CountWorkflows_ReturnsTheCounts()
	{
		FakeWorkflowStore store = new() { Counts = new Dictionary<WorkflowStatus, long> { [WorkflowStatus.Running] = 3 } };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/query/counts", UriKind.Relative),
			new WorkflowQuery(),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		WorkflowCountResult? body = await response.Content.ReadFromJsonAsync<WorkflowCountResult>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(3, body!.CountsByStatus[WorkflowStatus.Running]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeWorkflows_ReturnsTheResultAndHonoursFullPredicateFidelity()
	{
		FakeWorkflowStore store = new() { PurgeCount = 2 };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		WorkflowPurgeFilter filter = new()
		{
			CreatedTimeFrom = _now.AddDays(-30),
			RuntimeStatus = [WorkflowStatus.Completed, WorkflowStatus.Failed],
		};

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/purge", UriKind.Relative),
			filter,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		WorkflowPurgeResult? body = await response.Content.ReadFromJsonAsync<WorkflowPurgeResult>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(2, body!.DeletedInstanceCount);

		// Proves the bulk time/status-range filter the control plane's single-instance purge route cannot express
		// really reaches the store.
		Assert.NotNull(store.LastPurgeFilter);
		Assert.Equal(2, store.LastPurgeFilter.RuntimeStatus.Count);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeWorkflows_NoLimit_IsBoundedToOneBatch()
	{
		// The store plane's WorkflowPurgeFilter.Limit is optional and otherwise unbounded, unlike the control
		// plane's bulk-purge route, which always clamps to MAX_PAGE_SIZE -- an operator sending no Limit here
		// must not be able to hold one purge call open over an unbounded backlog.
		FakeWorkflowStore store = new() { PurgeCount = 0 };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		_ = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/purge", UriKind.Relative),
			new WorkflowPurgeFilter { CreatedTimeFrom = _now.AddDays(-30), RuntimeStatus = [WorkflowStatus.Completed] },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(1000, store.LastPurgeFilter!.Limit);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeWorkflows_NegativeLimit_DeletesNothing()
	{
		FakeWorkflowStore store = new() { PurgeCount = 0 };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		_ = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/purge", UriKind.Relative),
			new WorkflowPurgeFilter { CreatedTimeFrom = _now.AddDays(-30), RuntimeStatus = [WorkflowStatus.Completed], Limit = -5 },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(0, store.LastPurgeFilter!.Limit);
	}
}
