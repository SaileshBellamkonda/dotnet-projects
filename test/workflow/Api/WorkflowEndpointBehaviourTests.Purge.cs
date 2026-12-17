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
}
