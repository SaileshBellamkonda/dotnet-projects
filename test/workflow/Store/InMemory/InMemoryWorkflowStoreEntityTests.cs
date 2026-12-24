// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Tests of the entity facet. The kit has no suite for it, so these follow the cases the PostgreSQL store is tested
/// with: what counts as an entity that exists, what its status says, and what a cleanup may delete.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryWorkflowStoreEntityTests : IAsyncDisposable
{
	private const string EXISTS = """{"entityExists":true}""";
	private const string LOCKED = """{"entityExists":true,"lockedBy":"order-1","backlogQueueSize":3}""";
	private const string GONE = """{"entityExists":false}""";
	private const string GONE_BUT_LOCKED = """{"entityExists":false,"lockedBy":"order-1"}""";

	private readonly ManualTimeProvider _clock = new();
	private readonly InMemoryWorkflowStore _store;

	public InMemoryWorkflowStoreEntityTests() => _store = new InMemoryWorkflowStore(new() { HubName = "entities" }, timeProvider: _clock);

	private IWorkflowEntityStore Entities => Assert.IsAssignableFrom<IWorkflowEntityStore>((object)_store);

	public ValueTask DisposeAsync() => _store.DisposeAsync();

	[Fact]
	public async Task GetEntityAsync_ReturnsTheEntity_AndItsStateOnlyWhenAsked()
	{
		await SeedAsync("@counter@a@b", EXISTS, state: "41");

		WorkflowEntityMetadata? with = await Entities.GetEntityAsync("@counter@a@b", includeState: true, TestContext.Current.CancellationToken);
		WorkflowEntityMetadata? without = await Entities.GetEntityAsync("@counter@a@b", includeState: false, TestContext.Current.CancellationToken);

		Assert.Equal(new WorkflowEntityMetadata { InstanceId = "@counter@a@b", LastModifiedTime = _clock.Now, State = "41" }, with);
		Assert.Equal(with! with { State = null }, without);
	}

	// Each field is read on its own: one of the wrong kind is left out and the others stand.
	[Theory]
	[InlineData(EXISTS, null, 0)]
	[InlineData(LOCKED, "order-1", 3)]
	[InlineData("""{"entityExists":true,"lockedBy":5,"backlogQueueSize":"x","more":[1]}""", null, 0)]
	[InlineData("""{"entityExists":true,"backlogQueueSize":"7"}""", null, 7)]
	[InlineData("""{"entityExists":true,"backlogQueueSize":-1}""", null, 0)]
	public async Task GetEntityAsync_ReadsTheHolderAndTheBacklogFromTheStatus(string status, string? lockedBy, int backlog)
	{
		await SeedAsync("@counter@a", status);

		WorkflowEntityMetadata? entity = await Entities.GetEntityAsync("@counter@a", includeState: false, TestContext.Current.CancellationToken);

		Assert.Equal(lockedBy, entity?.LockedBy);
		Assert.Equal(backlog, entity?.BacklogQueueSize);
	}

	// Only a boolean field of the status itself says that an entity exists.
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("{}")]
	[InlineData(GONE)]
	[InlineData("entityExists: true")]
	[InlineData("""{"entityExists":"true"}""")]
	[InlineData("""{"note":"entityExists"}""")]
	[InlineData("""{"inner":{"entityExists":true}}""")]
	[InlineData("""["entityExists"]""")]
	public async Task GetEntityAsync_OfAnEntityThatDoesNotExist_ReturnsNull(string? status)
	{
		await SeedAsync("@counter@a", status);

		Assert.Null(await Entities.GetEntityAsync("@counter@a", includeState: false, TestContext.Current.CancellationToken));
		Assert.Empty(await ListAsync(new WorkflowEntityQuery()));
	}

	[Fact]
	public async Task GetEntityAsync_OfAWorkflowInstance_ReturnsNull()
	{
		await _store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = "order",
			ExecutionId = "first",
			ExecutionCreatedAt = _clock.Now,
			Name = "Order",
			Version = "1.0",
			StartMessagePayload = "{}",
			DedupeStatuses = [],
		}, TestContext.Current.CancellationToken);
		await TurnAsync(WorkflowWorkItemKind.Workflow, "order", EXISTS);

		Assert.Null(await Entities.GetEntityAsync("order", includeState: false, TestContext.Current.CancellationToken));
		Assert.Empty(await ListAsync(new WorkflowEntityQuery()));
	}

	// The prefix is text, so an underscore in it stands for itself.
	[Fact]
	public async Task QueryEntitiesAsync_PagesThroughTheEntitiesOfAPrefix()
	{
		foreach (string id in (string[])["@counter@a_2", "@counter@ab1", "@ledger@a_1", "@counter@a_1"])
		{
			await SeedAsync(id, EXISTS);
		}

		List<string> listed = await ListAsync(new WorkflowEntityQuery { InstanceIdStartsWith = "@counter@a_", PageSize = 1 });

		Assert.Equal(["@counter@a_1", "@counter@a_2"], listed);
	}

	[Theory]
	[InlineData(true, "@counter@held")]
	[InlineData(false, "@counter@free")]
	[InlineData(null, "@counter@free @counter@held")]
	public async Task QueryEntitiesAsync_ByLock_ListsOnlyThose(bool? lockedOnly, string expected)
	{
		await SeedAsync("@counter@held", LOCKED);
		await SeedAsync("@counter@free", EXISTS);

		Assert.Equal(expected, string.Join(' ', await ListAsync(new WorkflowEntityQuery { LockedOnly = lockedOnly })));
	}

	[Fact]
	public async Task QueryEntitiesAsync_WithAPageSizeAboveTheLimit_ReturnsAThousandAndContinues()
	{
		for (int i = 0; i < 1001; i++)
		{
			await SeedAsync($"@counter@{i:D4}", EXISTS);
		}

		WorkflowEntityQueryResult page = await Entities.QueryEntitiesAsync(new WorkflowEntityQuery { PageSize = 5000 }, TestContext.Current.CancellationToken);

		Assert.Equal(1000, page.Entities.Count);
		Assert.NotNull(page.ContinuationToken);
	}

	[Fact]
	public async Task QueryEntitiesAsync_WithATokenItDidNotIssue_IsRefused()
		=> await Assert.ThrowsAsync<WorkflowStoreException>(() => Entities.QueryEntitiesAsync(
			new WorkflowEntityQuery { ContinuationToken = "not a token" }, TestContext.Current.CancellationToken));

	[Fact]
	public async Task QueryEntitiesAsync_UnderARestriction_FillsThePageWithAllowedEntities()
	{
		await SeedAsync("@counter@a", EXISTS);
		await SeedAsync("@ledger@b", EXISTS, name: "ledger");
		await SeedAsync("@ledger@c", EXISTS, name: "ledger");

		WorkflowEntityQueryResult page = await Entities.QueryEntitiesAsync(
			new WorkflowEntityQuery { AllowedNamePatterns = ["ledger"], PageSize = 2 }, TestContext.Current.CancellationToken);

		Assert.Equal(["@ledger@b", "@ledger@c"], page.Entities.Select(entity => entity.InstanceId));
		Assert.Empty(await ListAsync(new WorkflowEntityQuery { AllowedNamePatterns = [] }));
		Assert.Equal(3, (await ListAsync(new WorkflowEntityQuery { AllowedNamePatterns = ["*"] })).Count);
	}

	// A peek: what was listed is still there for the dispatcher to claim.
	[Fact]
	public async Task ListEntityBacklogAsync_ListsTheMessagesInDeliveryOrder_AndLeavesThem()
	{
		await SendAsync("@counter@a", "later", _clock.Now.AddMinutes(-1));
		await _store.SendMessagesAsync([Message("@counter@a", "first"), Message("@counter@a", "second")], TestContext.Current.CancellationToken);

		// The first message made no instance, so it was dropped. A bootstrap makes one.
		await SeedAsync("@counter@b", EXISTS);
		await _store.SendMessagesAsync([Message("@counter@b", "second"), Message("@counter@b", "third")], TestContext.Current.CancellationToken);
		await SendAsync("@counter@b", "first", _clock.Now.AddMinutes(-1));

		IReadOnlyList<EntityBacklogMessageEnvelope> all = await BacklogAsync("@counter@b", 50);
		IReadOnlyList<EntityBacklogMessageEnvelope> two = await BacklogAsync("@counter@b", 2);

		Assert.Empty(await BacklogAsync("@counter@a", 50));
		Assert.Equal(["first", "second", "third"], all.Select(message => message.Payload));
		Assert.Equal(["first", "second"], two.Select(message => message.Payload));
		Assert.Equal(_clock.Now.AddMinutes(-1), all[0].AvailableAt.UtcDateTime);
		Assert.Equal(_clock.Now, all[0].CreatedAt.UtcDateTime);
		WorkflowClaim claim = Assert.IsType<WorkflowClaim>(await ClaimAsync(WorkflowWorkItemKind.Entity));
		Assert.Equal(all.Select(message => message.MessageId).Order(), claim.Messages.Select(message => message.MessageId).Order());
	}

	[Theory]
	[InlineData(true, true, "@counter@held", "@counter@empty")]
	[InlineData(true, false, "@counter@held", "")]
	[InlineData(false, true, "", "@counter@empty")]
	[InlineData(false, false, "", "")]
	public async Task ListEntitiesForCleanupAsync_ReportsWhatIsAskedFor(bool locks, bool empties, string orphaned, string empty)
	{
		await SeedAsync("@counter@held", GONE_BUT_LOCKED);
		await SeedAsync("@counter@empty", GONE);
		await SeedAsync("@counter@live", EXISTS);

		EntityCleanupResult result = await ScanAsync(locks, empties);

		Assert.Equal(orphaned, string.Join(' ', result.InstanceIdsWithOrphanedLocks));
		Assert.Equal(empty, string.Join(' ', result.EmptyEntityInstanceIds));
	}

	// Anything that may still be of use keeps an entity: a status nothing can read, a backlog field, a message or a
	// step. A message for another instance keeps nothing.
	[Fact]
	public async Task ApplyEntityCleanupAsync_DeletesOnlyTheNamedEntitiesThatAreStillEmpty()
	{
		await SeedAsync("@counter@unreadable", "entityExists");
		await SeedAsync("@counter@backlog", """{"backlogQueueSize":0}""");
		await SeedAsync("@counter@live", EXISTS);
		await SeedAsync("@counter@held", GONE_BUT_LOCKED);
		await SeedAsync("@counter@stepping", GONE, step: true);
		await SeedAsync("@counter@unnamed", GONE);
		await SeedAsync("@counter@blank", null);
		await SeedAsync("@counter@listed", """["entityExists"]""");
		await SeedAsync("@counter@signalled", GONE);
		await SeedAsync("@counter@empty", GONE);
		await SendAsync("elsewhere", "{}");
		string[] scanned = [.. (await ScanAsync(locks: false, empties: true)).EmptyEntityInstanceIds];

		// Arrives between the scan and the deletion.
		await SendAsync("@counter@signalled", "{}");
		string[] named = [.. scanned.Where(id => id != "@counter@unnamed"), "@counter@live", "@counter@held", "@counter@unknown"];

		IReadOnlyList<string> deleted = await ApplyAsync(named);

		Assert.Equal(["@counter@blank", "@counter@empty", "@counter@listed", "@counter@signalled", "@counter@unnamed"], scanned);
		Assert.Equal(["@counter@blank", "@counter@empty", "@counter@listed"], deleted);
		Assert.Single(await BacklogAsync("@counter@signalled", 50));
		Assert.Empty(await _store.GetHistoryEventsAsync("@counter@empty", "first", TestContext.Current.CancellationToken));
		Assert.Null(await _store.GetWorkflowStateAsync("@counter@empty", null, TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task ApplyEntityCleanupAsync_WithoutAName_DeletesNothing()
	{
		await SeedAsync("@counter@empty", GONE);

		Assert.Empty(await ApplyAsync([]));
		Assert.Equal(["@counter@empty"], (await ScanAsync(locks: false, empties: true)).EmptyEntityInstanceIds);
	}

	[Fact]
	public async Task ApplyEntityCleanupAsync_SparesAnEntityThatChangedInsideTheIdleWindow()
	{
		await SeedAsync("@counter@old", GONE);
		_clock.Advance(TimeSpan.FromHours(1));
		await SeedAsync("@counter@recent", GONE);
		TimeSpan window = TimeSpan.FromHours(1);
		EntityCleanupResult scanned = await ScanAsync(locks: false, empties: true, window);

		IReadOnlyList<string> deleted = await ApplyAsync(["@counter@old", "@counter@recent"], window);

		Assert.Equal(["@counter@old"], scanned.EmptyEntityInstanceIds);
		Assert.Equal(["@counter@old"], deleted);
	}

	// The limit is spent on entities that are deleted, not on those left alone before them.
	[Fact]
	public async Task ApplyEntityCleanupAsync_WithALimit_DeletesThatManyOfTheAllowedEmptyOnes()
	{
		await SeedAsync("@counter@a", EXISTS);
		await SeedAsync("@counter@b", GONE);
		await SeedAsync("@ledger@c", GONE, name: "ledger");
		await SeedAsync("@ledger@d", GONE, name: "ledger");
		await SeedAsync("@ledger@e", GONE, name: "ledger");
		string[] all = ["@counter@a", "@counter@b", "@ledger@c", "@ledger@d", "@ledger@e"];

		IReadOnlyList<string> allowed = await ApplyAsync(all, limit: 2, patterns: ["ledger"]);
		IReadOnlyList<string> rest = await ApplyAsync(all, limit: 5);

		Assert.Equal(["@ledger@c", "@ledger@d"], allowed);
		Assert.Equal(["@counter@b", "@ledger@e"], rest);
		await Assert.ThrowsAsync<WorkflowStoreException>(() => ApplyAsync(all, limit: -1));
	}

	// Removing an entity removes every run of it, so a restricted caller has to be allowed each of them and not only
	// the current one.
	[Fact]
	public async Task ApplyEntityCleanupAsync_UnderARestriction_SparesAnEntityWithARunThatIsNotAllowed()
	{
		await SeedAsync("@ledger@empty", GONE, name: "secret");
		await ContinueAsync("@ledger@empty", GONE, name: "ledger");
		await SeedAsync("@ledger@held", GONE_BUT_LOCKED, name: "secret");
		await ContinueAsync("@ledger@held", GONE_BUT_LOCKED, name: "ledger");
		await SeedAsync("@ledger@plain", GONE, name: "ledger");
		string[] named = ["@ledger@empty", "@ledger@plain"];

		EntityCleanupResult scanned = await ScanAsync(locks: true, empties: true, patterns: ["ledger"]);
		IReadOnlyList<string> allowed = await ApplyAsync(named, patterns: ["ledger"]);

		Assert.Empty(scanned.InstanceIdsWithOrphanedLocks);
		Assert.Equal(["@ledger@plain"], scanned.EmptyEntityInstanceIds);
		Assert.Equal(["@ledger@plain"], allowed);
		Assert.NotNull(await _store.GetWorkflowStateAsync("@ledger@empty", "first", TestContext.Current.CancellationToken));
		Assert.Equal(["@ledger@empty"], await ApplyAsync(named, patterns: ["*"]));
	}

	// A signal sent after the deletion finds no entity, unless the sender asked for one to be made.
	[Fact]
	public async Task ApplyEntityCleanupAsync_LeavesTheIdFreeForANewEntity()
	{
		await SeedAsync("@counter@a", GONE);
		await ApplyAsync(["@counter@a"]);

		await SendAsync("@counter@a", "dropped");
		IReadOnlyList<EntityBacklogMessageEnvelope> dropped = await BacklogAsync("@counter@a", 50);
		await SeedAsync("@counter@a", EXISTS);

		Assert.Empty(dropped);
		Assert.NotNull(await Entities.GetEntityAsync("@counter@a", includeState: false, TestContext.Current.CancellationToken));
	}

	private static WorkflowOutboundMessage Message(string target, string payload, DateTime? availableAt = null)
		=> new() { TargetInstanceId = target, Payload = payload, AvailableAt = availableAt };

	private Task SendAsync(string target, string payload, DateTime? availableAt = null)
		=> _store.SendMessagesAsync([Message(target, payload, availableAt)], TestContext.Current.CancellationToken);

	private Task<WorkflowClaim?> ClaimAsync(WorkflowWorkItemKind kind)
		=> _store.TryClaimWorkflowAsync(kind, TimeSpan.Zero, TestContext.Current.CancellationToken);

	// An entity as its dispatcher leaves it after a turn: made by a signal, then checkpointed with its status.
	private async Task SeedAsync(string instanceId, string? status, string name = "counter", string? state = null, bool step = false)
	{
		await _store.SendMessagesAsync(
			[
				Message(instanceId, "{}") with
				{
					TargetInstanceBootstrap = new WorkflowInstanceBootstrap { ExecutionId = "first", ExecutionCreatedAt = _clock.Now, Name = name, Version = "1.0" },
				},
			],
			TestContext.Current.CancellationToken).ConfigureAwait(false);
		await TurnAsync(WorkflowWorkItemKind.Entity, instanceId, status, name, state, step).ConfigureAwait(false);
	}

	// A later turn that continues as a new execution, so the instance holds two runs.
	private async Task ContinueAsync(string instanceId, string? status, string name)
	{
		await SendAsync(instanceId, "{}").ConfigureAwait(false);
		await TurnAsync(WorkflowWorkItemKind.Entity, instanceId, status, name, nextExecutionId: "second").ConfigureAwait(false);
	}

	private async Task TurnAsync(
		WorkflowWorkItemKind kind, string instanceId, string? status, string name = "counter", string? state = null, bool step = false,
		string? nextExecutionId = null)
	{
		WorkflowClaim claim = Assert.IsType<WorkflowClaim>(await ClaimAsync(kind).ConfigureAwait(false));
		Assert.Equal(instanceId, claim.InstanceId);
		string executionId = nextExecutionId ?? claim.ExecutionId;
		await _store.CheckpointWorkflowAsync(
			new WorkflowStoreCheckpoint
			{
				InstanceId = instanceId,
				ExecutionId = executionId,
				ExecutionCreatedAt = claim.ExecutionCreatedAt,
				ContinuedFrom = nextExecutionId is null
					? null
					: new PriorWorkflowExecution { ExecutionId = claim.ExecutionId, ExecutionCreatedAt = claim.ExecutionCreatedAt },
				LockToken = claim.LockToken,
				NewHistoryEvents = [new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = "{}" }],
				ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
				WorkflowMessages = [],
				TimerMessages = [],
				StepMessages = step ? [Message(instanceId, "{}")] : [],
				State = new WorkflowSnapshot
				{
					Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = executionId },
					Name = name,
					Status = WorkflowStatus.Running,
					CustomStatus = status,
					Input = state,
				},
			},
			TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private Task<IReadOnlyList<EntityBacklogMessageEnvelope>> BacklogAsync(string instanceId, int limit)
		=> Entities.ListEntityBacklogAsync(instanceId, limit, TestContext.Current.CancellationToken);

	private Task<EntityCleanupResult> ScanAsync(bool locks, bool empties, TimeSpan? window = null, IReadOnlyList<string>? patterns = null)
		=> Entities.ListEntitiesForCleanupAsync(
			new EntityCleanupRequest
			{
				ReleaseOrphanedLocks = locks,
				RemoveEmptyEntities = empties,
				EmptyEntityIdleWindow = window,
				AllowedNamePatterns = patterns,
			},
			TestContext.Current.CancellationToken);

	private async Task<IReadOnlyList<string>> ApplyAsync(
		IReadOnlyList<string> instanceIds, TimeSpan? window = null, int? limit = null, IReadOnlyList<string>? patterns = null)
	{
		EntityCleanupApplyResult result = await Entities.ApplyEntityCleanupAsync(
			new EntityCleanupApplyRequest { InstanceIds = instanceIds, EmptyEntityIdleWindow = window, Limit = limit, AllowedNamePatterns = patterns },
			TestContext.Current.CancellationToken).ConfigureAwait(false);
		return result.DeletedInstanceIds;
	}

	// Every page, so that paging that skips or repeats an entity shows up.
	private async Task<List<string>> ListAsync(WorkflowEntityQuery query)
	{
		List<string> ids = [];
		string? continuationToken = null;
		do
		{
			WorkflowEntityQueryResult page = await Entities.QueryEntitiesAsync(
				query with { ContinuationToken = continuationToken }, TestContext.Current.CancellationToken).ConfigureAwait(false);
			Assert.True(page.Entities.Count <= query.PageSize);
			ids.AddRange(page.Entities.Select(entity => entity.InstanceId));
			continuationToken = page.ContinuationToken;
		}
		while (continuationToken is not null);

		return ids;
	}
}
