// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Serializing;

namespace GoldBull.Workflow.Api;

/// <summary>
/// A <c>RaiseEvent</c> hook reaches only an instance of the workflow it names, once, through the event relay, which it starts
/// hidden under the delivery id.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WebhookRaiseTests
{
	private const string BODY = """{"order":"order-42","paid":true}""";

	private static Dictionary<string, string?> Hook() => new()
	{
		["pay:Scheme"] = "GitHub",
		["pay:Action"] = "RaiseEvent",
		["pay:EventName"] = "paid",
		["pay:InstanceIdExpression"] = "body.order",
	};

	private static WebhookTestHost Host(WorkflowStatus target = WorkflowStatus.Running)
	{
		WebhookTestHost host = new(Hook());
		host.Store.SnapshotsById = new Dictionary<string, WorkflowSnapshot> { ["order-42"] = RunFixtures.Snapshot(target) };
		return host;
	}

	[Fact]
	public async Task Delivery_StartsTheRelayHiddenForTheTarget()
	{
		using WebhookTestHost host = Host();

		using HttpResponseMessage response = await host.SendGitHubAsync("pay", BODY);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		(string instanceId, string name, string? version, object? input, StartWorkflowOptions? options) = host.Client.LastStart!.Value;
		Assert.Matches("^webhook-pay-[0-9a-f]{64}-1$", instanceId);
		Assert.Equal(("Workflow/EventRelay", "V1"), (name, version));
		Assert.True(options!.IsHidden);

		using JsonDocument relay = JsonDocument.Parse(((PreSerializedPayload)input!).Text!);
		Assert.Equal("order-42", relay.RootElement.GetProperty("instanceId").GetString());
		Assert.Equal("paid", relay.RootElement.GetProperty("eventName").GetString());
		Assert.True(relay.RootElement.GetProperty("data").GetProperty("body").GetProperty("paid").GetBoolean());
	}

	[Fact]
	public async Task Redelivery_HasNoEffect_AlsoAfterTheTargetIsGone()
	{
		using WebhookTestHost host = Host();
		using HttpResponseMessage first = await host.SendGitHubAsync("pay", BODY);
		string relay = host.Client.LastStart!.Value.InstanceId;
		host.Store.SnapshotsById = new Dictionary<string, WorkflowSnapshot> { [relay] = RunFixtures.Snapshot(WorkflowStatus.Completed, relay) };

		using HttpResponseMessage again = await host.SendGitHubAsync("pay", BODY);

		Assert.Equal(HttpStatusCode.OK, again.StatusCode);
		Assert.Equal(1, host.Starts);
	}

	[Fact]
	public async Task Redelivery_AfterAFailedRelay_StartsTheNextAttempt()
	{
		using WebhookTestHost host = Host();
		using HttpResponseMessage first = await host.SendGitHubAsync("pay", BODY);
		string relay = host.Client.LastStart!.Value.InstanceId;
		host.Store.SnapshotsById = new Dictionary<string, WorkflowSnapshot>
		{
			["order-42"] = RunFixtures.Snapshot(WorkflowStatus.Running),
			[relay] = RunFixtures.Snapshot(WorkflowStatus.Failed, relay),
		};

		using HttpResponseMessage again = await host.SendGitHubAsync("pay", BODY);

		Assert.Equal(HttpStatusCode.Accepted, again.StatusCode);
		Assert.Equal(relay[..^1] + "2", host.Client.LastStart!.Value.InstanceId);
	}

	/// <summary>A target that is missing, not of the hook's workflow, an entity or no id at all is answered alike, and nothing is sent.</summary>
	/// <param name="body">The delivery.</param>
	[Theory]
	[InlineData("""{"order":"nothing"}""")]
	[InlineData("""{"order":"payment-1"}""")]
	[InlineData("""{"order":"@Counter@k1"}""")]
	[InlineData("""{"order":42}""")]
	[InlineData("""{"order":"a/b"}""")]
	[InlineData("{}")]
	public async Task Delivery_ToNoTargetOfTheWorkflow_Answers404(string body)
	{
		using WebhookTestHost host = Host();
		WorkflowSnapshot entity = RunFixtures.Snapshot(WorkflowStatus.Running, "@Counter@k1");
		host.Store.SnapshotsById = new Dictionary<string, WorkflowSnapshot>
		{
			["@Counter@k1"] = entity,
			["payment-1"] = new()
			{
				Instance = new WorkflowInstanceId { InstanceId = "payment-1", ExecutionId = "e-1" },
				Name = "Payment",
				Status = WorkflowStatus.Running,
				CreatedTime = entity.CreatedTime,
				LastUpdatedTime = entity.LastUpdatedTime,
			},
		};

		using HttpResponseMessage response = await host.SendGitHubAsync("pay", body);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Equal(0, host.Starts);
	}

	[Theory]
	[InlineData(false, HttpStatusCode.ServiceUnavailable, 0)]
	[InlineData(true, HttpStatusCode.Accepted, 1)]
	public async Task Delivery_NeedsAWorkerThatRunsTheRelay(bool served, HttpStatusCode expected, int starts)
	{
		FakeWorkerRegistryWorkflowStore registry = new()
		{
			SnapshotsById = new Dictionary<string, WorkflowSnapshot> { ["order-42"] = RunFixtures.Snapshot(WorkflowStatus.Running) },
			Workers = served
				? [FakeWorkerRegistryWorkflowStore.Worker("w-1", definitions: [new WorkflowDefinitionDescriptor { Kind = WorkflowDefinitionKind.Workflow, Name = "Workflow/EventRelay", Version = "V1" }])]
				: [],
		};
		using WebhookTestHost host = new(Hook(), services: services => services.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => registry));

		using HttpResponseMessage response = await host.SendGitHubAsync("pay", BODY);

		Assert.Equal(expected, response.StatusCode);
		Assert.Equal(starts, host.Starts);
	}
}
