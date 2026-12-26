// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>
/// The name restriction cases of the kit. Each runs only for a store that declares <see cref="IWorkflowNameFilteringStore"/>
/// and skips, with a reason, for any other, so a third-party store that does not filter stays green.
/// </summary>
/// <remarks>
/// <strong>The expected rows come from <see cref="WorkflowNamePatterns"/>, never from the store.</strong> Each case seeds
/// instances of known names, asks the store under a pattern list, and compares with what the matcher says the list
/// allows. A store that declares the marker but ignores the patterns therefore fails every case with a restricted list.
/// </remarks>
public abstract partial class WorkflowStateStoreConformanceTests
{
	private const string NAME_FILTER_SKIP = "The store does not declare IWorkflowNameFilteringStore, so it promises no name filtering.";

	/// <summary>Gets the pattern lists the restricted cases run under, with the patterns joined by <c>|</c> and no text for an empty list.</summary>
	/// <value>One row per list: single and several patterns, <c>?</c>, lists that name the entity call or the event relay and so must not allow it, a wildcard over both, none that match, an empty one and the unrestricted one.</value>
	public static TheoryData<string> NamePatternLists =>
	[
		"Orders/*",
		"Orders/*|Billing/*",
		"Orders/Ship|Ledger/Sync|counter",
		"?rders/*|c?unter",
		"Workflow/*",
		"**",
		"Workflow/EntityCall|Orders/*",
		"Workflow/EventRelay|Orders/*",
		"Nothing",
		string.Empty,
		"*",
	];

