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

public sealed partial class WorkflowApprovalEndpointTests
{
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
}
