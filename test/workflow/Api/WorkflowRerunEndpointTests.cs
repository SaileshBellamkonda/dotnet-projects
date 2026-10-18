// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.IdentityModel.Tokens;

using Refit;

// Aliased rather than imported: that namespace's contract names collide with the client's.
using WorkflowApiFeatures = GoldBull.Workflow.Api.Contracts.WorkflowApiFeatures;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves running again from a task over HTTP: the preview, the queued request, and that both refuse alike.
/// </summary>
/// <remarks>The client is the engine's own over a fake store, so the rule applied is the real one.</remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowRerunEndpointTests
{
	private const string ISSUER = "https://issuer.test";
	private const string AUDIENCE = "workflow-api-tests";
	private const string RERUN_ROUTE = "/v1/api/default/workflows/inst-1/rerun";

	/// <summary>The sequence number of the record that scheduled step <c>B</c> in <see cref="History"/>.</summary>
	private const long PICKED = 7;

	private static readonly DateTime _deadline = new(2999, 1, 1, 0, 0, 0, DateTimeKind.Utc);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Preview_ListsWhatRunningAgainWouldDo_AndSendsNothing()
	{
		FakeWorkflowStore store = Store();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = Host(factory, store);
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		ApiResponse<RerunPreviewResponse> response = await api
			.PreviewRerunWorkflowAsync("default", "inst-1", "e-1", PICKED, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		RerunPreviewResponse preview = response.Content!;
		Assert.Equal(
			[(PICKED, "StepScheduled", "B"), (12L, "ApprovalRequested", "ops")],
			preview.TasksToRun.Select(task => (task.SequenceNumber, task.Kind, task.Name)));
		Assert.Equal(["go"], preview.EventsToDeliver);
		Assert.Equal(["@counter@a"], preview.LocksToRelease);

		RerunTimerResponse[] timers = [.. preview.TimersToSet];
		Assert.Equal(2, timers.Length);
		Assert.Equal("wake", timers[0].EventName);
		Assert.False(timers[0].IsExecutionDeadline);
		Assert.Null(timers[0].FireAt);
		Assert.True(timers[1].IsExecutionDeadline);
		Assert.Equal(new DateTimeOffset(_deadline), timers[1].FireAt!.Value);

		Assert.Null(store.LastSentMessages);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rerun_QueuesARequestThatRevivesTheFinishedInstance()
	{
		FakeWorkflowStore store = Store();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = Host(factory, store);
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		ApiResponse<string> response = await api
			.RerunWorkflowAsync(
				"default",
				"inst-1",
				new RerunWorkflowRequest { ExpectedExecutionId = "e-1", SequenceNumber = PICKED, Reason = "bad data" },
				TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		WorkflowOutboundMessage sent = Assert.Single(store.LastSentMessages!);
		Assert.True(sent.RevivesForRerun);
		WorkflowMessage message = (WorkflowMessage)JsonPayloadSerializer.Default.Deserialize(sent.Payload, typeof(WorkflowMessage))!;
		ExecutionRerunRecord rerun = Assert.IsType<ExecutionRerunRecord>(message.Event);
		Assert.Equal(PICKED, rerun.FromSequenceNumber);
		Assert.Equal("e-1", rerun.ExpectedExecutionId);
		Assert.Equal("bad data", rerun.Reason);
	}

	[Theory]
	[InlineData(WorkflowStatus.Running, "e-1", PICKED, true, HttpStatusCode.Conflict, nameof(WorkflowRerunRefusal.NotFinished))]
	[InlineData(WorkflowStatus.Completed, "e-0", PICKED, true, HttpStatusCode.Conflict, nameof(WorkflowRerunRefusal.StaleExecution))]
	[InlineData(WorkflowStatus.Completed, "e-1", 6L, true, HttpStatusCode.Conflict, nameof(WorkflowRerunRefusal.NotATask))]
	[InlineData(WorkflowStatus.Completed, "e-1", PICKED, false, HttpStatusCode.NotImplemented, nameof(WorkflowRerunRefusal.RerunUnsupported))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARefusal_IsTheSameProblem_ForThePreviewAndTheRequest_AndSendsNothing(
		WorkflowStatus status,
		string expectedExecutionId,
		long sequenceNumber,
		bool canRevive,
		HttpStatusCode expected,
		string refusal)
	{
		FakeWorkflowStore store = Store(status);
		store.CanReviveForRerun = canRevive;
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = Host(factory, store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage preview = await PreviewAsync(http, expectedExecutionId, sequenceNumber).ConfigureAwait(true);
		using HttpResponseMessage sent = await RerunAsync(http, new { expectedExecutionId, sequenceNumber }).ConfigureAwait(true);

		await AssertRefusedAsync(preview, expected, refusal).ConfigureAwait(true);
		await AssertRefusedAsync(sent, expected, refusal).ConfigureAwait(true);
		Assert.Null(store.LastSentMessages);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnUnknownInstance_Is404()
	{
		FakeWorkflowStore store = new() { CanReviveForRerun = true };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = Host(factory, store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage preview = await PreviewAsync(http, "e-1", PICKED).ConfigureAwait(true);
		using HttpResponseMessage sent = await RerunAsync(http, new { expectedExecutionId = "e-1", sequenceNumber = PICKED }).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, preview.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, sent.StatusCode);
		Assert.Null(store.LastSentMessages);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AStoreThatCannotBeUsedAsItIsSetUp_Is501_WithoutTheProvidersText()
	{
		// The HTTP store finds out only on sending that its server cannot deliver the request.
		FakeWorkflowStore store = Store();
		store.SendMessagesException = new WorkflowStoreConfigurationException("provider detail");
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = Host(factory, store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage sent = await RerunAsync(http, new { expectedExecutionId = "e-1", sequenceNumber = PICKED }).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, sent.StatusCode);
		string body = await sent.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.DoesNotContain("provider detail", body, StringComparison.Ordinal);

		store.GetWorkflowStateException = new WorkflowStoreConfigurationException("provider detail");
		using HttpResponseMessage preview = await PreviewAsync(http, "e-1", PICKED).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, preview.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AClientThatCannotRunAgain_Is501()
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndClient(Store(), new FakeWorkflowClient());
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage preview = await PreviewAsync(http, "e-1", PICKED).ConfigureAwait(true);
		using HttpResponseMessage sent = await RerunAsync(http, new { expectedExecutionId = "e-1", sequenceNumber = PICKED }).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, preview.StatusCode);
		Assert.Equal(HttpStatusCode.NotImplemented, sent.StatusCode);
	}

	[Theory]
	[InlineData("""{"sequenceNumber":7}""")]
	[InlineData("""{"expectedExecutionId":"e-1"}""")]
	[InlineData("""{"expectedExecutionId":" ","sequenceNumber":7}""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rerun_AnIncompleteRequest_Is400_AndSendsNothing(string body)
	{
		FakeWorkflowStore store = Store();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = Host(factory, store);
		using HttpClient http = host.CreateClient();
		using JsonDocument document = JsonDocument.Parse(body);

		using HttpResponseMessage response = await RerunAsync(http, document.RootElement).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastSentMessages);
	}

	[Theory]
	[InlineData(WorkflowApiPolicies.WORKFLOWS_READ, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden)]
	[InlineData(WorkflowApiPolicies.WORKFLOWS_CONTROL, HttpStatusCode.Forbidden, HttpStatusCode.Accepted)]
	[InlineData(WorkflowApiPolicies.WORKFLOWS_READ + " " + WorkflowApiPolicies.WORKFLOWS_CONTROL, HttpStatusCode.OK, HttpStatusCode.Accepted)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ThePreview_NeedsTheReadAndTheControlScope_AndTheRequestTheControlScope(string scopes, HttpStatusCode previewStatus, HttpStatusCode rerunStatus)
	{
		ArgumentNullException.ThrowIfNull(scopes);
		FakeWorkflowStore store = Store();
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, ISSUER, AUDIENCE, services =>
		{
			services.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => store);
			services.AddKeyedSingleton<IWorkflowClient>("default", (_, _) => new WorkflowClient(store));
		});
		using HttpClient http = host.CreateClient();
		http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, scopes.Split(' ')));

		using HttpResponseMessage preview = await PreviewAsync(http, "e-1", PICKED).ConfigureAwait(true);
		using HttpResponseMessage sent = await RerunAsync(http, new { expectedExecutionId = "e-1", sequenceNumber = PICKED }).ConfigureAwait(true);

		Assert.Equal(previewStatus, preview.StatusCode);
		Assert.Equal(rerunStatus, sent.StatusCode);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Entrypoint_ReportsRunningAgain_OnlyWhenTheStoreCanReviveForIt(bool canRevive)
	{
		FakeWorkflowStore store = new() { CanReviveForRerun = canRevive };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		using JsonDocument document = JsonDocument.Parse(
			await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal(canRevive, document.RootElement.GetProperty("features").GetProperty(WorkflowApiFeatures.WORKFLOW_RERUN).GetBoolean());

		// The client's copy is what a UI looks the flag up by.
		Assert.Equal(WorkflowApiFeatures.WORKFLOW_RERUN, WorkflowApiFeatureNames.WORKFLOW_RERUN);
	}

	private static WebApplicationFactory<Program> Host(WorkflowApiFactory factory, FakeWorkflowStore store)
		=> factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
		{
			services.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => store);
			services.AddKeyedSingleton<IWorkflowClient>("default", (_, _) => new WorkflowClient(store));
		}));

	private static Task<HttpResponseMessage> PreviewAsync(HttpClient http, string expectedExecutionId, long sequenceNumber)
		=> http.GetAsync(
			new Uri(string.Create(CultureInfo.InvariantCulture, $"{RERUN_ROUTE}/preview?expectedExecutionId={expectedExecutionId}&sequenceNumber={sequenceNumber}"), UriKind.Relative),
			TestContext.Current.CancellationToken);

	private static Task<HttpResponseMessage> RerunAsync<TBody>(HttpClient http, TBody body)
		=> http.PostAsJsonAsync(new Uri(RERUN_ROUTE, UriKind.Relative), body, TestContext.Current.CancellationToken);

	private static async Task AssertRefusedAsync(HttpResponseMessage response, HttpStatusCode expected, string refusal)
	{
		Assert.Equal(expected, response.StatusCode);
		using JsonDocument problem = JsonDocument.Parse(
			await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal(refusal, problem.RootElement.GetProperty("refusal").GetString());
	}

	private static FakeWorkflowStore Store(WorkflowStatus status = WorkflowStatus.Completed) => new()
	{
		Snapshot = new WorkflowSnapshot
		{
			Instance = new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = "e-1" },
			Name = "Payroll",
			Status = status,
		},
		History = History(),
		CanReviveForRerun = true,
	};

	/// <summary>A completed run: step <c>A</c>, then step <c>B</c>, then an event, a lock never left and an approval.</summary>
	private static WorkflowHistoryEnvelope[] History()
	{
		WorkflowEvent[] history =
		[
			new TurnStartedRecord { EventId = -1 },
			new ExecutionStartedRecord { EventId = -1, Name = "Payroll", Instance = new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = "e-1" } },
			new StepScheduledRecord { EventId = 0, Name = "A" },
			new TimerCreatedRecord { EventId = 1, FireAt = _deadline, EventName = "wake" },
			new TimerCreatedRecord { EventId = 2, FireAt = _deadline, IsExecutionDeadline = true },
			new TurnStartedRecord { EventId = -1 },
			new StepCompletedRecord { EventId = -1, TaskScheduledId = 0 },
			new StepScheduledRecord { EventId = 3, Name = "B" },
			new TurnStartedRecord { EventId = -1 },
			new StepCompletedRecord { EventId = -1, TaskScheduledId = 3 },
			new EventRaisedRecord { EventId = -1, Name = "go" },
			new EntityLockRequestedRecord { EventId = 4, LockSet = ["@counter@a"], ReplyToInstanceId = "inst-1", TaskScheduledId = 4 },
			new ApprovalRequestedRecord
			{
				EventId = 5,
				ApprovalId = "approval-1",
				GroupName = "ops",
				Description = "Ship it",
				Timeout = TimeSpan.FromHours(1),
				ExpiresAt = _deadline,
			},
			new ExecutionCompletedRecord { EventId = 6, Status = WorkflowStatus.Completed },
		];

		return [.. history.Select(static (recorded, index) => new WorkflowHistoryEnvelope { SequenceNumber = index, Payload = JsonPayloadSerializer.Default.Serialize(recorded)! })];
	}
}