	/// <summary>
	/// A restricted list returns exactly the instances the matcher allows, however the pages are cut, and the count agrees
	/// with the rows listed.
	/// </summary>
	/// <param name="list">The pattern list, joined by <c>|</c>.</param>
	[Theory]
	[MemberData(nameof(NamePatternLists))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryAsyncAndCountAsync_UnderANameRestriction_ReturnOnlyAllowedInstances_WithStablePaging(string list)
	{
		ArgumentNullException.ThrowIfNull(list);
		RequireNameFiltering();
		string[] patterns = ParsePatterns(list);
		List<NamedSeed> seeds = await SeedNamedInstancesAsync().ConfigureAwait(false);
		string[] expected = ExpectedIds(seeds, patterns);

		List<string> twoAtATime = await ListIdsAsync(patterns, 2).ConfigureAwait(false);
		List<string> threeAtATime = await ListIdsAsync(patterns, 3).ConfigureAwait(false);
		WorkflowCountResult count = await Store.CountAsync(new WorkflowQuery { AllowedNamePatterns = patterns }, TestContext.Current.CancellationToken).ConfigureAwait(false);

		string[] actual1 = [.. twoAtATime.Order(StringComparer.Ordinal)];
		Assert.Equal(expected, actual1);
		Assert.Equal(twoAtATime, threeAtATime);
		Assert.Equal(expected.Length, count.Total);
	}

	/// <summary>The trend counts only the instances the matcher allows. Entities are not part of a trend.</summary>
	/// <param name="list">The pattern list, joined by <c>|</c>.</param>
	[Theory]
	[MemberData(nameof(NamePatternLists))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetTrendAsync_UnderANameRestriction_CountsOnlyAllowedInstances(string list)
	{
		ArgumentNullException.ThrowIfNull(list);
		RequireNameFiltering();
		IWorkflowInsightsStore insights = Facet<IWorkflowInsightsStore>();
		string[] patterns = ParsePatterns(list);
		List<NamedSeed> seeds = await SeedNamedInstancesAsync().ConfigureAwait(false);

		IReadOnlyList<WorkflowTrendBucket> trend = await insights.GetTrendAsync(
			new WorkflowTrendQuery { TimeFrom = DateTime.UtcNow.AddHours(-3), TimeTo = DateTime.UtcNow.AddHours(1), Bucket = TimeSpan.FromHours(1), AllowedNamePatterns = patterns },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		long expected = seeds.Count(seed => !EntityInstanceId.IsEntity(seed.InstanceId) && WorkflowNamePatterns.IsExecutionAllowed(patterns, seed.Name, seed.InstanceId));
		Assert.Equal(expected, trend.Sum(static bucket => bucket.Created));
	}

	/// <summary>The entity list and the entity count hold only the entities the matcher allows.</summary>
	/// <param name="list">The pattern list, joined by <c>|</c>.</param>
	[Theory]
	[MemberData(nameof(NamePatternLists))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryEntitiesAsync_UnderANameRestriction_ListsAndCountsOnlyAllowedEntities(string list)
	{
		ArgumentNullException.ThrowIfNull(list);
		RequireNameFiltering();
		IWorkflowEntityStore entities = Facet<IWorkflowEntityStore>();
		string[] patterns = ParsePatterns(list);
		List<NamedSeed> seeds = await SeedNamedInstancesAsync().ConfigureAwait(false);
		string[] expected = ExpectedIds(seeds.Where(static seed => seed.Live), patterns);

		List<string> listed = [];
		string? token = null;
		int pages = 0;
		do
		{
			WorkflowEntityQueryResult page = await entities.QueryEntitiesAsync(
				new WorkflowEntityQuery { AllowedNamePatterns = patterns, PageSize = 1, ContinuationToken = token },
				TestContext.Current.CancellationToken).ConfigureAwait(false);
			listed.AddRange(page.Entities.Select(static entity => entity.InstanceId));
			token = page.ContinuationToken;
			Assert.InRange(++pages, 1, 50);
		}
		while (token is not null);

		string[] actual2 = [.. listed.Order(StringComparer.Ordinal)];
		Assert.Equal(expected, actual2);

		if (Store is IWorkflowInsightsStore insights)
		{
			long count = await insights.CountEntitiesAsync(new WorkflowEntityQuery { AllowedNamePatterns = patterns }, TestContext.Current.CancellationToken).ConfigureAwait(false);
			Assert.Equal(expected.Length, count);
		}
	}

	/// <summary>An approval is listed only when the execution that asked for it is allowed.</summary>
	/// <param name="list">The pattern list, joined by <c>|</c>.</param>
	[Theory]
	[MemberData(nameof(NamePatternLists))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryApprovalsAsync_UnderANameRestriction_ListsOnlyApprovalsOfAllowedExecutions(string list)
	{
		ArgumentNullException.ThrowIfNull(list);
		RequireNameFiltering();
		IWorkflowApprovalStore approvals = Facet<IWorkflowApprovalStore>();
		string[] patterns = ParsePatterns(list);
		(string Name, string InstanceId)[] plan =
		[
			("Orders/Ship", $"nf-approval-orders-{Guid.NewGuid():N}"),
			("Billing/Invoice", $"nf-approval-billing-{Guid.NewGuid():N}"),
			(WorkflowNamePatterns.ENTITY_CALL_WORKFLOW_NAME, $"nf-approval-call-{Guid.NewGuid():N}"),
			(WorkflowNamePatterns.EVENT_RELAY_WORKFLOW_NAME, $"nf-approval-relay-{Guid.NewGuid():N}"),
			("counter", $"@counter@{Guid.NewGuid():N}"),
		];
		Dictionary<string, (string Name, string InstanceId)> byApproval = [];
		foreach ((string name, string instanceId) in plan)
		{
			string approvalId = Guid.NewGuid().ToString("N");
			byApproval[approvalId] = (name, instanceId);
			await SeedCompletedInstanceAsync(
				instanceId,
				name,
				WorkflowStatus.Running,
				approvals: (id, executionId) => OpenApprovalChange(approvalId, id, executionId)).ConfigureAwait(false);
		}

		List<string> listed = [];
		string? token = null;
		int pages = 0;
		do
		{
			WorkflowApprovalQueryResult page = await approvals.QueryApprovalsAsync(
				new WorkflowApprovalQuery { AllowedNamePatterns = patterns, PageSize = 1, ContinuationToken = token },
				TestContext.Current.CancellationToken).ConfigureAwait(false);
			listed.AddRange(page.Approvals.Select(static approval => approval.Request.ApprovalId));
			token = page.ContinuationToken;
			Assert.InRange(++pages, 1, 50);
		}
		while (token is not null);

		string[] expected = [.. byApproval
			.Where(pair => WorkflowNamePatterns.IsExecutionAllowed(patterns, pair.Value.Name, pair.Value.InstanceId))
			.Select(static pair => pair.Key)
			.Order(StringComparer.Ordinal)];
		string[] actual3 = [.. listed.Order(StringComparer.Ordinal)];
		Assert.Equal(expected, actual3);
	}

	/// <summary>
	/// The cleanup report and the cleanup apply reach only the entities the matcher allows. The entities that qualify at all
	/// are what the same call reports for the unrestricted list, so the only thing the restriction may change is which of
	/// them are left out.
	/// </summary>
	/// <param name="list">The pattern list, joined by <c>|</c>.</param>
	[Theory]
	[MemberData(nameof(NamePatternLists))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EntityCleanup_UnderANameRestriction_ReportsAndDeletesOnlyAllowedEntities(string list)
	{
		ArgumentNullException.ThrowIfNull(list);
		RequireNameFiltering();
		IWorkflowEntityStore entities = Facet<IWorkflowEntityStore>();
		string[] patterns = ParsePatterns(list);
		List<NamedSeed> seeds = await SeedNamedInstancesAsync().ConfigureAwait(false);
		Dictionary<string, NamedSeed> entitySeeds = seeds.Where(static seed => EntityInstanceId.IsEntity(seed.InstanceId) && !seed.Live).ToDictionary(static seed => seed.InstanceId, StringComparer.Ordinal);
		CancellationToken ct = TestContext.Current.CancellationToken;

		EntityCleanupResult everything = await entities.ListEntitiesForCleanupAsync(
			new EntityCleanupRequest { ReleaseOrphanedLocks = false, RemoveEmptyEntities = true, AllowedNamePatterns = ["*"] },
			ct).ConfigureAwait(false);
		string[] qualifying = [.. everything.EmptyEntityInstanceIds.Where(entitySeeds.ContainsKey).Order(StringComparer.Ordinal)];
		Assert.NotEmpty(qualifying);
		string[] expected = [.. qualifying.Where(id => WorkflowNamePatterns.IsExecutionAllowed(patterns, entitySeeds[id].Name, id))];

		EntityCleanupResult report = await entities.ListEntitiesForCleanupAsync(
			new EntityCleanupRequest { ReleaseOrphanedLocks = false, RemoveEmptyEntities = true, AllowedNamePatterns = patterns },
			ct).ConfigureAwait(false);
		string[] actual4 = [.. report.EmptyEntityInstanceIds.Where(entitySeeds.ContainsKey).Order(StringComparer.Ordinal)];
		Assert.Equal(expected, actual4);

		// Every seeded id is named, the disallowed ones included: the pattern list alone decides what goes.
		EntityCleanupApplyResult applied = await entities.ApplyEntityCleanupAsync(
			new EntityCleanupApplyRequest { InstanceIds = [.. entitySeeds.Keys], AllowedNamePatterns = patterns },
			ct).ConfigureAwait(false);
		string[] actual5 = [.. applied.DeletedInstanceIds.Order(StringComparer.Ordinal)];
		Assert.Equal(expected, actual5);

		foreach (string id in entitySeeds.Keys)
		{
			WorkflowSnapshot? state = await Store.GetWorkflowStateAsync(id, null, ct).ConfigureAwait(false);
			Assert.Equal(!expected.Contains(id, StringComparer.Ordinal), state is not null);
		}
	}

	/// <summary>
	/// A restricted purge removes an instance only when every execution of it is allowed, and the count is the instances
	/// it removed. An instance whose executions have different names survives unless the list allows all of them.
	/// </summary>
	/// <param name="list">The pattern list, joined by <c>|</c>.</param>
	[Theory]
	[MemberData(nameof(NamePatternLists))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeInstancesAsync_UnderANameRestriction_RemovesOnlyInstancesWhoseEveryExecutionIsAllowed(string list)
	{
		ArgumentNullException.ThrowIfNull(list);
		RequireNameFiltering();
		string[] patterns = ParsePatterns(list);
		List<NamedSeed> seeds = await SeedNamedInstancesAsync().ConfigureAwait(false);
		string mixedId = $"nf-mixed-{Guid.NewGuid():N}";
		await SeedCompletedInstanceAsync(mixedId, "Orders/Ship", createdAt: DateTime.UtcNow.AddMinutes(-20)).ConfigureAwait(false);
		await SeedCompletedInstanceAsync(mixedId, "Billing/Invoice", createdAt: DateTime.UtcNow.AddMinutes(-10), dedupeStatuses: [WorkflowStatus.Completed]).ConfigureAwait(false);
		CancellationToken ct = TestContext.Current.CancellationToken;

		string[] expectedGone = ExpectedIds(seeds, patterns);
		bool mixedGoes = WorkflowNamePatterns.IsExecutionAllowed(patterns, "Orders/Ship", mixedId) && WorkflowNamePatterns.IsExecutionAllowed(patterns, "Billing/Invoice", mixedId);

		WorkflowPurgeResult result = await Store.PurgeInstancesAsync(
			new WorkflowPurgeFilter { CreatedTimeFrom = DateTime.UtcNow.AddHours(-3), RuntimeStatus = [WorkflowStatus.Completed], AllowedNamePatterns = patterns },
			ct).ConfigureAwait(false);

		Assert.Equal(expectedGone.Length + (mixedGoes ? 1 : 0), result.DeletedInstanceCount);
		foreach (NamedSeed seed in seeds)
		{
			WorkflowSnapshot? state = await Store.GetWorkflowStateAsync(seed.InstanceId, null, ct).ConfigureAwait(false);
			Assert.Equal(!expectedGone.Contains(seed.InstanceId, StringComparer.Ordinal), state is not null);
		}

		Assert.Equal(!mixedGoes, await Store.GetWorkflowStateAsync(mixedId, null, ct).ConfigureAwait(false) is not null);
	}

	private static string[] ParsePatterns(string list) => list.Length == 0 ? [] : list.Split('|');

	private static string[] ExpectedIds(IEnumerable<NamedSeed> seeds, string[] patterns)
		=> [.. seeds
			.Where(seed => WorkflowNamePatterns.IsExecutionAllowed(patterns, seed.Name, seed.InstanceId))
			.Select(static seed => seed.InstanceId)
			.Order(StringComparer.Ordinal)];

	private static WorkflowStoreApprovalChanges OpenApprovalChange(string approvalId, string instanceId, string executionId)
	{
		DateTime now = DateTime.UtcNow;
		DateTime requestedAt = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMillisecond));
		WorkflowApprovalRequest request = new()
		{
			ApprovalId = approvalId,
			InstanceId = instanceId,
			ExecutionId = executionId,
			TaskScheduledId = 0,
			GroupName = "operations",
			Description = "Conformance approval",
			RequestedAt = requestedAt,
			ExpiresAt = requestedAt + TimeSpan.FromHours(1),
		};

		return new WorkflowStoreApprovalChanges
		{
			Opened =
			[
				new WorkflowStoreApprovalOpening
				{
					Approval = request,
					TimeoutMessage = new WorkflowOutboundMessage
					{
						TargetInstanceId = instanceId,
						Payload = $$"""{"eventType":"ApprovalResolved","decision":"TimeOut","approvalId":"{{approvalId}}"}""",
						AvailableAt = request.ExpiresAt,
					},
				},
			],
			Closed = [],
		};
	}

	/// <summary>Skips the case unless the store under test declares that it applies name patterns.</summary>
	private void RequireNameFiltering()
		=> Assert.SkipWhen(Store is not IWorkflowNameFilteringStore, NAME_FILTER_SKIP);

	/// <summary>Gets a facet of the store under test, or skips the case for a store that has none.</summary>
	/// <typeparam name="TFacet">The facet interface.</typeparam>
	private TFacet Facet<TFacet>()
		where TFacet : class
	{
		Assert.SkipWhen(Store is not TFacet, $"The store does not implement {typeof(TFacet).Name}.");
		return (TFacet)(object)Store;
	}

	/// <summary>
	/// Seeds completed instances of known names: workflows of several names, one named like the entity call, one like the
	/// event relay, and two entities, each created a few seconds after the last so that the default order is the order of the list.
	/// </summary>
	private async Task<List<NamedSeed>> SeedNamedInstancesAsync()
	{
		string tag = Guid.NewGuid().ToString("N");
		(string Name, string InstanceId)[] plan =
		[
			("Orders/Ship", $"nf-orders-1-{tag}"),
			("Orders/Ship", $"nf-orders-2-{tag}"),
			("Orders/Return", $"nf-orders-3-{tag}"),
			("Billing/Invoice", $"nf-billing-1-{tag}"),
			("Billing/Invoice", $"nf-billing-2-{tag}"),
			("Ledger/Sync", $"nf-ledger-1-{tag}"),
			(WorkflowNamePatterns.ENTITY_CALL_WORKFLOW_NAME, $"nf-call-1-{tag}"),
			(WorkflowNamePatterns.EVENT_RELAY_WORKFLOW_NAME, $"nf-relay-1-{tag}"),
			("counter", $"@counter@{tag}"),
			("ledger", $"@ledger@{tag}"),
			("counter", $"@counter@live-{tag}"),
			("ledger", $"@ledger@live-{tag}"),
		];
		DateTime start = DateTime.UtcNow.AddMinutes(-30);
		List<NamedSeed> seeds = [];

		for (int index = 0; index < plan.Length; index++)
		{
			// A live entity publishes that it exists, as the engine does; the others are the empty entities a cleanup finds.
			bool live = plan[index].InstanceId.Contains("@live-", StringComparison.Ordinal);
			await SeedCompletedInstanceAsync(
				plan[index].InstanceId,
				plan[index].Name,
				createdAt: start.AddSeconds(index * 10),
				customStatus: live ? $"{{{EntityStatusTokens.EXISTS}}}" : null).ConfigureAwait(false);
			seeds.Add(new NamedSeed(plan[index].InstanceId, plan[index].Name, live));
		}

		return seeds;
	}

	private async Task<List<string>> ListIdsAsync(string[] patterns, int pageSize)
	{
		List<string> ids = [];
		string? token = null;
		int pages = 0;
		do
		{
			WorkflowQueryResult page = await Store.QueryAsync(
				new WorkflowQuery { AllowedNamePatterns = patterns, PageSize = pageSize, ContinuationToken = token },
				TestContext.Current.CancellationToken).ConfigureAwait(false);
			Assert.True(page.Instances.Count <= pageSize);
			ids.AddRange(page.Instances.Select(static snapshot => snapshot.Instance.InstanceId));
			token = page.ContinuationToken;
			Assert.InRange(++pages, 1, 50);
		}
		while (token is not null);

		return ids;
	}

	private sealed record NamedSeed(string InstanceId, string Name, bool Live);
}
