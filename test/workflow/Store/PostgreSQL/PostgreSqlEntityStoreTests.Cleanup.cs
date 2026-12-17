// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlEntityStoreTests
{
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
}
