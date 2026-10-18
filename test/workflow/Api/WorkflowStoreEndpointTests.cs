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
public sealed class WorkflowStoreEndpointTests
{
	private static readonly DateTime _now = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

	private static readonly JsonSerializerOptions _camelCase = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ClaimWorkflow_WorkAvailable_ReturnsTheClaim()
	{
		WorkflowClaim claim = new()
		{
			InstanceId = "inst-1",
			ExecutionId = "exec-1",
			ExecutionCreatedAt = _now,
			LockToken = "tok-1",
			LockedUntil = _now.AddMinutes(1),
			Messages = [new WorkflowMessageEnvelope { MessageId = "m-1", Payload = "{}" }],
		};
		FakeWorkflowStore store = new() { WorkflowClaimResult = claim };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/claim/workflow", UriKind.Relative),
			new ClaimWorkflowRequest { Kind = WorkflowWorkItemKind.Workflow, ReceiveTimeout = TimeSpan.FromSeconds(5) },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		WorkflowClaim? body = await response.Content.ReadFromJsonAsync<WorkflowClaim>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal("inst-1", body!.InstanceId);
		Assert.Equal(WorkflowWorkItemKind.Workflow, store.LastWorkflowClaimRequest!.Value.Kind);
		Assert.Equal(TimeSpan.FromSeconds(5), store.LastWorkflowClaimRequest.Value.ReceiveTimeout);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ClaimWorkflow_OversizedReceiveTimeout_IsCapped()
	{
		// An unbounded wait would hold the connection open far longer than any legitimate poll needs.
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		_ = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/claim/workflow", UriKind.Relative),
			new ClaimWorkflowRequest { Kind = WorkflowWorkItemKind.Workflow, ReceiveTimeout = TimeSpan.FromMinutes(10) },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(TimeSpan.FromSeconds(60), store.LastWorkflowClaimRequest!.Value.ReceiveTimeout);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ClaimWorkflow_MaxValueReceiveTimeout_DoesNotOverflow()
	{
		// TimeSpan.MaxValue would otherwise overflow a provider's own due-time arithmetic rather than merely
		// waiting a long time.
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/claim/workflow", UriKind.Relative),
			new ClaimWorkflowRequest { Kind = WorkflowWorkItemKind.Workflow, ReceiveTimeout = TimeSpan.MaxValue },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Equal(TimeSpan.FromSeconds(60), store.LastWorkflowClaimRequest!.Value.ReceiveTimeout);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ClaimWorkflow_NegativeReceiveTimeout_IsZero()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		_ = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/claim/workflow", UriKind.Relative),
			new ClaimWorkflowRequest { Kind = WorkflowWorkItemKind.Workflow, ReceiveTimeout = TimeSpan.FromSeconds(-5) },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(TimeSpan.Zero, store.LastWorkflowClaimRequest!.Value.ReceiveTimeout);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ClaimStep_OversizedReceiveTimeout_IsCapped()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		_ = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/claim/step", UriKind.Relative),
			new ClaimStepRequest { ReceiveTimeout = TimeSpan.FromMinutes(10) },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(TimeSpan.FromSeconds(60), store.LastStepClaimTimeout);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ClaimWorkflow_NothingAvailable_ReturnsNoContent()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/claim/workflow", UriKind.Relative),
			new ClaimWorkflowRequest { Kind = WorkflowWorkItemKind.Workflow, ReceiveTimeout = TimeSpan.FromSeconds(5) },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ClaimStep_WorkAvailable_ReturnsTheClaim()
	{
		StepClaim claim = new()
		{
			MessageId = "m-1",
			InstanceId = "inst-1",
			ExecutionId = "exec-1",
			LockToken = "tok-1",
			LockedUntil = _now.AddMinutes(1),
			Payload = "{}",
		};
		FakeWorkflowStore store = new() { StepClaimResult = claim };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/claim/step", UriKind.Relative),
			new ClaimStepRequest { ReceiveTimeout = TimeSpan.FromSeconds(5) },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		StepClaim? body = await response.Content.ReadFromJsonAsync<StepClaim>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal("m-1", body!.MessageId);
		Assert.Equal(TimeSpan.FromSeconds(5), store.LastStepClaimTimeout);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ClaimStep_NothingAvailable_ReturnsNoContent()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/claim/step", UriKind.Relative),
			new ClaimStepRequest { ReceiveTimeout = TimeSpan.FromSeconds(5) },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RenewWorkflowLock_ReturnsTheNewExpiry()
	{
		FakeWorkflowStore store = new() { RenewedLockedUntil = _now.AddMinutes(5) };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/renew/workflow", UriKind.Relative),
			new WorkflowLockRequest { InstanceId = "inst-1", LockToken = "tok-1" },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		RenewLockResponse? body = await response.Content.ReadFromJsonAsync<RenewLockResponse>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(_now.AddMinutes(5), body!.LockedUntil);
		Assert.Equal(("inst-1", "tok-1"), store.LastWorkflowLock);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RenewWorkflowLock_LeaseLost_Is409()
	{
		FakeWorkflowStore store = new() { StoreLeaseException = new LeaseLostException("reassigned") };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/renew/workflow", UriKind.Relative),
			new WorkflowLockRequest { InstanceId = "inst-1", LockToken = "tok-1" },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RenewStepLock_ReturnsTheNewExpiry()
	{
		FakeWorkflowStore store = new() { RenewedLockedUntil = _now.AddMinutes(5) };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/renew/step", UriKind.Relative),
			new StepLockRequest { MessageId = "m-1", LockToken = "tok-1" },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(("m-1", "tok-1"), store.LastStepLock);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RenewStepLock_LeaseLost_Is409()
	{
		FakeWorkflowStore store = new() { StoreLeaseException = new LeaseLostException("reassigned") };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/renew/step", UriKind.Relative),
			new StepLockRequest { MessageId = "m-1", LockToken = "tok-1" },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AbandonWorkflow_ReachesTheStore_AndIsNoContent()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/abandon/workflow", UriKind.Relative),
			new WorkflowLockRequest { InstanceId = "inst-1", LockToken = "tok-1" },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Equal(("inst-1", "tok-1"), store.LastWorkflowLock);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AbandonStep_ReachesTheStore_AndIsNoContent()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/abandon/step", UriKind.Relative),
			new StepLockRequest { MessageId = "m-1", LockToken = "tok-1" },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Equal(("m-1", "tok-1"), store.LastStepLock);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AbandonWorkflow_ForwardsRetryDelay()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/abandon/workflow", UriKind.Relative),
			new WorkflowLockRequest { InstanceId = "inst-1", LockToken = "tok-1", RetryDelay = TimeSpan.FromMinutes(5) },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Equal(("inst-1", "tok-1"), store.LastWorkflowLock);
		Assert.Equal(TimeSpan.FromMinutes(5), store.LastWorkflowAbandonRetryDelay);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AbandonWorkflow_LegacyBody_AbandonsImmediately()
	{
		// A pre-RetryDelay caller's body has no such field at all. It must reach the immediate 3-argument
		// overload, not the delay-aware one defaulted to TimeSpan.Zero - the two are not equivalent to a store
		// that treats a fresh lock token as a real backoff hold rather than "reclaimable right away."
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		using StringContent content = new("""{"instanceId":"inst-1","lockToken":"tok-1"}""", Encoding.UTF8, "application/json");

		using HttpResponseMessage response = await http.PostAsync(
			new Uri("/v1/api/default/store/abandon/workflow", UriKind.Relative),
			content,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Equal(("inst-1", "tok-1"), store.LastWorkflowLock);
		Assert.Null(store.LastWorkflowAbandonRetryDelay);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowClaim_DequeueCount_IsOptionalOnTheWire()
	{
		// A pre-DequeueCount peer's claim response has no such field at all. DequeueCount is deliberately not
		// `required`, so this must still deserialize - with 0 ("untracked") rather than fail the whole claim.
		const string json = """
			{
				"instanceId": "inst-1",
				"executionId": "exec-1",
				"executionCreatedAt": "2026-01-02T03:04:05Z",
				"lockToken": "tok-1",
				"lockedUntil": "2026-01-02T03:05:05Z",
				"messages": []
			}
			""";

		WorkflowClaim? claim = JsonSerializer.Deserialize<WorkflowClaim>(json, _camelCase);

		Assert.NotNull(claim);
		Assert.Equal(0, claim.DequeueCount);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ReleaseWorkflow_ReachesTheStore_AndIsNoContent()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/release/workflow", UriKind.Relative),
			new WorkflowLockRequest { InstanceId = "inst-1", LockToken = "tok-1" },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Equal(("inst-1", "tok-1"), store.LastWorkflowLock);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_ReachesTheStore_AndIsNoContent()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		WorkflowStoreCheckpoint checkpoint = NewCheckpoint();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/checkpoint", UriKind.Relative),
			checkpoint,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Equal("inst-1", store.LastCheckpoint!.InstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_LeaseLost_Is409()
	{
		FakeWorkflowStore store = new() { StoreLeaseException = new LeaseLostException("reassigned") };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/checkpoint", UriKind.Relative),
			NewCheckpoint(),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_AGenericStoreFailure_Is400()
	{
		// What IWorkflowStore.CheckpointWorkflowAsync can throw beyond a lease conflict and a store that is unavailable or
		// misconfigured - e.g. a ContinueAsNew checkpoint naming a previous execution that does not exist - must not
		// fall through to an unhandled 500, or HttpWorkflowStore's translation (any 5xx -> transient) would mislabel a
		// permanent failure as retryable.
		FakeWorkflowStore store = new() { StoreLeaseException = new WorkflowStoreException("no such previous execution") };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/checkpoint", UriKind.Relative),
			NewCheckpoint(),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_ATransientStoreFailure_Is503()
	{
		// A deadlock or a lost connection says that repeating the call may succeed. HttpWorkflowStore reads a 5xx as a
		// transient failure, which the engine retries without counting toward poisoning the workflow, and a 4xx as a
		// permanent one.
		FakeWorkflowStore store = new() { StoreLeaseException = new TransientWorkflowStoreException("db down", "40P01") };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/checkpoint", UriKind.Relative),
			NewCheckpoint(),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		Assert.Contains("db down", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true), StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_AMisconfiguredStore_Is503()
	{
		// A missing permission or table is the store's fault, not the workflow's, and the engine does not poison a workflow
		// for it in process: over HTTP it must read as a transient failure too, which only a 5xx does.
		FakeWorkflowStore store = new() { StoreLeaseException = new WorkflowStoreConfigurationException("permission denied for table", "42501") };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/checkpoint", UriKind.Relative),
			NewCheckpoint(),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		Assert.Contains("permission denied for table", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true), StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CompleteStep_ReachesTheStore_AndIsNoContent()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		StepCompletion completion = new()
		{
			MessageId = "m-1",
			LockToken = "tok-1",
			Response = new WorkflowOutboundMessage { TargetInstanceId = "inst-1", Payload = "{}" },
		};

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/complete-step", UriKind.Relative),
			completion,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Equal("m-1", store.LastStepCompletion!.MessageId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CompleteStep_LeaseLost_Is409()
	{
		FakeWorkflowStore store = new() { StoreLeaseException = new LeaseLostException("reassigned") };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		StepCompletion completion = new()
		{
			MessageId = "m-1",
			LockToken = "tok-1",
			Response = new WorkflowOutboundMessage { TargetInstanceId = "inst-1", Payload = "{}" },
		};

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/complete-step", UriKind.Relative),
			completion,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflow_ReachesTheStore_AndIsNoContent()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		CreateWorkflowRequest request = NewCreateRequest();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/create-workflow", UriKind.Relative),
			request,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Equal("inst-1", store.LastCreateWorkflowRequest!.InstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflow_DuplicateInstanceId_Is409()
	{
		FakeWorkflowStore store = new() { CreateWorkflowException = new WorkflowInstanceAlreadyExistsException("taken") };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/create-workflow", UriKind.Relative),
			NewCreateRequest(),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflow_NonTerminalDedupeStatus_Is400()
	{
		FakeWorkflowStore store = new() { CreateWorkflowException = new InvalidDedupeStatusException("not terminal") };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/create-workflow", UriKind.Relative),
			NewCreateRequest(),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_ReachesTheStore_AndIsNoContent()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		WorkflowOutboundMessage[] messages = [new WorkflowOutboundMessage { TargetInstanceId = "inst-1", Payload = "{}" }];

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/send-messages", UriKind.Relative),
			messages,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Equal("inst-1", Assert.Single(store.LastSentMessages!).TargetInstanceId);
	}

	[Theory]
	[InlineData(true, HttpStatusCode.NoContent)]
	[InlineData(false, HttpStatusCode.NotImplemented)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendRerunMessages_ReachesOnlyAStoreThatDeliversThem(bool canRevive, HttpStatusCode expected)
	{
		// A store that cannot revive a finished instance would keep the request and never deliver it.
		FakeWorkflowStore store = new() { CanReviveForRerun = canRevive };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		WorkflowOutboundMessage[] messages = [new WorkflowOutboundMessage { TargetInstanceId = "inst-1", Payload = "{}", RevivesForRerun = true }];

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/send-messages/rerun", UriKind.Relative),
			messages,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
		Assert.Equal(canRevive, store.LastSentMessages is [{ RevivesForRerun: true }]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetWorkflowState_ReturnsTheSnapshot()
	{
		WorkflowSnapshot snapshot = NewSnapshot();
		FakeWorkflowStore store = new() { Snapshot = snapshot };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(
			new Uri("/v1/api/default/store/state/inst-1", UriKind.Relative),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		WorkflowSnapshot? body = await response.Content.ReadFromJsonAsync<WorkflowSnapshot>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal("Greeter", body!.Name);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetWorkflowState_UnknownInstance_Is404()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(
			new Uri("/v1/api/default/store/state/no-such-instance", UriKind.Relative),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetAllExecutionStates_ReturnsTheExecutions()
	{
		FakeWorkflowStore store = new() { Executions = [NewSnapshot()] };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(
			new Uri("/v1/api/default/store/state/inst-1/executions", UriKind.Relative),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		IReadOnlyList<WorkflowSnapshot>? body = await response.Content.ReadFromJsonAsync<IReadOnlyList<WorkflowSnapshot>>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Single(body!);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetHistoryEvents_ReturnsTheEvents()
	{
		FakeWorkflowStore store = new() { History = [new WorkflowHistoryEnvelope { SequenceNumber = 1, Payload = "{}" }] };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(
			new Uri("/v1/api/default/store/state/inst-1/executions/exec-1/history", UriKind.Relative),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		IReadOnlyList<WorkflowHistoryEnvelope>? body = await response.Content.ReadFromJsonAsync<IReadOnlyList<WorkflowHistoryEnvelope>>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Single(body!);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetStepQueue_ReturnsTheQueuedMessages()
	{
		WorkflowStepQueueEntry entry = new() { ExecutionId = "exec-1", IsRunning = true, Payload = "{}" };
		FakeStepQueueWorkflowStore store = new() { StepQueue = [entry] };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(
			new Uri("/v1/api/default/store/state/inst-1/steps", UriKind.Relative),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		IReadOnlyList<WorkflowStepQueueEntry>? body = await response.Content.ReadFromJsonAsync<IReadOnlyList<WorkflowStepQueueEntry>>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(entry, Assert.Single(body!));
		Assert.Equal("inst-1", store.LastStepQueueInstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetStepQueue_OnAStoreThatCannotReadIt_Is501()
	{
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(new FakeWorkflowStore());
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(
			new Uri("/v1/api/default/store/state/inst-1/steps", UriKind.Relative),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, response.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryWorkflows_ReturnsTheResultAndHonoursFullPredicateFidelity()
	{
		FakeWorkflowStore store = new() { QueryResult = new WorkflowQueryResult { Instances = [NewSnapshot()] } };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		WorkflowQuery query = new()
		{
			RuntimeStatus = [WorkflowStatus.Running],
			Tags = new Dictionary<string, string>(StringComparer.Ordinal) { ["team"] = "platform" },
		};

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/query", UriKind.Relative),
			query,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		WorkflowQueryResult? body = await response.Content.ReadFromJsonAsync<WorkflowQueryResult>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Single(body!.Instances);

		// Proves the predicate the control-plane's query route cannot express (Tags) really reaches the store.
		Assert.NotNull(store.LastQuery);
		Assert.Equal("platform", store.LastQuery.Tags?["team"]);
		Assert.Equal(WorkflowStatus.Running, Assert.Single(store.LastQuery.RuntimeStatus!));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryWorkflows_ATokenFromTheOtherSortOrder_Is400()
	{
		// A 500 would reach a remote store client as a transient failure, and it would retry a request that can never succeed.
		FakeWorkflowStore store = new() { QueryException = new ContinuationTokenMismatchException("The token belongs to the other order.") };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/query", UriKind.Relative),
			new WorkflowQuery { SortDescending = true, ContinuationToken = "t" },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.True(store.LastQuery!.SortDescending);

		// The type is what the HTTP store provider matches, so this 400 stays distinct from every other.
		using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal("urn:goldbull:workflow:continuation-token-mismatch", problem.RootElement.GetProperty("type").GetString());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryWorkflows_ClampsAnAbusivePageSize()
	{
		// The store plane has no upper bound of its own on WorkflowQuery.PageSize -- an unbounded page size lets
		// one request ask the store for every row it has, same rationale as the control plane's own list route.
		FakeWorkflowStore store = new() { QueryResult = new WorkflowQueryResult { Instances = [] } };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		_ = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/query", UriKind.Relative),
			new WorkflowQuery { PageSize = int.MaxValue },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.NotNull(store.LastQuery);
		Assert.Equal(1000, store.LastQuery.PageSize);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CountWorkflows_ReturnsTheCounts()
	{
		FakeWorkflowStore store = new() { Counts = new Dictionary<WorkflowStatus, long> { [WorkflowStatus.Running] = 3 } };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/query/counts", UriKind.Relative),
			new WorkflowQuery(),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		WorkflowCountResult? body = await response.Content.ReadFromJsonAsync<WorkflowCountResult>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(3, body!.CountsByStatus[WorkflowStatus.Running]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeWorkflows_ReturnsTheResultAndHonoursFullPredicateFidelity()
	{
		FakeWorkflowStore store = new() { PurgeCount = 2 };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		WorkflowPurgeFilter filter = new()
		{
			CreatedTimeFrom = _now.AddDays(-30),
			RuntimeStatus = [WorkflowStatus.Completed, WorkflowStatus.Failed],
		};

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/purge", UriKind.Relative),
			filter,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		WorkflowPurgeResult? body = await response.Content.ReadFromJsonAsync<WorkflowPurgeResult>(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(2, body!.DeletedInstanceCount);

		// Proves the bulk time/status-range filter the control plane's single-instance purge route cannot express
		// really reaches the store.
		Assert.NotNull(store.LastPurgeFilter);
		Assert.Equal(2, store.LastPurgeFilter.RuntimeStatus.Count);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeWorkflows_NoLimit_IsBoundedToOneBatch()
	{
		// The store plane's WorkflowPurgeFilter.Limit is optional and otherwise unbounded, unlike the control
		// plane's bulk-purge route, which always clamps to MAX_PAGE_SIZE -- an operator sending no Limit here
		// must not be able to hold one purge call open over an unbounded backlog.
		FakeWorkflowStore store = new() { PurgeCount = 0 };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		_ = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/purge", UriKind.Relative),
			new WorkflowPurgeFilter { CreatedTimeFrom = _now.AddDays(-30), RuntimeStatus = [WorkflowStatus.Completed] },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(1000, store.LastPurgeFilter!.Limit);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeWorkflows_NegativeLimit_DeletesNothing()
	{
		FakeWorkflowStore store = new() { PurgeCount = 0 };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		_ = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/purge", UriKind.Relative),
			new WorkflowPurgeFilter { CreatedTimeFrom = _now.AddDays(-30), RuntimeStatus = [WorkflowStatus.Completed], Limit = -5 },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(0, store.LastPurgeFilter!.Limit);
	}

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
		{ "complete-step", new StepCompletion { MessageId = "m-1", LockToken = "tok-1", Response = new WorkflowOutboundMessage { TargetInstanceId = "inst-1", Payload = "{}" } } },
		{ "create-workflow", NewCreateRequest() },
		{ "send-messages", new WorkflowOutboundMessage[] { new() { TargetInstanceId = "inst-1", Payload = "{}" } } },
		{ "send-messages/rerun", new WorkflowOutboundMessage[] { new() { TargetInstanceId = "inst-1", Payload = "{}", RevivesForRerun = true } } },
		{ "query", new WorkflowQuery() },
		{ "query/counts", new WorkflowQuery() },
		{ "purge", new WorkflowPurgeFilter { CreatedTimeFrom = _now, RuntimeStatus = [] } },
	};

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWithApprovals_OnAStoreThatKeepsNone_Is501_AndAppliesNothing()
	{
		// A store without the facet would apply the rest of the batch and drop the approvals.
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/checkpoint/approvals", UriKind.Relative),
			NewCheckpoint() with { Approvals = new WorkflowStoreApprovalChanges { Opened = [], Closed = ["approval-1"] } },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, response.StatusCode);
		Assert.Null(store.LastCheckpoint);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWithApprovals_ATransientStoreFailure_Is503()
	{
		// The approval route shares the plain route's translation: a transient failure is a 5xx on both.
		FakeApprovalWorkflowStore store = new() { StoreLeaseException = new TransientWorkflowStoreException("db down", "08006") };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/checkpoint/approvals", UriKind.Relative),
			NewCheckpoint() with { Approvals = new WorkflowStoreApprovalChanges { Opened = [], Closed = ["approval-1"] } },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		Assert.NotNull(store.LastCheckpoint);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWithApprovals_AMisconfiguredStore_Is503()
	{
		FakeApprovalWorkflowStore store = new() { StoreLeaseException = new WorkflowStoreConfigurationException("relation does not exist", "42P01") };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/checkpoint/approvals", UriKind.Relative),
			NewCheckpoint() with { Approvals = new WorkflowStoreApprovalChanges { Opened = [], Closed = ["approval-1"] } },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		Assert.NotNull(store.LastCheckpoint);
	}

	[Theory]
	[InlineData("/v1/api/default/store/approvals/query")]
	[InlineData("/v1/api/default/store/approvals/notices/claim")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApprovalRoutes_OnAStoreThatKeepsNone_Are501(string route)
	{
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(new FakeWorkflowStore());
		using HttpClient http = host.CreateClient();

		// One body satisfies both: each route ignores the members it does not declare.
		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri(route, UriKind.Relative),
			new ClaimApprovalNoticeRequest { ReceiveTimeout = TimeSpan.Zero },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, response.StatusCode);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ResolveApproval_ADenyWithoutAReason_Is400_AndResolvesNothing(string? reason)
	{
		// Written as raw members: the SPI type cannot be built this way, and binding it would answer a 500.
		FakeApprovalWorkflowStore store = new();
		string approvalId = store.Open("operations");
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/approvals/resolve", UriKind.Relative),
			new { approvalId, result = new { decision = "Deny", reason }, message = new { targetInstanceId = "inst-1", payload = "{}" } },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Empty(store.Resolutions);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ResolveApproval_TheStoreContractsShape_ReachesTheStore()
	{
		FakeApprovalWorkflowStore store = new();
		string approvalId = store.Open("operations");
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/approvals/resolve", UriKind.Relative),
			new WorkflowStoreApprovalResolution
			{
				ApprovalId = approvalId,
				Result = new ApprovalResult(ApprovalDecision.Deny, "Change freeze"),
				DecidedBy = "alice",
				Message = new WorkflowOutboundMessage { TargetInstanceId = "inst-1", Payload = "{}" },
			},
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		WorkflowStoreApprovalResolution resolution = Assert.Single(store.Resolutions);
		Assert.Equal(ApprovalDecision.Deny, resolution.Result.Decision);
		Assert.Equal("Change freeze", resolution.Result.Reason);
		Assert.Equal("alice", resolution.DecidedBy);
		Assert.Equal(WorkflowApprovalStatus.Denied, (await store.ReadAsync(approvalId).ConfigureAwait(true)).Status);
	}

	[Theory]
	[InlineData("ApprovalResolved")]
	[InlineData("approvalresolved")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_AnApprovalResult_Is400_AndEnqueuesNothing(string spelling)
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		// The engine reads the discriminator without regard to case, so the refusal has to as well. The first message is
		// an ordinary one, which must not be queued either.
		WorkflowOutboundMessage result = ApprovalResultMessage();
		WorkflowOutboundMessage[] messages =
		[
			Queued(new EventRaisedRecord { EventId = -1, Name = "Approved" }),
			result with { Payload = result.Payload.Replace("\"ApprovalResolved\"", $"\"{spelling}\"", StringComparison.Ordinal) },
		];

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/send-messages", UriKind.Relative),
			messages,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Contains($"\"{spelling}\"", messages[1].Payload, StringComparison.Ordinal);
		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastSentMessages);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CompleteStep_WithAnApprovalResult_Is400_AndCompletesNothing()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/complete-step", UriKind.Relative),
			new StepCompletion { MessageId = "m-1", LockToken = "tok-1", Response = ApprovalResultMessage() },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastStepCompletion);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessagesAndCompleteStep_OtherEngineMessages_StillPass()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		WorkflowOutboundMessage[] messages = [Queued(new EventRaisedRecord { EventId = -1, Name = "ApprovalResolved" })];
		StepCompletion completion = new()
		{
			MessageId = "m-1",
			LockToken = "tok-1",
			Response = Queued(new StepCompletedRecord { EventId = -1, TaskScheduledId = 1 }),
		};

		using HttpResponseMessage sent = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/send-messages", UriKind.Relative),
			messages,
			TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpResponseMessage completed = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/complete-step", UriKind.Relative),
			completion,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, sent.StatusCode);
		Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
		Assert.Single(store.LastSentMessages!);
		Assert.Equal("m-1", store.LastStepCompletion!.MessageId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendRerunMessages_AnApprovalResult_Is400_AndEnqueuesNothing()
	{
		FakeWorkflowStore store = new() { CanReviveForRerun = true };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		WorkflowOutboundMessage[] messages = [ApprovalResultMessage() with { RevivesForRerun = true }];

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/send-messages/rerun", UriKind.Relative),
			messages,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastSentMessages);
	}

	[Theory]
	[InlineData("a/b")]
	[InlineData("a.b")]
	[InlineData("a b")]
	[InlineData("a%2Fb")]
	[InlineData("@@k")]
	[InlineData("@a@")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflow_AnInstanceIdOutsideTheRule_Is400NamingTheField_AndCreatesNothing(string instanceId)
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/create-workflow", UriKind.Relative),
			NewCreateRequest() with { InstanceId = instanceId },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Contains("InstanceId", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true), StringComparison.Ordinal);
		Assert.Null(store.LastCreateWorkflowRequest);
	}

	[Theory]
	[InlineData("inst-1")]
	[InlineData("@counter@k")]
	[InlineData("order:2026_07-1@x")]
	[InlineData("Заказ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflow_AnInstanceIdInsideTheRule_ReachesTheStore(string instanceId)
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/create-workflow", UriKind.Relative),
			NewCreateRequest() with { InstanceId = instanceId },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Equal(instanceId, store.LastCreateWorkflowRequest!.InstanceId);
	}

	[Theory]
	[InlineData("send-messages", "a/b")]
	[InlineData("send-messages", "a.b")]
	[InlineData("send-messages", "@@k")]
	[InlineData("send-messages", "@a@")]
	[InlineData("send-messages", "")]
	[InlineData("send-messages/rerun", "a/b")]
	[InlineData("send-messages/rerun", "a b")]
	[InlineData("send-messages/rerun", "@a@")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_ABatchWithATargetOutsideTheRule_Is400NamingTheField_AndEnqueuesNothing(string route, string badTarget)
	{
		ArgumentNullException.ThrowIfNull(route);

		FakeWorkflowStore store = new() { CanReviveForRerun = true };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		bool rerun = route.EndsWith("rerun", StringComparison.Ordinal);

		// The first message is an ordinary one, which must not be queued either.
		WorkflowOutboundMessage[] messages =
		[
			new() { TargetInstanceId = "inst-1", Payload = "{}", RevivesForRerun = rerun },
			new() { TargetInstanceId = badTarget, Payload = "{}", RevivesForRerun = rerun },
		];

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri($"/v1/api/default/store/{route}", UriKind.Relative),
			messages,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Contains("TargetInstanceId", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true), StringComparison.Ordinal);
		Assert.Null(store.LastSentMessages);
	}

	[Theory]
	[InlineData("send-messages")]
	[InlineData("send-messages/rerun")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_ATargetOf256Characters_Is400_AndEnqueuesNothing(string route)
	{
		ArgumentNullException.ThrowIfNull(route);

		FakeWorkflowStore store = new() { CanReviveForRerun = true };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri($"/v1/api/default/store/{route}", UriKind.Relative),
			new WorkflowOutboundMessage[] { new() { TargetInstanceId = new string('a', 256), Payload = "{}", RevivesForRerun = true } },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastSentMessages);
	}

	[Theory]
	[InlineData("send-messages", "inst-1")]
	[InlineData("send-messages", "@counter@k")]
	[InlineData("send-messages", "order:2026_07-1@x")]
	[InlineData("send-messages/rerun", "@counter@k")]
	[InlineData("send-messages/rerun", "Заказ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_ATargetInsideTheRule_ReachesTheStore(string route, string target)
	{
		ArgumentNullException.ThrowIfNull(route);

		FakeWorkflowStore store = new() { CanReviveForRerun = true };
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri($"/v1/api/default/store/{route}", UriKind.Relative),
			new WorkflowOutboundMessage[] { new() { TargetInstanceId = target, Payload = "{}", RevivesForRerun = route.EndsWith("rerun", StringComparison.Ordinal) } },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Equal(target, Assert.Single(store.LastSentMessages!).TargetInstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AStoreRoute_RefusingAnId_NeverRepeatsItInTheProblem()
	{
		FakeWorkflowStore store = new();
		using WorkflowApiFactory factory = new(StoreEnabledSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/send-messages", UriKind.Relative),
			new WorkflowOutboundMessage[] { new() { TargetInstanceId = "x/SECRETTOKEN", Payload = "{}" } },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.DoesNotContain("SECRETTOKEN", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true), StringComparison.Ordinal);
	}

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
