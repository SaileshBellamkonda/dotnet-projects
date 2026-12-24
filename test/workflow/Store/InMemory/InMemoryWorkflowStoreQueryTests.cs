// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Tests the parts of query and purge that the conformance kit does not reach: what a continuation token stays valid
/// across, how large a page gets, and what a purge takes with it and leaves alone.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryWorkflowStoreQueryTests : IAsyncDisposable
{
	private static readonly InMemoryWorkflowStoreOptions _options = new() { HubName = "queries" };

	private readonly ManualTimeProvider _clock = new();
	private readonly InMemoryWorkflowDatabase _database = new();
	private readonly InMemoryWorkflowStore _store;
	private readonly InMemoryWorkflowStore _other;

	public InMemoryWorkflowStoreQueryTests()
	{
		_store = new InMemoryWorkflowStore(_options, _database, _clock);
		_other = new InMemoryWorkflowStore(_options, _database, _clock);
	}

	public async ValueTask DisposeAsync()
	{
		await _store.DisposeAsync().ConfigureAwait(false);
		await _other.DisposeAsync().ConfigureAwait(false);
	}

	// A token marks a place in the order, not a count of rows, so what arrives on either side of it shifts nothing.
	[Theory]
	[InlineData(false, "d")]
	[InlineData(true, "a")]
	public async Task QueryAsync_WithAToken_ContinuesBehindItWhateverArrivedMeanwhile(bool descending, string expectedLast)
	{
		await CreateAsync("b");
		await CreateAsync("c");
		await CreateAsync("d");
		await CreateAsync("a", createdAt: _clock.Now.AddMinutes(-1));
		WorkflowQueryResult first = await QueryAsync(new WorkflowQuery { PageSize = 3, SortDescending = descending });
		await CreateAsync("older", createdAt: _clock.Now.AddHours(descending ? 1 : -1));

		WorkflowQueryResult second = await _other.QueryAsync(
			new WorkflowQuery { PageSize = 3, SortDescending = descending, ContinuationToken = first.ContinuationToken },
			TestContext.Current.CancellationToken);

		Assert.Equal([expectedLast], Ids(second));
		Assert.Null(second.ContinuationToken);
	}

	[Theory]
	[InlineData("not base64 !")]
	[InlineData("bm90IGpzb24")]
	[InlineData("bnVsbA")]
	[InlineData("e30")]
	public async Task QueryAsync_WithATokenTheStoreDidNotIssue_IsRefused(string token)
		=> await Assert.ThrowsAsync<WorkflowStoreException>(() => QueryAsync(new WorkflowQuery { ContinuationToken = token }));

	[Theory]
	[InlineData(0, 100)]
	[InlineData(int.MaxValue, 1000)]
	public async Task QueryAsync_BoundsThePage(int pageSize, int expected)
	{
		for (int i = 0; i <= 1000; i++)
		{
			await CreateAsync($"instance-{i}");
		}

		WorkflowQueryResult page = await QueryAsync(new WorkflowQuery { PageSize = pageSize });

		Assert.Equal(expected, page.Instances.Count);
		Assert.NotNull(page.ContinuationToken);
	}

	[Fact]
	public async Task PurgeInstancesAsync_RemovesEveryExecutionAndItsHistory()
	{
		await FinishAsync("one", "first");
		await CreateAsync("one", "second", dedupe: [WorkflowStatus.Completed]);
		await FinishClaimedAsync();

		WorkflowPurgeResult result = await PurgeAsync(new WorkflowPurgeFilter { CreatedTimeFrom = DateTime.UnixEpoch, RuntimeStatus = [] });

		Assert.Equal(1, result.DeletedInstanceCount);
		Assert.Empty(await _store.GetAllExecutionStatesAsync("one", TestContext.Current.CancellationToken));
		Assert.Empty(await _store.GetHistoryEventsAsync("one", "second", TestContext.Current.CancellationToken));
	}

	// Over a range the oldest go first, so that repeating a bounded purge drains a backlog from its old end.
	[Fact]
	public async Task PurgeInstancesAsync_WithALimit_RemovesTheOldestFirst()
	{
		await FinishAsync("newer", "first");
		_clock.Advance(TimeSpan.FromMinutes(-1));
		await FinishAsync("older", "first");

		await PurgeAsync(new WorkflowPurgeFilter { CreatedTimeFrom = DateTime.UnixEpoch, RuntimeStatus = [], Limit = 1 });

		Assert.Equal(["newer"], Ids(await QueryAsync(new WorkflowQuery())));
	}

	[Fact]
	public async Task PurgeInstancesAsync_NeverRemovesAnUnfinishedInstance()
	{
		await CreateAsync("pending");

		WorkflowPurgeResult result = await PurgeAsync(new WorkflowPurgeFilter
		{
			CreatedTimeFrom = DateTime.UnixEpoch,
			RuntimeStatus = [WorkflowStatus.Pending],
		});

		Assert.Equal(0, result.DeletedInstanceCount);
	}

	[Fact]
	public async Task PurgeInstancesAsync_WithANegativeLimit_IsRefused()
		=> await Assert.ThrowsAsync<WorkflowStoreException>(
			() => PurgeAsync(new WorkflowPurgeFilter { CreatedTimeFrom = DateTime.UnixEpoch, RuntimeStatus = [], Limit = -1 }));

	private static string[] Ids(WorkflowQueryResult result) => [.. result.Instances.Select(snapshot => snapshot.Instance.InstanceId)];

	private Task CreateAsync(string instanceId, string executionId = "first", DateTime? createdAt = null, IReadOnlyList<WorkflowStatus>? dedupe = null)
		=> _store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = executionId,
			ExecutionCreatedAt = createdAt ?? _clock.Now,
			Name = "Order",
			Version = "1.0",
			StartMessagePayload = "{}",
			DedupeStatuses = dedupe ?? [],
		}, TestContext.Current.CancellationToken);

	private async Task FinishAsync(string instanceId, string executionId)
	{
		await CreateAsync(instanceId, executionId).ConfigureAwait(false);
		await FinishClaimedAsync().ConfigureAwait(false);
	}

	/// <summary>Claims the one instance that has work and completes it, with one history event.</summary>
	private async Task FinishClaimedAsync()
	{
		WorkflowClaim claim = Assert.IsType<WorkflowClaim>(
			await _store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.Zero, TestContext.Current.CancellationToken).ConfigureAwait(false));

		await _store.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
		{
			InstanceId = claim.InstanceId,
			ExecutionId = claim.ExecutionId,
			ExecutionCreatedAt = claim.ExecutionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = "{}" }],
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

	private Task<WorkflowQueryResult> QueryAsync(WorkflowQuery query)
		=> _store.QueryAsync(query, TestContext.Current.CancellationToken);

	private Task<WorkflowPurgeResult> PurgeAsync(WorkflowPurgeFilter filter)
		=> _store.PurgeInstancesAsync(filter, TestContext.Current.CancellationToken);
}
