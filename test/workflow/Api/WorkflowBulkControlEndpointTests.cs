// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Contracts;

using Microsoft.AspNetCore.Mvc.Testing;

using Refit;

using BulkControlRequest = GoldBull.Workflow.Api.Client.BulkControlRequest;
using BulkControlResponse = GoldBull.Workflow.Api.Client.BulkControlResponse;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves bulk terminate, suspend and resume: one outcome per requested id, and a message only to an instance that can
/// still act on it.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowBulkControlEndpointTests
{
	private static readonly string[] _oneInstance = ["a"];

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Terminate_MixedIds_ReportsOneOutcomeForEachInOrder()
	{
		FakeWorkflowStore store = new()
		{
			SnapshotsById = new Dictionary<string, WorkflowSnapshot>(StringComparer.Ordinal)
			{
				["running"] = Snapshot("running", WorkflowStatus.Running),
				["done"] = Snapshot("done", WorkflowStatus.Completed),
				["waiting"] = Snapshot("waiting", WorkflowStatus.Suspended),
			},
			UnreadableInstanceId = "broken",
		};
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(store, client);
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		// The failing id comes before the last good one: one failure must not end the batch.
		ApiResponse<BulkControlResponse> response = await api
			.TerminateWorkflowsAsync(
				"default",
				new BulkControlRequest { InstanceIds = ["running", "done", "missing", "@counter@a", " ", "broken", "waiting"], Reason = "cleanup" },
				TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);
		Assert.Equal(
			["running=Accepted", "done=Finished", "missing=NotFound", "@counter@a=Rejected", " =Rejected", "broken=Failed", "waiting=Accepted"],
			response.Content!.Results.Select(result => $"{result.InstanceId}={result.Outcome}"));
		Assert.Equal(["terminate:running:cleanup", "terminate:waiting:cleanup"], client.Calls);
	}

	[Theory]
	[InlineData("terminate")]
	[InlineData("suspend")]
	[InlineData("resume")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EachOperation_ReachesTheClientWithItsOwnVerb(string operation)
	{
		FakeWorkflowStore store = new() { Snapshot = Snapshot("a", WorkflowStatus.Running) };
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(store, client);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http
			.PostAsJsonAsync(new Uri($"/v1/api/default/workflows/{operation}", UriKind.Relative), new { instanceIds = _oneInstance }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal($"{operation}:a:", Assert.Single(client.Calls));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(101)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NoIdsOrMoreThanAHundred_Is400_AndSendsNothing(int count)
	{
		FakeWorkflowStore store = new() { Snapshot = Snapshot("a", WorkflowStatus.Running) };
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(store, client);
		using HttpClient http = host.CreateClient();

		string[] instanceIds = [.. Enumerable.Range(0, count).Select(index => index.ToString(CultureInfo.InvariantCulture))];
		using HttpResponseMessage response = await http
			.PostAsJsonAsync(new Uri("/v1/api/default/workflows/terminate", UriKind.Relative), new { instanceIds }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Entrypoint_ReportsTheOperatorActions()
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(new FakeWorkflowStore());
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		using JsonDocument document = JsonDocument.Parse(
			await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		JsonElement features = document.RootElement.GetProperty("features");

		Assert.True(features.GetProperty(WorkflowApiFeatures.WORKFLOW_BULK_CONTROL).GetBoolean());
		Assert.True(features.GetProperty(WorkflowApiFeatures.WORKFLOW_RESTART).GetBoolean());
		Assert.True(features.GetProperty(WorkflowApiFeatures.ENTITY_SIGNAL).GetBoolean());

		// The client's copies are what a UI looks the flags up by.
		Assert.Equal(WorkflowApiFeatures.WORKFLOW_BULK_CONTROL, WorkflowApiFeatureNames.WORKFLOW_BULK_CONTROL);
		Assert.Equal(WorkflowApiFeatures.WORKFLOW_RESTART, WorkflowApiFeatureNames.WORKFLOW_RESTART);
		Assert.Equal(WorkflowApiFeatures.ENTITY_SIGNAL, WorkflowApiFeatureNames.ENTITY_SIGNAL);
	}

	private static WorkflowSnapshot Snapshot(string instanceId, WorkflowStatus status) => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = "e-1" },
		Name = "Payroll",
		Status = status,
	};
}
