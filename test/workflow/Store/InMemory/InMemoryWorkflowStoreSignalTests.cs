// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Tests that new work ends a wait at once. The clock of these tests fires no timer, so a claim that waits can only be
/// woken by a signal. The kit cannot tell that apart from the poll that finds the same work a moment later.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryWorkflowStoreSignalTests : IAsyncDisposable
{
	private static readonly InMemoryWorkflowStoreOptions _options = new() { HubName = "signals" };
	private static readonly TimeSpan _long = TimeSpan.FromMinutes(5);

	// Only fails a test that would otherwise hang.
	private static readonly TimeSpan _patience = TimeSpan.FromSeconds(10);

	private readonly InMemoryWorkflowDatabase _database = new();
	private readonly StalledTimeProvider _clock = new();
	private readonly InMemoryWorkflowStore _client;
	private readonly InMemoryWorkflowStore _worker;
	private readonly InMemoryWorkflowStore _elsewhere;

	public InMemoryWorkflowStoreSignalTests()
	{
		_client = new InMemoryWorkflowStore(_options, _database, _clock);
		_worker = new InMemoryWorkflowStore(_options, _database, _clock);
		_elsewhere = new InMemoryWorkflowStore(new() { HubName = "other" }, _database, _clock);
	}

	public async ValueTask DisposeAsync()
	{
		await _client.DisposeAsync().ConfigureAwait(false);
		await _worker.DisposeAsync().ConfigureAwait(false);
		await _elsewhere.DisposeAsync().ConfigureAwait(false);
	}

	[Fact]
	public async Task TryClaimWorkflowAsync_WhileWaiting_IsWokenByACreatedInstance()
	{
		Task<WorkflowClaim?> claim = ClaimAsync(WorkflowWorkItemKind.Workflow);
		Assert.False(claim.IsCompleted);

		await CreateAsync("one");

		Assert.Equal("one", (await WithinAsync(claim))?.InstanceId);
	}

	// The message goes to the other pool than the one of the instance that sends it.
	[Fact]
	public async Task TryClaimWorkflowAsync_WhileWaiting_IsWokenByAMessageOfACheckpoint()
	{
		await CreateAsync("one");
		WorkflowClaim first = Assert.IsType<WorkflowClaim>(await ClaimAsync(WorkflowWorkItemKind.Workflow));
		Task<WorkflowClaim?> entity = ClaimAsync(WorkflowWorkItemKind.Entity);
		Assert.False(entity.IsCompleted);

		await CheckpointAsync(first, messages:
		[
			new WorkflowOutboundMessage
			{
				TargetInstanceId = "@counter@one",
				Payload = "{}",
				TargetInstanceBootstrap = new WorkflowInstanceBootstrap
				{
					ExecutionId = "entity",
					ExecutionCreatedAt = DateTime.UtcNow,
					Name = "counter",
					Version = string.Empty,
				},
			},
		]);

		Assert.Equal("@counter@one", (await WithinAsync(entity))?.InstanceId);
	}

	[Fact]
	public async Task TryClaimStepAsync_WhileWaiting_IsWokenByAScheduledStepAndItsCompletionWakesTheWorkflow()
	{
		await CreateAsync("one");
		WorkflowClaim first = Assert.IsType<WorkflowClaim>(await ClaimAsync(WorkflowWorkItemKind.Workflow));
		Task<StepClaim?> step = _worker.TryClaimStepAsync(_long, TestContext.Current.CancellationToken);
		Assert.False(step.IsCompleted);

		await CheckpointAsync(first, steps: [new WorkflowOutboundMessage { TargetInstanceId = "one", Payload = "{}" }]);
		StepClaim claimed = Assert.IsType<StepClaim>(await WithinAsync(step));

		Task<WorkflowClaim?> next = ClaimAsync(WorkflowWorkItemKind.Workflow);
		Assert.False(next.IsCompleted);
		await _client.CompleteStepAsync(new StepCompletion
		{
			MessageId = claimed.MessageId,
			LockToken = claimed.LockToken,
			Response = new WorkflowOutboundMessage { TargetInstanceId = "one", Payload = "{}" },
		}, TestContext.Current.CancellationToken);

		Assert.Equal("one", (await WithinAsync(next))?.InstanceId);
	}

	// A message that arrives while the instance is leased wakes nobody to any use: the checkpoint that ends the lease
	// is what makes it claimable.
	[Fact]
	public async Task TryClaimWorkflowAsync_WhileWaiting_IsWokenByTheCheckpointThatReleasesAPendingMessage()
	{
		await CreateAsync("one");
		WorkflowClaim first = Assert.IsType<WorkflowClaim>(await ClaimAsync(WorkflowWorkItemKind.Workflow));
		await _client.SendMessagesAsync([new WorkflowOutboundMessage { TargetInstanceId = "one", Payload = "{}" }], TestContext.Current.CancellationToken);
		Task<WorkflowClaim?> claim = ClaimAsync(WorkflowWorkItemKind.Workflow);
		Assert.False(claim.IsCompleted);

		await CheckpointAsync(first);

		Assert.Equal("one", (await WithinAsync(claim))?.InstanceId);
	}

	[Fact]
	public async Task WaitForWorkAsync_IsNotEndedByWorkOfTheOtherPoolOrAnotherHub()
	{
		IWorkAvailableSignal worker = Assert.IsAssignableFrom<IWorkAvailableSignal>((object)_worker);
		IWorkAvailableSignal elsewhere = Assert.IsAssignableFrom<IWorkAvailableSignal>((object)_elsewhere);
		Task workflows = worker.WaitForWorkAsync(WorkflowWorkItemKind.Workflow, _long, TestContext.Current.CancellationToken);
		Task entities = worker.WaitForWorkAsync(WorkflowWorkItemKind.Entity, _long, TestContext.Current.CancellationToken);
		Task otherHub = elsewhere.WaitForWorkAsync(WorkflowWorkItemKind.Workflow, _long, TestContext.Current.CancellationToken);

		await CreateAsync("one");
		await WithinAsync(workflows);
		await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);

		Assert.False(entities.IsCompleted);
		Assert.False(otherHub.IsCompleted);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public async Task WaitForWorkAsync_WithNoTimeToWait_ReturnsAtOnce(int milliseconds)
	{
		IWorkAvailableSignal worker = Assert.IsAssignableFrom<IWorkAvailableSignal>((object)_worker);

		await WithinAsync(worker.WaitForWorkAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromMilliseconds(milliseconds), TestContext.Current.CancellationToken));
	}

	private static Task<T> WithinAsync<T>(Task<T> task) => task.WaitAsync(_patience, TestContext.Current.CancellationToken);

	private static Task WithinAsync(Task task) => task.WaitAsync(_patience, TestContext.Current.CancellationToken);

	private Task<WorkflowClaim?> ClaimAsync(WorkflowWorkItemKind kind)
		=> _worker.TryClaimWorkflowAsync(kind, _long, TestContext.Current.CancellationToken);

	private Task CreateAsync(string instanceId)
		=> _client.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = "first",
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = "Order",
			Version = "1.0",
			StartMessagePayload = "{}",
			DedupeStatuses = [],
		}, TestContext.Current.CancellationToken);

	private Task CheckpointAsync(
		WorkflowClaim claim, IReadOnlyList<WorkflowOutboundMessage>? messages = null, IReadOnlyList<WorkflowOutboundMessage>? steps = null)
		=> _client.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
		{
			InstanceId = claim.InstanceId,
			ExecutionId = claim.ExecutionId,
			ExecutionCreatedAt = claim.ExecutionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [],
			ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
			WorkflowMessages = messages ?? [],
			TimerMessages = [],
			StepMessages = steps ?? [],
			State = null,
		}, TestContext.Current.CancellationToken);
}
