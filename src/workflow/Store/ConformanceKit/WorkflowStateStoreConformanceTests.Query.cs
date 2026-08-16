// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

public abstract partial class WorkflowStateStoreConformanceTests
{
	/// <summary>
	/// A <c>NamePrefix</c> filter returns only the instance whose name starts with it, excluding an unrelated
	/// instance seeded alongside it.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryAsync_WithANamePrefixFilter_ReturnsOnlyMatchingInstances()
	{
		string prefix = $"query-name-{Guid.NewGuid():N}";
		(string matchingId, _, _) = await SeedCompletedInstanceAsync(name: $"{prefix}-Order").ConfigureAwait(false);
		await SeedCompletedInstanceAsync(name: "UnrelatedWorkflow").ConfigureAwait(false);

		WorkflowQueryResult result = await Store.QueryAsync(new WorkflowQuery { NamePrefix = prefix }, TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowSnapshot onlyMatch = Assert.Single(result.Instances);
		Assert.Equal(matchingId, onlyMatch.Instance.InstanceId);
	}

	/// <summary>
	/// A prefix containing an underscore is matched literally, not as a SQL <c>LIKE</c> wildcard: an instance
	/// whose name differs only where the underscores sit is excluded, proving the store escapes or avoids
	/// <c>LIKE</c> semantics for this filter.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryAsync_NamePrefixContainingAnUnderscore_IsNotTreatedAsAWildcard()
	{
		// A prefix is a prefix, not a pattern. A store that reaches for SQL LIKE inherits _ and % as wildcards for
		// free, and the result is a filter that quietly over-matches — the worst shape for a query surface, because
		// a caller sees plausible rows rather than an error. Underscores are ordinary in workflow names, so this is
		// reached by accident rather than by malice.
		string prefix = $"query_name_{Guid.NewGuid():N}";
		(string matchingId, _, _) = await SeedCompletedInstanceAsync(name: $"{prefix}-Order").ConfigureAwait(false);

		// Differs from the prefix only where the underscores are, so it matches iff they are wildcards.
		await SeedCompletedInstanceAsync(name: prefix.Replace('_', 'X') + "-Order").ConfigureAwait(false);

		WorkflowQueryResult result = await Store.QueryAsync(new WorkflowQuery { NamePrefix = prefix }, TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowSnapshot onlyMatch = Assert.Single(result.Instances);
		Assert.Equal(matchingId, onlyMatch.Instance.InstanceId);
	}

	/// <summary>
	/// <c>CountAsync</c> applied to a name-prefix filter agrees with the rows that filter would return: the
	/// total and the per-status breakdown both reflect only the matching instances, and a status with zero
	/// matches is absent from the breakdown rather than reported as zero.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CountAsync_HonoursTheSameFilterAsTheQuery()
	{
		// The contract that makes a count usable: it must agree with the rows the same filter returns. A count
		// answering a different filter is worse than none, because a dashboard shows totals that contradict its
		// own table and nothing appears broken.
		string prefix = $"count-{Guid.NewGuid():N}";
		await SeedCompletedInstanceAsync(name: $"{prefix}-A", status: WorkflowStatus.Completed).ConfigureAwait(false);
		await SeedCompletedInstanceAsync(name: $"{prefix}-B", status: WorkflowStatus.Completed).ConfigureAwait(false);
		await SeedCompletedInstanceAsync(name: $"{prefix}-C", status: WorkflowStatus.Failed).ConfigureAwait(false);
		await SeedCompletedInstanceAsync(name: "unrelated-workflow", status: WorkflowStatus.Completed).ConfigureAwait(false);

		WorkflowCountResult counts = await Store.CountAsync(
			new WorkflowQuery { NamePrefix = prefix },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(3, counts.Total);
		Assert.Equal(2, counts.CountsByStatus[WorkflowStatus.Completed]);
		Assert.Equal(1, counts.CountsByStatus[WorkflowStatus.Failed]);

		// Absent, not zero. A store inventing zeroes would be asserting which statuses exist, which is the engine's
		// business rather than storage's.
		Assert.False(counts.CountsByStatus.ContainsKey(WorkflowStatus.Running));
	}

	/// <summary>
	/// <c>PageSize</c> describes a page, not a filter: <c>CountAsync</c> with a page size of one still reports
	/// the full matching set's total, not the size of a single page.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CountAsync_IgnoresPaging_SoItCountsTheSetRatherThanThePage()
	{
		// PageSize describes a page, not a filter. A store honouring it would return the size of one page -- which
		// is the one number the caller can already work out, instead of the one it cannot.
		string prefix = $"count-paging-{Guid.NewGuid():N}";
		await SeedCompletedInstanceAsync(name: $"{prefix}-A").ConfigureAwait(false);
		await SeedCompletedInstanceAsync(name: $"{prefix}-B").ConfigureAwait(false);
		await SeedCompletedInstanceAsync(name: $"{prefix}-C").ConfigureAwait(false);

		WorkflowCountResult counts = await Store.CountAsync(
			new WorkflowQuery { NamePrefix = prefix, PageSize = 1 },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(3, counts.Total);
	}

	/// <summary>
	/// A <c>RuntimeStatus</c> filter returns only the instance in that status, excluding one seeded in the same
	/// isolated hub with a different status.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryAsync_WithARuntimeStatusFilter_ReturnsOnlyMatchingInstances()
	{
		// This test's own task hub is freshly isolated (see InitializeAsync), so the two instances seeded here
		// are the only ones the query below can possibly see.
		(string completedId, _, _) = await SeedCompletedInstanceAsync(status: WorkflowStatus.Completed).ConfigureAwait(false);
		await SeedCompletedInstanceAsync(status: WorkflowStatus.Failed).ConfigureAwait(false);

		WorkflowQueryResult result = await Store.QueryAsync(
			new WorkflowQuery { RuntimeStatus = [WorkflowStatus.Completed] },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowSnapshot onlyMatch = Assert.Single(result.Instances);
		Assert.Equal(completedId, onlyMatch.Instance.InstanceId);
	}

	/// <summary>
	/// A <c>Tags</c> filter returns only the instance carrying the requested tag value, excluding an untagged
	/// instance seeded alongside it.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryAsync_WithATagFilter_ReturnsOnlyInstancesCarryingAllRequestedTags()
	{
		string tagValue = Guid.NewGuid().ToString("N");
		(string taggedId, _, _) = await SeedCompletedInstanceAsync(tags: new Dictionary<string, string>(StringComparer.Ordinal) { ["team"] = tagValue }).ConfigureAwait(false);
		await SeedCompletedInstanceAsync().ConfigureAwait(false);

		// Set in the initializer rather than mutated after construction: the SPI models a query's tag filter as a
		// read-only dictionary, which is the one shape change the retype forced. Same filter, same assertion.
		WorkflowQuery query = new() { Tags = new Dictionary<string, string>(StringComparer.Ordinal) { ["team"] = tagValue } };

		WorkflowQueryResult result = await Store.QueryAsync(query, TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Contains(result.Instances, s => s.Instance.InstanceId == taggedId);
		Assert.All(result.Instances, s => Assert.Equal(taggedId, s.Instance.InstanceId));
	}

	/// <summary>
	/// A <c>CompletedTimeFrom</c>/<c>CompletedTimeTo</c> range including the instance's actual completion time
	/// returns it, while a range starting after that time excludes it.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryAsync_WithACompletedTimeRange_ExcludesInstancesOutsideIt()
	{
		(string insideId, _, DateTime completedAt) = await SeedCompletedInstanceAsync().ConfigureAwait(false);

		WorkflowQueryResult result = await Store.QueryAsync(new WorkflowQuery
		{
			InstanceIdPrefix = insideId,
			CompletedTimeFrom = completedAt.AddMinutes(-1),
			CompletedTimeTo = completedAt.AddMinutes(1),
		}, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Contains(result.Instances, s => s.Instance.InstanceId == insideId);

		WorkflowQueryResult outsideResult = await Store.QueryAsync(new WorkflowQuery
		{
			InstanceIdPrefix = insideId,
			CompletedTimeFrom = completedAt.AddDays(1),
		}, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.DoesNotContain(outsideResult.Instances, s => s.Instance.InstanceId == insideId);
	}

	/// <summary>
	/// The upper bound of a creation or completion time range excludes the instant it names, in a query and in a count
	/// alike, so adjacent ranges neither overlap nor leave a gap.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryAsync_AndCountAsync_ExcludeTheUpperBoundOfATimeRange()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		(string instanceId, _, _) = await SeedCompletedInstanceAsync().ConfigureAwait(false);
		WorkflowSnapshot stored = Assert.Single((await Store.QueryAsync(new WorkflowQuery { InstanceIdPrefix = instanceId }, ct).ConfigureAwait(false)).Instances);
		DateTime createdAt = stored.CreatedTime;
		DateTime completedAt = stored.CompletedTime!.Value;

		(WorkflowQuery Query, int Expected)[] cases =
		[
			(new WorkflowQuery { InstanceIdPrefix = instanceId, CreatedTimeTo = createdAt }, 0),
			(new WorkflowQuery { InstanceIdPrefix = instanceId, CreatedTimeFrom = createdAt, CreatedTimeTo = createdAt.AddMilliseconds(1) }, 1),
			(new WorkflowQuery { InstanceIdPrefix = instanceId, CompletedTimeTo = completedAt }, 0),
			(new WorkflowQuery { InstanceIdPrefix = instanceId, CompletedTimeFrom = completedAt, CompletedTimeTo = completedAt.AddMilliseconds(1) }, 1),
		];

		foreach ((WorkflowQuery query, int expected) in cases)
		{
			Assert.Equal(expected, (await Store.QueryAsync(query, ct).ConfigureAwait(false)).Instances.Count);
			Assert.Equal(expected, (await Store.CountAsync(query, ct).ConfigureAwait(false)).Total);
		}
	}

	/// <summary>
	/// <c>ExcludeEntities</c> omits instances whose ID is shaped like an entity ID (<c>@name@key</c>), while an
	/// ordinary instance matching the same name prefix is still returned.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryAsync_ExcludingEntities_OmitsInstancesShapedLikeAnEntityId()
	{
		string prefix = $"query-excl-{Guid.NewGuid():N}";
		string entityInstanceId = $"@{prefix}@key1";
		await SeedCompletedInstanceAsync(instanceId: entityInstanceId).ConfigureAwait(false);
		(string plainId, _, _) = await SeedCompletedInstanceAsync(name: prefix).ConfigureAwait(false);

		WorkflowQueryResult result = await Store.QueryAsync(
			new WorkflowQuery { NamePrefix = prefix, ExcludeEntities = true },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Contains(result.Instances, s => s.Instance.InstanceId == plainId);
		Assert.DoesNotContain(result.Instances, s => s.Instance.InstanceId == entityInstanceId);
	}

	/// <summary>
	/// Repeatedly following the <c>ContinuationToken</c> with a small <c>PageSize</c> eventually visits every
	/// matching instance exactly once, with no duplicates or omissions across pages.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryAsync_WithASmallPageSize_PagesThroughAllMatchesViaTheContinuationToken()
	{
		string prefix = $"query-page-{Guid.NewGuid():N}";
		HashSet<string> seeded = [];
		for (int i = 0; i < 5; i++)
		{
			(string id, _, _) = await SeedCompletedInstanceAsync(name: prefix).ConfigureAwait(false);
			seeded.Add(id);
		}

		HashSet<string> collected = [];
		string? continuationToken = null;
		do
		{
			WorkflowQueryResult page = await Store.QueryAsync(new WorkflowQuery
			{
				NamePrefix = prefix,
				PageSize = 2,
				ContinuationToken = continuationToken,
			}, TestContext.Current.CancellationToken).ConfigureAwait(false);

			foreach (WorkflowSnapshot state in page.Instances)
			{
				collected.Add(state.Instance.InstanceId);
			}

			continuationToken = page.ContinuationToken;
		}
		while (continuationToken is not null);

		Assert.Equal(seeded, collected);
	}

	/// <summary>A query row carries the deferred-start time the instance was created with.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryAsync_ReturnsTheScheduledStartTime()
	{
		string instanceId = NewInstanceId();
		DateTime scheduledStart = DateTime.UtcNow.AddHours(1);
		await Seeder.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = Guid.NewGuid().ToString("N"),
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = "DeferredWorkflow",
			Version = "1.0",
			StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
			ScheduledStartTime = scheduledStart,
			DedupeStatuses = [],
		}, TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowQueryResult result = await Store.QueryAsync(
			new WorkflowQuery { InstanceIdPrefix = instanceId },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowSnapshot only = Assert.Single(result.Instances);
		Assert.NotNull(only.ScheduledStartTime);

		// Compared with a tolerance: a store may keep less precision than DateTime carries.
		Assert.Equal(scheduledStart, only.ScheduledStartTime.Value, TimeSpan.FromMilliseconds(1));
	}

	/// <summary>A query row for a sub-workflow carries the parent's instance, execution and scheduling task ids.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryAsync_ReturnsTheParentLinkageOfASubWorkflow()
	{
		ParentWorkflowInfo parent = new()
		{
			Instance = new WorkflowInstanceId { InstanceId = "parent-instance", ExecutionId = "parent-execution" },
			TaskScheduleId = 7,
		};
		(string childId, _, _) = await SeedCompletedInstanceAsync(parent: parent).ConfigureAwait(false);

		WorkflowQueryResult result = await Store.QueryAsync(
			new WorkflowQuery { InstanceIdPrefix = childId },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowSnapshot only = Assert.Single(result.Instances);
		Assert.NotNull(only.Parent);
		Assert.Equal("parent-instance", only.Parent.Instance.InstanceId);
		Assert.Equal("parent-execution", only.Parent.Instance.ExecutionId);
		Assert.Equal(7, only.Parent.TaskScheduleId);
	}

	/// <summary>
	/// Paging newest first visits every instance exactly once, in the reverse of the oldest-first order, even when
	/// several share one creation time and a page boundary falls among them.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryAsync_NewestFirst_PagesTiedCreationTimesWithoutGaps()
	{
		string prefix = $"query-desc-{Guid.NewGuid():N}";
		DateTime tied = DateTime.UtcNow;
		List<string> seeded = [];
		for (int i = 0; i < 5; i++)
		{
			(string id, _, _) = await SeedCompletedInstanceAsync(name: prefix, createdAt: tied).ConfigureAwait(false);
			seeded.Add(id);
		}

		// One later instance, so the order is not decided by the tie-break alone.
		(string newest, _, _) = await SeedCompletedInstanceAsync(name: prefix, createdAt: tied.AddSeconds(1)).ConfigureAwait(false);
		seeded.Add(newest);

		List<string> ascending = await PageThroughAsync(prefix, sortDescending: false).ConfigureAwait(false);
		List<string> descending = await PageThroughAsync(prefix, sortDescending: true).ConfigureAwait(false);

		Assert.Equal(seeded.Order(StringComparer.Ordinal), descending.Order(StringComparer.Ordinal));
		Assert.Equal(newest, descending[0]);

		// Compared with the store's own ascending order rather than an ordinal sort, so the check does not depend on the
		// store's collation.
		Assert.Equal(Enumerable.Reverse(ascending), descending);
	}

	/// <summary>A continuation token read in one sort order is rejected when presented with the other.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryAsync_ATokenFromTheOtherSortOrder_IsRejected()
	{
		string prefix = $"query-mismatch-{Guid.NewGuid():N}";
		await SeedCompletedInstanceAsync(name: prefix).ConfigureAwait(false);
		await SeedCompletedInstanceAsync(name: prefix).ConfigureAwait(false);

		WorkflowQueryResult page = await Store.QueryAsync(
			new WorkflowQuery { NamePrefix = prefix, PageSize = 1, SortDescending = true },
			TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(page.ContinuationToken);

		await Assert.ThrowsAsync<ContinuationTokenMismatchException>(() => Store.QueryAsync(
			new WorkflowQuery { NamePrefix = prefix, PageSize = 1, ContinuationToken = page.ContinuationToken },
			TestContext.Current.CancellationToken)).ConfigureAwait(false);
	}

	/// <summary>Follows continuation tokens, two rows at a time, and returns the instance ids in the order they arrived.</summary>
	private async Task<List<string>> PageThroughAsync(string namePrefix, bool sortDescending)
	{
		List<string> collected = [];
		string? continuationToken = null;
		do
		{
			WorkflowQueryResult page = await Store.QueryAsync(new WorkflowQuery
			{
				NamePrefix = namePrefix,
				PageSize = 2,
				ContinuationToken = continuationToken,
				SortDescending = sortDescending,
			}, TestContext.Current.CancellationToken).ConfigureAwait(false);

			collected.AddRange(page.Instances.Select(state => state.Instance.InstanceId));
			continuationToken = page.ContinuationToken;
		}
		while (continuationToken is not null);

		return collected;
	}

	/// <summary>
	/// A hidden instance is left out of a query and its count unless <see cref="WorkflowQuery.IncludeHidden"/> is set,
	/// and the rows and the count agree either way.
	/// </summary>
	/// <param name="includeHidden">Whether the read asks for hidden instances.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryAsyncAndCountAsync_LeaveAHiddenInstanceOut_UnlessIncludeHidden(bool includeHidden)
	{
		string prefix = $"query-hidden-{Guid.NewGuid():N}";
		(string visibleId, _, _) = await SeedCompletedInstanceAsync(name: $"{prefix}-visible").ConfigureAwait(false);
		(string hiddenId, _, _) = await SeedCompletedInstanceAsync(name: $"{prefix}-hidden", isHidden: true).ConfigureAwait(false);
		WorkflowQuery query = new() { NamePrefix = prefix, IncludeHidden = includeHidden };

		WorkflowQueryResult result = await Store.QueryAsync(query, TestContext.Current.CancellationToken).ConfigureAwait(false);
		WorkflowCountResult counts = await Store.CountAsync(query, TestContext.Current.CancellationToken).ConfigureAwait(false);

		string[] expected = includeHidden ? [visibleId, hiddenId] : [visibleId];
		Assert.Equal(expected.Order(StringComparer.Ordinal), result.Instances.Select(snapshot => snapshot.Instance.InstanceId).Order(StringComparer.Ordinal));
		Assert.All(result.Instances, snapshot => Assert.Equal(snapshot.Instance.InstanceId == hiddenId, snapshot.IsHidden));
		Assert.Equal(expected.Length, counts.Total);
	}

	/// <summary>
	/// A hidden run stays hidden when its instance id is used again by a visible instance: with previous executions
	/// asked for and hidden ones not, only the visible run is listed and counted.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryAsyncAndCountAsync_LeaveAnEarlierHiddenRunOut_WhenItsIdIsReusedByAVisibleInstance()
	{
		string instanceId = NewInstanceId();
		await SeedCompletedInstanceAsync(instanceId: instanceId, isHidden: true).ConfigureAwait(false);
		string visibleExecutionId = Guid.NewGuid().ToString("N");
		await Seeder.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = visibleExecutionId,
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = "ConformanceTestWorkflow",
			Version = "1.0",
			StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
			DedupeStatuses = [WorkflowStatus.Completed],
		}, TestContext.Current.CancellationToken).ConfigureAwait(false);
		WorkflowQuery query = new() { InstanceIdPrefix = instanceId, IncludePreviousExecutions = true };

		WorkflowQueryResult result = await Store.QueryAsync(query, TestContext.Current.CancellationToken).ConfigureAwait(false);
		WorkflowCountResult counts = await Store.CountAsync(query, TestContext.Current.CancellationToken).ConfigureAwait(false);
		WorkflowQueryResult all = await Store.QueryAsync(query with { IncludeHidden = true }, TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(visibleExecutionId, Assert.Single(result.Instances).Instance.ExecutionId);
		Assert.Equal(1L, counts.Total);
		Assert.Equal([true, false], all.Instances.OrderBy(snapshot => snapshot.CreatedTime).Select(snapshot => snapshot.IsHidden));
	}

	/// <summary>A read of one instance by its id returns it, hidden or not, with its flag.</summary>
	/// <param name="isHidden">Whether the instance was created hidden.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetWorkflowStateAsync_ReturnsTheInstanceWithItsHiddenFlag(bool isHidden)
	{
		(string instanceId, _, _) = await SeedCompletedInstanceAsync(isHidden: isHidden).ConfigureAwait(false);

		WorkflowSnapshot? state = await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.NotNull(state);
		Assert.Equal(isHidden, state.IsHidden);
	}
}
