// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves this provider's <see cref="IWorkflowInsightsStore"/> surface against a real PostgreSQL container, by holding
/// each figure to the read it accompanies: the entity total to a paged walk, the trend to the counts, and the paged
/// history to the whole one.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class PostgreSqlInsightsStoreTests(PostgreSqlContainerFixture fixture) : IAsyncLifetime
{
	private PostgreSqlWorkflowStore _store = null!;

	private IWorkflowInsightsStore Insights => _store;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		PostgreSqlWorkflowStoreOptions options = new()
		{
			HubName = $"insights-{Guid.NewGuid():N}",
			EnableListenNotify = false,
		};

		_store = new PostgreSqlWorkflowStore(fixture.DataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance);
		await _store.CreateIfNotExistsAsync().ConfigureAwait(false);
		await _store.StartAsync().ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await _store.StopAsync(isForced: true).ConfigureAwait(false);
		await _store.DeleteAsync().ConfigureAwait(false);
		await _store.DisposeAsync().ConfigureAwait(false);
		GC.SuppressFinalize(this);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Store_ImplementsTheInsightsFacet()
	{
		// The guard against the facet being dropped and the API quietly reporting the features as unavailable.
		Assert.IsAssignableFrom<IWorkflowInsightsStore>(_store);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CountEntities_EqualsWhatAPagedWalkReturns()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string prefix = $"{EntityInstanceId.SEPARATOR}total{Guid.NewGuid():N}{EntityInstanceId.SEPARATOR}";
		string exists = "{" + EntityStatusTokens.EXISTS + "}";
		for (int i = 0; i < 5; i++)
		{
			await SeedAsync(prefix + i.ToString(CultureInfo.InvariantCulture), "EntityHost", WorkflowStatus.Running, exists).ConfigureAwait(true);
		}

		await SeedAsync(prefix + "locked", "EntityHost", WorkflowStatus.Running, "{" + EntityStatusTokens.EXISTS + "," + EntityStatusTokens.LOCKED_BY + "caller\"}").ConfigureAwait(true);
		await SeedAsync(prefix + "gone", "EntityHost", WorkflowStatus.Running, "{}").ConfigureAwait(true);

		IWorkflowEntityStore entities = _store;
		List<string> walked = [];
		string? token = null;
		do
		{
			WorkflowEntityQueryResult page = await entities.QueryEntitiesAsync(
				new WorkflowEntityQuery { InstanceIdStartsWith = prefix, PageSize = 2, ContinuationToken = token },
				ct).ConfigureAwait(true);
			walked.AddRange(page.Entities.Select(entity => entity.InstanceId));
			token = page.ContinuationToken;
		}
		while (token is not null);

		long total = await Insights.CountEntitiesAsync(new WorkflowEntityQuery { InstanceIdStartsWith = prefix, PageSize = 2 }, ct).ConfigureAwait(true);
		long locked = await Insights.CountEntitiesAsync(new WorkflowEntityQuery { InstanceIdStartsWith = prefix, LockedOnly = true }, ct).ConfigureAwait(true);
		long unlocked = await Insights.CountEntitiesAsync(new WorkflowEntityQuery { InstanceIdStartsWith = prefix, LockedOnly = false }, ct).ConfigureAwait(true);

		Assert.Equal(6L, total);
		Assert.Equal(walked.Count, total);
		Assert.Equal(1L, locked);
		Assert.Equal(5L, unlocked);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetTrend_BucketSumsEqualTheCounts()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string prefix = $"trend-{Guid.NewGuid():N}";
		DateTime now = DateTime.UtcNow;
		// Whole seconds, so the interval origin survives the store's microsecond precision exactly.
		DateTime start = new DateTime(now.Ticks - (now.Ticks % TimeSpan.TicksPerSecond), DateTimeKind.Utc).AddMinutes(-30);
		TimeSpan bucket = TimeSpan.FromMinutes(10);

		await SeedAsync($"{prefix}-a", prefix, WorkflowStatus.Completed).ConfigureAwait(true);
		await SeedAsync($"{prefix}-b", prefix, WorkflowStatus.Completed).ConfigureAwait(true);
		await SeedAsync($"{prefix}-c", prefix, WorkflowStatus.Failed).ConfigureAwait(true);
		await SeedAsync($"{prefix}-d", prefix, WorkflowStatus.Running).ConfigureAwait(true);

		// An entity under the same name is not a workflow.
		await SeedAsync(EntityInstanceId.Format(prefix, "key"), prefix, WorkflowStatus.Running).ConfigureAwait(true);

		DateTime end = start.AddHours(1);
		IReadOnlyList<WorkflowTrendBucket> buckets = await Insights.GetTrendAsync(
			new WorkflowTrendQuery { TimeFrom = start, TimeTo = end, Bucket = bucket, NamePrefix = prefix },
			ct).ConfigureAwait(true);

		IWorkflowStateStore state = _store;
		WorkflowCountResult created = await state.CountAsync(
			new WorkflowQuery { NamePrefix = prefix, ExcludeEntities = true, CreatedTimeFrom = start, CreatedTimeTo = end },
			ct).ConfigureAwait(true);
		WorkflowCountResult completed = await state.CountAsync(
			new WorkflowQuery { NamePrefix = prefix, ExcludeEntities = true, CompletedTimeFrom = start, CompletedTimeTo = end },
			ct).ConfigureAwait(true);

		Assert.Equal(4L, created.Total);
		Assert.Equal(created.Total, buckets.Sum(entry => entry.Created));
		Assert.Equal(3L, completed.Total);
		Assert.Equal(completed.Total, buckets.Sum(entry => entry.CompletedByStatus.Values.Sum()));
		foreach ((WorkflowStatus status, long count) in completed.CountsByStatus)
		{
			Assert.Equal(count, buckets.Sum(entry => entry.CompletedByStatus.GetValueOrDefault(status)));
		}

		Assert.All(buckets, entry => Assert.Equal(0L, (entry.Start - start).Ticks % bucket.Ticks));
		Assert.Equal(buckets.Select(entry => entry.Start).Order(), buckets.Select(entry => entry.Start));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetHistoryPage_PagesConcatenateToTheWholeHistory()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = $"history-{Guid.NewGuid():N}";
		List<WorkflowHistoryEnvelope> recorded =
		[
			.. Enumerable.Range(0, 5).Select(sequence => new WorkflowHistoryEnvelope
			{
				SequenceNumber = sequence,
				Payload = $"event {sequence.ToString(CultureInfo.InvariantCulture)}",
			}),
		];
		string executionId = await SeedAsync(instanceId, "History", WorkflowStatus.Running, history: recorded).ConfigureAwait(true);

		List<WorkflowHistoryEnvelope> paged = [];
		long? after = null;
		IReadOnlyList<WorkflowHistoryEnvelope> page;
		do
		{
			page = await Insights.GetHistoryPageAsync(instanceId, executionId, after, 2, ct).ConfigureAwait(true);
			paged.AddRange(page);
			after = page.Count > 0 ? page[^1].SequenceNumber : after;
		}
		while (page.Count == 2);

		IWorkflowStateStore state = _store;
		IReadOnlyList<WorkflowHistoryEnvelope> whole = await state.GetHistoryEventsAsync(instanceId, executionId, ct).ConfigureAwait(true);
		Assert.Equal(whole, paged);
		Assert.Equal(recorded, paged);

		IReadOnlyList<WorkflowHistoryEnvelope> rest = await Insights.GetHistoryPageAsync(instanceId, executionId, 2, pageSize: null, ct).ConfigureAwait(true);
		Assert.Equal([3L, 4L], rest.Select(envelope => envelope.SequenceNumber));
		Assert.Empty(await Insights.GetHistoryPageAsync(instanceId, executionId, 4, 2, ct).ConfigureAwait(true));
		Assert.Empty(await Insights.GetHistoryPageAsync(instanceId, "no-such-execution", afterSequence: null, pageSize: 2, ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetRecentRuns_ListsTheNewestInstancesOfExactlyThatName_WithoutEntities()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string name = $"runs-{Guid.NewGuid():N}";
		await SeedAsync($"{name}-1", name, WorkflowStatus.Completed).ConfigureAwait(true);
		await SeedAsync($"{name}-2", name, WorkflowStatus.Failed).ConfigureAwait(true);
		await SeedAsync($"{name}-3", name, WorkflowStatus.Running).ConfigureAwait(true);
		await SeedAsync($"{name}-longer", name + "-longer", WorkflowStatus.Running).ConfigureAwait(true);
		await SeedAsync(EntityInstanceId.Format(name, "key"), name, WorkflowStatus.Running).ConfigureAwait(true);

		IReadOnlyList<WorkflowSnapshot> runs = await Insights.GetRecentRunsAsync(name, 10, ct).ConfigureAwait(true);
		IReadOnlyList<WorkflowSnapshot> newest = await Insights.GetRecentRunsAsync(name, 2, ct).ConfigureAwait(true);

		Assert.Equal([$"{name}-3", $"{name}-2", $"{name}-1"], runs.Select(run => run.Instance.InstanceId));
		Assert.Equal([WorkflowStatus.Running, WorkflowStatus.Failed, WorkflowStatus.Completed], runs.Select(run => run.Status));
		Assert.Equal([$"{name}-3", $"{name}-2"], newest.Select(run => run.Instance.InstanceId));
		Assert.Empty(await Insights.GetRecentRunsAsync(name.ToUpperInvariant(), 10, ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryChildWorkflows_ListsOnlyTheDirectChildrenOfTheNamedParentExecutions()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string parent = $"parent-{Guid.NewGuid():N}";
		await SeedAsync($"{parent}-a", "Child", WorkflowStatus.Running, parent: Parent(parent, "p-1", 0)).ConfigureAwait(true);
		await SeedAsync($"{parent}-b", "Child", WorkflowStatus.Completed, parent: Parent(parent, "p-1", 1)).ConfigureAwait(true);
		await SeedAsync($"{parent}-earlier", "Child", WorkflowStatus.Completed, parent: Parent(parent, "p-0", 0)).ConfigureAwait(true);
		await SeedAsync($"{parent}-grandchild", "Child", WorkflowStatus.Running, parent: Parent($"{parent}-a", "a-1", 0)).ConfigureAwait(true);
		await SeedAsync($"{parent}-other", "Child", WorkflowStatus.Running, parent: Parent($"{parent}-someone-else", "p-1", 0)).ConfigureAwait(true);

		WorkflowQueryResult first = await Insights.QueryChildWorkflowsAsync(parent, ["p-1"], 1, continuationToken: null, ct).ConfigureAwait(true);
		WorkflowQueryResult second = await Insights.QueryChildWorkflowsAsync(parent, ["p-1"], 1, first.ContinuationToken, ct).ConfigureAwait(true);
		WorkflowQueryResult third = await Insights.QueryChildWorkflowsAsync(parent, ["p-1"], 1, second.ContinuationToken, ct).ConfigureAwait(true);
		WorkflowQueryResult both = await Insights.QueryChildWorkflowsAsync(parent, ["p-1", "p-0"], 10, continuationToken: null, ct).ConfigureAwait(true);

		Assert.Equal($"{parent}-a", Assert.Single(first.Instances).Instance.InstanceId);
		Assert.Equal($"{parent}-b", Assert.Single(second.Instances).Instance.InstanceId);
		Assert.Empty(third.Instances);
		Assert.Null(third.ContinuationToken);
		Assert.Equal([$"{parent}-a", $"{parent}-b", $"{parent}-earlier"], both.Instances.Select(child => child.Instance.InstanceId));
		Assert.Equal("p-0", both.Instances[2].Parent?.Instance.ExecutionId);
	}

	[Theory]
	[InlineData(false, 1L, 1L)]
	[InlineData(true, 3L, 2L)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetTrend_CountsHiddenInstancesOnlyWhenAsked_AndAgreesWithTheCounts(bool includeHidden, long expectedCreated, long expectedCompleted)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string prefix = $"trend-hidden-{Guid.NewGuid():N}";
		DateTime start = DateTime.UtcNow.AddMinutes(-30);
		DateTime end = start.AddHours(1);
		await SeedAsync($"{prefix}-visible", prefix, WorkflowStatus.Completed).ConfigureAwait(true);
		await SeedAsync($"{prefix}-done", prefix, WorkflowStatus.Completed, hidden: true).ConfigureAwait(true);
		await SeedAsync($"{prefix}-running", prefix, WorkflowStatus.Running, hidden: true).ConfigureAwait(true);

		IReadOnlyList<WorkflowTrendBucket> buckets = await Insights.GetTrendAsync(
			new WorkflowTrendQuery { TimeFrom = start, TimeTo = end, Bucket = TimeSpan.FromHours(1), NamePrefix = prefix, IncludeHidden = includeHidden },
			ct).ConfigureAwait(true);
		IWorkflowStateStore state = _store;
		WorkflowCountResult created = await state.CountAsync(
			new WorkflowQuery { NamePrefix = prefix, CreatedTimeFrom = start, CreatedTimeTo = end, IncludeHidden = includeHidden },
			ct).ConfigureAwait(true);

		Assert.Equal(expectedCreated, buckets.Sum(entry => entry.Created));
		Assert.Equal(expectedCreated, created.Total);
		Assert.Equal(expectedCompleted, buckets.Sum(entry => entry.CompletedByStatus.Values.Sum()));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetRecentRuns_ListsHiddenInstancesOnlyWhenAsked()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string name = $"runs-hidden-{Guid.NewGuid():N}";
		await SeedAsync($"{name}-visible", name, WorkflowStatus.Completed).ConfigureAwait(true);
		await SeedAsync($"{name}-hidden", name, WorkflowStatus.Completed, hidden: true).ConfigureAwait(true);

		IReadOnlyList<WorkflowSnapshot> byDefault = await Insights.GetRecentRunsAsync(name, 10, ct).ConfigureAwait(true);
		IReadOnlyList<WorkflowSnapshot> without = await Insights.GetRecentRunsAsync(name, 10, includeHidden: false, ct).ConfigureAwait(true);
		IReadOnlyList<WorkflowSnapshot> with = await Insights.GetRecentRunsAsync(name, 10, includeHidden: true, ct).ConfigureAwait(true);

		Assert.Equal($"{name}-visible", Assert.Single(byDefault).Instance.InstanceId);
		Assert.Equal($"{name}-visible", Assert.Single(without).Instance.InstanceId);
		Assert.Equal([$"{name}-hidden", $"{name}-visible"], with.Select(run => run.Instance.InstanceId));
		Assert.Equal([true, false], with.Select(run => run.IsHidden));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryChildWorkflows_ListsHiddenChildren_WithTheirFlag()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string parent = $"parent-hidden-{Guid.NewGuid():N}";
		await SeedAsync($"{parent}-a", "Child", WorkflowStatus.Running, parent: Parent(parent, "p-1", 0), hidden: true).ConfigureAwait(true);
		await SeedAsync($"{parent}-b", "Child", WorkflowStatus.Running, parent: Parent(parent, "p-1", 1)).ConfigureAwait(true);

		WorkflowQueryResult children = await Insights.QueryChildWorkflowsAsync(parent, ["p-1"], 10, continuationToken: null, ct).ConfigureAwait(true);

		Assert.Equal([$"{parent}-a", $"{parent}-b"], children.Instances.Select(child => child.Instance.InstanceId));
		Assert.Equal([true, false], children.Instances.Select(child => child.IsHidden));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryChildWorkflows_ListsAChildThatHasNotRun_WithItsParent()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string parent = $"parent-pending-{Guid.NewGuid():N}";
		string child = $"{parent}-child";
		IWorkflowStore sender = _store;

		// Created by the message that starts it: no claim, no turn and no checkpoint of its own has happened.
		await sender.SendMessagesAsync(
		[
			new WorkflowOutboundMessage
			{
				TargetInstanceId = child,
				Payload = """{"eventType":"ExecutionStarted"}""",
				TargetInstanceBootstrap = new WorkflowInstanceBootstrap
				{
					ExecutionId = Guid.NewGuid().ToString("N"),
					ExecutionCreatedAt = DateTime.UtcNow,
					Name = "Child",
					Version = "1.0",
					Parent = Parent(parent, "p-1", 3),
				},
			},
		], ct).ConfigureAwait(true);

		WorkflowQueryResult children = await Insights.QueryChildWorkflowsAsync(parent, ["p-1"], 10, continuationToken: null, ct).ConfigureAwait(true);

		WorkflowSnapshot listed = Assert.Single(children.Instances);
		Assert.Equal(child, listed.Instance.InstanceId);
		Assert.Equal(WorkflowStatus.Pending, listed.Status);
		Assert.Equal(parent, listed.Parent?.Instance.InstanceId);
		Assert.Equal("p-1", listed.Parent?.Instance.ExecutionId);
		Assert.Equal(3, listed.Parent?.TaskScheduleId);
	}

	private static ParentWorkflowInfo Parent(string instanceId, string executionId, int taskId)
		=> new() { Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = executionId }, TaskScheduleId = taskId };

	/// <summary>Creates one instance through the ordinary write path and checkpoints it into the given state.</summary>
	/// <returns>A task completing with the execution id.</returns>
	private async Task<string> SeedAsync(
		string instanceId,
		string name,
		WorkflowStatus status,
		string? customStatus = null,
		IReadOnlyList<WorkflowHistoryEnvelope>? history = null,
		ParentWorkflowInfo? parent = null,
		bool hidden = false)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		IWorkflowStore seeder = _store;
		string executionId = Guid.NewGuid().ToString("N");
		DateTime executionCreatedAt = DateTime.UtcNow;

		await seeder.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = executionId,
			ExecutionCreatedAt = executionCreatedAt,
			Name = name,
			Version = "1.0",
			StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
			DedupeStatuses = [],
			IsHidden = hidden,
		}, ct).ConfigureAwait(false);

		WorkflowWorkItemKind claimKind = EntityInstanceId.IsEntity(instanceId) ? WorkflowWorkItemKind.Entity : WorkflowWorkItemKind.Workflow;
		WorkflowClaim claim = (await seeder.TryClaimWorkflowAsync(claimKind, TimeSpan.FromSeconds(5), ct).ConfigureAwait(false))!;

		DateTime updatedAt = DateTime.UtcNow;
		await seeder.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
		{
			InstanceId = instanceId,
			ExecutionId = executionId,
			ExecutionCreatedAt = executionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = history ?? [],
			ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [],
			State = new WorkflowSnapshot
			{
				Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = executionId },
				Name = name,
				Version = "1.0",
				Status = status,
				CustomStatus = customStatus,
				Parent = parent,
				CreatedTime = executionCreatedAt,
				LastUpdatedTime = updatedAt,
				CompletedTime = status is WorkflowStatus.Completed or WorkflowStatus.Failed ? updatedAt : null,
			},
		}, ct).ConfigureAwait(false);

		return executionId;
	}
}
