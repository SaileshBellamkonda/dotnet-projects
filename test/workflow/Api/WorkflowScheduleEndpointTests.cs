// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using GoldBull.Workflow.Api.Security;
using GoldBull.Workflow.Schedules;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the schedule management and preview routes: they are there only when a host maps them, each needs its policy,
/// and each refusal has its own status.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
	Justification = "Underscores improve readability in test method names, and UPPER_SNAKE_CASE is this repository's constant style.")]
public sealed class WorkflowScheduleEndpointTests
{
	private const string ISSUER = "https://issuer.test";
	private const string AUDIENCE = "workflow-api-tests";
	private const string DEFINITION = """{"id":"nightly","workflowName":"Order","cron":"0 2 * * *"}""";
	private const string UPDATE = """{"revision":1,"definition":{"id":"nightly","workflowName":"Order","interval":"00:05:00"}}""";
	private const string PREVIEW = """{"definition":{"id":"nightly","workflowName":"Order","cron":"0 2 * * *"},"count":3}""";

	/// <summary>Every management and preview route, with a body where it takes one.</summary>
	public static TheoryData<string, string, string?> Routes { get; } = new()
	{
		{ "GET", "schedules", null },
		{ "POST", "schedules", DEFINITION },
		{ "GET", "schedules/nightly", null },
		{ "PUT", "schedules/nightly", UPDATE },
		{ "DELETE", "schedules/nightly", null },
		{ "POST", "schedules/nightly/pause", null },
		{ "POST", "schedules/nightly/resume", null },
		{ "GET", "schedules/nightly/preview?count=3", null },
		{ "POST", "schedules/preview", PREVIEW },
	};

