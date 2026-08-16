// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>
/// Exercises the guarantees durable entities rest on that are the <em>store's</em> to make: that the two claim
/// pools are disjoint, that an entity id survives storage byte for byte, and that a signal to an entity nobody
/// has addressed before creates it.
/// </summary>
/// <remarks>
/// Deferred until durable entities gave these guarantees something real to pin.
/// <para>
/// <strong>Everything here is provider-agnostic on purpose, and one thing deliberately is not tested.</strong>
/// The continuation token's encoding is documented as the provider's own business, so a kit test asserting its
/// shape would pin an implementation detail every other provider is free to choose differently; the
/// encode/decode/tamper cases therefore live provider-side, where <c>InternalsVisibleTo</c> reaches the codec.
/// What belongs here is behaviour any conformant store must exhibit.
/// </para>
/// <para>
/// <strong>Dispatch isolation is the load-bearing one.</strong> Entities and workflows are the same table rows
/// distinguished only by the shape of their id, so the split between the two claim pools is a predicate a
/// provider has to get exactly right. Getting it wrong hands entity work to a dispatcher with no entity
/// registrations — which parks it, consuming the messages — and workflow work to one that cannot replay it.
/// Neither failure raises.
/// </para>
/// </remarks>
public abstract partial class WorkflowStoreConformanceTests
{
	/// <summary>
	/// Asserts the isolation guarantee from the workflow side: claiming a <see cref="WorkflowWorkItemKind.Workflow"/>
	/// work item must never return an entity-addressed instance, even when one exists and has pending work.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ClaimWorkflow_NeverReturnsAnEntityInstance()
	{
		// The isolation guarantee, from the workflow side. A provider whose predicate ignored the entity flag
		// would pass every other test in this kit and fail only here.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string entityId = EntityInstanceId.Format("conformance", Guid.NewGuid().ToString("N"));
		await CreateInstanceAsync(entityId).ConfigureAwait(true);

		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(1), ct).ConfigureAwait(true);

		Assert.True(
			claim is null || !EntityInstanceId.IsEntity(claim.InstanceId),
			$"The workflow pool returned entity-addressed instance '{claim?.InstanceId}'.");
	}

	/// <summary>
	/// Asserts the inverse isolation guarantee: claiming a <see cref="WorkflowWorkItemKind.Entity"/> work item
	/// must never return a non-entity (workflow) instance, since the two pools are selected by opposite senses of
	/// the same predicate and each direction can break independently.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ClaimEntity_NeverReturnsAWorkflowInstance()
	{
		// And from the entity side. Both directions are asserted because the two pools are selected by opposite
		// senses of one predicate, and inverting it breaks each direction independently.
		CancellationToken ct = TestContext.Current.CancellationToken;
		await CreateInstanceAsync().ConfigureAwait(true);

		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromSeconds(1), ct).ConfigureAwait(true);

		Assert.True(
			claim is null || EntityInstanceId.IsEntity(claim.InstanceId),
			$"The entity pool returned non-entity instance '{claim?.InstanceId}'.");
	}

	/// <summary>
	/// Proves the entity claim pool is not merely empty by construction: an entity instance with pending work is
	/// actually returned by an entity claim, not just excluded from the workflow pool by the negative tests above.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ClaimEntity_ReturnsAnEntityThatHasWork()
	{
		// The negative tests above pass vacuously against a store that claims nothing at all, so the pool has to
		// be shown actually working.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string entityId = EntityInstanceId.Format("conformance", Guid.NewGuid().ToString("N"));
		await CreateInstanceAsync(entityId).ConfigureAwait(true);

		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);

		Assert.NotNull(claim);
		Assert.Equal(entityId, claim.InstanceId);
	}

	/// <summary>
	/// Proves an entity id survives storage byte for byte across several key shapes, including one containing an
	/// embedded '@' — the id must round-trip unchanged because it is split on the first '@' after the prefix and
	/// never re-parsed, normalized, escaped, or truncated en route.
	/// </summary>
	/// <param name="keySuffix">
	/// One of several suffix shapes appended to a unique key before formatting the entity id, exercising '@'
	/// separators, colons, dashes, underscores and mixed casing that storage must not alter.
	/// </param>
	[Theory]
	[InlineData("simple")]
	[InlineData("key@with@separators")]
	[InlineData("key-with:colons_and-dashes")]
	[InlineData("UPPER_and_lower")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EntityInstanceId_RoundTripsThroughStorageUnchanged(string keySuffix)
	{
		// A key containing '@' is the case that matters, and it works only because the id is split on the
		// FIRST '@' after the prefix and nothing between here and storage re-parses it. A provider that
		// normalized, escaped or truncated the id would break addressing silently — every later signal would
		// land on a different entity, or on none.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string key = $"{keySuffix}-{Guid.NewGuid():N}";
		string entityId = EntityInstanceId.Format("conformance", key);
		await CreateInstanceAsync(entityId).ConfigureAwait(true);

		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);

		Assert.NotNull(claim);
		Assert.Equal(entityId, claim.InstanceId);
		Assert.True(EntityInstanceId.TryParse(claim.InstanceId, out string? name, out string? parsedKey));
		Assert.Equal("conformance", name);
		Assert.Equal(key, parsedKey);
	}

	/// <summary>
	/// Proves auto-start: sending a message to an entity id nobody has addressed before creates the instance from
	/// the message's bootstrap information, rather than writing a message that lands on an instance with no row —
	/// never claimable, never reported, gone.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessage_ToAnEntityThatDoesNotExist_CreatesItFromTheBootstrap()
	{
		// Auto-start. Without it a signal to a never-seen entity writes a message addressed to an instance that
		// has no row — never claimable, never reported, gone. There is deliberately no separate "create entity"
		// call, so this path is the only way an entity is ever born.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string entityId = EntityInstanceId.Format("autostart", Guid.NewGuid().ToString("N"));

		await Store.SendMessagesAsync(
			[
				new WorkflowOutboundMessage
				{
					TargetInstanceId = entityId,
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

		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);

		Assert.NotNull(claim);
		Assert.Equal(entityId, claim.InstanceId);
		Assert.Single(claim.Messages);
	}

	/// <summary>
	/// Proves a checkpoint with a null published state still consumes its messages without failing — the contract
	/// two engine paths (a dispatcher discarding a corrupt or purged batch, and an entity dispatcher parking an
	/// unresolvable instance) rely on to end a redelivery loop, rather than looping forever against a provider
	/// that writes default state instead of skipping the write.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_WithNoPublishedState_ConsumesMessagesWithoutFailing()
	{
		// "Consume and enqueue, but publish nothing" — the contract IWorkflowStore states for a null state. Two
		// engine paths depend on it and both exist to END a redelivery loop: the workflow dispatcher discarding
		// a corrupt or purged batch, and the entity dispatcher parking an instance it cannot resolve. A provider
		// that writes defaults instead of skipping turns each of them into the loop it was written to stop, so
		// this belongs in the kit rather than in any one provider's tests.
		CancellationToken ct = TestContext.Current.CancellationToken;
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(true);

		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);
		Assert.NotNull(claim);

		await Store.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
		{
			InstanceId = instanceId,
			ExecutionId = executionId,
			ExecutionCreatedAt = executionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [],
			ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [],
			State = null,
		}, ct).ConfigureAwait(true);

		// Consumed, so the batch cannot be redelivered, and the instance is no longer claimable.
		Assert.Null(await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromMilliseconds(500), ct).ConfigureAwait(true));
	}
}
