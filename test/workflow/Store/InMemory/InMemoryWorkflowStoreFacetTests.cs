// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Tests the parts of the step queue and the worker registry that the conformance kit does not reach: the order of the
/// queue, what the registry keeps of what it was given, and the edge at which a worker turns stale.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryWorkflowStoreFacetTests : IAsyncDisposable
{
	private readonly ManualTimeProvider _clock = new();
	private readonly InMemoryWorkflowStore _store;

	public InMemoryWorkflowStoreFacetTests() => _store = new InMemoryWorkflowStore(new() { HubName = "facets" }, timeProvider: _clock);

	public ValueTask DisposeAsync() => _store.DisposeAsync();

	// The steps of one turn share their time, so the order within it has to come from somewhere else.
	[Fact]
	public async Task GetStepQueueAsync_ReadsTheStepsInTheOrderTheyWereScheduled()
	{
		await _store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = "one",
			ExecutionId = "first",
			ExecutionCreatedAt = _clock.Now,
			Name = "Order",
			Version = "1.0",
			StartMessagePayload = "{}",
			DedupeStatuses = [],
		}, TestContext.Current.CancellationToken);
		WorkflowClaim claim = Assert.IsType<WorkflowClaim>(
			await _store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.Zero, TestContext.Current.CancellationToken));
		string[] payloads = [.. Enumerable.Range(0, 20).Select(i => $"step-{i}")];
		await _store.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
		{
			InstanceId = "one",
			ExecutionId = "first",
			ExecutionCreatedAt = claim.ExecutionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [],
			ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [.. payloads.Select(payload => new WorkflowOutboundMessage { TargetInstanceId = "one", Payload = payload })],
			State = null,
		}, TestContext.Current.CancellationToken);

		IReadOnlyList<WorkflowStepQueueEntry>? queue = await Facet<IWorkflowStepQueueStore>().GetStepQueueAsync("one", TestContext.Current.CancellationToken);

		Assert.Equal(payloads, queue?.Select(entry => entry.Payload));
	}

	[Fact]
	public async Task RegisterWorkerAsync_KeepsACopyOfTheDefinitions()
	{
		List<WorkflowDefinitionDescriptor> definitions = [new() { Kind = WorkflowDefinitionKind.Workflow, Name = "Order" }];
		await RegisterAsync("worker", definitions);

		definitions.Clear();

		Assert.Equal("Order", Assert.Single(Assert.Single(await ListAsync()).Definitions).Name);
	}

	// Stale means silent for longer than three intervals, so a worker at exactly three is not yet.
	[Fact]
	public async Task ListWorkersAsync_TurnsAWorkerStaleOnlyAfterThreeIntervals()
	{
		await RegisterAsync("worker", []);

		_clock.Advance(TimeSpan.FromMinutes(3));
		bool atThree = Assert.Single(await ListAsync()).IsStale;
		_clock.Advance(TimeSpan.FromTicks(1));
		bool afterThree = Assert.Single(await ListAsync()).IsStale;

		Assert.False(atThree);
		Assert.True(afterThree);
	}

	[Fact]
	public async Task ListWorkersAsync_AfterTheHubIsDeleted_IsEmpty()
	{
		await RegisterAsync("worker", []);

		await _store.DeleteAsync(TestContext.Current.CancellationToken);

		Assert.Empty(await ListAsync());
	}

	// A host finds what a store offers by the interfaces it declares, so none that the PostgreSQL store declares may
	// be missing.
	[Fact]
	public void TheStore_DeclaresEveryFacetOfTheWorkflowStore()
	{
		Type[] facets =
		[
			typeof(IWorkflowStore), typeof(IWorkflowStateStore), typeof(IWorkAvailableSignal), typeof(IWorkflowNameFilteringStore),
			typeof(IWorkflowEntityStore), typeof(IWorkflowInsightsStore), typeof(IWorkflowStoreMaintenance), typeof(IWorkflowWorkerRegistry),
			typeof(IWorkflowChangeFeed), typeof(IWorkflowApprovalStore), typeof(IWorkflowStepQueueStore), typeof(IWorkflowLogStore),
			typeof(IWorkflowConnectorStore), typeof(IWorkflowConnectorPublishingStore), typeof(IWorkflowLimitStore),
			typeof(IAsyncDisposable),
		];

		Assert.All(facets, facet => Assert.IsAssignableFrom(facet, _store));
	}

	private TFacet Facet<TFacet>()
		where TFacet : class
		=> Assert.IsAssignableFrom<TFacet>((object)_store);

	private Task RegisterAsync(string workerId, IReadOnlyList<WorkflowDefinitionDescriptor> definitions)
		=> Facet<IWorkflowWorkerRegistry>().RegisterWorkerAsync(
			new WorkflowWorkerRegistration { WorkerId = workerId, HeartbeatInterval = TimeSpan.FromMinutes(1), Definitions = definitions },
			TestContext.Current.CancellationToken);

	private async Task<IReadOnlyList<WorkflowWorkerInfo>> ListAsync()
		=> Assert.IsAssignableFrom<IReadOnlyList<WorkflowWorkerInfo>>(
			await Facet<IWorkflowWorkerRegistry>().ListWorkersAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));
}