	[Theory]
	[MemberData(nameof(Routes))]
	public async Task EveryRoute_WhenNotMapped_Is404(string method, string route, string? body)
	{
		FakeScheduleWorkflowStore store = Seeded();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, method, $"default/{route}", body).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Equal(1, Assert.Single(store.Schedules.Values).Revision);
	}

	[Theory]
	[MemberData(nameof(Routes))]
	public async Task EveryRoute_OnAStoreThatKeepsNoSchedules_Is501_AndOnAnUnknownHubIs404(string method, string route, string? body)
	{
		using WorkflowApiFactory factory = new(ScheduleSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(new FakeWorkflowStore());
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage unsupported = await SendAsync(http, method, $"default/{route}", body).ConfigureAwait(true);
		using HttpResponseMessage unknown = await SendAsync(http, method, $"unknown-hub/{route}", body).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, unsupported.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
	}

	[Theory]
	[InlineData(true, true, true)]
	[InlineData(true, false, false)]
	[InlineData(false, true, false)]
	public async Task Entrypoint_ReportsSchedules_OnlyWhenMappedAndKept(bool mapped, bool kept, bool expected)
	{
		using WorkflowApiFactory factory = new(mapped ? ScheduleSettings() : WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(kept ? new FakeScheduleWorkflowStore() : new FakeWorkflowStore());
		using HttpClient http = host.CreateClient();

		using JsonDocument entrypoint = await ReadJsonAsync(http, "default").ConfigureAwait(true);

		Assert.Equal(expected, entrypoint.RootElement.GetProperty("features").GetProperty(Contracts.WorkflowApiFeatures.SCHEDULES).GetBoolean());
	}

	[Fact]
	public void TheFeatureAndPolicyNames_AreTheOnesTheClientPublishes()
	{
		Assert.Equal(Contracts.WorkflowApiFeatures.SCHEDULES, WorkflowApiFeatureNames.SCHEDULES);
		Assert.Equal(WorkflowApiPolicies.SCHEDULES_READ, WorkflowApiPolicyNames.SCHEDULES_READ);
		Assert.Equal(WorkflowApiPolicies.SCHEDULES_MANAGE, WorkflowApiPolicyNames.SCHEDULES_MANAGE);
	}

	[Fact]
	public async Task Create_AnswersTheStoredSchedule_AndItCanBeRead()
	{
		FakeScheduleWorkflowStore store = new();
		using WorkflowApiFactory factory = new(ScheduleSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage created = await SendAsync(http, "POST", "default/schedules", DEFINITION).ConfigureAwait(true);
		using JsonDocument body = await ParseAsync(created).ConfigureAwait(true);
		using JsonDocument read = await ReadJsonAsync(http, "default/schedules/nightly").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, created.StatusCode);
		Assert.EndsWith("/v1/api/default/schedules/nightly", created.Headers.Location!.OriginalString, StringComparison.Ordinal);
		foreach (JsonDocument schedule in new[] { body, read })
		{
			Assert.Equal("nightly", schedule.RootElement.GetProperty("definition").GetProperty("id").GetString());
			Assert.Equal("Skip", schedule.RootElement.GetProperty("definition").GetProperty("overlap").GetString());
			Assert.Equal(1, schedule.RootElement.GetProperty("revision").GetInt64());
			Assert.False(schedule.RootElement.GetProperty("paused").GetBoolean());
			Assert.NotEqual(default, schedule.RootElement.GetProperty("nextDueAt").GetDateTime());
		}
	}

	[Fact]
	public async Task Create_AnIdThatExists_Is409()
	{
		FakeScheduleWorkflowStore store = Seeded();
		using WorkflowApiFactory factory = new(ScheduleSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, "POST", "default/schedules", DEFINITION).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
		Assert.Equal(1, Assert.Single(store.Schedules.Values).Revision);
	}

	[Fact]
	public async Task Create_BeyondTheCapOfTheHub_Is409()
	{
		FakeScheduleWorkflowStore store = new() { CreateException = new WorkflowScheduleLimitExceededException("The hub is full.") };
		using WorkflowApiFactory factory = new(ScheduleSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, "POST", "default/schedules", DEFINITION).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
	}

	[Fact]
	public async Task Create_ThatFindsTheHubDeleted_Is404_AndNamesTheProblemType()
	{
		FakeScheduleWorkflowStore store = new() { CreateException = new HubNotFoundException("The hub was deleted.") };
		using WorkflowApiFactory factory = new(ScheduleSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, "POST", "default/schedules", DEFINITION).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		using JsonDocument problem = await ParseAsync(response).ConfigureAwait(true);
		Assert.Equal("urn:goldbull:workflow:hub-not-found", problem.RootElement.GetProperty("type").GetString());
	}

	[Theory]
	[InlineData("""{"id":"nightly","workflowName":"Order"}""", "Exactly one of a cron expression and an interval must be set.")]
	[InlineData("""{"id":"nightly","workflowName":"Order","cron":"0 2 * * *","timeZoneId":"Nowhere/Town"}""", "The time zone is not known")]
	[InlineData("""{"id":"nightly","workflowName":"Workflow/EntityCall","cron":"0 2 * * *"}""", "Workflow/EntityCall")]
	public async Task Create_AnInvalidDefinition_Is400_WithTheReason_AndStoresNothing(string definition, string reason)
	{
		FakeScheduleWorkflowStore store = new();
		using WorkflowApiFactory factory = new(ScheduleSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, "POST", "default/schedules", definition).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		using JsonDocument problem = await ParseAsync(response).ConfigureAwait(true);
		Assert.Contains(reason, problem.RootElement.GetProperty("detail").GetString(), StringComparison.Ordinal);
		Assert.Empty(store.Schedules);
	}

	[Fact]
	public async Task List_PassesTheFilterAndThePage_ToTheStore()
	{
		FakeScheduleWorkflowStore store = Seeded();
		store.NextContinuationToken = "next";
		using WorkflowApiFactory factory = new(ScheduleSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using JsonDocument page = await ReadJsonAsync(http, "default/schedules?name=Order&pageSize=2&continuationToken=here").ConfigureAwait(true);

		Assert.Equal("nightly", Assert.Single(page.RootElement.GetProperty("schedules").EnumerateArray()).GetProperty("definition").GetProperty("id").GetString());
		Assert.Equal("next", page.RootElement.GetProperty("continuationToken").GetString());
		Assert.Equal("Order", store.LastScheduleQuery!.WorkflowNamePattern);
		Assert.Equal(2, store.LastScheduleQuery.PageSize);
		Assert.Equal("here", store.LastScheduleQuery.ContinuationToken);
		Assert.Null(store.LastScheduleQuery.AllowedNamePatterns);
	}

	[Fact]
	public async Task List_ATokenTheStoreRefuses_Is400_WithoutTheStoresMessage()
	{
		FakeScheduleWorkflowStore store = new() { ScheduleQueryException = new WorkflowStoreException("detail of the store") };
		using WorkflowApiFactory factory = new(ScheduleSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, "GET", "default/schedules?continuationToken=bad").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.DoesNotContain("detail of the store", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("GET", "schedules/none", null)]
	[InlineData("PUT", "schedules/none", """{"revision":1,"definition":{"id":"none","workflowName":"Order","interval":"00:05:00"}}""")]
	[InlineData("DELETE", "schedules/none", null)]
	[InlineData("POST", "schedules/none/pause", null)]
	[InlineData("POST", "schedules/none/resume", null)]
	[InlineData("GET", "schedules/none/preview?count=3", null)]
	public async Task ARoute_ForAnUnknownSchedule_Is404(string method, string route, string? body)
	{
		FakeScheduleWorkflowStore store = Seeded();
		using WorkflowApiFactory factory = new(ScheduleSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, method, $"default/{route}", body).ConfigureAwait(true);

		// A mapped route that finds nothing, which a route that is not there would also answer: the known id has to work.
		using HttpResponseMessage known = await SendAsync(http, "GET", "default/schedules/nightly").ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, known.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Fact]
	public async Task Update_ReplacesTheDefinition_AndAStaleRevisionIs409()
	{
		FakeScheduleWorkflowStore store = Seeded();
		using WorkflowApiFactory factory = new(ScheduleSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage updated = await SendAsync(http, "PUT", "default/schedules/nightly", UPDATE).ConfigureAwait(true);
		using JsonDocument body = await ParseAsync(updated).ConfigureAwait(true);
		using HttpResponseMessage stale = await SendAsync(http, "PUT", "default/schedules/nightly", UPDATE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
		Assert.Equal(2, body.RootElement.GetProperty("revision").GetInt64());
		Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
		Assert.Equal(TimeSpan.FromMinutes(5), store.Schedules["nightly"].Definition.Interval);
		Assert.Equal(2, store.Schedules["nightly"].Revision);
	}

	[Theory]
	[InlineData("""{"revision":1,"definition":{"id":"other","workflowName":"Order","interval":"00:05:00"}}""")]
	[InlineData("""{"revision":1,"definition":{"id":"nightly","workflowName":"Order"}}""")]
	public async Task Update_AnotherIdOrAnInvalidDefinition_Is400_AndChangesNothing(string update)
	{
		FakeScheduleWorkflowStore store = Seeded();
		_ = store.Seed("other");
		using WorkflowApiFactory factory = new(ScheduleSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, "PUT", "default/schedules/nightly", update).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.All(store.Schedules.Values, static schedule => Assert.Equal(1, schedule.Revision));
	}

	[Fact]
	public async Task Delete_Is204_AndThenTheScheduleIsGone()
	{
		FakeScheduleWorkflowStore store = Seeded();
		using WorkflowApiFactory factory = new(ScheduleSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage deleted = await SendAsync(http, "DELETE", "default/schedules/nightly").ConfigureAwait(true);
		using HttpResponseMessage again = await SendAsync(http, "DELETE", "default/schedules/nightly").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
		Assert.Empty(store.Schedules);
	}

	[Fact]
	public async Task PauseAndResume_AnswerTheChangedSchedule()
	{
		FakeScheduleWorkflowStore store = Seeded();
		using WorkflowApiFactory factory = new(ScheduleSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage paused = await SendAsync(http, "POST", "default/schedules/nightly/pause").ConfigureAwait(true);
		using JsonDocument pausedBody = await ParseAsync(paused).ConfigureAwait(true);
		using HttpResponseMessage resumed = await SendAsync(http, "POST", "default/schedules/nightly/resume").ConfigureAwait(true);
		using JsonDocument resumedBody = await ParseAsync(resumed).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, paused.StatusCode);
		Assert.True(pausedBody.RootElement.GetProperty("paused").GetBoolean());
		Assert.Equal(HttpStatusCode.OK, resumed.StatusCode);
		Assert.False(resumedBody.RootElement.GetProperty("paused").GetBoolean());
		Assert.NotNull(store.Schedules["nightly"].NextDueAt);
	}

	[Fact]
	public async Task Resume_OfAScheduleThatKeepsChanging_Is409()
	{
		FakeScheduleWorkflowStore store = new() { ResumeConflicts = true };
		_ = store.Seed("nightly", paused: true);
		using WorkflowApiFactory factory = new(ScheduleSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, "POST", "default/schedules/nightly/resume").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
		Assert.True(store.Schedules["nightly"].Paused);
	}

	[Theory]
	[InlineData("GET", "schedules/nightly/preview?count=3", null)]
	[InlineData("POST", "schedules/preview", PREVIEW)]
	public async Task Preview_AnswersTheNextDueTimes(string method, string route, string? body)
	{
		FakeScheduleWorkflowStore store = Seeded();
		using WorkflowApiFactory factory = new(ScheduleSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, method, $"default/{route}", body).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		using JsonDocument preview = await ParseAsync(response).ConfigureAwait(true);
		List<DateTime> due = [.. preview.RootElement.GetProperty("dueTimes").EnumerateArray().Select(static time => time.GetDateTime().ToUniversalTime())];
		Assert.Equal(3, due.Count);
		Assert.All(due, static time => Assert.Equal(new TimeSpan(2, 0, 0), time.TimeOfDay));
		Assert.Equal(due.Order(), due);
	}

	[Theory]
	[InlineData("GET", "schedules/nightly/preview?count=0", null)]
	[InlineData("GET", "schedules/nightly/preview?count=101", null)]
	[InlineData("POST", "schedules/preview", """{"definition":{"id":"nightly","workflowName":"Order","cron":"0 2 * * *"},"count":0}""")]
	[InlineData("POST", "schedules/preview", """{"definition":{"id":"nightly","workflowName":"Order"},"count":3}""")]
	public async Task Preview_ABadCountOrDefinition_Is400(string method, string route, string? body)
	{
		FakeScheduleWorkflowStore store = Seeded();
		using WorkflowApiFactory factory = new(ScheduleSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, method, $"default/{route}", body).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}

	[Theory]
	[InlineData(WorkflowApiPolicies.SCHEDULES_MANAGE, "GET", "schedules", null)]
	[InlineData(WorkflowApiPolicies.SCHEDULES_MANAGE, "GET", "schedules/nightly", null)]
	[InlineData(WorkflowApiPolicies.SCHEDULES_MANAGE, "GET", "schedules/nightly/preview?count=3", null)]
	[InlineData(WorkflowApiPolicies.SCHEDULES_MANAGE, "POST", "schedules/preview", PREVIEW)]
	[InlineData(WorkflowApiPolicies.SCHEDULES_READ, "POST", "schedules", DEFINITION)]
	[InlineData(WorkflowApiPolicies.SCHEDULES_READ, "PUT", "schedules/nightly", UPDATE)]
	[InlineData(WorkflowApiPolicies.SCHEDULES_READ, "DELETE", "schedules/nightly", null)]
	[InlineData(WorkflowApiPolicies.SCHEDULES_READ, "POST", "schedules/nightly/pause", null)]
	[InlineData(WorkflowApiPolicies.SCHEDULES_READ, "POST", "schedules/nightly/resume", null)]
	public async Task ARoute_WithoutItsScope_Is403(string onlyScope, string method, string route, string? body)
	{
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, [onlyScope]);
		FakeScheduleWorkflowStore store = Seeded();
		using WorkflowApiFactory factory = new(ScheduleSettings(WorkflowApiFactory.SecuredSettings()));
		using WebApplicationFactory<Program> host = SecuredHost(factory, signingKey, store);
		using HttpClient http = Bearer(host, token);

		using HttpResponseMessage response = await SendAsync(http, method, $"default/{route}", body).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		Assert.Equal(1, Assert.Single(store.Schedules.Values).Revision);
	}

	[Fact]
	public async Task TheCaller_IsRecordedAsTheActor()
	{
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string alice = JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, [WorkflowApiPolicies.SCHEDULES_MANAGE], subject: "alice");
		string bob = JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, [WorkflowApiPolicies.SCHEDULES_MANAGE], subject: "bob");
		FakeScheduleWorkflowStore store = new();
		using WorkflowApiFactory factory = new(ScheduleSettings(WorkflowApiFactory.SecuredSettings()));
		using WebApplicationFactory<Program> host = SecuredHost(factory, signingKey, store);
		using HttpClient first = Bearer(host, alice);
		using HttpClient second = Bearer(host, bob);

		using HttpResponseMessage created = await SendAsync(first, "POST", "default/schedules", DEFINITION).ConfigureAwait(true);
		using HttpResponseMessage paused = await SendAsync(second, "POST", "default/schedules/nightly/pause").ConfigureAwait(true);

		Assert.Equal("alice", store.Schedules["nightly"].CreatedBy);
		Assert.Equal("bob", store.Schedules["nightly"].UpdatedBy);

		using HttpResponseMessage resumed = await SendAsync(first, "POST", "default/schedules/nightly/resume").ConfigureAwait(true);
		Assert.Equal("alice", store.Schedules["nightly"].UpdatedBy);

		using HttpResponseMessage updated = await SendAsync(second, "PUT", "default/schedules/nightly", UPDATE.Replace("\"revision\":1", "\"revision\":3", StringComparison.Ordinal)).ConfigureAwait(true);
		Assert.Equal("bob", store.Schedules["nightly"].UpdatedBy);
	}

	// The resolver that names who decides an approval names the actor of a schedule too, so the claim settings change both.
	[Fact]
	public async Task WithClaimsThatNameAPerson_TheActorIsNamedByThem_AndACallerWithoutThemIsNotNamed()
	{
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string person = JwtTestTokenFactory.CreateToken(
			signingKey, ISSUER, AUDIENCE, [WorkflowApiPolicies.SCHEDULES_MANAGE], scopeClaimType: "scp", subject: "alice", claims: [new("tid", "a-tenant"), new("oid", "an-object")]);
		string application = JwtTestTokenFactory.CreateToken(
			signingKey, ISSUER, AUDIENCE, [WorkflowApiPolicies.SCHEDULES_MANAGE], subject: "service-principal", claims: [new("tid", "a-tenant"), new("oid", "another-object")]);
		FakeScheduleWorkflowStore store = new();
		Dictionary<string, string?> settings = ScheduleSettings(WorkflowApiFactory.SecuredSettings());
		settings["WorkflowApi:Authentication:ApproverIdClaimTypes:0"] = "tid";
		settings["WorkflowApi:Authentication:ApproverIdClaimTypes:1"] = "oid";
		settings["WorkflowApi:Authentication:RequiredUserClaimTypes:0"] = "scp";
		using WorkflowApiFactory factory = new(settings);
		using WebApplicationFactory<Program> host = SecuredHost(factory, signingKey, store);
		using HttpClient first = Bearer(host, person);
		using HttpClient second = Bearer(host, application);

		using HttpResponseMessage created = await SendAsync(first, "POST", "default/schedules", DEFINITION).ConfigureAwait(true);

		Assert.Equal("a-tenant/an-object", store.Schedules["nightly"].CreatedBy);

		using HttpResponseMessage paused = await SendAsync(second, "POST", "default/schedules/nightly/pause").ConfigureAwait(true);

		Assert.True(paused.IsSuccessStatusCode, paused.StatusCode.ToString());
		Assert.Null(store.Schedules["nightly"].UpdatedBy);
	}

	private static FakeScheduleWorkflowStore Seeded()
	{
		FakeScheduleWorkflowStore store = new();
		_ = store.Seed("nightly");
		return store;
	}

	private static Dictionary<string, string?> ScheduleSettings(Dictionary<string, string?>? settings = null)
	{
		settings ??= WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:EnableSchedules"] = "true";
		return settings;
	}

	private static WebApplicationFactory<Program> SecuredHost(WorkflowApiFactory factory, SecurityKey signingKey, FakeWorkflowStore store)
		=> factory.WithLocalJwtSigningKey(signingKey, ISSUER, AUDIENCE, services => services.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => store));

	private static HttpClient Bearer(WebApplicationFactory<Program> host, string token)
	{
		HttpClient http = host.CreateClient();
		http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
		return http;
	}

	private static async Task<HttpResponseMessage> SendAsync(HttpClient http, string method, string route, string? body = null)
	{
		using HttpRequestMessage request = new(new HttpMethod(method), new Uri($"/v1/api/{route}", UriKind.Relative));
		if (body is not null)
		{
			request.Content = new StringContent(body, Encoding.UTF8, "application/json");
		}

		return await http.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(true);
	}

	private static async Task<JsonDocument> ParseAsync(HttpResponseMessage response)
		=> JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));

	private static async Task<JsonDocument> ReadJsonAsync(HttpClient http, string route)
	{
		using HttpResponseMessage response = await SendAsync(http, "GET", route).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		return await ParseAsync(response).ConfigureAwait(true);
	}
}
