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
/// Proves restart: what a new instance carries over from the one it was made from, and every reason to refuse.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowRestartEndpointTests
{
	private const string ISSUER = "https://issuer.test";
	private const string AUDIENCE = "workflow-api-tests";
	private const string ORIGINAL_INPUT = """{"n":123456789012345678901234567890}""";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Restart_StartsANewInstance_WithTheOriginalNameVersionInputAndTags()
	{
		FakeWorkflowStore store = new() { Snapshot = Finished(), History = History(ORIGINAL_INPUT) };
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(store, client);
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		ApiResponse<StartWorkflowResponse> response = await api
			.RestartWorkflowAsync("default", "inst-1", new RestartWorkflowRequest(), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		string newInstanceId = response.Content!.InstanceId;
		Assert.NotEqual("inst-1", newInstanceId);
		Assert.EndsWith($"/default/workflows/{newInstanceId}", response.Headers!.Location!.ToString(), StringComparison.Ordinal);

		(string startedId, string name, string? version, object? input, StartWorkflowOptions? options) = client.LastStart!.Value;
		Assert.Equal(newInstanceId, startedId);
		Assert.Equal("Payroll", name);
		Assert.Equal("V2", version);
		Assert.Equal(ORIGINAL_INPUT, Assert.IsType<PreSerializedPayload>(input).Text);

		// Tags carry over; the original run's start time and deadline do not, and nothing is ever replaced.
		Assert.NotNull(options);
		Assert.Equal("prod", options.Tags!["env"]);
		Assert.Null(options.StartAt);
		Assert.Null(options.Deadline);
		Assert.Null(options.ReuseIfStatus);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Restart_WithOverrideInput_UsesItUnderTheChosenId()
	{
		FakeWorkflowStore store = new() { Snapshot = Finished(), History = History(ORIGINAL_INPUT) };
		FakeWorkflowClient client = new();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(store, client);
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		ApiResponse<StartWorkflowResponse> response = await api
			.RestartWorkflowAsync(
				"default",
				"inst-1",
				new RestartWorkflowRequest { OverrideInput = true, Input = JsonSerializer.SerializeToElement(new { n = 2 }), NewInstanceId = "inst-2" },
				TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.Equal("inst-2", response.Content!.InstanceId);
		Assert.Equal("""start:inst-2:{"n":2}:tags=1:startAt=<null>:reuseIfStatus=<null>""", Assert.Single(client.Calls));
	}

	[Theory]
	[InlineData(true, true)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(false, false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Restart_KeepsWhetherTheSourceIsHidden(bool hidden, bool tagged)
	{
		WorkflowSnapshot source = Finished() with { IsHidden = hidden };
		FakeWorkflowStore store = new() { Snapshot = tagged ? source : source with { Tags = null }, History = History(ORIGINAL_INPUT) };
		FakeWorkflowClient client = new();

		using HttpResponseMessage response = await PostRestartAsync(store, client, "inst-1", new { }).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		StartWorkflowOptions? options = client.LastStart!.Value.Options;
		Assert.Equal(hidden, options?.IsHidden ?? false);
		Assert.Equal(tagged ? 1 : 0, options?.Tags?.Count ?? 0);

		// A visible source with nothing to carry over is started as plainly as before.
		Assert.Equal(hidden || tagged, options is not null);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Restart_AnUnknownInstance_Is404()
	{
		using HttpResponseMessage response = await PostRestartAsync(new FakeWorkflowStore(), new FakeWorkflowClient(), "inst-1", new { }).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Theory]
	[InlineData(WorkflowStatus.Running)]
	[InlineData(WorkflowStatus.Pending)]
	[InlineData(WorkflowStatus.Suspended)]
	[InlineData(WorkflowStatus.ContinuedAsNew)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Restart_AnInstanceThatHasNotFinished_Is409(WorkflowStatus status)
	{
		FakeWorkflowStore store = new() { Snapshot = Finished(status), History = History(ORIGINAL_INPUT) };
		FakeWorkflowClient client = new();

		using HttpResponseMessage response = await PostRestartAsync(store, client, "inst-1", new { }).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Restart_ASubWorkflow_Is409(bool parentOnTheState)
	{
		// The history alone names the parent for a row written before the parent columns were filled.
		ParentWorkflowInfo parent = new() { TaskScheduleId = 1, Instance = new WorkflowInstanceId { InstanceId = "parent", ExecutionId = "p-1" } };
		FakeWorkflowStore store = new()
		{
			Snapshot = parentOnTheState ? Finished() with { Parent = parent } : Finished(),
			History = History(ORIGINAL_INPUT, parentOnTheState ? null : parent),
		};
		FakeWorkflowClient client = new();

		using HttpResponseMessage response = await PostRestartAsync(store, client, "inst-1", new { }).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Restart_AnEntity_Is409()
	{
		FakeWorkflowStore store = new() { Snapshot = Finished(), History = History(ORIGINAL_INPUT) };
		FakeWorkflowClient client = new();

		using HttpResponseMessage response = await PostRestartAsync(store, client, "@counter@a", new { }).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Restart_WithNoRecordedHistory_Is409_UnlessTheInputIsSupplied()
	{
		// With nothing recorded the original input is unknown, and starting with none would be a silent change.
		FakeWorkflowStore store = new() { Snapshot = Finished(), History = [] };
		FakeWorkflowClient client = new();

		using HttpResponseMessage refused = await PostRestartAsync(store, client, "inst-1", new { }).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
		Assert.Empty(client.Calls);

		using HttpResponseMessage accepted = await PostRestartAsync(store, client, "inst-1", new { overrideInput = true, input = 7, newInstanceId = "inst-2" }).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
		Assert.Equal("start:inst-2:7:tags=1:startAt=<null>:reuseIfStatus=<null>", Assert.Single(client.Calls));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Restart_ToATakenId_Is409()
	{
		FakeWorkflowStore store = new() { Snapshot = Finished(), History = History(ORIGINAL_INPUT) };
		FakeWorkflowClient client = new() { StartFailure = new WorkflowInstanceAlreadyExistsException("taken") };

		using HttpResponseMessage response = await PostRestartAsync(store, client, "inst-1", new { newInstanceId = "taken" }).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
	}

	[Theory]
	[InlineData("""{"input":{"n":1}}""")]
	[InlineData("""{"newInstanceId":"inst-1"}""")]
	[InlineData("""{"newInstanceId":"@counter@a"}""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Restart_AnUnusableRequest_Is400_AndStartsNothing(string body)
	{
		FakeWorkflowStore store = new() { Snapshot = Finished(), History = History(ORIGINAL_INPUT) };
		FakeWorkflowClient client = new();
		using JsonDocument document = JsonDocument.Parse(body);

		using HttpResponseMessage response = await PostRestartAsync(store, client, "inst-1", document.RootElement).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Theory]
	[InlineData(WorkflowApiPolicies.WORKFLOWS_CREATE, HttpStatusCode.Forbidden)]
	[InlineData(WorkflowApiPolicies.WORKFLOWS_CONTROL, HttpStatusCode.Forbidden)]
	[InlineData(WorkflowApiPolicies.WORKFLOWS_CREATE + " " + WorkflowApiPolicies.WORKFLOWS_CONTROL, HttpStatusCode.Created)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Restart_NeedsBothTheCreateAndTheControlScope(string scopes, HttpStatusCode expected)
	{
		ArgumentNullException.ThrowIfNull(scopes);
		FakeWorkflowStore store = new() { Snapshot = Finished(), History = History(ORIGINAL_INPUT) };
		FakeWorkflowClient client = new();
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, ISSUER, AUDIENCE, services =>
		{
			services.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => store);
			services.AddKeyedSingleton<IWorkflowClient>("default", (_, _) => client);
		});
		using HttpClient http = host.CreateClient();
		http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
			"Bearer",
			JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, scopes.Split(' ')));

		using HttpResponseMessage response = await http
			.PostAsJsonAsync(new Uri("/v1/api/default/workflows/inst-1/restart", UriKind.Relative), new { }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
	}

	private static async Task<HttpResponseMessage> PostRestartAsync<TBody>(FakeWorkflowStore store, FakeWorkflowClient client, string instanceId, TBody body)
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(store, client);
		using HttpClient http = host.CreateClient();

		return await http
			.PostAsJsonAsync(new Uri($"/v1/api/default/workflows/{instanceId}/restart", UriKind.Relative), body, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
	}

	private static WorkflowSnapshot Finished(WorkflowStatus status = WorkflowStatus.Failed) => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = "e-1" },
		Name = "Payroll",
		Version = "V2",
		Status = status,
		Tags = new Dictionary<string, string>(StringComparer.Ordinal) { ["env"] = "prod" },
		ScheduledStartTime = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
	};

	/// <summary>The start of a recorded history, with the start record behind the turn marker as the engine writes it.</summary>
	private static WorkflowHistoryEnvelope[] History(string input, ParentWorkflowInfo? parent = null) =>
	[
		Envelope(0, new TurnStartedRecord { EventId = -1 }),
		Envelope(1, new ExecutionStartedRecord { EventId = -1, Name = "Payroll", Version = "V2", Input = input, Parent = parent }),
	];

	private static WorkflowHistoryEnvelope Envelope(long sequenceNumber, WorkflowEvent record)
		=> new() { SequenceNumber = sequenceNumber, Payload = JsonPayloadSerializer.Default.Serialize(record)! };
}
