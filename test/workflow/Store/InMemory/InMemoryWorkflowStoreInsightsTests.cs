// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Tests of the insights facet. The kit has no suite for it, so these follow the cases the PostgreSQL store is tested
/// with: the figures agree with the lists beside them, and each read lists what it says and nothing more.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryWorkflowStoreInsightsTests : IAsyncDisposable
{
	private static readonly TimeSpan _hour = TimeSpan.FromHours(1);

	private readonly ManualTimeProvider _clock = new();
	private readonly InMemoryWorkflowStore _store;
	private readonly DateTime _start;

	public InMemoryWorkflowStoreInsightsTests()
	{
		_store = new InMemoryWorkflowStore(new() { HubName = "insights" }, timeProvider: _clock);
		_start = _clock.Now;
	}

	private IWorkflowInsightsStore Insights => Assert.IsAssignableFrom<IWorkflowInsightsStore>((object)_store);

	public ValueTask DisposeAsync() => _store.DisposeAsync();

	[Fact]
	public async Task CountEntitiesAsync_EqualsWhatAPagedWalkLists()
	{
		for (int i = 0; i < 6; i++)
		{
			await RunAsync($"@counter@{i}", "counter", customStatus: i == 0 ? """{"entityExists":true,"lockedBy":"x"}""" : """{"entityExists":true}""");
		}

		await RunAsync("@counter@gone", "counter", customStatus: """{"entityExists":false}""");
		IWorkflowEntityStore entities = Assert.IsAssignableFrom<IWorkflowEntityStore>((object)_store);
		int walked = 0;
		string? token = null;
		do
		{
			WorkflowEntityQueryResult page = await entities.QueryEntitiesAsync(
				new WorkflowEntityQuery { PageSize = 4, ContinuationToken = token }, TestContext.Current.CancellationToken);
			walked += page.Entities.Count;
			token = page.ContinuationToken;
		}
		while (token is not null);

		Assert.Equal(6, walked);
		Assert.Equal(6L, await CountEntitiesAsync(new WorkflowEntityQuery()));
		Assert.Equal(1L, await CountEntitiesAsync(new WorkflowEntityQuery { LockedOnly = true }));
		Assert.Equal(5L, await CountEntitiesAsync(new WorkflowEntityQuery { LockedOnly = false }));
		Assert.Equal(6L, await CountEntitiesAsync(new WorkflowEntityQuery { PageSize = 1, InstanceIdStartsWith = "@counter@" }));
	}

	// The intervals start at the start of the range, which ends before its upper bound. Entities are never counted.
	[Theory]
	[InlineData(false, 1, 1)]
	[InlineData(true, 2, 2)]
	public async Task GetTrendAsync_CountsCreationsAndCompletionsByInterval(bool includeHidden, int created, int completed)
	{
		await RunAsync("visible", "Order", WorkflowStatus.Completed, completedAfter: _hour + _hour);
		await RunAsync("hidden", "Order", WorkflowStatus.Failed, hidden: true, completedAfter: _hour + _hour);
		await RunAsync("@counter@a", "counter", WorkflowStatus.Completed, completedAfter: TimeSpan.Zero);
		_clock.Advance(TimeSpan.FromHours(10));
		await RunAsync("at the end", "Order");

		IReadOnlyList<WorkflowTrendBucket> buckets = await TrendAsync(new WorkflowTrendQuery
		{
			TimeFrom = _start,
			TimeTo = _clock.Now,
			Bucket = _hour + TimeSpan.FromMinutes(30),
			IncludeHidden = includeHidden,
		});

		Assert.Equal([_start, _start + _hour + TimeSpan.FromMinutes(30)], buckets.Select(bucket => bucket.Start));
		Assert.Equal([created, 0L], buckets.Select(bucket => bucket.Created));
		Assert.Empty(buckets[0].CompletedByStatus);
		Assert.Equal(completed, buckets[1].CompletedByStatus.Values.Sum());
		Assert.Equal(1L, buckets[1].CompletedByStatus[WorkflowStatus.Completed]);
	}

	[Fact]
	public async Task GetTrendAsync_CountsOnlyWhatTheFiltersSelect()
	{
		await RunAsync("one", "Order", tags: new() { ["team"] = "a", ["site"] = "north" });
		await RunAsync("two", "Order", tags: new() { ["team"] = "b" });
		await RunAsync("three", "Billing", tags: new() { ["team"] = "a" });
		WorkflowTrendQuery query = new() { TimeFrom = _start, TimeTo = _start + _hour, Bucket = _hour };

		Assert.Equal(3L, (await TrendAsync(query)).Sum(bucket => bucket.Created));
		Assert.Equal(2L, (await TrendAsync(query with { NamePrefix = "Ord" })).Sum(bucket => bucket.Created));
		Assert.Equal(2L, (await TrendAsync(query with { Tags = new Dictionary<string, string> { ["team"] = "a" } })).Sum(bucket => bucket.Created));
		Assert.Equal(1L, (await TrendAsync(query with { AllowedNamePatterns = ["Billing"] })).Sum(bucket => bucket.Created));
		Assert.Empty(await TrendAsync(query with { AllowedNamePatterns = [] }));
	}

	[Fact]
	public async Task GetHistoryPageAsync_PagesConcatenateToTheWholeHistory()
	{
		await RunAsync("one", "Order", events: 5);

		List<long> paged = [];
		IReadOnlyList<WorkflowHistoryEnvelope> page;
		long? after = null;
		do
		{
			page = await HistoryAsync("one", after, pageSize: 2);
			paged.AddRange(page.Select(envelope => envelope.SequenceNumber));
			after = paged[^1];
		}
		while (page.Count == 2);

		Assert.Equal([0L, 1L, 2L, 3L, 4L], paged);
		Assert.Equal([3L, 4L], (await HistoryAsync("one", 2, pageSize: null)).Select(envelope => envelope.SequenceNumber));
		Assert.Empty(await HistoryAsync("one", 4, pageSize: 2));
		Assert.Empty(await Insights.GetHistoryPageAsync("one", "no-such-execution", null, null, TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task GetRecentRunsAsync_ListsTheNewestRunsOfExactlyThatName()
	{
		await RunAsync("one", "Order", WorkflowStatus.Completed);
		_clock.Advance(_hour);
		await RunAsync("three", "Order", WorkflowStatus.Failed);
		await RunAsync("two", "Order");
		_clock.Advance(_hour);
		await RunAsync("secret", "Order", hidden: true);
		await RunAsync("other", "order");
		await RunAsync("@counter@a", "Order");

		IReadOnlyList<WorkflowSnapshot> runs = await Insights.GetRecentRunsAsync("Order", 10, TestContext.Current.CancellationToken);
		IReadOnlyList<WorkflowSnapshot> newest = await Insights.GetRecentRunsAsync("Order", 2, TestContext.Current.CancellationToken);
		IReadOnlyList<WorkflowSnapshot> all = await Insights.GetRecentRunsAsync("Order", 10, includeHidden: true, TestContext.Current.CancellationToken);

		Assert.Equal(["two", "three", "one"], runs.Select(run => run.Instance.InstanceId));
		Assert.Equal([WorkflowStatus.Running, WorkflowStatus.Failed, WorkflowStatus.Completed], runs.Select(run => run.Status));
		Assert.Equal(["two", "three"], newest.Select(run => run.Instance.InstanceId));
		Assert.Equal(["secret", "two", "three", "one"], all.Select(run => run.Instance.InstanceId));
		Assert.True(all[0].IsHidden);
		Assert.Null(all[0].Input);
	}

	[Fact]
	public async Task QueryChildWorkflowsAsync_ListsTheDirectChildrenOfTheNamedExecutions()
	{
		await RunAsync("a", "Child", parent: ("parent", "p-1"));
		await RunAsync("b", "Child", parent: ("parent", "p-1"), hidden: true);
		_clock.Advance(_hour);
		await RunAsync("earlier", "Child", parent: ("parent", "p-0"));
		await RunAsync("grandchild", "Child", parent: ("a", "p-1"));
		await RunAsync("stranger", "Child", parent: ("else", "p-1"));

		WorkflowQueryResult first = await ChildrenAsync(["p-1"], 1, token: null);
		WorkflowQueryResult second = await ChildrenAsync(["p-1"], 1, first.ContinuationToken);
		WorkflowQueryResult third = await ChildrenAsync(["p-1"], 1, second.ContinuationToken);
		WorkflowQueryResult both = await ChildrenAsync(["p-1", "p-0"], 10, token: null);

		Assert.Equal("a", Assert.Single(first.Instances).Instance.InstanceId);
		Assert.Equal("b", Assert.Single(second.Instances).Instance.InstanceId);
		Assert.True(second.Instances[0].IsHidden);
		Assert.Empty(third.Instances);
		Assert.Null(third.ContinuationToken);
		Assert.Equal(["a", "b", "earlier"], both.Instances.Select(child => child.Instance.InstanceId));
		Assert.Equal("p-0", both.Instances[2].Parent?.Instance.ExecutionId);
	}

	// The message that starts a child names the parent, so the child is listed before it has run.
	[Fact]
	public async Task QueryChildWorkflowsAsync_ListsAChildThatHasNotRun()
	{
		await _store.SendMessagesAsync(
			[
				new WorkflowOutboundMessage
				{
					TargetInstanceId = "child",
					Payload = "{}",
					TargetInstanceBootstrap = new WorkflowInstanceBootstrap
					{
						ExecutionId = "first",
						ExecutionCreatedAt = _clock.Now,
						Name = "Child",
						Version = "1.0",
						Parent = new ParentWorkflowInfo { Instance = new WorkflowInstanceId { InstanceId = "parent", ExecutionId = "p-1" }, TaskScheduleId = 3 },
					},
				},
			],
			TestContext.Current.CancellationToken);

		WorkflowSnapshot listed = Assert.Single((await ChildrenAsync(["p-1"], 10, token: null)).Instances);

		Assert.Equal(WorkflowStatus.Pending, listed.Status);
		Assert.Equal(3, listed.Parent?.TaskScheduleId);
	}

	[Fact]
	public async Task QueryChildWorkflowsAsync_WithATokenOfADescendingQuery_IsRefused()
	{
		await RunAsync("one", "Order");
		WorkflowQueryResult newestFirst = await _store.QueryAsync(new WorkflowQuery { PageSize = 1, SortDescending = true }, TestContext.Current.CancellationToken);

		await Assert.ThrowsAsync<ContinuationTokenMismatchException>(() => ChildrenAsync(["p-1"], 1, newestFirst.ContinuationToken));
	}

	// A new instance taken through its first turn.
	private async Task RunAsync(
		string instanceId,
		string name,
		WorkflowStatus status = WorkflowStatus.Running,
		bool hidden = false,
		TimeSpan? completedAfter = null,
		string? customStatus = null,
		Dictionary<string, string>? tags = null,
		int events = 0,
		(string InstanceId, string ExecutionId)? parent = null)
	{
		await _store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = "first",
			ExecutionCreatedAt = _clock.Now,
			Name = name,
			Version = "1.0",
			StartMessagePayload = "{}",
			DedupeStatuses = [],
			IsHidden = hidden,
			Tags = tags,
		}, TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowWorkItemKind kind = instanceId.StartsWith('@') ? WorkflowWorkItemKind.Entity : WorkflowWorkItemKind.Workflow;
		WorkflowClaim claim = Assert.IsType<WorkflowClaim>(
			await _store.TryClaimWorkflowAsync(kind, TimeSpan.Zero, TestContext.Current.CancellationToken).ConfigureAwait(false));
		Assert.Equal(instanceId, claim.InstanceId);
		await _store.CheckpointWorkflowAsync(
			new WorkflowStoreCheckpoint
			{
				InstanceId = instanceId,
				ExecutionId = "first",
				ExecutionCreatedAt = claim.ExecutionCreatedAt,
				LockToken = claim.LockToken,
				NewHistoryEvents = [.. Enumerable.Range(0, events).Select(i => new WorkflowHistoryEnvelope { SequenceNumber = i, Payload = "{}" })],
				ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
				WorkflowMessages = [],
				TimerMessages = [],
				StepMessages = [],
				State = new WorkflowSnapshot
				{
					Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = "first" },
					Name = name,
					Version = "1.0",
					Status = status,
					CustomStatus = customStatus,
					Tags = tags ?? [],
					Input = "input",
					CompletedTime = completedAfter is { } after ? _clock.Now + after : null,
					Parent = parent is { } from
						? new ParentWorkflowInfo { Instance = new WorkflowInstanceId { InstanceId = from.InstanceId, ExecutionId = from.ExecutionId }, TaskScheduleId = 1 }
						: null,
				},
			},
			TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private Task<long> CountEntitiesAsync(WorkflowEntityQuery query)
		=> Insights.CountEntitiesAsync(query, TestContext.Current.CancellationToken);

	private Task<IReadOnlyList<WorkflowTrendBucket>> TrendAsync(WorkflowTrendQuery query)
		=> Insights.GetTrendAsync(query, TestContext.Current.CancellationToken);

	private Task<IReadOnlyList<WorkflowHistoryEnvelope>> HistoryAsync(string instanceId, long? after, int? pageSize)
		=> Insights.GetHistoryPageAsync(instanceId, "first", after, pageSize, TestContext.Current.CancellationToken);

	private Task<WorkflowQueryResult> ChildrenAsync(IReadOnlyList<string> executionIds, int pageSize, string? token)
		=> Insights.QueryChildWorkflowsAsync("parent", executionIds, pageSize, token, TestContext.Current.CancellationToken);
}
