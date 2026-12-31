// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Contracts;

using Microsoft.AspNetCore.Mvc.Testing;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves what a write answers when the hub is deleted under it: the store refuses with
/// <see cref="HubNotFoundException"/>, and every route that can meet that answers <c>404</c> with problem details.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeletedHubEndpointTests
{
	private const string MESSAGE = "Hub default was deleted while this call waited for it; nothing was written.";

	private static readonly DateTime _now = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

	/// <summary>Gets one case for each route that reaches a write the store can refuse for a deleted hub.</summary>
	public static TheoryData<string> Routes => new()
	{
		"store/create-workflow",
		"store/send-messages",
		"store/send-messages/rerun",
		"store/send-messages/limits",
		"store/logs",
		"store/workers/register",
		"admin/keys",
		"workflows",
		"workflows/inst-1/raiseEvent/approved",
	};

	[Theory]
	[MemberData(nameof(Routes))]
	public async Task AWriteThatFindsTheHubDeleted_Is404WithProblemDetails(string route)
	{
		using HttpResponseMessage response = await PostToADeletedHubAsync(route).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
	}

	/// <summary>
	/// A client takes a bare <c>404</c> of some of these routes for a server that has no such route, so the store plane marks
	/// the one that means a deleted hub.
	/// </summary>
	[Theory]
	[InlineData("store/create-workflow")]
	[InlineData("store/send-messages")]
	[InlineData("store/send-messages/rerun")]
	[InlineData("store/send-messages/limits")]
	[InlineData("store/logs")]
	[InlineData("store/workers/register")]
	public async Task AStoreRouteThatFindsTheHubDeleted_NamesTheProblemType(string route)
	{
		using HttpResponseMessage response = await PostToADeletedHubAsync(route).ConfigureAwait(true);

		using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal("urn:goldbull:workflow:hub-not-found", problem.RootElement.GetProperty("type").GetString());
	}

	/// <summary>Posts to a route of a host whose stores refuse every write for a deleted hub.</summary>
	private static async Task<HttpResponseMessage> PostToADeletedHubAsync(string route)
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:EnableStore"] = "true";
		settings["WorkflowApi:EnableAdmin"] = "true";
		using WorkflowApiFactory factory = new(settings);
		using WebApplicationFactory<Program> host = route switch
		{
			"store/logs" => factory.WithStore(new FakeLogWorkflowStore { AppendException = new HubNotFoundException(MESSAGE) }),
			"store/workers/register" => factory.WithStore(new FakeWorkerRegistryWorkflowStore { RegisterException = new HubNotFoundException(MESSAGE) }),
			"admin/keys" => factory.WithStoreAndApiKeyStore(new FakeWorkflowStore(), new FakeApiKeyStore { CreateException = new HubNotFoundException(MESSAGE) }),
			_ => factory.WithStore(new FakeWorkflowStore
			{
				CanReviveForRerun = true,
				SupportsStepLimits = true,
				CreateWorkflowException = new HubNotFoundException(MESSAGE),
				SendMessagesException = new HubNotFoundException(MESSAGE),
			}),
		};
		using HttpClient http = host.CreateClient();

		return await http.PostAsJsonAsync(
			new Uri($"/v1/api/default/{route}", UriKind.Relative),
			Body(route),
			TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private static object Body(string route) => route switch
	{
		"store/create-workflow" => new CreateWorkflowRequest
		{
			InstanceId = "inst-1",
			ExecutionId = "exec-1",
			ExecutionCreatedAt = _now,
			Name = "Greeter",
			Version = string.Empty,
			StartMessagePayload = "{}",
			DedupeStatuses = [],
		},
		"store/logs" => new WorkflowLogAppendRequest
		{
			InstanceId = "inst-1",
			ExecutionId = "exec-1",
			Entries = [],
			MaxEntryBytes = 100,
			MaxEntriesPerExecution = 100,
		},
		"store/workers/register" => new WorkflowWorkerRegistration { WorkerId = "worker-1", HeartbeatInterval = TimeSpan.FromSeconds(30), Definitions = [] },
		"admin/keys" => new CreateApiKeyRequest { Name = "worker-1", Scopes = "workflow.store" },
		"workflows" => new { name = "Greeter" },
		"workflows/inst-1/raiseEvent/approved" => new { approved = true },
		_ => new[] { new WorkflowOutboundMessage { TargetInstanceId = "inst-1", Payload = "{}" } },
	};
}
