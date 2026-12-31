// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using GoldBull.Workflow.Api.Contracts;
using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the store-plane endpoints (<c>WorkflowStoreEndpoints</c>): each one reaches the resolved store with
/// the right arguments and translates its result — including the two lease-conflict exceptions — into the right
/// HTTP shape, and that the plane genuinely requires API-key authentication rather than merely documenting it.
/// </summary>
/// <remarks>
/// 401/403 behavior for the fine-grained control-plane policies is proven generically against <c>/v1/api/default</c>
/// by <c>WorkflowApiSecurityTests</c> and does not need a bespoke test per route here — every route below only
/// needs <see cref="WorkflowApiFactory.UnsecuredSettings"/> plus the store flag to exercise its own handler logic.
/// See <c>EndpointPolicyCoverageTests</c> for the test that would have caught an unprotected store route shipping
/// silently, and <see cref="StorePlane_RejectsAValidJwtBearerToken_EvenCarryingTheStoreScope"/> below for the
/// scheme-pinning this plane adds on top of that.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed partial class WorkflowStoreEndpointTests
{
	private static readonly DateTime _now = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

	private static readonly JsonSerializerOptions _camelCase = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StorePlane_RejectsAValidJwtBearerToken_EvenCarryingTheStoreScope()
	{
		// The scheme-pinning proof: a JWT that would satisfy every fine-grained control-plane policy, carrying the
		// store scope itself, must still be rejected here -- the plane is API-key-only, not merely scope-gated.
		const string Issuer = "https://issuer.test";
		const string Audience = "workflow-api-tests";
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		string token = JwtTestTokenFactory.CreateToken(signingKey, Issuer, Audience, [WorkflowApiPolicies.STORE]);

		Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings();
		settings["WorkflowApi:EnableStore"] = "true";
		using WorkflowApiFactory factory = new(settings);
		using WebApplicationFactory<Program> host = factory.WithLocalJwtSigningKey(signingKey, Issuer, Audience);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		using HttpResponseMessage response = await client.PostAsJsonAsync(
			new Uri("/v1/api/default/store/claim/workflow", UriKind.Relative),
			new ClaimWorkflowRequest { Kind = WorkflowWorkItemKind.Workflow, ReceiveTimeout = TimeSpan.FromSeconds(5) },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
		Assert.NotEqual(HttpStatusCode.NoContent, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StorePlane_AcceptsAConfiguredApiKeyCarryingTheStoreScope()
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.SecuredSettings();
		settings["WorkflowApi:EnableStore"] = "true";
		settings["WorkflowApi:Authentication:ApiKeys:0:Key"] = "worker-key";
		settings["WorkflowApi:Authentication:ApiKeys:0:Scopes"] = WorkflowApiPolicies.STORE;
		using WorkflowApiFactory factory = new(settings);
		FakeWorkflowStore store = new();
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient client = host.CreateClient();
		client.DefaultRequestHeaders.Add("X-API-Key", "worker-key");

		using HttpResponseMessage response = await client.PostAsJsonAsync(
			new Uri("/v1/api/default/store/claim/workflow", UriKind.Relative),
			new ClaimWorkflowRequest { Kind = WorkflowWorkItemKind.Workflow, ReceiveTimeout = TimeSpan.FromSeconds(5) },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
	}

	[Theory]
	[MemberData(nameof(RoutesWithValidBodies))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StoreRoute_UnknownTaskHub_Is404(string routeSuffix, object body)
	{
		// A fully valid body for the route's own request type: minimal-API model binding runs before the handler
		// body does, so an incomplete body would 400 on deserialization and never reach the "unknown hub" check
		// this test means to exercise.
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using HttpClient http = factory.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri($"/v1/api/unknown-hub/store/{routeSuffix}", UriKind.Relative),
			body,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Theory]
	[InlineData("state/inst-1")]
	[InlineData("state/inst-1/executions")]
	[InlineData("state/inst-1/executions/exec-1/history")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StoreReadRoute_UnknownTaskHub_Is404(string routeSuffix)
	{
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using HttpClient http = factory.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(
			new Uri($"/v1/api/unknown-hub/store/{routeSuffix}", UriKind.Relative),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	public static TheoryData<string, object> RoutesWithValidBodies() => new()
	{
		{ "claim/workflow", new ClaimWorkflowRequest { Kind = WorkflowWorkItemKind.Workflow, ReceiveTimeout = TimeSpan.FromSeconds(5) } },
		{ "claim/step", new ClaimStepRequest { ReceiveTimeout = TimeSpan.FromSeconds(5) } },
		{ "renew/workflow", new WorkflowLockRequest { InstanceId = "inst-1", LockToken = "tok-1" } },
		{ "renew/step", new StepLockRequest { MessageId = "m-1", LockToken = "tok-1" } },
		{ "abandon/workflow", new WorkflowLockRequest { InstanceId = "inst-1", LockToken = "tok-1" } },
		{ "abandon/step", new StepLockRequest { MessageId = "m-1", LockToken = "tok-1" } },
		{ "release/workflow", new WorkflowLockRequest { InstanceId = "inst-1", LockToken = "tok-1" } },
		{ "checkpoint", NewCheckpoint() },
		{ "checkpoint/limits", NewCheckpoint() },
		{ "complete-step", new StepCompletion { MessageId = "m-1", LockToken = "tok-1", Response = new WorkflowOutboundMessage { TargetInstanceId = "inst-1", Payload = "{}" } } },
		{ "create-workflow", NewCreateRequest() },
		{ "send-messages", new WorkflowOutboundMessage[] { new() { TargetInstanceId = "inst-1", Payload = "{}" } } },
		{ "send-messages/rerun", new WorkflowOutboundMessage[] { new() { TargetInstanceId = "inst-1", Payload = "{}", RevivesForRerun = true } } },
		{ "send-messages/limits", new WorkflowOutboundMessage[] { new() { TargetInstanceId = "inst-1", Payload = "{}", FairnessKey = "tenant-a" } } },
		{ "query", new WorkflowQuery() },
		{ "query/counts", new WorkflowQuery() },
		{ "purge", new WorkflowPurgeFilter { CreatedTimeFrom = _now, RuntimeStatus = [] } },
	};

	private static WorkflowOutboundMessage ApprovalResultMessage()
		=> Queued(new ApprovalResolvedRecord { EventId = -1, TaskScheduledId = 3, ApprovalId = "approval-1", Decision = ApprovalDecision.Approve });

	/// <summary>Builds the message the engine would queue for an event.</summary>
	private static WorkflowOutboundMessage Queued(WorkflowEvent workflowEvent) => new()
	{
		TargetInstanceId = "inst-1",
		Payload = JsonPayloadSerializer.Default.Serialize(new WorkflowMessage
		{
			Event = workflowEvent,
			Instance = new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = "exec-1" },
		})!,
	};

	private static WorkflowSnapshot NewSnapshot() => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = "exec-1" },
		Name = "Greeter",
		Status = WorkflowStatus.Running,
		CreatedTime = _now,
		LastUpdatedTime = _now,
	};

	private static WorkflowStoreCheckpoint NewCheckpoint() => new()
	{
		InstanceId = "inst-1",
		ExecutionId = "exec-1",
		ExecutionCreatedAt = _now,
		LockToken = "tok-1",
		NewHistoryEvents = [],
		ConsumedMessageIds = [],
		WorkflowMessages = [],
		TimerMessages = [],
		StepMessages = [],
	};

	private static CreateWorkflowRequest NewCreateRequest() => new()
	{
		InstanceId = "inst-1",
		ExecutionId = "exec-1",
		ExecutionCreatedAt = _now,
		Name = "Greeter",
		Version = string.Empty,
		StartMessagePayload = "{}",
		DedupeStatuses = [],
	};

	private static Dictionary<string, string?> StoreEnabledSettings()
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:EnableStore"] = "true";
		return settings;
	}
}
