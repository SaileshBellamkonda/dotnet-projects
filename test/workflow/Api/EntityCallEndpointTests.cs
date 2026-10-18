// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;

using Refit;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the entity call endpoint: what it starts, when it refuses to start anything, who may call it, and that no
/// other route starts the built-in workflow from a caller's own input.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EntityCallEndpointTests
{
	private const string ISSUER = "https://issuer.test";
	private const string AUDIENCE = "workflow-api-tests";

	[Fact]
	public async Task Call_StartsTheEntityCallWorkflow_AndAnswersWithItsInstance()
	{
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(Published(), client);
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		ApiResponse<StartWorkflowResponse> response = await api
			.CallEntityAsync(
				"default",
				"counter",
				"a",
				new CallEntityRequest { Operation = "add", Input = JsonSerializer.SerializeToElement(5) },
				TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		(string startedId, string name, string? version, object? input, StartWorkflowOptions? options) = client.LastStart!.Value;

		// There is no source to take visibility from: the call instance is started with the defaults, so it is visible.
		Assert.Null(options);
		Assert.Equal(startedId, response.Content!.InstanceId);
		Assert.Equal("e-1", response.Content.ExecutionId);
		Assert.EndsWith($"/default/workflows/{startedId}", response.Headers!.Location!.ToString(), StringComparison.Ordinal);
		Assert.Equal(WorkflowConstants.WORKFLOW_ENTITY_CALL_NAME, name);
		Assert.Equal(WorkflowConstants.WORKFLOW_ENTITY_CALL_VERSION, version);

		using JsonDocument call = JsonDocument.Parse(Assert.IsType<PreSerializedPayload>(input).Text!);
		Assert.Equal("@counter@a", call.RootElement.GetProperty("entityId").GetString());
		Assert.Equal("add", call.RootElement.GetProperty("operation").GetString());
		Assert.Equal(5, call.RootElement.GetProperty("input").GetInt32());
	}

	[Theory]
	[InlineData("no registry")]
	[InlineData("no workers")]
	[InlineData("stale publisher")]
	[InlineData("other version")]
	public async Task Call_WithoutAHealthyPublisher_Is501AndStartsNothing(string situation)
	{
		FakeWorkflowStore store = situation switch
		{
			"no registry" => new FakeWorkflowStore(),
			"no workers" => new FakeWorkerRegistryWorkflowStore(),
			"stale publisher" => Published(isStale: true),
			_ => Published(version: "V0"),
		};
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(store, client);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/counter/call/a", UriKind.Relative), new { operation = "add" }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, response.StatusCode);
		Assert.Null(client.LastStart);
	}

	[Theory]
	[InlineData("/v1/api/default/entities/a@b/call/k", """{"operation":"add"}""")]
	[InlineData("/v1/api/default/entities/counter/call/k", """{"operation":" "}""")]
	public async Task Call_WithABadNameOrNoOperation_Is400(string path, string body)
	{
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(Published(), client);
		using HttpClient http = host.CreateClient();
		using StringContent content = new(body, System.Text.Encoding.UTF8, "application/json");

		using HttpResponseMessage response = await http.PostAsync(new Uri(path, UriKind.Relative), content, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(client.LastStart);
	}

	[Theory]
	[InlineData(true, false, HttpStatusCode.Forbidden)]
	[InlineData(false, true, HttpStatusCode.Forbidden)]
	[InlineData(true, true, HttpStatusCode.Accepted)]
	public async Task Call_NeedsBothTheSignalAndTheCreateScope(bool signal, bool create, HttpStatusCode expected)
	{
		List<string> scopes = [];
		if (signal)
		{
			scopes.Add(WorkflowApiPolicies.ENTITIES_SIGNAL);
		}

		if (create)
		{
			scopes.Add(WorkflowApiPolicies.WORKFLOWS_CREATE);
		}

		FakeWorkerRegistryWorkflowStore store = Published();
		FakeWorkflowClient client = new();
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(
			signingKey,
			ISSUER,
			AUDIENCE,
			services =>
			{
				services.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => store);
				services.AddKeyedSingleton<IWorkflowClient>("default", (_, _) => client);
			});
		using HttpClient http = host.CreateClient();
		http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, scopes));

		using HttpResponseMessage response = await http
			.PostAsJsonAsync(new Uri("/v1/api/default/entities/counter/call/a", UriKind.Relative), new { operation = "add" }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
	}

	[Fact]
	public async Task Start_OfTheEntityCallWorkflow_IsRefused()
	{
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(Published(), client);
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		ApiResponse<StartWorkflowResponse> response = await api
			.StartWorkflowAsync("default", new StartWorkflowRequest { Name = WorkflowConstants.WORKFLOW_ENTITY_CALL_NAME }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(client.LastStart);
	}

	[Fact]
	public async Task Restart_OfAnEntityCall_IsRefused()
	{
		FakeWorkflowStore store = new()
		{
			Snapshot = new WorkflowSnapshot
			{
				Instance = new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = "e-1" },
				Name = WorkflowConstants.WORKFLOW_ENTITY_CALL_NAME,
				Status = WorkflowStatus.Failed,
			},
		};
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(store, client);
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		ApiResponse<StartWorkflowResponse> response = await api
			.RestartWorkflowAsync(
				"default",
				"inst-1",
				new RestartWorkflowRequest { OverrideInput = true, Input = JsonSerializer.SerializeToElement(new { entityId = "@counter@a", operation = "delete" }) },
				TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
		Assert.Null(client.LastStart);
	}

	[Fact]
	public async Task TheEntityCallWorkflow_IsNotListedAsADefinition_AndDiscoveryReportsTheCall()
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(Published());
		using HttpClient http = host.CreateClient();

		string definitions = await http.GetStringAsync(new Uri("/v1/api/default/definitions", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		string entrypoint = await http.GetStringAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal("[]", definitions);
		using JsonDocument document = JsonDocument.Parse(entrypoint);
		Assert.True(document.RootElement.GetProperty("features").GetProperty(WorkflowApiFeatureNames.ENTITY_CALL).GetBoolean());
	}

	private static FakeWorkerRegistryWorkflowStore Published(bool isStale = false, string version = WorkflowConstants.WORKFLOW_ENTITY_CALL_VERSION)
		=> new()
		{
			Workers =
			[
				FakeWorkerRegistryWorkflowStore.Worker(
					"a",
					isStale,
					definitions:
					[
						new WorkflowDefinitionDescriptor
						{
							Kind = WorkflowDefinitionKind.Workflow,
							Name = WorkflowConstants.WORKFLOW_ENTITY_CALL_NAME,
							Version = version,
						},
					]),
			],
		};
}
