// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Tests the parts of the change feed that the conformance kit does not reach: what a watcher that does not read is
/// given, which stores of one hub share signals, and when a watch ends.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryWorkflowStoreChangeFeedTests : IAsyncDisposable
{
	private static readonly InMemoryWorkflowStoreOptions _options = new() { HubName = "changes" };

	// Only fails a test that would otherwise hang.
	private static readonly TimeSpan _patience = TimeSpan.FromSeconds(10);

	private readonly InMemoryWorkflowDatabase _database = new();
	private readonly InMemoryWorkflowStore _client;
	private readonly InMemoryWorkflowStore _worker;
	private readonly InMemoryWorkflowStore _elsewhere;

	public InMemoryWorkflowStoreChangeFeedTests()
	{
		_client = new InMemoryWorkflowStore(_options, _database);
		_worker = new InMemoryWorkflowStore(_options, _database);
		_elsewhere = new InMemoryWorkflowStore(new() { HubName = "other" }, _database);
	}

	// Disposing the stores ends the watches that the tests leave open.
	public async ValueTask DisposeAsync()
	{
		await _client.DisposeAsync().ConfigureAwait(false);
		await _worker.DisposeAsync().ConfigureAwait(false);
		await _elsewhere.DisposeAsync().ConfigureAwait(false);
	}

	[Fact]
	public async Task WatchAsync_ThatFallsBehind_IsToldToReadAgainAndGivenTheNewest()
	{
		IAsyncEnumerator<WorkflowChange> watch = await StartAsync(_client);
		for (int i = 0; i < 300; i++)
		{
			await CreateAsync($"instance-{i}");
		}

		Assert.Equal(WorkflowChange.Resync, await NextAsync(watch));
		List<string> delivered = [];
		while (delivered.LastOrDefault() != "instance-299")
		{
			delivered.Add((await NextAsync(watch)).InstanceId);
		}

		Assert.InRange(delivered.Count, 1, 256);
		Assert.Equal(Enumerable.Range(300 - delivered.Count, delivered.Count).Select(i => $"instance-{i}"), delivered);
	}

	// The filter applies as a signal arrives, so signals a watcher never gets cannot push out the ones it wants.
	[Fact]
	public async Task WatchAsync_OfOneInstance_IsNotCrowdedOutByTheOthers()
	{
		IAsyncEnumerator<WorkflowChange> watch = await StartAsync(_client, "watched");
		await CreateAsync("watched");
		for (int i = 0; i < 300; i++)
		{
			await CreateAsync($"instance-{i}");
		}

		Assert.Equal(WorkflowChangeKind.Created, (await NextAsync(watch)).Kind);
	}

	[Fact]
	public async Task WatchAsync_OfAChangeThatIsStillUnread_SignalsItOnce()
	{
		await ScheduleStepAsync("one");
		IAsyncEnumerator<WorkflowChange> watch = await StartAsync(_client);
		for (int i = 0; i < 2; i++)
		{
			StepClaim step = await ClaimStepAsync();
			await _worker.AbandonStepAsync(step.MessageId, step.LockToken, TestContext.Current.CancellationToken);
		}

		await CreateAsync("two");

		Assert.Equal(WorkflowChangeKind.StepClaimed, (await NextAsync(watch)).Kind);
		Assert.Equal(WorkflowChangeKind.StepAbandoned, (await NextAsync(watch)).Kind);
		Assert.Equal("two", (await NextAsync(watch)).InstanceId);
	}

	[Fact]
	public async Task WatchAsync_AfterAStepIsGivenUpUnderAStaleToken_SignalsNothing()
	{
		await ScheduleStepAsync("one");
		StepClaim step = await ClaimStepAsync();
		IAsyncEnumerator<WorkflowChange> watch = await StartAsync(_client);

		await _worker.AbandonStepAsync(step.MessageId, Guid.NewGuid().ToString(), TestContext.Current.CancellationToken);
		await CreateAsync("two");

		Assert.Equal("two", (await NextAsync(watch)).InstanceId);
	}

	[Fact]
	public async Task WatchAsync_SeesTheChangesOfEveryStoreOfItsHubAndNoOther()
	{
		IAsyncEnumerator<WorkflowChange> watch = await StartAsync(_worker);
		IAsyncEnumerator<WorkflowChange> other = await StartAsync(_elsewhere);

		await CreateAsync("here");
		await CreateAsync("there", _elsewhere);

		Assert.Equal("here", (await NextAsync(watch)).InstanceId);
		Assert.Equal("there", (await NextAsync(other)).InstanceId);
	}

	[Fact]
	public async Task WatchAsync_EndsWhenTheStoreThatServesItStops_AndNotWhenAnotherDoes()
	{
		IAsyncEnumerator<WorkflowChange> stopped = await StartAsync(_client);
		IAsyncEnumerator<WorkflowChange> kept = await StartAsync(_worker);

		await _client.StopAsync(isForced: true, TestContext.Current.CancellationToken);

		Assert.False(await MoveAsync(stopped));
		await CreateAsync("one");
		Assert.Equal("one", (await NextAsync(kept)).InstanceId);
		await StartAsync(_client);
	}

	[Fact]
	public async Task WatchAsync_EndsWhenTheServiceProviderIsDisposed()
	{
		ServiceProvider provider = new ServiceCollection()
			.AddInMemoryWorkflowStore(options => options.HubName = "changes")
			.BuildServiceProvider();
		IWorkflowStore store = provider.GetRequiredService<IWorkflowStore>();
		IAsyncEnumerator<WorkflowChange> watch = await StartAsync((InMemoryWorkflowStore)store);

		await provider.DisposeAsync();

		Assert.False(await MoveAsync(watch));
		Assert.Throws<ObjectDisposedException>(() => Feed((InMemoryWorkflowStore)store).WatchAsync(new WorkflowChangeFilter(), TestContext.Current.CancellationToken));
	}

	// A watcher whose changes keep coming must still be able to leave.
	[Fact]
	public async Task WatchAsync_WhenCanceledWithSignalsWaiting_EndsWithTheCancellation()
	{
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		IAsyncEnumerator<WorkflowChange> watch = Feed(_client)
			.WatchAsync(new WorkflowChangeFilter(), cancellation.Token)
			.GetAsyncEnumerator(cancellation.Token);
		Assert.True(await MoveAsync(watch));
		await CreateAsync("one");

		await cancellation.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => MoveAsync(watch));
	}

	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	public void WatchAsync_WithABlankInstanceId_IsRefused(string instanceId)
		=> Assert.Throws<ArgumentException>(
			() => Feed(_client).WatchAsync(new WorkflowChangeFilter { InstanceId = instanceId }, TestContext.Current.CancellationToken));

	[Fact]
	public void WatchAsync_WithoutAFilter_IsRefused()
		=> Assert.Throws<ArgumentNullException>(() => Feed(_client).WatchAsync(null!, TestContext.Current.CancellationToken));

	private static IWorkflowChangeFeed Feed(InMemoryWorkflowStore store) => Assert.IsAssignableFrom<IWorkflowChangeFeed>((object)store);

	private static Task<bool> MoveAsync(IAsyncEnumerator<WorkflowChange> watch)
		=> watch.MoveNextAsync().AsTask().WaitAsync(_patience, TestContext.Current.CancellationToken);

	private static async Task<WorkflowChange> NextAsync(IAsyncEnumerator<WorkflowChange> watch)
	{
		Assert.True(await MoveAsync(watch).ConfigureAwait(false));
		return watch.Current;
	}

	/// <summary>Starts a watch and takes its first item, which says that the watch is live.</summary>
	private static async Task<IAsyncEnumerator<WorkflowChange>> StartAsync(InMemoryWorkflowStore store, string? instanceId = null)
	{
		IAsyncEnumerator<WorkflowChange> watch = Feed(store)
			.WatchAsync(new WorkflowChangeFilter { InstanceId = instanceId }, TestContext.Current.CancellationToken)
			.GetAsyncEnumerator(TestContext.Current.CancellationToken);
		Assert.Equal(WorkflowChange.Resync, await NextAsync(watch).ConfigureAwait(false));
		return watch;
	}

	private Task CreateAsync(string instanceId, InMemoryWorkflowStore? store = null)
		=> (store ?? _client).CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = "first",
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = "Order",
			Version = "1.0",
			StartMessagePayload = "{}",
			DedupeStatuses = [],
		}, TestContext.Current.CancellationToken);

	/// <summary>Creates an instance whose first turn schedules one step.</summary>
	private async Task ScheduleStepAsync(string instanceId)
	{
		await CreateAsync(instanceId).ConfigureAwait(false);
		WorkflowClaim claim = Assert.IsType<WorkflowClaim>(
			await _worker.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.Zero, TestContext.Current.CancellationToken).ConfigureAwait(false));

		await _worker.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
		{
			InstanceId = claim.InstanceId,
			ExecutionId = claim.ExecutionId,
			ExecutionCreatedAt = claim.ExecutionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [],
			ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = "{}" }],
			State = null,
		}, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private async Task<StepClaim> ClaimStepAsync()
		=> Assert.IsType<StepClaim>(await _worker.TryClaimStepAsync(TimeSpan.Zero, TestContext.Current.CancellationToken).ConfigureAwait(false));
}
