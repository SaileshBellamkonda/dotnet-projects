// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Tests the parts of the run logs and of maintenance that the conformance kit does not reach: what takes a log away,
/// when an execution stays full, how large a page gets, and which workers a round removes.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryWorkflowStoreLogTests : IAsyncDisposable
{
	private readonly ManualTimeProvider _clock = new();
	private readonly InMemoryWorkflowDatabase _database = new();
	private readonly InMemoryWorkflowStore _store;
	private readonly InMemoryWorkflowStore _elsewhere;

	public InMemoryWorkflowStoreLogTests()
	{
		_store = new InMemoryWorkflowStore(new() { HubName = "logs", WorkerRetention = TimeSpan.FromHours(1) }, _database, _clock);
		_elsewhere = new InMemoryWorkflowStore(new() { HubName = "other" }, _database, _clock);
	}

	public async ValueTask DisposeAsync()
	{
		await _store.DisposeAsync().ConfigureAwait(false);
		await _elsewhere.DisposeAsync().ConfigureAwait(false);
	}

	[Fact]
	public async Task GetLogsAsync_AfterTheInstanceIsReplaced_IsEmpty()
	{
		await CreateAsync("first");
		await AppendAsync("first", ["of the first run"]);
		await CompleteAsync();

		await CreateAsync("second", [WorkflowStatus.Completed]);

		Assert.Empty(await ReadAsync("first"));
	}

	[Theory]
	[InlineData(0, 100)]
	[InlineData(5000, 1000)]
	public async Task GetLogsAsync_BoundsThePage(int pageSize, int expected)
	{
		await CreateAsync("first");
		await AppendAsync("first", [.. Enumerable.Range(0, 1001).Select(i => $"entry-{i}")]);
		WorkflowLogQuery query = new() { InstanceId = "one", ExecutionId = "first" };

		IReadOnlyList<WorkflowLogEntry>? page = await Logs.GetLogsAsync(
			pageSize == 0 ? query : query with { PageSize = pageSize }, TestContext.Current.CancellationToken);

		Assert.Equal(expected, page?.Count);
	}

	// The marker takes the number after the last entry kept, and its time is the store's.
	[Fact]
	public async Task AppendLogsAsync_AfterTheLimitWasReached_TakesNothingUnderAHigherOne()
	{
		await CreateAsync("first");
		await AppendAsync("first", ["one", "two"], maxEntries: 1);

		await AppendAsync("first", ["three"], maxEntries: 100);

		IReadOnlyList<WorkflowLogEntry> kept = await ReadAsync("first");
		Assert.Equal([1L, 2L], kept.Select(entry => entry.SequenceNumber));
		Assert.Equal(WorkflowLogLimits.LIMIT_REACHED_EVENT_NAME, kept[1].EventName);
		Assert.Equal(_clock.Now, kept[1].Timestamp);
	}

	// A worker goes once it is silent for longer than the retention, in every hub, as one database serves them all.
	[Fact]
	public async Task RunMaintenanceAsync_RemovesTheWorkersSilentForLongerThanTheRetention()
	{
		await RegisterAsync(_store, "silent", TimeSpan.FromMinutes(1));
		await RegisterAsync(_elsewhere, "silent", TimeSpan.FromMinutes(1));
		_clock.Advance(TimeSpan.FromHours(1));

		await MaintainAsync();
		int atRetention = (await ListAsync(_store)).Count;
		_clock.Advance(TimeSpan.FromTicks(1));
		await MaintainAsync();

		Assert.Equal(1, atRetention);
		Assert.Empty(await ListAsync(_store));
		Assert.Empty(await ListAsync(_elsewhere));
	}

	// However short the retention, a worker that is not stale yet stays.
	[Fact]
	public async Task RunMaintenanceAsync_KeepsAWorkerThatIsNotStale()
	{
		await RegisterAsync(_store, "slow", TimeSpan.FromHours(1));
		_clock.Advance(TimeSpan.FromHours(3));

		await MaintainAsync();

		Assert.Single(await ListAsync(_store));
	}

	private IWorkflowLogStore Logs => Assert.IsAssignableFrom<IWorkflowLogStore>((object)_store);

	private async Task MaintainAsync()
		=> Assert.True(await Assert.IsAssignableFrom<IWorkflowStoreMaintenance>((object)_store)
			.RunMaintenanceAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));

	private static Task RegisterAsync(InMemoryWorkflowStore store, string workerId, TimeSpan interval)
		=> store.RegisterWorkerAsync(new() { WorkerId = workerId, HeartbeatInterval = interval }, TestContext.Current.CancellationToken);

	private static async Task<IReadOnlyList<WorkflowWorkerInfo>> ListAsync(InMemoryWorkflowStore store)
		=> Assert.IsAssignableFrom<IReadOnlyList<WorkflowWorkerInfo>>(
			await store.ListWorkersAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));

	private Task CreateAsync(string executionId, IReadOnlyList<WorkflowStatus>? dedupe = null)
		=> _store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = "one",
			ExecutionId = executionId,
			ExecutionCreatedAt = _clock.Now,
			Name = "Order",
			Version = "1.0",
			StartMessagePayload = "{}",
			DedupeStatuses = dedupe ?? [],
		}, TestContext.Current.CancellationToken);

	private async Task CompleteAsync()
	{
		WorkflowClaim claim = Assert.IsType<WorkflowClaim>(
			await _store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.Zero, TestContext.Current.CancellationToken).ConfigureAwait(false));

		await _store.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
		{
			InstanceId = claim.InstanceId,
			ExecutionId = claim.ExecutionId,
			ExecutionCreatedAt = claim.ExecutionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [],
			ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [],
			State = new WorkflowSnapshot
			{
				Instance = new WorkflowInstanceId { InstanceId = claim.InstanceId, ExecutionId = claim.ExecutionId },
				Name = "Order",
				Status = WorkflowStatus.Completed,
				CompletedTime = _clock.Now,
			},
		}, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private Task AppendAsync(string executionId, string[] messages, int maxEntries = WorkflowLogLimits.DEFAULT_MAX_ENTRIES_PER_EXECUTION)
		=> Logs.AppendLogsAsync(new WorkflowLogAppendRequest
		{
			InstanceId = "one",
			ExecutionId = executionId,
			Entries = [.. messages.Select(message => new WorkflowLogEntry
			{
				Timestamp = DateTime.UtcNow,
				Level = WorkflowLogLevel.Information,
				Category = "Tests",
				Message = message,
			})],
			MaxEntriesPerExecution = maxEntries,
		}, TestContext.Current.CancellationToken);

	private async Task<IReadOnlyList<WorkflowLogEntry>> ReadAsync(string executionId)
		=> Assert.IsAssignableFrom<IReadOnlyList<WorkflowLogEntry>>(await Logs.GetLogsAsync(
			new WorkflowLogQuery { InstanceId = "one", ExecutionId = executionId }, TestContext.Current.CancellationToken).ConfigureAwait(false));
}
