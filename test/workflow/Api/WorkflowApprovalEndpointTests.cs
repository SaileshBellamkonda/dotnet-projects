// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;
using System.Security.Claims;

using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the approval routes: they are there only when a host maps them, they show and decide only the approvals of the
/// caller's groups, a decision needs a signed-in user, and each refusal has its own status.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowApprovalEndpointTests
{
	private const string ISSUER = "https://issuer.test";
	private const string AUDIENCE = "workflow-api-tests";
	private const string OPERATIONS = "operations";
	private const string FINANCE = "finance";
	private const string APPROVE = """{"decision":"Approve"}""";

	[Theory]
	[InlineData("GET", "approvals")]
	[InlineData("GET", "approvals/{id}")]
	[InlineData("POST", "approvals/{id}/decision")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EveryRoute_WhenNotMapped_Is404(string method, string route)
	{
		ArgumentNullException.ThrowIfNull(route);

		// The store keeps approvals and the caller is in the group, so only the missing mapping can refuse.
		FakeApprovalWorkflowStore store = new();
		string approvalId = store.Open(OPERATIONS);
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = CreateHost(factory, store, new FakeApprovalAuthorizer { Groups = [OPERATIONS] });
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, method, $"default/{route.Replace("{id}", approvalId, StringComparison.Ordinal)}", APPROVE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Empty(store.Resolutions);
		Assert.Null(store.LastApprovalQuery);
	}

	[Theory]
	[InlineData(true, true, true)]
	[InlineData(true, false, false)]
	[InlineData(false, true, false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Entrypoint_ReportsApprovals_OnlyWhenMappedAndKept(bool mapped, bool kept, bool expected)
	{
		using WorkflowApiFactory factory = new(mapped ? ApprovalSettings() : WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = CreateHost(factory, kept ? new FakeApprovalWorkflowStore() : new FakeWorkflowStore(), authorizer: null);
		using HttpClient http = host.CreateClient();

		using JsonDocument entrypoint = await ReadJsonAsync(http, "default").ConfigureAwait(true);

		Assert.Equal(expected, entrypoint.RootElement.GetProperty("features").GetProperty(Contracts.WorkflowApiFeatures.APPROVALS).GetBoolean());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheFeatureName_IsTheOneTheClientPublishes()
		=> Assert.Equal(Contracts.WorkflowApiFeatures.APPROVALS, WorkflowApiFeatureNames.APPROVALS);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACaller_SeesOnlyItsOwnGroups()
	{
		FakeApprovalWorkflowStore store = new();
		string ours = store.Open(OPERATIONS);
		string theirs = store.Open(FINANCE);
		using WorkflowApiFactory factory = new(ApprovalSettings());

		// Spelled in another case: group names are compared without regard to it.
		using WebApplicationFactory<Program> host = CreateHost(factory, store, new FakeApprovalAuthorizer { Groups = ["Operations"] });
		using HttpClient http = host.CreateClient();

		Assert.Equal([ours], await ListIdsAsync(http, "default/approvals").ConfigureAwait(true));

		// Asking for another group narrows the caller's own; it never widens them.
		Assert.Empty(await ListIdsAsync(http, $"default/approvals?groupName={FINANCE}").ConfigureAwait(true));
		Assert.Equal([ours], await ListIdsAsync(http, $"default/approvals?groupName={OPERATIONS}&groupName={FINANCE}").ConfigureAwait(true));

		using HttpResponseMessage visible = await SendAsync(http, "GET", $"default/approvals/{ours}").ConfigureAwait(true);
		using HttpResponseMessage hidden = await SendAsync(http, "GET", $"default/approvals/{theirs}").ConfigureAwait(true);
		using HttpResponseMessage unknown = await SendAsync(http, "GET", "default/approvals/no-such-approval").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, visible.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnotherGroupsApproval_CannotBeResolved_AndIs404()
	{
		FakeApprovalWorkflowStore store = new();
		string theirs = store.Open(FINANCE);
		using WorkflowApiFactory factory = new(ApprovalSettings());
		using WebApplicationFactory<Program> host = CreateHost(factory, store, new FakeApprovalAuthorizer { Groups = [OPERATIONS] });
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, "POST", $"default/approvals/{theirs}/decision", APPROVE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Empty(store.Resolutions);
		Assert.Equal(WorkflowApprovalStatus.Pending, (await store.ReadAsync(theirs).ConfigureAwait(true)).Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Paging_NeverReachesAnotherGroup()
	{
		FakeApprovalWorkflowStore store = new();
		List<string> ours = [];
		for (int index = 0; index < 5; index++)
		{
			ours.Add(store.Open(OPERATIONS));
			_ = store.Open(FINANCE);
		}

		using WorkflowApiFactory factory = new(ApprovalSettings());
		using WebApplicationFactory<Program> host = CreateHost(factory, store, new FakeApprovalAuthorizer { Groups = [OPERATIONS] });
		using HttpClient http = host.CreateClient();

		List<string> seen = [];
		string? token = null;
		do
		{
			string query = token is null ? "default/approvals?pageSize=2" : $"default/approvals?pageSize=2&continuationToken={Uri.EscapeDataString(token)}";
			using JsonDocument page = await ReadJsonAsync(http, query).ConfigureAwait(true);
			seen.AddRange(Ids(page));
			token = page.RootElement.TryGetProperty("continuationToken", out JsonElement next) ? next.GetString() : null;

			Assert.Equal([OPERATIONS], store.LastApprovalQuery!.GroupNames);
		}
		while (token is not null);

		Assert.Equal(ours.Order(StringComparer.Ordinal), seen.Order(StringComparer.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AProviderThatIgnoresTheGroupFilter_StillShowsOnlyTheCallersGroups()
	{
		FakeApprovalWorkflowStore store = new() { IgnoresGroupFilter = true };
		string ours = store.Open(OPERATIONS);
		_ = store.Open(FINANCE);
		using WorkflowApiFactory factory = new(ApprovalSettings());
		using WebApplicationFactory<Program> host = CreateHost(factory, store, new FakeApprovalAuthorizer { Groups = [OPERATIONS] });
		using HttpClient http = host.CreateClient();

		Assert.Equal([ours], await ListIdsAsync(http, "default/approvals").ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WithNoAuthorizerRegistered_NothingIsShownOrDecided()
	{
		FakeApprovalWorkflowStore store = new();
		string approvalId = store.Open(OPERATIONS);
		using WorkflowApiFactory factory = new(ApprovalSettings());
		using WebApplicationFactory<Program> host = CreateHost(factory, store, authorizer: null);
		using HttpClient http = host.CreateClient();

		Assert.Empty(await ListIdsAsync(http, "default/approvals").ConfigureAwait(true));

		using HttpResponseMessage read = await SendAsync(http, "GET", $"default/approvals/{approvalId}").ConfigureAwait(true);
		using HttpResponseMessage decide = await SendAsync(http, "POST", $"default/approvals/{approvalId}/decision", APPROVE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, decide.StatusCode);
		Assert.Empty(store.Resolutions);
	}

	[Theory]
	[InlineData("GET", "approvals")]
	[InlineData("GET", "approvals/{id}")]
	[InlineData("POST", "approvals/{id}/decision")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AFailingAuthorizer_AllowsNothing(string method, string route)
	{
		ArgumentNullException.ThrowIfNull(route);

		FakeApprovalWorkflowStore store = new();
		string approvalId = store.Open(OPERATIONS);
		FakeApprovalAuthorizer authorizer = new() { Groups = [OPERATIONS], Failure = new InvalidOperationException("The directory is down.") };
		using WorkflowApiFactory factory = new(ApprovalSettings());
		using WebApplicationFactory<Program> host = CreateHost(factory, store, authorizer);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, method, $"default/{route.Replace("{id}", approvalId, StringComparison.Ordinal)}", APPROVE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
		Assert.Empty(store.Resolutions);
		Assert.Null(store.LastApprovalQuery);
		Assert.Equal(WorkflowApprovalStatus.Pending, (await store.ReadAsync(approvalId).ConfigureAwait(true)).Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Decide_IsAccepted_AndASecondDecisionIs409()
	{
		FakeApprovalWorkflowStore store = new();
		string approvalId = store.Open(OPERATIONS);
		using WorkflowApiFactory factory = new(ApprovalSettings());
		using WebApplicationFactory<Program> host = CreateHost(factory, store, new FakeApprovalAuthorizer { Groups = [OPERATIONS] });
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage first = await SendAsync(http, "POST", $"default/approvals/{approvalId}/decision", APPROVE).ConfigureAwait(true);
		using HttpResponseMessage second = await SendAsync(http, "POST", $"default/approvals/{approvalId}/decision", """{"decision":"Deny","reason":"Too late"}""").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
		Assert.Equal($"/v1/api/default/approvals/{approvalId}", first.Headers.Location?.OriginalString);
		Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
		Assert.Equal(WorkflowApprovalStatus.Approved, (await store.ReadAsync(approvalId).ConfigureAwait(true)).Status);
		Assert.Equal("inst-1", store.Resolutions[0].Message.TargetInstanceId);
	}

	[Theory]
	[InlineData("""{"decision":"Deny"}""")]
	[InlineData("""{"decision":"Deny","reason":"   "}""")]
	[InlineData("""{"decision":"TimeOut"}""")]
	[InlineData("""{"decision":7}""")]
	[InlineData("""{"decision":"Maybe"}""")]
	[InlineData("""{"reason":"No decision"}""")]
	[InlineData("{}")]
	[InlineData("not json")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Decide_AnUnacceptableBody_Is400(string body)
	{
		// A body wrongly read as TimeOut would be refused further on, as a 403: the engine alone records a timeout.
		FakeApprovalWorkflowStore store = new();
		string approvalId = store.Open(OPERATIONS);
		using WorkflowApiFactory factory = new(ApprovalSettings());
		using WebApplicationFactory<Program> host = CreateHost(factory, store, new FakeApprovalAuthorizer { Groups = [OPERATIONS] });
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, "POST", $"default/approvals/{approvalId}/decision", body).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Empty(store.Resolutions);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Decide_AfterTheExpiry_Is410()
	{
		FakeApprovalWorkflowStore store = new();
		string approvalId = store.Open(OPERATIONS, expiresIn: TimeSpan.FromMinutes(-1));
		using WorkflowApiFactory factory = new(ApprovalSettings());
		using WebApplicationFactory<Program> host = CreateHost(factory, store, new FakeApprovalAuthorizer { Groups = [OPERATIONS] });
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, "POST", $"default/approvals/{approvalId}/decision", APPROVE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
		Assert.Equal(WorkflowApprovalStatus.Pending, (await store.ReadAsync(approvalId).ConfigureAwait(true)).Status);
	}

	[Theory]
	[InlineData("""{"decision":"Approve"}""")]
	[InlineData("""{"decision":"Deny","reason":"Too late"}""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Decide_AfterTheEngineTimedItOut_Is410(string body)
	{
		FakeApprovalWorkflowStore store = new();
		string approvalId = store.Open(OPERATIONS, expiresIn: TimeSpan.FromMinutes(-1));
		store.RecordDueTimeouts();
		using WorkflowApiFactory factory = new(ApprovalSettings());
		using WebApplicationFactory<Program> host = CreateHost(factory, store, new FakeApprovalAuthorizer { Groups = [OPERATIONS] });
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, "POST", $"default/approvals/{approvalId}/decision", body).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
		Assert.Equal(WorkflowApprovalStatus.TimedOut, (await store.ReadAsync(approvalId).ConfigureAwait(true)).Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheExpireRoute_IsGone_AndIs404()
	{
		// The routes are mapped, the store keeps approvals and the caller is in the group, so only the missing route can refuse.
		FakeApprovalWorkflowStore store = new();
		string approvalId = store.Open(OPERATIONS);
		using WorkflowApiFactory factory = new(ApprovalSettings());
		using WebApplicationFactory<Program> host = CreateHost(factory, store, new FakeApprovalAuthorizer { Groups = [OPERATIONS] });
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, "POST", $"default/approvals/{approvalId}/expire").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Empty(store.Resolutions);
		Assert.Equal(WorkflowApprovalStatus.Pending, (await store.ReadAsync(approvalId).ConfigureAwait(true)).Status);
	}

	[Theory]
	[InlineData("GET", "approvals")]
	[InlineData("GET", "approvals/a-1")]
	[InlineData("POST", "approvals/a-1/decision")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EveryRoute_OnAStoreThatKeepsNoApprovals_Is501_AndOnAnUnknownHubIs404(string method, string route)
	{
		using WorkflowApiFactory factory = new(ApprovalSettings());
		using WebApplicationFactory<Program> host = CreateHost(factory, new FakeWorkflowStore(), new FakeApprovalAuthorizer { Groups = [OPERATIONS] });
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage unsupported = await SendAsync(http, method, $"default/{route}", APPROVE).ConfigureAwait(true);
		using HttpResponseMessage unknown = await SendAsync(http, method, $"unknown-hub/{route}", APPROVE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, unsupported.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
	}

	[Theory]
	[InlineData("status=Nope")]
	[InlineData("status=42")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task List_AnUnknownStatus_Is400(string query)
	{
		using WorkflowApiFactory factory = new(ApprovalSettings());
		using WebApplicationFactory<Program> host = CreateHost(factory, new FakeApprovalWorkflowStore(), new FakeApprovalAuthorizer { Groups = [OPERATIONS] });
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await SendAsync(http, "GET", $"default/approvals?{query}").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task List_ATokenTheStoreRefuses_Is400_WithoutTheStoresMessage()
	{
		FakeApprovalWorkflowStore store = new() { ApprovalQueryException = new WorkflowStoreException("detail of the store") };
		using WorkflowApiFactory factory = new(ApprovalSettings());
		using WebApplicationFactory<Program> host = CreateHost(factory, store, new FakeApprovalAuthorizer { Groups = [OPERATIONS] });
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage refused = await SendAsync(http, "GET", "default/approvals?continuationToken=bad").ConfigureAwait(true);
		using HttpResponseMessage failed = await SendAsync(http, "GET", "default/approvals").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
		Assert.DoesNotContain("detail of the store", await refused.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true), StringComparison.Ordinal);

		// Without a token there is nothing of the caller's to blame.
		Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Decide_WithAnApiKey_IsRejected_ThoughTheKeyMayRead()
	{
		Dictionary<string, string?> settings = ApprovalSettings(WorkflowApiFactory.SecuredSettings());
		settings["WorkflowApi:Authentication:ApiKeys:0:Key"] = "secret-key";
		settings["WorkflowApi:Authentication:ApiKeys:0:Scopes"] = $"{WorkflowApiPolicies.APPROVALS_READ} {WorkflowApiPolicies.APPROVALS_DECIDE}";
		FakeApprovalWorkflowStore store = new();
		string approvalId = store.Open(OPERATIONS);
		using WorkflowApiFactory factory = new(settings);
		using WebApplicationFactory<Program> host = SecuredHost(factory, JwtTestTokenFactory.CreateSigningKey(), store, new FakeApprovalAuthorizer { Groups = [OPERATIONS] });
		using HttpClient http = host.CreateClient();
		http.DefaultRequestHeaders.Add("X-API-Key", "secret-key");

		using HttpResponseMessage read = await SendAsync(http, "GET", $"default/approvals/{approvalId}").ConfigureAwait(true);
		using HttpResponseMessage decide = await SendAsync(http, "POST", $"default/approvals/{approvalId}/decision", APPROVE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, read.StatusCode);
		Assert.Equal(HttpStatusCode.Unauthorized, decide.StatusCode);
		Assert.Empty(store.Resolutions);
	}

	[Theory]
	[InlineData(null, null, null)]
	[InlineData("worker-app", "client_id", "worker-app")]
	[InlineData("worker-app", "azp", "worker-app")]
	[InlineData("service-principal", "idtyp", "app")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Decide_WithAnApplicationsOwnToken_Is403(string? subject, string? claimType, string? claimValue)
	{
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		IReadOnlyList<Claim> claims = claimType is null ? [] : [new Claim(claimType, claimValue!)];
		string token = JwtTestTokenFactory.CreateToken(
			signingKey,
			ISSUER,
			AUDIENCE,
			[WorkflowApiPolicies.DISCOVERY_READ, WorkflowApiPolicies.APPROVALS_READ, WorkflowApiPolicies.APPROVALS_DECIDE],
			subject: subject,
			claims: claims);
		FakeApprovalWorkflowStore store = new();
		string approvalId = store.Open(OPERATIONS);
		using WorkflowApiFactory factory = new(ApprovalSettings(WorkflowApiFactory.SecuredSettings()));
		using WebApplicationFactory<Program> host = SecuredHost(factory, signingKey, store, new FakeApprovalAuthorizer { Groups = [OPERATIONS] });
		using HttpClient http = Bearer(host, token);

		using HttpResponseMessage response = await SendAsync(http, "POST", $"default/approvals/{approvalId}/decision", APPROVE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		Assert.Empty(store.Resolutions);

		// Discovery says so too, so a client does not offer what would be refused.
		using JsonDocument entrypoint = await ReadJsonAsync(http, "default").ConfigureAwait(true);
		JsonElement authorized = entrypoint.RootElement.GetProperty("authorized");
		Assert.True(authorized.GetProperty(WorkflowApiPolicies.APPROVALS_READ).GetBoolean());
		Assert.False(authorized.GetProperty(WorkflowApiPolicies.APPROVALS_DECIDE).GetBoolean());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Decide_WithAUsersToken_RecordsWhoDecided()
	{
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, [WorkflowApiPolicies.APPROVALS_DECIDE], subject: "alice");
		FakeApprovalWorkflowStore store = new();
		string approvalId = store.Open(OPERATIONS);
		using WorkflowApiFactory factory = new(ApprovalSettings(WorkflowApiFactory.SecuredSettings()));
		using WebApplicationFactory<Program> host = SecuredHost(factory, signingKey, store, new FakeApprovalAuthorizer { Groups = [OPERATIONS] });
		using HttpClient http = Bearer(host, token);

		using HttpResponseMessage response = await SendAsync(http, "POST", $"default/approvals/{approvalId}/decision", APPROVE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		Assert.Equal("alice", (await store.ReadAsync(approvalId).ConfigureAwait(true)).DecidedBy);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AHostsOwnUserResolver_ReplacesTheDefault()
	{
		// The default would refuse this token: it has no subject at all.
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, [WorkflowApiPolicies.APPROVALS_DECIDE], subject: null);
		FakeApprovalWorkflowStore store = new();
		string approvalId = store.Open(OPERATIONS);
		using WorkflowApiFactory factory = new(ApprovalSettings(WorkflowApiFactory.SecuredSettings()));
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, ISSUER, AUDIENCE, services =>
		{
			services.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => store);
			services.AddSingleton<IWorkflowApprovalAuthorizer>(new FakeApprovalAuthorizer { Groups = [OPERATIONS] });
			services.AddSingleton<IWorkflowApprovalUserResolver>(new FixedUserResolver("employee-7"));
		});
		using HttpClient http = Bearer(host, token);

		using HttpResponseMessage response = await SendAsync(http, "POST", $"default/approvals/{approvalId}/decision", APPROVE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		Assert.Equal("employee-7", (await store.ReadAsync(approvalId).ConfigureAwait(true)).DecidedBy);
	}

	[Theory]
	[InlineData(WorkflowApiPolicies.APPROVALS_READ, "POST", "decision")]
	[InlineData(WorkflowApiPolicies.APPROVALS_DECIDE, "GET", "")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARoute_WithoutItsScope_Is403(string scope, string method, string action)
	{
		ArgumentNullException.ThrowIfNull(action);

		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, [scope]);
		FakeApprovalWorkflowStore store = new();
		string approvalId = store.Open(OPERATIONS);
		using WorkflowApiFactory factory = new(ApprovalSettings(WorkflowApiFactory.SecuredSettings()));
		using WebApplicationFactory<Program> host = SecuredHost(factory, signingKey, store, new FakeApprovalAuthorizer { Groups = [OPERATIONS] });
		using HttpClient http = Bearer(host, token);

		string route = action.Length == 0 ? $"default/approvals/{approvalId}" : $"default/approvals/{approvalId}/{action}";
		using HttpResponseMessage response = await SendAsync(http, method, route, APPROVE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		Assert.Empty(store.Resolutions);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Approvals_AreIsolatedByTaskHub()
	{
		Dictionary<string, string?> settings = ApprovalSettings(WorkflowApiFactory.SecuredSettings());
		settings["WorkflowApi:TaskHubs:hub-b:ConnectionString"] = WorkflowApiFactory.UNUSED_CONNECTION_STRING;
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string[] scopes = [WorkflowApiPolicies.APPROVALS_READ, WorkflowApiPolicies.APPROVALS_DECIDE];
		string unrestricted = JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, scopes);
		string restricted = JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, scopes, hubs: ["hub-b"]);
		FakeApprovalWorkflowStore first = new();
		FakeApprovalWorkflowStore second = new();
		string approvalId = first.Open(OPERATIONS);
		FakeApprovalAuthorizer authorizer = new() { Groups = [OPERATIONS] };
		using WorkflowApiFactory factory = new(settings);
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, ISSUER, AUDIENCE, services =>
		{
			services.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => first);
			services.AddKeyedSingleton<IWorkflowStore>("hub-b", (_, _) => second);
			services.AddSingleton<IWorkflowApprovalAuthorizer>(authorizer);
		});
		using HttpClient anyHub = Bearer(host, unrestricted);
		using HttpClient oneHub = Bearer(host, restricted);

		Assert.Empty(await ListIdsAsync(anyHub, "hub-b/approvals").ConfigureAwait(true));
		using HttpResponseMessage read = await SendAsync(anyHub, "GET", $"hub-b/approvals/{approvalId}").ConfigureAwait(true);
		using HttpResponseMessage decide = await SendAsync(anyHub, "POST", $"hub-b/approvals/{approvalId}/decision", APPROVE).ConfigureAwait(true);
		using HttpResponseMessage otherHub = await SendAsync(oneHub, "GET", $"default/approvals/{approvalId}").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, decide.StatusCode);
		Assert.Equal(HttpStatusCode.Forbidden, otherHub.StatusCode);
		Assert.Empty(first.Resolutions);
		Assert.Empty(second.Resolutions);
		Assert.NotEmpty(authorizer.AskedHubs);
		Assert.All(authorizer.AskedHubs, hub => Assert.Equal("hub-b", hub));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheClaimAuthorizer_TakesOneGroupFromEachClaim()
	{
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string member = JwtTestTokenFactory.CreateToken(
			signingKey,
			ISSUER,
			AUDIENCE,
			[WorkflowApiPolicies.APPROVALS_READ],
			claims: [new Claim("approval_group", "network operations"), new Claim("approval_group", FINANCE)]);
		string outsider = JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, [WorkflowApiPolicies.APPROVALS_READ]);
		FakeApprovalWorkflowStore store = new();
		string spaced = store.Open("network operations");
		string finance = store.Open(FINANCE);
		_ = store.Open("network");
		using WorkflowApiFactory factory = new(ApprovalSettings(WorkflowApiFactory.SecuredSettings()));
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, ISSUER, AUDIENCE, services =>
		{
			services.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => store);
			services.AddWorkflowApprovalClaimAuthorizer("approval_group");
		});
		using HttpClient memberClient = Bearer(host, member);
		using HttpClient outsiderClient = Bearer(host, outsider);

		IReadOnlyList<string> seen = await ListIdsAsync(memberClient, "default/approvals").ConfigureAwait(true);

		Assert.Equal(new[] { spaced, finance }.Order(StringComparer.Ordinal), seen.Order(StringComparer.Ordinal));
		Assert.Empty(await ListIdsAsync(outsiderClient, "default/approvals").ConfigureAwait(true));
	}

	private static Dictionary<string, string?> ApprovalSettings(Dictionary<string, string?>? settings = null)
	{
		settings ??= WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:EnableApprovals"] = "true";
		return settings;
	}

	private static WebApplicationFactory<Program> CreateHost(WorkflowApiFactory factory, FakeWorkflowStore store, IWorkflowApprovalAuthorizer? authorizer)
		=> factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
		{
			services.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => store);
			if (authorizer is not null)
			{
				services.AddSingleton(authorizer);
			}
		}));

	private static WebApplicationFactory<Program> SecuredHost(WorkflowApiFactory factory, SecurityKey signingKey, FakeWorkflowStore store, IWorkflowApprovalAuthorizer authorizer)
		=> factory.WithLocalJwtSigningKey(signingKey, ISSUER, AUDIENCE, services =>
		{
			services.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => store);
			services.AddSingleton(authorizer);
		});

	private static HttpClient Bearer(WebApplicationFactory<Program> host, string token)
	{
		HttpClient http = host.CreateClient();
		http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
		return http;
	}

	/// <summary>Sends one request below the API's route prefix, with the body only when it is a POST that takes one.</summary>
	private static async Task<HttpResponseMessage> SendAsync(HttpClient http, string method, string route, string? body = null)
	{
		using HttpRequestMessage request = new(new HttpMethod(method), new Uri($"/v1/api/{route}", UriKind.Relative));
		if (body is not null && request.Method == HttpMethod.Post)
		{
			request.Content = new StringContent(body, Encoding.UTF8, "application/json");
		}

		return await http.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(true);
	}

	private static async Task<JsonDocument> ReadJsonAsync(HttpClient http, string route)
	{
		using HttpResponseMessage response = await SendAsync(http, "GET", route).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	private static async Task<IReadOnlyList<string>> ListIdsAsync(HttpClient http, string route)
	{
		using JsonDocument page = await ReadJsonAsync(http, route).ConfigureAwait(true);
		return Ids(page);
	}

	private static IReadOnlyList<string> Ids(JsonDocument page)
		=> [.. page.RootElement.GetProperty("approvals").EnumerateArray().Select(approval => approval.GetProperty("approvalId").GetString()!)];

	private sealed class FixedUserResolver(string userId) : IWorkflowApprovalUserResolver
	{
		public string? GetUserId(ClaimsPrincipal caller) => userId;
	}
}
