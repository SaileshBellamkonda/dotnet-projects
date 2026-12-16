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

public sealed partial class WorkflowStoreEndpointTests
{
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
}
