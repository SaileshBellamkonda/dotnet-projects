// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Security;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Tests that entity signal, force-release and cleanup apply change only entities whose names a restricted caller may
/// see, and that the entity call is refused to every restricted caller.
/// </summary>
/// <remarks>
/// A signal or force-release for an entity name outside the caller's patterns answers the plain 404 and reaches neither
/// the client nor the store; an unrestricted caller keeps today's answers. The entity call starts a workflow instance
/// whose name does not say which entity it serves, so a restricted caller is refused with 403 before anything runs.
/// Cleanup apply takes its patterns from the caller's access, never from the body, and needs a store that filters.
/// An entity name holds no <c>@</c> and a key may, so a key cannot pass for part of the name.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowNameEntityWriteTests
{
	private const string SIGNAL_BODY = """{"operation":"add"}""";
	private const string CALL_BODY = """{"operation":"get"}""";

	private static readonly string[] _callerPatterns = ["Counter*"];

	private static WorkflowEntityMetadata Locked(string name, string key)
		=> new()
		{
			InstanceId = EntityInstanceId.Format(name, key),
			LastModifiedTime = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
			State = "1",
			LockedBy = "holder",
		};

	[Fact]
	public async Task RestrictedCaller_SignalToAnAllowedName_ReachesTheClient()
	{
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(new RecordingWorkflowStore(), new FakeWorkflowNameAuthorizer(_callerPatterns), client: client);

		using HttpResponseMessage response = await host.PostAsync("default/entities/Counter/signal/k1", WorkflowApiPolicies.ENTITIES_SIGNAL, SIGNAL_BODY).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		Assert.Single(client.Calls);
	}

	[Theory]
	[InlineData("Other")]
	[InlineData("a")]
	public async Task RestrictedCaller_SignalToAHiddenName_Is404AndSendsNothing(string name)
	{
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(new RecordingWorkflowStore(), new FakeWorkflowNameAuthorizer(_callerPatterns), client: client);

		using HttpResponseMessage response = await host.PostAsync($"default/entities/{name}/signal/Counter@x", WorkflowApiPolicies.ENTITIES_SIGNAL, SIGNAL_BODY).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Fact]
	public async Task RestrictedCaller_SignalWithAnEmptyList_Is404AndSendsNothing()
	{
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(new RecordingWorkflowStore(), new FakeWorkflowNameAuthorizer(), client: client);

		using HttpResponseMessage response = await host.PostAsync("default/entities/Counter/signal/k1", WorkflowApiPolicies.ENTITIES_SIGNAL, SIGNAL_BODY).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Fact]
	public async Task UnrestrictedCaller_SignalToAnyName_IsAccepted()
	{
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(new RecordingWorkflowStore(), new FakeWorkflowNameAuthorizer("*"), client: client);

		using HttpResponseMessage response = await host.PostAsync("default/entities/Other/signal/k1", WorkflowApiPolicies.ENTITIES_SIGNAL, SIGNAL_BODY).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		Assert.Single(client.Calls);
	}

	[Fact]
	public async Task RestrictedCaller_ForceReleaseOfAnAllowedName_ReachesTheClient()
	{
		FakeWorkflowClient client = new();
		RecordingWorkflowStore store = new() { Entity = Locked("Counter", "k1") };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(_callerPatterns), client: client);

		using HttpResponseMessage response = await host.PostAsync("default/entities/Counter/forceReleaseLock/k1", WorkflowApiPolicies.ENTITIES_CONTROL, "{}").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		Assert.Single(client.Calls);
	}

	[Fact]
	public async Task RestrictedCaller_ForceReleaseOfAHiddenName_AnswersWhatAMissingEntityAnswers()
	{
		FakeWorkflowClient hiddenClient = new();
		RecordingWorkflowStore hiddenStore = new() { Entity = Locked("Other", "k1") };
		using WorkflowNameTestHost hiddenHost = new(hiddenStore, new FakeWorkflowNameAuthorizer(_callerPatterns), client: hiddenClient);
		FakeWorkflowClient missingClient = new();
		using WorkflowNameTestHost missingHost = new(new RecordingWorkflowStore(), new FakeWorkflowNameAuthorizer(_callerPatterns), client: missingClient);

		using HttpResponseMessage hidden = await hiddenHost.PostAsync("default/entities/Other/forceReleaseLock/k1", WorkflowApiPolicies.ENTITIES_CONTROL, "{}").ConfigureAwait(true);
		using HttpResponseMessage missing = await missingHost.PostAsync("default/entities/Counter/forceReleaseLock/k1", WorkflowApiPolicies.ENTITIES_CONTROL, "{}").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
		Assert.Equal(missing.StatusCode, hidden.StatusCode);
		Assert.Empty(hiddenClient.Calls);
		Assert.Null(hiddenStore.LastEntityInstanceId);
	}

	[Fact]
	public async Task RestrictedCaller_ForceReleaseWithAKeyHoldingAt_ChecksTheNameNotTheKey()
	{
		FakeWorkflowClient client = new();
		RecordingWorkflowStore store = new() { Entity = Locked("a", "Counter@c") };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(_callerPatterns), client: client);

		using HttpResponseMessage response = await host.PostAsync("default/entities/a/forceReleaseLock/Counter@c", WorkflowApiPolicies.ENTITIES_CONTROL, "{}").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Empty(client.Calls);
		Assert.Null(store.LastEntityInstanceId);
	}

	[Fact]
	public async Task UnrestrictedCaller_ForceRelease_ReadsTheEntityOnceAndReleases()
	{
		FakeWorkflowClient client = new();
		RecordingWorkflowStore store = new() { Entity = Locked("Other", "k1") };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("*"), client: client);

		using HttpResponseMessage response = await host.PostAsync("default/entities/Other/forceReleaseLock/k1", WorkflowApiPolicies.ENTITIES_CONTROL, "{}").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		Assert.Single(client.Calls);
	}

	[Theory]
	[InlineData("Counter")]
	[InlineData("Other")]
	public async Task RestrictedCaller_EntityCall_Is403AndNothingRuns(string name)
	{
		FakeWorkflowClient client = new();
		RecordingWorkflowStore store = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(_callerPatterns), client: client);

		using HttpResponseMessage response = await host.PostAsync(
			$"default/entities/{name}/call/k1",
			[WorkflowApiPolicies.ENTITIES_SIGNAL, WorkflowApiPolicies.WORKFLOWS_CREATE],
			CALL_BODY).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		Assert.Empty(client.Calls);
		Assert.Null(store.LastEntityInstanceId);
	}

	[Fact]
	public async Task RestrictedCaller_EntityCallWithAnEmptyList_Is403()
	{
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(new RecordingWorkflowStore(), new FakeWorkflowNameAuthorizer(), client: client);

		using HttpResponseMessage response = await host.PostAsync(
			"default/entities/Counter/call/k1",
			[WorkflowApiPolicies.ENTITIES_SIGNAL, WorkflowApiPolicies.WORKFLOWS_CREATE],
			CALL_BODY).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Fact]
	public async Task UnrestrictedCaller_EntityCall_IsNotRefusedByTheNameGate()
	{
		using WorkflowNameTestHost host = new(new RecordingWorkflowStore(), new FakeWorkflowNameAuthorizer("*"), client: new FakeWorkflowClient());

		using HttpResponseMessage response = await host.PostAsync(
			"default/entities/Counter/call/k1",
			[WorkflowApiPolicies.ENTITIES_SIGNAL, WorkflowApiPolicies.WORKFLOWS_CREATE],
			CALL_BODY).ConfigureAwait(true);

		Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
	}

	[Fact]
	public async Task RestrictedCaller_CleanupApply_SendsExactlyTheCallersPatterns_NotTheBodys()
	{
		NameFilteringWorkflowStore store = new() { EmptyEntities = [EntityInstanceId.Format("Counter", "k1")] };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(_callerPatterns));

		using HttpResponseMessage response = await host.PostAsync(
			"default/entities/cleanup/apply",
			WorkflowApiPolicies.ENTITIES_CLEAN,
			"""{"instanceIds":["@Counter@k1"],"allowedNamePatterns":["*"]}""").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(1, store.ApplyEntityCleanupCalls);
		Assert.Equal(_callerPatterns, store.LastApplyEntityCleanupRequest!.AllowedNamePatterns);
		Assert.Contains("@Counter@k1", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true), StringComparison.Ordinal);
	}

	[Fact]
	public async Task RestrictedCaller_CleanupApply_WithAnEmptyList_SendsAnEmptyListNotNull()
	{
		NameFilteringWorkflowStore store = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer());

		using HttpResponseMessage response = await host.PostAsync("default/entities/cleanup/apply", WorkflowApiPolicies.ENTITIES_CLEAN, """{"instanceIds":["@Counter@k1"]}""").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.NotNull(store.LastApplyEntityCleanupRequest!.AllowedNamePatterns);
		Assert.Empty(store.LastApplyEntityCleanupRequest.AllowedNamePatterns);
	}

	[Fact]
	public async Task RestrictedCaller_CleanupApply_OnAStoreThatCannotFilter_Is403BeforeTheStoreIsCalled()
	{
		RecordingWorkflowStore store = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(_callerPatterns));

		using HttpResponseMessage response = await host.PostAsync("default/entities/cleanup/apply", WorkflowApiPolicies.ENTITIES_CLEAN, """{"instanceIds":["@Counter@k1"]}""").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		Assert.Equal(0, store.ApplyEntityCleanupCalls);
	}

	[Fact]
	public async Task UnrestrictedCaller_CleanupApply_PassesNullPatternsOnAnyStore()
	{
		RecordingWorkflowStore store = new() { EmptyEntities = [EntityInstanceId.Format("Other", "k1")] };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("*"));

		using HttpResponseMessage response = await host.PostAsync("default/entities/cleanup/apply", WorkflowApiPolicies.ENTITIES_CLEAN, """{"instanceIds":["@Other@k1"]}""").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Null(store.LastApplyEntityCleanupRequest!.AllowedNamePatterns);
		Assert.Contains("@Other@k1", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true), StringComparison.Ordinal);
	}
}
