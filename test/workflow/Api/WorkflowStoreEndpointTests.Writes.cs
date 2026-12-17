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
}
