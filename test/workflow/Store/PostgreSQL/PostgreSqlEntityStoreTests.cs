// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves this provider's <see cref="IWorkflowEntityStore"/> surface against a real PostgreSQL container: the three
/// entity routines, and the custom-status token contract they are built on.
/// </summary>
/// <remarks>
/// <strong>Not in the conformance kit, deliberately.</strong> The kit's optional-facet idiom is a silent early
/// return when a store does not implement the facet under test, so an entity suite written there would pass
/// vacuously against any provider that never implemented it — including this one, if the implementation were
/// removed. These assertions therefore live provider-side, where the facet is not optional; the first test below
/// makes that non-optional-ness explicit rather than assumed.
/// <para>
/// Entities are seeded through the ordinary write path, because that is how the entity dispatcher will create them
/// too: an instance whose id follows <c>@name@key</c>, whose custom status carries the tokens, and whose input
/// carries the state the perpetual continue-as-new rotation would have written.
/// </para>
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is fixed and literal; every value is parameterized.")]
public sealed class PostgreSqlEntityStoreTests(PostgreSqlContainerFixture fixture) : IAsyncLifetime
{
	private PostgreSqlWorkflowStore _store = null!;

	private IWorkflowEntityStore Entities => _store;

	/// <summary>Gets the seeding surface. Every SPI member is implemented explicitly, so it is only reachable through the interface.</summary>
	private IWorkflowStore Seeder => _store;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		PostgreSqlWorkflowStoreOptions options = new()
		{
			HubName = $"entity-{Guid.NewGuid():N}",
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
	public void Store_ImplementsTheEntityFacet()
	{
		// The guard against a vacuous suite: every test below would pass by doing nothing if this were false.
		Assert.IsAssignableFrom<IWorkflowEntityStore>(_store);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_ExistingEntity_ReturnsMetadata_AndWithholdsStateUnlessAsked()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = EntityInstanceId.Format("counter", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(instanceId, state: """{"value":7}""", exists: true).ConfigureAwait(true);

		WorkflowEntityMetadata? withoutState = await Entities.GetEntityAsync(instanceId, includeState: false, ct).ConfigureAwait(true);
		WorkflowEntityMetadata? withState = await Entities.GetEntityAsync(instanceId, includeState: true, ct).ConfigureAwait(true);

		Assert.NotNull(withoutState);
		Assert.Equal(instanceId, withoutState.InstanceId);
		Assert.Null(withoutState.State);

		Assert.NotNull(withState);
		Assert.Equal("""{"value":7}""", withState.State);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_KeyContainingTheSeparator_RoundTrips()
	{
		// A key containing the separator is an explicit requirement. It works only because the id is split on the
		// FIRST '@' after the prefix, and because nothing between here and the database re-parses it.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = EntityInstanceId.Format("counter", $"tenant@{Guid.NewGuid():N}");
		await SeedEntityAsync(instanceId, state: """{"value":1}""", exists: true).ConfigureAwait(true);

		WorkflowEntityMetadata? entity = await Entities.GetEntityAsync(instanceId, includeState: true, ct).ConfigureAwait(true);

		Assert.NotNull(entity);
		Assert.Equal(instanceId, entity.InstanceId);
		Assert.True(EntityInstanceId.TryParse(entity.InstanceId, out string? name, out string? key));
		Assert.Equal("counter", name);
		Assert.StartsWith("tenant@", key, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_WithoutTheExistsToken_ReturnsNull_SoExistenceIsDecidedInSql()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = EntityInstanceId.Format("counter", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(instanceId, state: null, exists: false).ConfigureAwait(true);

		Assert.Null(await Entities.GetEntityAsync(instanceId, includeState: true, ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_OrdinaryWorkflowInstance_ReturnsNull()
	{
		// An instance id with no second '@' is a workflow by the generated column's own rule, even carrying the
		// exists token — so the entity facet must not see it.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = $"@notanentity-{Guid.NewGuid():N}";
		await SeedEntityAsync(instanceId, state: """{"value":1}""", exists: true).ConfigureAwait(true);

		Assert.Null(await Entities.GetEntityAsync(instanceId, includeState: true, ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryEntities_FiltersByPrefix_AndPagesStablyAcrossPages()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string prefix = $"{EntityInstanceId.SEPARATOR}cart{Guid.NewGuid():N}{EntityInstanceId.SEPARATOR}";
		List<string> seeded = [];
		for (int i = 0; i < 5; i++)
		{
			string id = prefix + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
			seeded.Add(id);
			await SeedEntityAsync(id, state: """{"v":1}""", exists: true).ConfigureAwait(true);
		}

		// One unrelated entity that must never appear under the prefix.
		await SeedEntityAsync(EntityInstanceId.Format("other", Guid.NewGuid().ToString("N")), state: """{"v":1}""", exists: true).ConfigureAwait(true);

		List<string> paged = [];
		string? token = null;
		do
		{
			WorkflowEntityQueryResult page = await Entities.QueryEntitiesAsync(
				new WorkflowEntityQuery { InstanceIdStartsWith = prefix, PageSize = 2, ContinuationToken = token },
				ct).ConfigureAwait(true);

			paged.AddRange(page.Entities.Select(e => e.InstanceId));
			token = page.ContinuationToken;
		}
		while (token is not null);

		Assert.Equal(seeded.Order(StringComparer.Ordinal), paged);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryEntities_PrefixContainingAnUnderscore_IsNotTreatedAsAWildcard()
	{
		// The reason this routine uses STARTS_WITH rather than LIKE: '_' is a single-character wildcard in LIKE,
		// and entity names very commonly contain one.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string discriminator = Guid.NewGuid().ToString("N");
		string wanted = EntityInstanceId.Format($"order_total{discriminator}", "a");
		string decoy = EntityInstanceId.Format($"orderXtotal{discriminator}", "a");

		await SeedEntityAsync(wanted, state: """{"v":1}""", exists: true).ConfigureAwait(true);
		await SeedEntityAsync(decoy, state: """{"v":1}""", exists: true).ConfigureAwait(true);

		WorkflowEntityQueryResult page = await Entities.QueryEntitiesAsync(
			new WorkflowEntityQuery { InstanceIdStartsWith = $"@order_total{discriminator}@" },
			ct).ConfigureAwait(true);

		Assert.Equal([wanted], page.Entities.Select(e => e.InstanceId));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryEntities_ExcludesEntitiesWithoutTheExistsToken()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string prefix = $"{EntityInstanceId.SEPARATOR}mixed{Guid.NewGuid():N}{EntityInstanceId.SEPARATOR}";
		string live = prefix + "live";
		string gone = prefix + "gone";

		await SeedEntityAsync(live, state: """{"v":1}""", exists: true).ConfigureAwait(true);
		await SeedEntityAsync(gone, state: null, exists: false).ConfigureAwait(true);

		WorkflowEntityQueryResult page = await Entities.QueryEntitiesAsync(
			new WorkflowEntityQuery { InstanceIdStartsWith = prefix },
			ct).ConfigureAwait(true);

		Assert.Equal([live], page.Entities.Select(e => e.InstanceId));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_Locked_ReportsTheHolderAndBacklog()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = EntityInstanceId.Format("counter", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(instanceId, state: """{"value":1}""", exists: true, lockedBy: "@caller@1", backlog: 3).ConfigureAwait(true);

		WorkflowEntityMetadata? entity = await Entities.GetEntityAsync(instanceId, includeState: false, ct).ConfigureAwait(true);

		Assert.NotNull(entity);
		Assert.Equal("@caller@1", entity.LockedBy);
		Assert.Equal(3, entity.BacklogQueueSize);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_Unlocked_ReportsNoHolderAndZeroBacklog()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = EntityInstanceId.Format("counter", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(instanceId, state: """{"value":1}""", exists: true).ConfigureAwait(true);

		WorkflowEntityMetadata? entity = await Entities.GetEntityAsync(instanceId, includeState: false, ct).ConfigureAwait(true);

		Assert.NotNull(entity);
		Assert.Null(entity.LockedBy);
		Assert.Equal(0, entity.BacklogQueueSize);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryEntities_LockedOnlyFilter_NarrowsToLockedOrUnlockedOnly()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string prefix = $"{EntityInstanceId.SEPARATOR}mix{Guid.NewGuid():N}{EntityInstanceId.SEPARATOR}";
		string locked = prefix + "locked";
		string unlocked = prefix + "unlocked";

		await SeedEntityAsync(locked, state: """{"v":1}""", exists: true, lockedBy: "@caller@1").ConfigureAwait(true);
		await SeedEntityAsync(unlocked, state: """{"v":1}""", exists: true).ConfigureAwait(true);

		WorkflowEntityQueryResult lockedOnly = await Entities.QueryEntitiesAsync(
			new WorkflowEntityQuery { InstanceIdStartsWith = prefix, LockedOnly = true },
			ct).ConfigureAwait(true);
		Assert.Equal([locked], lockedOnly.Entities.Select(e => e.InstanceId));

		WorkflowEntityQueryResult unlockedOnly = await Entities.QueryEntitiesAsync(
			new WorkflowEntityQuery { InstanceIdStartsWith = prefix, LockedOnly = false },
			ct).ConfigureAwait(true);
		Assert.Equal([unlocked], unlockedOnly.Entities.Select(e => e.InstanceId));

		WorkflowEntityQueryResult both = await Entities.QueryEntitiesAsync(
			new WorkflowEntityQuery { InstanceIdStartsWith = prefix, LockedOnly = null },
			ct).ConfigureAwait(true);
		Assert.Equal([locked, unlocked], both.Entities.Select(e => e.InstanceId).Order(StringComparer.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryEntities_TamperedContinuationToken_ThrowsTheStoresOwnExceptionType()
	{
		// A token arrives from outside the process, so a mangled one is an input error rather than a bug — and it
		// must not surface as a raw FormatException from the codec.
		CancellationToken ct = TestContext.Current.CancellationToken;

		await Assert.ThrowsAsync<WorkflowStoreException>(
			() => Entities.QueryEntitiesAsync(new WorkflowEntityQuery { ContinuationToken = "!!!not-base64!!!" }, ct)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListEntitiesForCleanup_SeparatesLockedFromEmpty_AndReportsNeitherWhenNotAsked()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string locked = EntityInstanceId.Format("locked", Guid.NewGuid().ToString("N"));
		string empty = EntityInstanceId.Format("empty", Guid.NewGuid().ToString("N"));
		string live = EntityInstanceId.Format("live", Guid.NewGuid().ToString("N"));

		await SeedEntityAsync(locked, state: null, exists: false, lockedBy: "@caller@1").ConfigureAwait(true);
		await SeedEntityAsync(empty, state: null, exists: false).ConfigureAwait(true);
		await SeedEntityAsync(live, state: """{"v":1}""", exists: true).ConfigureAwait(true);

		EntityCleanupResult both = await Entities.ListEntitiesForCleanupAsync(
			new EntityCleanupRequest { ReleaseOrphanedLocks = true, RemoveEmptyEntities = true },
			ct).ConfigureAwait(true);

		Assert.Contains(locked, both.InstanceIdsWithOrphanedLocks, StringComparer.Ordinal);
		Assert.Contains(empty, both.EmptyEntityInstanceIds, StringComparer.Ordinal);

		// A live entity is neither, and a locked one is never counted as empty even though it has no state.
		Assert.DoesNotContain(live, both.InstanceIdsWithOrphanedLocks, StringComparer.Ordinal);
		Assert.DoesNotContain(live, both.EmptyEntityInstanceIds, StringComparer.Ordinal);
		Assert.DoesNotContain(locked, both.EmptyEntityInstanceIds, StringComparer.Ordinal);

		EntityCleanupResult neither = await Entities.ListEntitiesForCleanupAsync(
			new EntityCleanupRequest { ReleaseOrphanedLocks = false, RemoveEmptyEntities = false },
			ct).ConfigureAwait(true);

		Assert.Empty(neither.InstanceIdsWithOrphanedLocks);
		Assert.Empty(neither.EmptyEntityInstanceIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListEntitiesForCleanup_IdleWindow_WithholdsAnEntityThatChangedTooRecently()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string empty = EntityInstanceId.Format("recent", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(empty, state: null, exists: false).ConfigureAwait(true);

		EntityCleanupResult withWindow = await Entities.ListEntitiesForCleanupAsync(
			new EntityCleanupRequest { ReleaseOrphanedLocks = false, RemoveEmptyEntities = true, EmptyEntityIdleWindow = TimeSpan.FromHours(1) },
			ct).ConfigureAwait(true);

		Assert.DoesNotContain(empty, withWindow.EmptyEntityInstanceIds, StringComparer.Ordinal);

		EntityCleanupResult withoutWindow = await Entities.ListEntitiesForCleanupAsync(
			new EntityCleanupRequest { ReleaseOrphanedLocks = false, RemoveEmptyEntities = true },
			ct).ConfigureAwait(true);

		Assert.Contains(empty, withoutWindow.EmptyEntityInstanceIds, StringComparer.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListEntitiesForCleanup_BacklogToken_KeepsAnEntityOutOfTheEmptySet()
	{
		// "Empty" is the absence of ALL THREE tokens. An entity with work still queued has nothing to delete.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string busy = EntityInstanceId.Format("busy", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(busy, state: null, exists: false, backlog: 3).ConfigureAwait(true);

		EntityCleanupResult result = await Entities.ListEntitiesForCleanupAsync(
			new EntityCleanupRequest { ReleaseOrphanedLocks = false, RemoveEmptyEntities = true },
			ct).ConfigureAwait(true);

		Assert.DoesNotContain(busy, result.EmptyEntityInstanceIds, StringComparer.Ordinal);
	}

	/// <summary>
	/// Seeds one instance through the ordinary write path, with an entity-shaped custom status.
	/// </summary>
	/// <remarks>
	/// Builds the custom status by hand from <see cref="EntityStatusTokens"/> rather than through a serializer,
	/// because the tokens are the contract SQL matches on: a test that went through a serializer would pass even
	/// if that serializer started writing spaces after its colons, which is exactly the change that would break
	/// every routine.
	/// <para>
	/// <strong>State is written by rotating the execution, not by updating one.</strong> An execution's input is
	/// immutable once it is set — the checkpoint upsert fills <c>INPUT</c> only while it is still <c>NULL</c> and
	/// never overwrites it, because what an execution started with cannot change. So this seeds the way the entity dispatcher
	/// will: a continue-as-new checkpoint that mints a new execution carrying the state as its input. Seeding any
	/// other way tests a shape production never produces.
	/// </para>
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListEntitiesForCleanup_EntityWithAMessageWaiting_IsNotReportedAsEmpty()
	{
		// THE IMPLICIT-DELETION INTERLOCK. An entity deletes itself by returning no state, which leaves an instance
		// row whose custom status carries none of the tokens — indistinguishable, to the cleanup predicate, from an
		// entity that was never used. That is fine right up until a signal lands for it, because the deletion and
		// the arrival are two independent writers and nothing orders them.
		//
		// The backlog token cannot close this. It is the DISPATCHER's count as of its last checkpoint, so a message
		// that arrives afterwards is invisible to it — which is precisely the window that matters. Only the queue
		// itself knows, so the predicate has to ask the queue.
		//
		// Getting this wrong destroys an entity that a workflow is at that moment waiting on: the purge deletes the
		// pending message along with the instance, so a caller parked on CallEntity is never answered.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string emptied = EntityInstanceId.Format("emptied", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(emptied, state: null, exists: false).ConfigureAwait(true);

		EntityCleanupRequest request = new() { ReleaseOrphanedLocks = false, RemoveEmptyEntities = true };

		EntityCleanupResult beforeTheSignal = await Entities.ListEntitiesForCleanupAsync(request, ct).ConfigureAwait(true);
		Assert.Contains(emptied, beforeTheSignal.EmptyEntityInstanceIds, StringComparer.Ordinal);

		await Seeder.SendMessagesAsync(
			[
				new WorkflowOutboundMessage
				{
					TargetInstanceId = emptied,
					Payload = """{"eventType":"EventRaised","name":"add"}""",
				},
			],
			ct).ConfigureAwait(true);

		EntityCleanupResult afterTheSignal = await Entities.ListEntitiesForCleanupAsync(request, ct).ConfigureAwait(true);
		Assert.DoesNotContain(emptied, afterTheSignal.EmptyEntityInstanceIds, StringComparer.Ordinal);

		// And the message is still there to be delivered — the point of withholding the advice in the first place.
		WorkflowClaim? claim = await Seeder.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);
		Assert.NotNull(claim);
		Assert.Equal(emptied, claim.InstanceId);
		Assert.Single(claim.Messages);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListEntitiesForCleanup_MessageForAnUnrelatedInstance_DoesNotShieldAnEmptyEntity()
	{
		// The other half, and the reason the queue predicate has to be correlated rather than a bare EXISTS: a
		// predicate that shielded every entity whenever the hub's queue was non-empty would pass the test above and
		// disable implicit deletion entirely for any busy hub.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string emptied = EntityInstanceId.Format("unshielded", Guid.NewGuid().ToString("N"));
		string other = EntityInstanceId.Format("noisy", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(emptied, state: null, exists: false).ConfigureAwait(true);

		await Seeder.SendMessagesAsync(
			[
				new WorkflowOutboundMessage
				{
					TargetInstanceId = other,
					Payload = """{"eventType":"EventRaised","name":"add"}""",
					TargetInstanceBootstrap = new WorkflowInstanceBootstrap
					{
						ExecutionId = Guid.NewGuid().ToString("N"),
						ExecutionCreatedAt = DateTime.UtcNow,
						Name = "autostart",
						Version = string.Empty,
					},
				},
			],
			ct).ConfigureAwait(true);

		EntityCleanupResult result = await Entities.ListEntitiesForCleanupAsync(
			new EntityCleanupRequest { ReleaseOrphanedLocks = false, RemoveEmptyEntities = true },
			ct).ConfigureAwait(true);

		Assert.Contains(emptied, result.EmptyEntityInstanceIds, StringComparer.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_DeletesEmptyEntities_AndSparesLockedOrLiveOnes()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string empty = EntityInstanceId.Format("empty", Guid.NewGuid().ToString("N"));
		string locked = EntityInstanceId.Format("locked", Guid.NewGuid().ToString("N"));
		string live = EntityInstanceId.Format("live", Guid.NewGuid().ToString("N"));

		await SeedEntityAsync(empty, state: null, exists: false).ConfigureAwait(true);
		await SeedEntityAsync(locked, state: null, exists: false, lockedBy: "@caller@1").ConfigureAwait(true);
		await SeedEntityAsync(live, state: """{"v":1}""", exists: true).ConfigureAwait(true);

		// All three are named, so a locked or a live entity is spared by what it is, not by being left out of the list.
		EntityCleanupApplyResult result = await Entities.ApplyEntityCleanupAsync(
			new EntityCleanupApplyRequest { InstanceIds = [empty, locked, live] },
			ct).ConfigureAwait(true);

		Assert.Contains(empty, result.DeletedInstanceIds, StringComparer.Ordinal);
		Assert.DoesNotContain(locked, result.DeletedInstanceIds, StringComparer.Ordinal);
		Assert.DoesNotContain(live, result.DeletedInstanceIds, StringComparer.Ordinal);

		Assert.False(await InstanceRowExistsAsync(empty, ct).ConfigureAwait(true));
		Assert.True(await InstanceRowExistsAsync(locked, ct).ConfigureAwait(true));
		Assert.True(await InstanceRowExistsAsync(live, ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_IdleWindow_SparesAnEntityThatChangedTooRecently()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string recent = EntityInstanceId.Format("recent", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(recent, state: null, exists: false).ConfigureAwait(true);

		EntityCleanupApplyResult withWindow = await Entities.ApplyEntityCleanupAsync(
			new EntityCleanupApplyRequest { InstanceIds = [recent], EmptyEntityIdleWindow = TimeSpan.FromHours(1) },
			ct).ConfigureAwait(true);

		Assert.DoesNotContain(recent, withWindow.DeletedInstanceIds, StringComparer.Ordinal);
		Assert.True(await InstanceRowExistsAsync(recent, ct).ConfigureAwait(true));

		EntityCleanupApplyResult withoutWindow = await Entities.ApplyEntityCleanupAsync(
			new EntityCleanupApplyRequest { InstanceIds = [recent] },
			ct).ConfigureAwait(true);

		Assert.Contains(recent, withoutWindow.DeletedInstanceIds, StringComparer.Ordinal);
		Assert.False(await InstanceRowExistsAsync(recent, ct).ConfigureAwait(true));
	}

	/// <summary>
	/// Proves the claim guard: <c>SP_APPLY_ENTITY_CLEANUP</c> adds a <c>LOCK_TOKEN IS NULL</c> check beyond
	/// <c>FN_LIST_ENTITIES_FOR_CLEANUP</c>'s own predicate, so a claim that outlived its checkpoint is never
	/// deleted out from under the worker holding it.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_ClaimedInstance_IsNeverDeleted()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string claimed = EntityInstanceId.Format("claimed", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(claimed, state: null, exists: false).ConfigureAwait(true);
		await SetLockTokenAsync(claimed, ct).ConfigureAwait(true);

		EntityCleanupApplyResult result = await Entities.ApplyEntityCleanupAsync(
			new EntityCleanupApplyRequest { InstanceIds = [claimed] },
			ct).ConfigureAwait(true);

		Assert.DoesNotContain(claimed, result.DeletedInstanceIds, StringComparer.Ordinal);
		Assert.True(await InstanceRowExistsAsync(claimed, ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_InstanceIds_DeletesOnlyThoseThatStillQualify()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string reviewed = EntityInstanceId.Format("reviewed", Guid.NewGuid().ToString("N"));
		string locked = EntityInstanceId.Format("reviewed-locked", Guid.NewGuid().ToString("N"));
		string live = EntityInstanceId.Format("reviewed-live", Guid.NewGuid().ToString("N"));
		string unreviewed = EntityInstanceId.Format("unreviewed", Guid.NewGuid().ToString("N"));

		await SeedEntityAsync(reviewed, state: null, exists: false).ConfigureAwait(true);
		await SeedEntityAsync(locked, state: null, exists: false, lockedBy: "@caller@1").ConfigureAwait(true);
		await SeedEntityAsync(live, state: """{"v":1}""", exists: true).ConfigureAwait(true);
		await SeedEntityAsync(unreviewed, state: null, exists: false).ConfigureAwait(true);

		EntityCleanupApplyResult nothing = await Entities.ApplyEntityCleanupAsync(new EntityCleanupApplyRequest { InstanceIds = [] }, ct).ConfigureAwait(true);
		EntityCleanupApplyResult result = await Entities.ApplyEntityCleanupAsync(
			new EntityCleanupApplyRequest { InstanceIds = [reviewed, locked, live] },
			ct).ConfigureAwait(true);

		Assert.Empty(nothing.DeletedInstanceIds);
		Assert.Equal(reviewed, Assert.Single(result.DeletedInstanceIds));
		Assert.False(await InstanceRowExistsAsync(reviewed, ct).ConfigureAwait(true));
		Assert.True(await InstanceRowExistsAsync(locked, ct).ConfigureAwait(true));
		Assert.True(await InstanceRowExistsAsync(live, ct).ConfigureAwait(true));
		// It qualifies, and the scan would report it, but it was not named.
		Assert.True(await InstanceRowExistsAsync(unreviewed, ct).ConfigureAwait(true));
	}

	/// <summary>Proves the batching limit: a call with a limit deletes no more than that many entities.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_Limit_CapsHowManyAreDeletedInOneCall()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string[] empties =
		[
			EntityInstanceId.Format("capped", Guid.NewGuid().ToString("N")),
			EntityInstanceId.Format("capped", Guid.NewGuid().ToString("N")),
			EntityInstanceId.Format("capped", Guid.NewGuid().ToString("N")),
		];

		foreach (string instanceId in empties)
		{
			await SeedEntityAsync(instanceId, state: null, exists: false).ConfigureAwait(true);
		}

		EntityCleanupApplyResult firstCall = await Entities.ApplyEntityCleanupAsync(
			new EntityCleanupApplyRequest { InstanceIds = empties, Limit = 1 },
			ct).ConfigureAwait(true);
		Assert.Single(firstCall.DeletedInstanceIds);

		EntityCleanupApplyResult secondCall = await Entities.ApplyEntityCleanupAsync(
			new EntityCleanupApplyRequest { InstanceIds = empties },
			ct).ConfigureAwait(true);
		Assert.Equal(2, secondCall.DeletedInstanceIds.Count);
	}

	/// <summary>
	/// Proves the core design guarantee: apply re-derives candidates rather than trusting a stale id list, so a
	/// message that arrives after a reviewed scan but before apply is never lost. Direct translation of
	/// <see cref="ListEntitiesForCleanup_EntityWithAMessageWaiting_IsNotReportedAsEmpty"/> into the delete
	/// context — the load-bearing test for this whole slice.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_ReDerivesCandidates_SoAMessageThatArrivedAfterAScanIsNotLost()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string emptied = EntityInstanceId.Format("racing", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(emptied, state: null, exists: false).ConfigureAwait(true);

		// The reviewed scan: reports the entity as a candidate, exactly as an operator would see before confirming.
		EntityCleanupResult scan = await Entities.ListEntitiesForCleanupAsync(
			new EntityCleanupRequest { ReleaseOrphanedLocks = false, RemoveEmptyEntities = true },
			ct).ConfigureAwait(true);
		Assert.Contains(emptied, scan.EmptyEntityInstanceIds, StringComparer.Ordinal);

		// A signal lands in the gap between the scan being reviewed and apply being confirmed.
		await Seeder.SendMessagesAsync(
			[
				new WorkflowOutboundMessage
				{
					TargetInstanceId = emptied,
					Payload = """{"eventType":"EventRaised","name":"add"}""",
				},
			],
			ct).ConfigureAwait(true);

		EntityCleanupApplyResult apply = await Entities.ApplyEntityCleanupAsync(
			new EntityCleanupApplyRequest { InstanceIds = [emptied] },
			ct).ConfigureAwait(true);

		Assert.DoesNotContain(emptied, apply.DeletedInstanceIds, StringComparer.Ordinal);
		Assert.True(await InstanceRowExistsAsync(emptied, ct).ConfigureAwait(true));

		// And the message survives to be delivered — the point of not trusting the stale scan result.
		WorkflowClaim? claim = await Seeder.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);
		Assert.NotNull(claim);
		Assert.Equal(emptied, claim.InstanceId);
		Assert.Single(claim.Messages);
	}

	/// <summary>
	/// A cleanup that meets an entity another transaction holds, as <c>SP_SEND_MESSAGES</c> does before it queues a signal,
	/// passes over it without waiting, and a later one finds the signal and leaves the entity.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_RacingAConcurrentSend_SkipsTheEntityAndKeepsTheSignal()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string emptied = EntityInstanceId.Format("racing-concurrent", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(emptied, state: null, exists: false).ConfigureAwait(true);

		NpgsqlConnection lockHolder = fixture.DataSource.CreateConnection();
		await using (lockHolder.ConfigureAwait(true))
		{
			await lockHolder.OpenAsync(ct).ConfigureAwait(true);
			NpgsqlTransaction lockHolderTx = await lockHolder.BeginTransactionAsync(ct).ConfigureAwait(true);
			await using (lockHolderTx.ConfigureAwait(true))
			{
				// Stands in for SP_SEND_MESSAGES's own lock step, which the fix takes before its message insert.
				NpgsqlCommand lockRow = new("SELECT 1 FROM WORKFLOW.INSTANCES WHERE HUB = @HUB AND INSTANCE_ID = @INSTANCE_ID FOR UPDATE", lockHolder, lockHolderTx);
				await using (lockRow.ConfigureAwait(true))
				{
					lockRow.Parameters.AddWithValue("HUB", _store.HubName);
					lockRow.Parameters.AddWithValue("INSTANCE_ID", emptied);
					await lockRow.ExecuteScalarAsync(ct).ConfigureAwait(true);
				}

				EntityCleanupApplyResult skipped = await Entities.ApplyEntityCleanupAsync(new EntityCleanupApplyRequest { InstanceIds = [emptied] }, ct)
					.WaitAsync(TimeSpan.FromSeconds(10), ct).ConfigureAwait(true);
				Assert.Empty(skipped.DeletedInstanceIds);

				// The rest of SP_SEND_MESSAGES: insert the message, recompute the
				// target's visibility exactly like the real procedure's own recompute does, then commit.
				NpgsqlCommand insertMessage = new(
					"INSERT INTO WORKFLOW.MESSAGES (HUB, TARGET_INSTANCE_ID, PAYLOAD) VALUES (@HUB, @TARGET, @PAYLOAD)",
					lockHolder,
					lockHolderTx);
				await using (insertMessage.ConfigureAwait(true))
				{
					insertMessage.Parameters.AddWithValue("HUB", _store.HubName);
					insertMessage.Parameters.AddWithValue("TARGET", emptied);
					insertMessage.Parameters.AddWithValue("PAYLOAD", """{"eventType":"EventRaised","name":"add"}""");
					await insertMessage.ExecuteNonQueryAsync(ct).ConfigureAwait(true);
				}

				NpgsqlCommand recomputeVisibility = new(
					"""
					UPDATE WORKFLOW.INSTANCES
					SET PENDING_AT = LEAST(COALESCE(PENDING_AT, CURRENT_TIMESTAMP), CURRENT_TIMESTAMP),
						VISIBLE_AT = LEAST(COALESCE(VISIBLE_AT, CURRENT_TIMESTAMP), CURRENT_TIMESTAMP)
					WHERE HUB = @HUB AND INSTANCE_ID = @TARGET
					""",
					lockHolder,
					lockHolderTx);
				await using (recomputeVisibility.ConfigureAwait(true))
				{
					recomputeVisibility.Parameters.AddWithValue("HUB", _store.HubName);
					recomputeVisibility.Parameters.AddWithValue("TARGET", emptied);
					await recomputeVisibility.ExecuteNonQueryAsync(ct).ConfigureAwait(true);
				}

				await lockHolderTx.CommitAsync(ct).ConfigureAwait(true);

				EntityCleanupApplyResult result = await Entities.ApplyEntityCleanupAsync(new EntityCleanupApplyRequest { InstanceIds = [emptied] }, ct).ConfigureAwait(true);

				Assert.DoesNotContain(emptied, result.DeletedInstanceIds, StringComparer.Ordinal);
				Assert.True(await InstanceRowExistsAsync(emptied, ct).ConfigureAwait(true));

				WorkflowClaim? claim = await Seeder.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);
				Assert.NotNull(claim);
				Assert.Equal(emptied, claim.InstanceId);
				Assert.Single(claim.Messages);
			}
		}
	}

	/// <summary>
	/// The other direction: a real, concurrent <c>SP_SEND_MESSAGES</c> call that loses the lock race to a cleanup
	/// call already in flight must silently skip the vanished target, rather than inserting a message that would
	/// otherwise sit orphaned forever (nothing scans <c>MESSAGES</c> for a target with no <c>INSTANCES</c> row).
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_RacingAConcurrentCleanupThatWins_SilentlySkipsTheVanishedTarget()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string emptied = EntityInstanceId.Format("racing-cleanup-wins", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(emptied, state: null, exists: false).ConfigureAwait(true);

		NpgsqlConnection cleanupHolder = fixture.DataSource.CreateConnection();
		await using (cleanupHolder.ConfigureAwait(true))
		{
			await cleanupHolder.OpenAsync(ct).ConfigureAwait(true);
			NpgsqlTransaction cleanupTx = await cleanupHolder.BeginTransactionAsync(ct).ConfigureAwait(true);
			await using (cleanupTx.ConfigureAwait(true))
			{
				// Runs SP_APPLY_ENTITY_CLEANUP's full body (lock + fresh re-check + delete) but withholds the
				// commit, so it keeps holding the row lock statement 1 acquired.
				NpgsqlCommand applyCleanup = new("CALL WORKFLOW.SP_APPLY_ENTITY_CLEANUP(@P_HUB, @P_EMPTY_IDLE_WINDOW, @P_LIMIT, NULL)", cleanupHolder, cleanupTx);
				await using (applyCleanup.ConfigureAwait(true))
				{
					applyCleanup.Parameters.AddWithValue("P_HUB", _store.HubName);
					applyCleanup.Parameters.AddWithValue("P_EMPTY_IDLE_WINDOW", DBNull.Value);
					applyCleanup.Parameters.AddWithValue("P_LIMIT", DBNull.Value);
					await applyCleanup.ExecuteNonQueryAsync(ct).ConfigureAwait(true);
				}

				Task sendTask = Seeder.SendMessagesAsync(
					[new WorkflowOutboundMessage { TargetInstanceId = emptied, Payload = """{"eventType":"EventRaised","name":"add"}""" }],
					ct);

				Assert.True(await WaitForABlockedLockAsync(ct).ConfigureAwait(true), "The send call never blocked on the held lock — the test setup is not exercising the race it claims to.");

				await cleanupTx.CommitAsync(ct).ConfigureAwait(true);
				await sendTask.ConfigureAwait(true);

				Assert.False(await InstanceRowExistsAsync(emptied, ct).ConfigureAwait(true));
				Assert.False(await MessageExistsForTargetAsync(emptied, ct).ConfigureAwait(true));
			}
		}
	}

	/// <summary>
	/// The same race for a message that carries a bootstrap, which every signal from outside a workflow does: the send
	/// must wait for a cleanup that already holds the row, and then create the entity afresh. Without that lock the
	/// message is inserted while the cleanup cannot see it, and the instance is deleted from beneath it.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_WithABootstrap_RacingACleanupHoldingTheRow_CreatesTheEntityAfresh()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string emptied = EntityInstanceId.Format("racing-bootstrap", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(emptied, state: null, exists: false).ConfigureAwait(true);

		NpgsqlConnection cleanupHolder = fixture.DataSource.CreateConnection();
		await using (cleanupHolder.ConfigureAwait(true))
		{
			await cleanupHolder.OpenAsync(ct).ConfigureAwait(true);
			NpgsqlTransaction cleanupTx = await cleanupHolder.BeginTransactionAsync(ct).ConfigureAwait(true);
			await using (cleanupTx.ConfigureAwait(true))
			{
				// Stands in for SP_APPLY_ENTITY_CLEANUP's first statement: the candidate is locked, not yet deleted.
				NpgsqlCommand lockRow = new("SELECT 1 FROM WORKFLOW.INSTANCES WHERE HUB = @HUB AND INSTANCE_ID = @INSTANCE_ID FOR UPDATE", cleanupHolder, cleanupTx);
				await using (lockRow.ConfigureAwait(true))
				{
					lockRow.Parameters.AddWithValue("HUB", _store.HubName);
					lockRow.Parameters.AddWithValue("INSTANCE_ID", emptied);
					await lockRow.ExecuteScalarAsync(ct).ConfigureAwait(true);
				}

				Task sendTask = Seeder.SendMessagesAsync(
					[
						new WorkflowOutboundMessage
						{
							TargetInstanceId = emptied,
							Payload = """{"eventType":"EventRaised","name":"add"}""",
							TargetInstanceBootstrap = new WorkflowInstanceBootstrap
							{
								ExecutionId = Guid.NewGuid().ToString("N"),
								ExecutionCreatedAt = DateTime.UtcNow,
								Name = "racing-bootstrap",
								Version = string.Empty,
							},
						},
					],
					ct);

				Assert.True(await WaitForABlockedLockAsync(ct).ConfigureAwait(true), "The send call never blocked on the held lock — the test setup is not exercising the race it claims to.");

				// The rest of the cleanup: delete everything it can see, the instance row last.
				NpgsqlCommand delete = new(
					"""
					DELETE FROM WORKFLOW.HISTORY WHERE HUB = @HUB AND INSTANCE_ID = @INSTANCE_ID;
					DELETE FROM WORKFLOW.EXECUTIONS WHERE HUB = @HUB AND INSTANCE_ID = @INSTANCE_ID;
					DELETE FROM WORKFLOW.MESSAGES WHERE HUB = @HUB AND TARGET_INSTANCE_ID = @INSTANCE_ID;
					DELETE FROM WORKFLOW.INSTANCES WHERE HUB = @HUB AND INSTANCE_ID = @INSTANCE_ID;
					""",
					cleanupHolder,
					cleanupTx);
				await using (delete.ConfigureAwait(true))
				{
					delete.Parameters.AddWithValue("HUB", _store.HubName);
					delete.Parameters.AddWithValue("INSTANCE_ID", emptied);
					await delete.ExecuteNonQueryAsync(ct).ConfigureAwait(true);
				}

				await cleanupTx.CommitAsync(ct).ConfigureAwait(true);
				await sendTask.ConfigureAwait(true);

				Assert.True(await InstanceRowExistsAsync(emptied, ct).ConfigureAwait(true), "The message was queued against an instance that no longer exists.");

				WorkflowClaim? claim = await Seeder.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);
				Assert.NotNull(claim);
				Assert.Equal(emptied, claim.InstanceId);
				Assert.Single(claim.Messages);
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_ConcurrentSendsToOverlappingEntitySetsInDifferentOrders_NeverDeadlock()
	{
		// SP_SEND_MESSAGES locks entity targets in ascending INSTANCE_ID order specifically to prevent this: two
		// concurrent calls locking the same two rows in opposite orders is the textbook deadlock shape.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string a = EntityInstanceId.Format("deadlock-a", Guid.NewGuid().ToString("N"));
		string b = EntityInstanceId.Format("deadlock-b", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(a, state: """{"v":1}""", exists: true).ConfigureAwait(true);
		await SeedEntityAsync(b, state: """{"v":1}""", exists: true).ConfigureAwait(true);

		for (int iteration = 0; iteration < 25; iteration++)
		{
			Task sendAThenB = Seeder.SendMessagesAsync(
				[
					new WorkflowOutboundMessage { TargetInstanceId = a, Payload = """{"eventType":"EventRaised","name":"x"}""" },
					new WorkflowOutboundMessage { TargetInstanceId = b, Payload = """{"eventType":"EventRaised","name":"x"}""" },
				],
				ct);
			Task sendBThenA = Seeder.SendMessagesAsync(
				[
					new WorkflowOutboundMessage { TargetInstanceId = b, Payload = """{"eventType":"EventRaised","name":"x"}""" },
					new WorkflowOutboundMessage { TargetInstanceId = a, Payload = """{"eventType":"EventRaised","name":"x"}""" },
				],
				ct);

			await Task.WhenAll(sendAThenB, sendBThenA).ConfigureAwait(true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListEntityBacklog_MessagesQueuedForTheEntity_AreListedOldestFirst()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = EntityInstanceId.Format("counter", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(instanceId, state: null, exists: false).ConfigureAwait(true);

		await Seeder.SendMessagesAsync(
			[
				new WorkflowOutboundMessage
				{
					TargetInstanceId = instanceId,
					Payload = """{"eventType":"EntityCallScheduled","name":"add","input":"1"}""",
					AvailableAt = DateTime.UtcNow,
				},
				new WorkflowOutboundMessage
				{
					TargetInstanceId = instanceId,
					Payload = """{"eventType":"EntityCallScheduled","name":"subtract","input":"2"}""",
					AvailableAt = DateTime.UtcNow.AddSeconds(1),
				},
			],
			ct).ConfigureAwait(true);

		IReadOnlyList<EntityBacklogMessageEnvelope> backlog = await Entities.ListEntityBacklogAsync(instanceId, limit: 50, ct).ConfigureAwait(true);

		Assert.Equal(2, backlog.Count);
		Assert.Contains("\"name\":\"add\"", backlog[0].Payload, StringComparison.Ordinal);
		Assert.Contains("\"name\":\"subtract\"", backlog[1].Payload, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListEntityBacklog_MessagesOfOneSend_AreListedInTheOrderSent()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = EntityInstanceId.Format("counter", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(instanceId, state: null, exists: false).ConfigureAwait(true);
		List<WorkflowOutboundMessage> messages = [.. Enumerable.Range(1, 8).Select(position => new WorkflowOutboundMessage
		{
			TargetInstanceId = instanceId,
			Payload = $$"""{"eventType":"EntityCallScheduled","position":{{position}}}""",
		})];

		await Seeder.SendMessagesAsync(messages, ct).ConfigureAwait(true);
		IReadOnlyList<EntityBacklogMessageEnvelope> backlog = await Entities.ListEntityBacklogAsync(instanceId, limit: 50, ct).ConfigureAwait(true);

		Assert.Equal(messages.Select(message => message.Payload), backlog.Select(message => message.Payload));
	}

	[Theory]
	[InlineData("SELECT * FROM workflow.fn_query_entities(p_hub => @hub, p_page_size => 10)")]
	[InlineData("SELECT * FROM workflow.fn_list_entities_for_cleanup(p_hub => @hub, p_remove_empty_entities => TRUE, p_limit => 10)")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnEntityPage_FetchesEachExecutionByItsKey_InsteadOfReadingThoseOfTheHub(string call)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await SeedEntitiesAmongOtherExecutionsAsync(ct).ConfigureAwait(true);

		string plans = await RoutinePlans.ExplainAsync(fixture.DataSource, call, _store.HubName, ct).ConfigureAwait(true);

		string partition = $"executions_{DateTime.UtcNow.AddMinutes(-1):yyyy_MM}";
		Assert.Contains($"on {partition}", plans, StringComparison.Ordinal);
		Assert.DoesNotContain($"Seq Scan on {partition}", plans, StringComparison.Ordinal);
		Assert.Contains("using idx_instances_entities_order on instances", plans, StringComparison.Ordinal);
		Assert.DoesNotContain("Hash Join", plans, StringComparison.Ordinal);
		Assert.DoesNotContain("Merge Join", plans, StringComparison.Ordinal);
	}

	/// <summary>Seeds entities, half of them empty, among many times as many executions of workflows.</summary>
	private async Task SeedEntitiesAmongOtherExecutionsAsync(CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("""
			WITH seeded AS (
				SELECT CASE WHEN g <= 2000 THEN '@seed@' ELSE 'seed-' END || g AS instance_id,
					CASE WHEN g <= 2000 AND g % 2 = 0 THEN '{"entityExists":true}' END AS custom_status,
					CURRENT_TIMESTAMP - INTERVAL '1 minute' AS created_at
				FROM generate_series(1, 10000) AS g
			), instances AS (
				INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status)
				SELECT @hub, s.instance_id, 'execution', s.created_at, 'Completed'
				FROM seeded AS s
			)
			INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, run_status, custom_status)
			SELECT @hub, s.instance_id, 'execution', s.created_at, 'Seed', 'Completed', s.custom_status
			FROM seeded AS s
			""");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _store.HubName);
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}

		NpgsqlCommand analyze = fixture.DataSource.CreateCommand("ANALYZE workflow.executions, workflow.instances");
		await using (analyze.ConfigureAwait(false))
		{
			_ = await analyze.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListEntityBacklog_AnEntityWithNoBacklog_ReturnsAnEmptyList()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = EntityInstanceId.Format("counter", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(instanceId, state: """{"value":1}""", exists: true).ConfigureAwait(true);

		IReadOnlyList<EntityBacklogMessageEnvelope> backlog = await Entities.ListEntityBacklogAsync(instanceId, limit: 50, ct).ConfigureAwait(true);

		Assert.Empty(backlog);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListEntityBacklog_RespectsTheLimit()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = EntityInstanceId.Format("counter", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(instanceId, state: null, exists: false).ConfigureAwait(true);

		await Seeder.SendMessagesAsync(
			[
				new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EntityCallScheduled","name":"a"}""" },
				new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EntityCallScheduled","name":"b"}""" },
				new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EntityCallScheduled","name":"c"}""" },
			],
			ct).ConfigureAwait(true);

		IReadOnlyList<EntityBacklogMessageEnvelope> backlog = await Entities.ListEntityBacklogAsync(instanceId, limit: 2, ct).ConfigureAwait(true);

		Assert.Equal(2, backlog.Count);
	}

	/// <summary>
	/// The corruption-relevant proof: listing a peek must have no effect on delivery. Corruption-checked by
	/// temporarily wrapping <c>FN_LIST_ENTITY_BACKLOG</c>'s body in a <c>DELETE ... RETURNING</c> in place of the
	/// plain <c>SELECT</c> — the message stops being claimable afterward, confirming this assertion is load-bearing
	/// and not vacuous, then reverted.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListEntityBacklog_IsAPeek_TheMessageIsStillClaimableAfterListing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = EntityInstanceId.Format("counter", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(instanceId, state: null, exists: false).ConfigureAwait(true);

		await Seeder.SendMessagesAsync(
			[new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EntityCallScheduled","name":"add"}""" }],
			ct).ConfigureAwait(true);

		IReadOnlyList<EntityBacklogMessageEnvelope> backlog = await Entities.ListEntityBacklogAsync(instanceId, limit: 50, ct).ConfigureAwait(true);
		Assert.Single(backlog);

		// Confirm the peek above did not consume the message.
		WorkflowClaim? claim = await Seeder.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);
		Assert.NotNull(claim);
		Assert.Equal(instanceId, claim.InstanceId);
		Assert.Single(claim.Messages);
	}

	/// <summary>
	/// Polls <c>pg_locks</c> until a non-granted (waiting) lock appears, or a timeout elapses.
	/// </summary>
	/// <remarks>
	/// The deterministic alternative to a hopeful <c>Task.Delay</c> before asserting a concurrent call is
	/// genuinely blocked, not just slow — the test container has no other concurrent activity, so any waiting
	/// lock observed here is the one the test itself provoked.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EntityReads_WithAStatusThatIsNotJson_DoNotRaise_AndNeverTreatTheEntityAsEmpty()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await InsertEntityAsync("@broken@1", """{"entityExists":true,"lockedBy":"a"b"}""", ct).ConfigureAwait(true);
		await InsertEntityAsync("@broken@2", """{"entityExists":true,"backlogQueueSize":\u0000""", ct).ConfigureAwait(true);
		await InsertEntityAsync("@fine@1", """{"entityExists":true}""", ct).ConfigureAwait(true);

		Assert.Null(await Entities.GetEntityAsync("@broken@1", includeState: false, ct).ConfigureAwait(true));
		WorkflowEntityQueryResult listed = await Entities.QueryEntitiesAsync(new WorkflowEntityQuery(), ct).ConfigureAwait(true);
		Assert.Equal(["@fine@1"], listed.Entities.Select(entity => entity.InstanceId));

		EntityCleanupResult candidates = await Entities.ListEntitiesForCleanupAsync(
			new EntityCleanupRequest { ReleaseOrphanedLocks = true, RemoveEmptyEntities = true }, ct).ConfigureAwait(true);
		Assert.Empty(candidates.EmptyEntityInstanceIds);

		EntityCleanupApplyResult applied = await Entities.ApplyEntityCleanupAsync(
			new EntityCleanupApplyRequest { InstanceIds = ["@broken@1", "@broken@2"] }, ct).ConfigureAwait(true);
		Assert.Empty(applied.DeletedInstanceIds);
	}

	[Theory]
	[InlineData("""{"before":[1],"entityExists":true,"lockedBy":"owner","backlogQueueSize":3,"after":{"x":1}}""")]
	[InlineData("""{ "entityExists" : true, "lockedBy" : "owner", "backlogQueueSize" : 3 }""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_ReadsTheFieldsOfTheStatus_WhateverElseItHolds(string customStatus)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await InsertEntityAsync("@counter@extra", customStatus, ct).ConfigureAwait(true);

		WorkflowEntityMetadata? entity = await Entities.GetEntityAsync("@counter@extra", includeState: false, ct).ConfigureAwait(true);

		Assert.NotNull(entity);
		Assert.Equal("owner", entity.LockedBy);
		Assert.Equal(3, entity.BacklogQueueSize);
	}

	[Theory]
	[InlineData("""{"nested":{"entityExists":true}}""")]
	[InlineData("""{"entityExists":"true"}""")]
	[InlineData("""["entityExists",true]""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetEntity_WithTheTokenAnywhereButAsItsOwnBooleanField_IsNotAnEntity(string customStatus)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await InsertEntityAsync("@counter@decoy", customStatus, ct).ConfigureAwait(true);

		Assert.Null(await Entities.GetEntityAsync("@counter@decoy", includeState: false, ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListEntitiesForCleanup_PastOnePage_ReportsEveryCandidate_AndAQueryPageStaysBounded()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await InsertEntitiesAsync("@empty@", "{}", 1005, ct).ConfigureAwait(true);
		await InsertEntitiesAsync("@full@", """{"entityExists":true}""", 1005, ct).ConfigureAwait(true);

		EntityCleanupResult candidates = await Entities.ListEntitiesForCleanupAsync(
			new EntityCleanupRequest { ReleaseOrphanedLocks = false, RemoveEmptyEntities = true }, ct).ConfigureAwait(true);
		Assert.Equal(1005, candidates.EmptyEntityInstanceIds.Distinct(StringComparer.Ordinal).Count());

		WorkflowEntityQueryResult page = await Entities.QueryEntitiesAsync(new WorkflowEntityQuery { PageSize = int.MaxValue }, ct).ConfigureAwait(true);
		Assert.Equal(1000, page.Entities.Count);
		Assert.NotNull(page.ContinuationToken);
	}

	[Theory]
	[InlineData("", 100L)]
	[InlineData(", p_limit => NULL", 100L)]
	[InlineData(", p_limit => 0", 1L)]
	[InlineData(", p_limit => 5000", 1000L)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListEntitiesForCleanupFunction_IsBounded(string limit, long expected)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await InsertEntitiesAsync("@empty@", "{}", 1005, ct).ConfigureAwait(true);

		Assert.Equal(expected, await CountAsync($"workflow.fn_list_entities_for_cleanup(@hub, p_remove_empty_entities => TRUE{limit})", ct).ConfigureAwait(true));
	}

	[Theory]
	[InlineData("workflow.fn_query_entities(@hub, p_page_size => NULL)", 100L)]
	[InlineData("workflow.fn_query_entities(@hub, p_page_size => -1)", 1L)]
	[InlineData("workflow.fn_query_entities(@hub, p_page_size => 5000)", 1000L)]
	[InlineData("workflow.fn_list_entity_backlog(@hub, '@full@1', NULL)", 50L)]
	[InlineData("workflow.fn_list_entity_backlog(@hub, '@full@1', -1)", 1L)]
	[InlineData("workflow.fn_list_entity_backlog(@hub, '@full@1', 5000)", 1000L)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnEntityPage_IsBounded(string read, long expected)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await InsertEntitiesAsync("@full@", """{"entityExists":true}""", 1005, ct).ConfigureAwait(true);
		await ExecuteAsync(
			"INSERT INTO workflow.messages (hub, target_instance_id, payload) SELECT @hub, '@full@1', 'p' FROM generate_series(1, 1005)",
			ct).ConfigureAwait(true);

		Assert.Equal(expected, await CountAsync(read, ct).ConfigureAwait(true));
	}

	private Task InsertEntityAsync(string instanceId, string customStatus, CancellationToken cancellationToken)
		=> ExecuteAsync(
			"""
			WITH instance AS (
				INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status)
				VALUES (@hub, @id, 'current', CURRENT_TIMESTAMP, 'Running')
				RETURNING hub, instance_id, current_execution_id, current_execution_created_at
			)
			INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, run_status, custom_status)
			SELECT hub, instance_id, current_execution_id, current_execution_created_at, 'EntityHost', 'Running', @status FROM instance
			""",
			cancellationToken,
			("id", instanceId),
			("status", customStatus));

	private Task InsertEntitiesAsync(string prefix, string customStatus, int count, CancellationToken cancellationToken)
		=> ExecuteAsync(
			"""
			WITH instance AS (
				INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status)
				SELECT @hub, @prefix || g, 'current', CURRENT_TIMESTAMP, 'Running' FROM generate_series(1, @count) AS g
				RETURNING hub, instance_id, current_execution_id, current_execution_created_at
			)
			INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, run_status, custom_status)
			SELECT hub, instance_id, current_execution_id, current_execution_created_at, 'EntityHost', 'Running', @status FROM instance
			""",
			cancellationToken,
			("prefix", prefix),
			("status", customStatus),
			("count", count));

	private async Task ExecuteAsync(string sql, CancellationToken cancellationToken, params (string Name, object Value)[] values)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _store.HubName);
			foreach ((string name, object value) in values)
			{
				_ = command.Parameters.AddWithValue(name, value);
			}

			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	private async Task<long> CountAsync(string source, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand($"SELECT count(*) FROM {source}");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _store.HubName);
			return (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_DeletesWhatTheEntityOwns_AndSparesOneWithAStepStillQueued()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await InsertEntityAsync("@gone@1", "{}", ct).ConfigureAwait(true);
		await InsertEntityAsync("@busy@1", "{}", ct).ConfigureAwait(true);
		await ExecuteAsync(
			"""
			INSERT INTO workflow.step_messages (hub, instance_id, execution_id, payload) VALUES (@hub, '@busy@1', 'current', 'step');
			INSERT INTO workflow.log_streams (hub, instance_id, execution_id, execution_created_at) VALUES (@hub, '@gone@1', 'current', CURRENT_TIMESTAMP);
			INSERT INTO workflow.approvals (hub, approval_id, instance_id, execution_id, task_scheduled_id, group_name, description, requested_at, expires_at, status)
			VALUES (@hub, 'a', '@gone@1', 'current', 1, 'ops', 'd', CURRENT_TIMESTAMP, CURRENT_TIMESTAMP + INTERVAL '1 hour', 'Pending');
			""",
			ct).ConfigureAwait(true);

		EntityCleanupResult candidates = await Entities.ListEntitiesForCleanupAsync(
			new EntityCleanupRequest { ReleaseOrphanedLocks = false, RemoveEmptyEntities = true }, ct).ConfigureAwait(true);
		Assert.Equal(["@gone@1"], candidates.EmptyEntityInstanceIds);

		EntityCleanupApplyResult applied = await Entities.ApplyEntityCleanupAsync(
			new EntityCleanupApplyRequest { InstanceIds = ["@gone@1", "@busy@1"] }, ct).ConfigureAwait(true);

		Assert.Equal(["@gone@1"], applied.DeletedInstanceIds);
		Assert.Equal(0L, await CountAsync("workflow.log_streams WHERE hub = @hub", ct).ConfigureAwait(true));
		Assert.Equal(0L, await CountAsync("workflow.approvals WHERE hub = @hub", ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApplyEntityCleanup_WithEntitiesThatHaveAMessageWaiting_FillsItsLimitFromTheOthers()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await InsertEntityAsync("@a@1", "{}", ct).ConfigureAwait(true);
		await InsertEntityAsync("@b@1", "{}", ct).ConfigureAwait(true);
		await ExecuteAsync("INSERT INTO workflow.messages (hub, target_instance_id, payload) VALUES (@hub, '@a@1', 'signal')", ct).ConfigureAwait(true);

		EntityCleanupApplyResult applied = await Entities.ApplyEntityCleanupAsync(
			new EntityCleanupApplyRequest { InstanceIds = ["@a@1", "@b@1"], Limit = 1 }, ct).ConfigureAwait(true);

		Assert.Equal(["@b@1"], applied.DeletedInstanceIds);
	}

	private async Task<bool> WaitForABlockedLockAsync(CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			DateTime deadline = DateTime.UtcNow.AddSeconds(10);
			while (DateTime.UtcNow < deadline)
			{
				NpgsqlCommand command = new("SELECT COUNT(*) FROM pg_locks WHERE NOT GRANTED", connection);
				await using (command.ConfigureAwait(false))
				{
					long waiting = (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
					if (waiting > 0)
					{
						return true;
					}
				}

				await Task.Delay(TimeSpan.FromMilliseconds(25), cancellationToken).ConfigureAwait(false);
			}

			return false;
		}
	}

	/// <summary>Checks whether any message is still queued for a target instance.</summary>
	private async Task<bool> MessageExistsForTargetAsync(string instanceId, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			NpgsqlCommand command = new(
				"SELECT COUNT(*) FROM WORKFLOW.MESSAGES WHERE HUB = @HUB AND TARGET_INSTANCE_ID = @INSTANCE_ID",
				connection);
			await using (command.ConfigureAwait(false))
			{
				command.Parameters.AddWithValue("HUB", _store.HubName);
				command.Parameters.AddWithValue("INSTANCE_ID", instanceId);
				long count = (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
				return count > 0;
			}
		}
	}

	/// <summary>Checks whether an instance row still physically exists, independent of the entity-exists token.</summary>
	/// <remarks>
	/// <see cref="IWorkflowEntityStore.GetEntityAsync"/> cannot answer this: it returns <see langword="null"/> for
	/// an entity with no exists token whether or not the row itself was ever deleted (see
	/// <see cref="GetEntity_WithoutTheExistsToken_ReturnsNull_SoExistenceIsDecidedInSql"/>), so an apply test needs
	/// a check that reads the table directly instead.
	/// </remarks>
	private async Task<bool> InstanceRowExistsAsync(string instanceId, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			NpgsqlCommand command = new(
				"SELECT COUNT(*) FROM WORKFLOW.INSTANCES WHERE HUB = @HUB AND INSTANCE_ID = @INSTANCE_ID",
				connection);
			await using (command.ConfigureAwait(false))
			{
				command.Parameters.AddWithValue("HUB", _store.HubName);
				command.Parameters.AddWithValue("INSTANCE_ID", instanceId);
				long count = (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
				return count > 0;
			}
		}
	}

	/// <summary>
	/// Sets an instance's <c>LOCK_TOKEN</c> directly, simulating a claim that outlived its checkpoint — the one
	/// state <see cref="SeedEntityAsync"/> cannot produce, since its own checkpoint always clears the token it
	/// claims with.
	/// </summary>
	private async Task SetLockTokenAsync(string instanceId, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			NpgsqlCommand command = new(
				"""
				UPDATE WORKFLOW.INSTANCES SET LOCK_TOKEN = @LOCK_TOKEN, LOCKED_UNTIL = CURRENT_TIMESTAMP + INTERVAL '5 minutes'
				WHERE HUB = @HUB AND INSTANCE_ID = @INSTANCE_ID
				""",
				connection);
			await using (command.ConfigureAwait(false))
			{
				command.Parameters.AddWithValue("LOCK_TOKEN", Guid.NewGuid());
				command.Parameters.AddWithValue("HUB", _store.HubName);
				command.Parameters.AddWithValue("INSTANCE_ID", instanceId);
				await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
			}
		}
	}

	private async Task SeedEntityAsync(string instanceId, string? state, bool exists, string? lockedBy = null, int backlog = 0)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string executionId = Guid.NewGuid().ToString("N");
		DateTime executionCreatedAt = DateTime.UtcNow;

		List<string> fields = [];
		if (exists)
		{
			fields.Add(EntityStatusTokens.EXISTS);
		}

		if (lockedBy is not null)
		{
			fields.Add(EntityStatusTokens.LOCKED_BY + lockedBy + "\"");
		}

		if (backlog > 0)
		{
			fields.Add(EntityStatusTokens.BACKLOG + backlog.ToString(System.Globalization.CultureInfo.InvariantCulture));
		}

		string customStatus = "{" + string.Join(',', fields) + "}";

		await Seeder.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = executionId,
			ExecutionCreatedAt = executionCreatedAt,
			Name = "EntityHost",
			Version = "1.0",
			StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
			DedupeStatuses = [],
		}, ct).ConfigureAwait(false);

		WorkflowWorkItemKind claimKind = EntityInstanceId.IsEntity(instanceId) ? WorkflowWorkItemKind.Entity : WorkflowWorkItemKind.Workflow;
		WorkflowClaim claim = (await Seeder.TryClaimWorkflowAsync(claimKind, TimeSpan.FromSeconds(5), ct).ConfigureAwait(false))!;

		// ONE checkpoint, which is itself the rotation: a continue-as-new mints the next execution inside the same
		// claim it was decided in. Splitting it in two would release the lease on the first and fail the second.
		string nextExecutionId = Guid.NewGuid().ToString("N");
		DateTime nextCreatedAt = DateTime.UtcNow;

		await Seeder.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
		{
			InstanceId = instanceId,
			ExecutionId = nextExecutionId,
			ExecutionCreatedAt = nextCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [],
			ConsumedMessageIds = [.. claim.Messages.Select(m => m.MessageId)],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [],
			ContinuedFrom = new PriorWorkflowExecution { ExecutionId = executionId, ExecutionCreatedAt = executionCreatedAt },
			State = new WorkflowSnapshot
			{
				Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = nextExecutionId },
				Name = "EntityHost",
				Version = "1.0",
				Status = WorkflowStatus.Running,
				CreatedTime = nextCreatedAt,
				LastUpdatedTime = DateTime.UtcNow,
				CustomStatus = customStatus,
				Input = state,
			},
		}, ct).ConfigureAwait(false);
	}
}
