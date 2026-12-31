// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using GoldBull.Workflow.Schedules;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Which fairness key a start or a schedule gets. A caller does not choose it unless the host allows that, a restart keeps
/// the instance's own, and a webhook takes the one of its hook and nothing from the delivery.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
	Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowFairnessKeyEndpointTests
{
	private const string START = """{"name":"Order","fairnessKey":"from-body"}""";
	private const string CREATE = """{"id":"new","workflowName":"Order","cron":"0 2 * * *","fairnessKey":"from-body"}""";

	[Theory]
	[InlineData(false, null, START, null)]
	[InlineData(false, "resolved", START, "resolved")]
	[InlineData(false, "", START, null)]
	[InlineData(true, null, START, "from-body")]
	[InlineData(true, "resolved", START, "from-body")]
	[InlineData(true, "resolved", """{"name":"Order"}""", "resolved")]
	[InlineData(true, "resolved", """{"name":"Order","fairnessKey":""}""", "resolved")]
	public async Task Start_TakesTheKeyTheHostAllows(bool allowCallerKey, string? resolved, string body, string? expected)
	{
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(Settings(allowCallerKey));
		using WebApplicationFactory<Program> host = WithResolver(factory.WithStoreAndClient(new FakeWorkflowStore(), client), resolved);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, HttpMethod.Post, "default/workflows", body).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.Equal(expected, client.LastStart!.Value.Options?.FairnessKey);
	}

	[Fact]
	public async Task Start_WithAKeyThatIsTooLong_Is400()
	{
		using WorkflowApiFactory factory = new(Settings(allowCallerKey: true));
		using WebApplicationFactory<Program> host = factory.WithStore(new FakeScheduleWorkflowStore());
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(
			http,
			HttpMethod.Post,
			"default/workflows",
			$$"""{"name":"Order","fairnessKey":"{{new string('k', 201)}}"}""").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}

	[Theory]
	[InlineData(false, null)]
	[InlineData(true, "resolved")]
	public async Task Restart_KeepsTheKeyOfTheInstance(bool allowCallerKey, string? resolved)
	{
		// No tags and not hidden, so that the key alone has to bring the start options along.
		FakeWorkflowStore store = new()
		{
			Snapshot = new WorkflowSnapshot
			{
				Instance = new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = "e-1" },
				Name = "Order",
				Status = WorkflowStatus.Completed,
				FairnessKey = "tenant-a",
			},
		};
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(Settings(allowCallerKey));
		using WebApplicationFactory<Program> host = WithResolver(factory.WithStoreAndClient(store, client), resolved);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, HttpMethod.Post, "default/workflows/inst-1/restart", """{"overrideInput":true}""")
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.Equal("tenant-a", client.LastStart!.Value.Options?.FairnessKey);
	}

	[Theory]
	[InlineData(false, null, null)]
	[InlineData(false, "resolved", "resolved")]
	[InlineData(true, null, "from-body")]
	[InlineData(true, "resolved", "from-body")]
	public async Task ScheduleCreate_StoresTheKeyTheHostAllows(bool allowCallerKey, string? resolved, string? expected)
	{
		FakeScheduleWorkflowStore store = new();
		using WorkflowApiFactory factory = new(Settings(allowCallerKey));
		using WebApplicationFactory<Program> host = WithResolver(factory.WithStore(store), resolved);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, HttpMethod.Post, "default/schedules", CREATE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.Equal(expected, store.Schedules["new"].Definition.FairnessKey);
	}

	// Without the option a caller cannot send the key back, so the stored one stays unless the resolver names one. With
	// the option the definition is replaced as sent, as every other member of it is.
	[Theory]
	[InlineData(false, null, "from-body", "stored")]
	[InlineData(false, null, null, "stored")]
	[InlineData(false, "resolved", "from-body", "resolved")]
	[InlineData(true, null, "from-body", "from-body")]
	[InlineData(true, "resolved", "from-body", "from-body")]
	[InlineData(true, "resolved", null, "resolved")]
	[InlineData(true, null, null, null)]
	public async Task ScheduleUpdate_StoresTheKeyTheHostAllows(bool allowCallerKey, string? resolved, string? sent, string? expected)
	{
		FakeScheduleWorkflowStore store = new();
		using WorkflowApiFactory factory = new(Settings(allowCallerKey));
		using WebApplicationFactory<Program> host = WithResolver(factory.WithStore(store), resolved);
		using HttpClient http = host.CreateClient();
		using HttpResponseMessage created = await SendAsync(http, HttpMethod.Post, "default/schedules", CREATE).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.Created, created.StatusCode);
		store.SetFairnessKey("new", "stored");
		string update = JsonSerializer.Serialize(new
		{
			revision = 1,
			definition = new { id = "new", workflowName = "Order", interval = "00:05:00", fairnessKey = sent },
		});

		using HttpResponseMessage response = await SendAsync(http, HttpMethod.Put, "default/schedules/new", update).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(expected, store.Schedules["new"].Definition.FairnessKey);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Entrypoint_SaysWhetherTheCallerMaySetTheKey(bool allowCallerKey)
	{
		using WorkflowApiFactory factory = new(Settings(allowCallerKey));
		using WebApplicationFactory<Program> host = factory.WithStore(new FakeWorkflowStore());
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, HttpMethod.Get, "default", body: null).ConfigureAwait(true);
		using JsonDocument entrypoint = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));

		Assert.Equal(allowCallerKey, entrypoint.RootElement.GetProperty("features").GetProperty("workflow.fairnessKey").GetBoolean());
	}

	[Theory]
	[InlineData("tenant-a")]
	[InlineData(null)]
	public async Task Webhook_Start_CarriesTheKeyOfTheHook_AndNoneFromTheDelivery(string? configured)
	{
		using WebhookTestHost host = new(
			new Dictionary<string, string?>
			{
				["orders:Scheme"] = "GitHub",
				["orders:FairnessKey"] = configured,
				["orders:Input"] = "body",
				["orders:AllowedHeaders:0"] = "X-Fairness-Key",
			});

		using HttpResponseMessage response = await host.SendGitHubAsync(
			"orders",
			"""{"fairnessKey":"from-body"}""",
			headers: ("X-Fairness-Key", "from-header")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		Assert.Equal(configured, host.Client.LastStart!.Value.Options?.FairnessKey);
	}

	[Fact]
	public async Task Webhook_RaisedEvent_CarriesTheKeyOfTheHookOnTheRelay()
	{
		using WebhookTestHost host = new(
			new Dictionary<string, string?>
			{
				["orders:Scheme"] = "GitHub",
				["orders:Action"] = "RaiseEvent",
				["orders:EventName"] = "paid",
				["orders:InstanceIdExpression"] = "body.id",
				["orders:FairnessKey"] = "tenant-a",
			},
			services: static services => services.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => new FakeWorkerRegistryWorkflowStore
			{
				SnapshotsById = new Dictionary<string, WorkflowSnapshot> { ["order-42"] = RunFixtures.Snapshot(WorkflowStatus.Running) },
				Workers =
				[
					FakeWorkerRegistryWorkflowStore.Worker("w-1", definitions:
					[
						new WorkflowDefinitionDescriptor { Kind = WorkflowDefinitionKind.Workflow, Name = WorkflowConstants.WORKFLOW_EVENT_RELAY_NAME, Version = WorkflowConstants.WORKFLOW_EVENT_RELAY_VERSION },
					]),
				],
			}));

		using HttpResponseMessage response = await host.SendGitHubAsync("orders", """{"id":"order-42","fairnessKey":"from-body"}""").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		StartWorkflowOptions options = host.Client.LastStart!.Value.Options!;
		Assert.True(options.IsHidden);
		Assert.Equal("tenant-a", options.FairnessKey);
	}

	[Fact]
	public async Task ConnectorTest_CarriesTheKeyOfTheCaller()
	{
		using ConnectorTestHost host = new(fairnessKeys: new FixedFairnessKey("tenant-a"));
		await host.AddWorkerAsync("orders").ConfigureAwait(true);
		await host.SeedAsync().ConfigureAwait(true);

		ConnectorAnswer answer = await host.SendAsync(
			HttpMethod.Post,
			"default/connectors/crm/versions/1/operations/get/test",
			body: """{"connection":"crm-prod","arguments":{}}""").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, answer.Status);
		Assert.Equal("tenant-a", host.Client.LastStart!.Value.Options?.FairnessKey);
	}

	private static Dictionary<string, string?> Settings(bool allowCallerKey)
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:EnableSchedules"] = "true";
		settings["WorkflowApi:AllowCallerFairnessKey"] = allowCallerKey ? "true" : "false";
		return settings;
	}

	// A null key stands for a host that registers no resolver.
	private static WebApplicationFactory<Program> WithResolver(WebApplicationFactory<Program> host, string? key)
		=> key is null
			? host
			: host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<IWorkflowFairnessKeyResolver>(new FixedFairnessKey(key))));

	private static async Task<HttpResponseMessage> SendAsync(HttpClient http, HttpMethod method, string route, string? body)
	{
		using HttpRequestMessage request = new(method, new Uri($"/v1/api/{route}", UriKind.Relative));
		if (body is not null)
		{
			request.Content = new StringContent(body, Encoding.UTF8, "application/json");
		}

		return await http.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private sealed class FixedFairnessKey(string key) : IWorkflowFairnessKeyResolver
	{
		public Task<string?> GetFairnessKeyAsync(ClaimsPrincipal caller, string taskHub, CancellationToken cancellationToken = default)
			=> Task.FromResult<string?>(key);
	}
}
