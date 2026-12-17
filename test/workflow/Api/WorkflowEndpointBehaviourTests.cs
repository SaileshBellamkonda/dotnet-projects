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
public sealed partial class WorkflowEndpointBehaviourTests
{
	private static readonly string[] _cleanupInstanceIds = ["@e@1", "@e@2"];
	private static readonly string[] _noInstanceIds = [];
	private static readonly string[] _blankInstanceIds = [" "];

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
