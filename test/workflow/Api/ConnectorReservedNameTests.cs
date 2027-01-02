// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Security;
using GoldBull.Workflow.Schedules;

namespace GoldBull.Workflow.Api;

/// <summary>Only the test route starts the connector test workflow: every other way the API starts a workflow refuses its name, with any service key.</summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The fake stores hold nothing to dispose.")]
public sealed class ConnectorReservedNameTests
{
	private const string INSTANCE = "default/workflows/order-42";

	public static TheoryData<string> ReservedNames => ["RestPublished/ConnectorTest", "orders/RestPublished/ConnectorTest"];

	private static WorkflowSnapshot Snapshot(string name, WorkflowStatus status)
		=> RunFixtures.Snapshot(status) with { Name = name };

	private static ConnectorRowStore Instance(string name, WorkflowStatus status)
	{
		WorkflowSnapshot snapshot = Snapshot(name, status);
		return new ConnectorRowStore
		{
			Snapshot = snapshot,
			SnapshotsByExecutionId = new Dictionary<string, WorkflowSnapshot> { ["e-1"] = snapshot },
			Executions = [snapshot],
			History = RunFixtures.History(ending: null),
		};
	}

	[Theory]
	[MemberData(nameof(ReservedNames))]
	public async Task Start_OfTheTestWorkflow_IsRefused(string name)
	{
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(new FakeWorkflowStore(), authorizer: null, client: client);

		using HttpResponseMessage response = await host.PostAsync("default/workflows", WorkflowApiPolicies.WORKFLOWS_CREATE, $$"""{"name":"{{name}}"}""");

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Fact]
	public async Task Start_OfANameThatOnlyEndsAlike_IsNotRefused()
	{
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(new FakeWorkflowStore(), authorizer: null, client: client);

		using HttpResponseMessage response = await host.PostAsync("default/workflows", WorkflowApiPolicies.WORKFLOWS_CREATE, """{"name":"MyRestPublished/ConnectorTest"}""");

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
	}

	[Theory]
	[InlineData("restart", """{"overrideInput":true,"input":{}}""", "RestPublished/ConnectorTest")]
	[InlineData("rewind", """{"reason":"r"}""", "RestPublished/ConnectorTest")]
	[InlineData("rerun", """{"expectedExecutionId":"e-1","sequenceNumber":2}""", "RestPublished/ConnectorTest")]
	[InlineData("restart", """{"overrideInput":true,"input":{}}""", "orders/RestPublished/ConnectorTest")]
	[InlineData("rewind", """{"reason":"r"}""", "orders/RestPublished/ConnectorTest")]
	[InlineData("rerun", """{"expectedExecutionId":"e-1","sequenceNumber":2}""", "orders/RestPublished/ConnectorTest")]
	public async Task RunningATestAgain_IsRefused(string action, string body, string name)
	{
		FakeWorkflowClient client = new() { SupportsRerun = true, PlanHistory = RunFixtures.History(WorkflowStatus.Completed) };
		using WorkflowNameTestHost host = new(Instance(name, WorkflowStatus.Failed), authorizer: null, client: client);

		using HttpResponseMessage response = await host.SendAsync(
			HttpMethod.Post, $"{INSTANCE}/{action}", [WorkflowApiPolicies.WORKFLOWS_CREATE, WorkflowApiPolicies.WORKFLOWS_CONTROL], body: body);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Theory]
	[MemberData(nameof(ReservedNames))]
	public async Task PreviewingARerunOfATest_IsRefused(string name)
	{
		FakeWorkflowClient client = new() { SupportsRerun = true, PlanHistory = RunFixtures.History(WorkflowStatus.Completed) };
		using WorkflowNameTestHost host = new(Instance(name, WorkflowStatus.Failed), authorizer: null, client: client);

		using HttpResponseMessage response = await host.GetAsync(
			$"{INSTANCE}/rerun/preview?expectedExecutionId=e-1&sequenceNumber=2", [WorkflowApiPolicies.WORKFLOWS_READ, WorkflowApiPolicies.WORKFLOWS_CONTROL]);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Theory]
	[MemberData(nameof(ReservedNames))]
	public async Task Scheduling_TheTestWorkflow_IsRefused(string name)
	{
		FakeScheduleWorkflowStore store = new();
		_ = store.Seed("nightly");
		using WorkflowNameTestHost host = new(store, authorizer: null);

		using HttpResponseMessage create = await host.PostAsync(
			"default/schedules", WorkflowApiPolicies.SCHEDULES_MANAGE, $$"""{"id":"hourly","workflowName":"{{name}}","cron":"0 * * * *"}""");
		using HttpResponseMessage update = await host.SendAsync(
			HttpMethod.Put, "default/schedules/nightly", [WorkflowApiPolicies.SCHEDULES_MANAGE],
			body: """{"revision":1,"definition":{"id":"nightly","workflowName":"@name","cron":"0 * * * *"}}""".Replace("@name", name, StringComparison.Ordinal));

		Assert.Equal(HttpStatusCode.BadRequest, create.StatusCode);
		Assert.Equal(HttpStatusCode.BadRequest, update.StatusCode);
		Assert.Equal("Order", Assert.Single(store.Schedules).Value.Definition.WorkflowName);
	}

	[Theory]
	[InlineData("trigger", "{}")]
	[InlineData("backfill", """{"from":"2020-01-01T00:00:00Z","to":"2020-01-02T00:00:00Z"}""")]
	[InlineData("resume", "{}")]
	public async Task StartingAStoredScheduleOfTheTestWorkflow_IsRefused(string action, string body)
	{
		// Such a schedule can only come from host code or the store plane; the API still starts nothing from it.
		FakeScheduleWorkflowStore store = new();
		_ = store.Seed("nightly", paused: true, workflowName: "orders/RestPublished/ConnectorTest");
		using WorkflowNameTestHost host = new(store, authorizer: null);

		using HttpResponseMessage response = await host.PostAsync($"default/schedules/nightly/{action}", WorkflowApiPolicies.SCHEDULES_MANAGE, body);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
		Assert.Empty(store.Started);
		Assert.True(store.Schedules["nightly"].Paused);
	}

	[Theory]
	[InlineData("RestPublished/ConnectorTest", null)]
	[InlineData("orders/RestPublished/ConnectorTest", null)]
	[InlineData("RestPublished/ConnectorTest", "RaiseEvent")]
	public void Webhook_ThatNamesTheTestWorkflow_StopsTheHost(string name, string? action)
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:Webhooks:ci:TaskHub"] = "default";
		settings["WorkflowApi:Webhooks:ci:Scheme"] = "GitHub";
		settings["WorkflowApi:Webhooks:ci:Secret"] = "secret:env:UNUSED_HOOK_SECRET";
		settings["WorkflowApi:Webhooks:ci:WorkflowName"] = name;
		if (action is not null)
		{
			settings["WorkflowApi:Webhooks:ci:Action"] = action;
			settings["WorkflowApi:Webhooks:ci:EventName"] = "go";
			settings["WorkflowApi:Webhooks:ci:InstanceId"] = "id";
		}

		using WorkflowApiFactory factory = new(settings);

		InvalidOperationException refusal = Assert.Throws<InvalidOperationException>(factory.CreateClient);
		Assert.Contains("WorkflowName must not be a built-in engine workflow.", refusal.Message, StringComparison.Ordinal);
	}
}
