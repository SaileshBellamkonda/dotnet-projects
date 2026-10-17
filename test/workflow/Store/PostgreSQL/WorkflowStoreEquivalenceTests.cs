// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves this provider's write and read halves agree on the same rows, against a real PostgreSQL.
/// </summary>
/// <remarks>
/// Each test drives <see cref="IWorkflowStore"/>'s transport and atomic operations — claiming, checkpointing,
/// completing — and then verifies the outcome through <see cref="IWorkflowStateStore"/> rather than through the
/// contract that produced it. That is a stronger statement than either suite alone: the two halves are
/// interoperable on the same data, not merely individually self-consistent. The conformance kit proves each half
/// against its contract; this proves the seam between them.
/// </remarks>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[Trait("Category", "Integration")]
public sealed class WorkflowStoreEquivalenceTests(PostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateAndClaim_ThroughTheEngineContract_ProducesAClaimTheReaderAgreesWith()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		PostgreSqlWorkflowStore store = await NewStoreAsync(ct).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable storeScope = store.ConfigureAwait(true);
		IWorkflowStore engine = store;

		string instanceId = $"inst-{Guid.NewGuid():N}";
		string executionId = $"exec-{Guid.NewGuid():N}";

		await engine.CreateWorkflowAsync(NewCreateRequest(instanceId, executionId), ct).ConfigureAwait(true);

		WorkflowClaim? claim = await engine.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(10), ct).ConfigureAwait(true);

		Assert.NotNull(claim);
		Assert.Equal(instanceId, claim.InstanceId);
		Assert.Equal(executionId, claim.ExecutionId);
		Assert.Single(claim.Messages);
		Assert.NotEqual(default, claim.LockedUntil);

		// The read half sees the instance the transport half created.
		WorkflowSnapshot? snapshot = await ((IWorkflowStateStore)store).GetWorkflowStateAsync(instanceId, executionId, ct).ConfigureAwait(true);
		Assert.Equal("EquivalenceWorkflow", snapshot?.Name);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_ThroughTheEngineContract_IsVisibleToTheReader()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		PostgreSqlWorkflowStore store = await NewStoreAsync(ct).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable storeScope = store.ConfigureAwait(true);
		IWorkflowStore engine = store;

		string instanceId = $"inst-{Guid.NewGuid():N}";
		string executionId = $"exec-{Guid.NewGuid():N}";
		DateTime createdAt = DateTime.UtcNow;

		await engine.CreateWorkflowAsync(NewCreateRequest(instanceId, executionId, createdAt), ct).ConfigureAwait(true);
		WorkflowClaim claim = (await engine.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(10), ct).ConfigureAwait(true))!;

		await engine.CheckpointWorkflowAsync(
			new WorkflowStoreCheckpoint
			{
				InstanceId = instanceId,
				ExecutionId = executionId,
				ExecutionCreatedAt = createdAt,
				LockToken = claim.LockToken,
				NewHistoryEvents =
				[
					new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = """{"eventType":"TurnStarted","eventId":-1}""" },
				],
				ConsumedMessageIds = [.. claim.Messages.Select(m => m.MessageId)],
				WorkflowMessages = [],
				TimerMessages = [],
				StepMessages = [],
				State = new WorkflowSnapshot
				{
					Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = executionId },
					Name = "EquivalenceWorkflow",
					Version = "1.0",
					Status = WorkflowStatus.Running,
					CustomStatus = "\"engine wrote this\"",
					CreatedTime = createdAt,
					LastUpdatedTime = DateTime.UtcNow,
				},
			},
			ct).ConfigureAwait(true);

		// Written through the transport half, read back through the read half.
		WorkflowSnapshot? current = await ((IWorkflowStateStore)store).GetWorkflowStateAsync(instanceId, executionId, ct).ConfigureAwait(true);

		Assert.Equal("\"engine wrote this\"", current?.CustomStatus);

		IReadOnlyList<WorkflowHistoryEnvelope> history = await ((IWorkflowStateStore)store).GetHistoryEventsAsync(instanceId, executionId, ct).ConfigureAwait(true);
		Assert.Single(history);
		Assert.Equal(0, history[0].SequenceNumber);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflow_WithAnEmptyDedupeList_RejectsAnExistingInstance()
	{
		// The corrected semantics, settled against the routine rather than against a doc comment. The SPI first
		// documented empty as "always create, replacing any existing instance"; SP_CREATE_WORKFLOW raises
		// when the existing status is NOT in the list, so an empty list blocks EVERY existing instance. That is
		// the non-overwriting default, and the difference between the two readings is a silent clobber of a
		// running workflow's history.
		CancellationToken ct = TestContext.Current.CancellationToken;
		PostgreSqlWorkflowStore store = await NewStoreAsync(ct).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable storeScope = store.ConfigureAwait(true);
		IWorkflowStore engine = store;

		string instanceId = $"inst-{Guid.NewGuid():N}";
		await engine.CreateWorkflowAsync(NewCreateRequest(instanceId, $"exec-{Guid.NewGuid():N}"), ct).ConfigureAwait(true);

		await Assert.ThrowsAsync<WorkflowInstanceAlreadyExistsException>(
			() => engine.CreateWorkflowAsync(NewCreateRequest(instanceId, $"exec-{Guid.NewGuid():N}"), ct)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflow_WithAPermittedStatus_ReplacesTheExistingInstance()
	{
		// The other half of the same rule: a status that IS listed permits the create, which replaces the
		// instance. Together these two tests pin both directions of the semantics the audit corrected. The
		// existing instance must first reach a genuinely terminal status -- SP_CREATE_WORKFLOW now raises DT005
		// for a non-terminal DedupeStatuses entry, closing the same "destroy live history" hole the bulk-purge
		// terminal-only guard closed for purge.
		CancellationToken ct = TestContext.Current.CancellationToken;
		PostgreSqlWorkflowStore store = await NewStoreAsync(ct).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable storeScope = store.ConfigureAwait(true);
		IWorkflowStore engine = store;

		string instanceId = $"inst-{Guid.NewGuid():N}";
		string firstExecutionId = $"exec-{Guid.NewGuid():N}";
		string secondExecutionId = $"exec-{Guid.NewGuid():N}";
		DateTime createdAt = DateTime.UtcNow;

		await engine.CreateWorkflowAsync(NewCreateRequest(instanceId, firstExecutionId, createdAt), ct).ConfigureAwait(true);
		WorkflowClaim claim = (await engine.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(10), ct).ConfigureAwait(true))!;
		await engine.CheckpointWorkflowAsync(
			new WorkflowStoreCheckpoint
			{
				InstanceId = instanceId,
				ExecutionId = firstExecutionId,
				ExecutionCreatedAt = createdAt,
				LockToken = claim.LockToken,
				NewHistoryEvents = [],
				ConsumedMessageIds = [.. claim.Messages.Select(m => m.MessageId)],
				WorkflowMessages = [],
				TimerMessages = [],
				StepMessages = [],
				State = new WorkflowSnapshot
				{
					Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = firstExecutionId },
					Name = "EquivalenceWorkflow",
					Version = "1.0",
					Status = WorkflowStatus.Failed,
					CreatedTime = createdAt,
					LastUpdatedTime = DateTime.UtcNow,
					CompletedTime = DateTime.UtcNow,
				},
			},
			ct).ConfigureAwait(true);

		CreateWorkflowRequest replacement = NewCreateRequest(instanceId, secondExecutionId) with
		{
			DedupeStatuses = [WorkflowStatus.Failed],
		};

		await engine.CreateWorkflowAsync(replacement, ct).ConfigureAwait(true);

		WorkflowSnapshot? current = await ((IWorkflowStateStore)store).GetWorkflowStateAsync(instanceId, executionId: null, ct).ConfigureAwait(true);
		Assert.Equal(secondExecutionId, current?.Instance.ExecutionId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RenewAndAbandon_BehaveAsTheContractStates()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		PostgreSqlWorkflowStore store = await NewStoreAsync(ct).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable storeScope = store.ConfigureAwait(true);
		IWorkflowStore engine = store;

		string instanceId = $"inst-{Guid.NewGuid():N}";
		await engine.CreateWorkflowAsync(NewCreateRequest(instanceId, $"exec-{Guid.NewGuid():N}"), ct).ConfigureAwait(true);
		WorkflowClaim claim = (await engine.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(10), ct).ConfigureAwait(true))!;

		DateTime renewed = await engine.RenewWorkflowLockAsync(instanceId, claim.LockToken, ct).ConfigureAwait(true);
		Assert.True(renewed >= claim.LockedUntil);

		await engine.AbandonWorkflowAsync(instanceId, claim.LockToken, ct).ConfigureAwait(true);

		// Abandon makes the instance immediately claimable again — the point of abandoning.
		WorkflowClaim? reclaimed = await engine.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(10), ct).ConfigureAwait(true);
		Assert.Equal(instanceId, reclaimed?.InstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AbandonAndRelease_NeverRaiseOnALeaseMismatch()
	{
		// One of the five provider obligations that an audit found dropped from the SPI docs and that were restored. The
		// contract states it; this is the first time anything has checked the implementation still honours it.
		CancellationToken ct = TestContext.Current.CancellationToken;
		PostgreSqlWorkflowStore store = await NewStoreAsync(ct).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable storeScope = store.ConfigureAwait(true);
		IWorkflowStore engine = store;

		string instanceId = $"inst-{Guid.NewGuid():N}";
		await engine.CreateWorkflowAsync(NewCreateRequest(instanceId, $"exec-{Guid.NewGuid():N}"), ct).ConfigureAwait(true);
		WorkflowClaim? ignored = await engine.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(10), ct).ConfigureAwait(true);
		Assert.NotNull(ignored);

		string wrongToken = Guid.NewGuid().ToString();

		await engine.AbandonWorkflowAsync(instanceId, wrongToken, ct).ConfigureAwait(true);
		await engine.ReleaseWorkflowAsync(instanceId, wrongToken, ct).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_WithAStaleLeaseToken_IsRejectedBeforeAnythingIsApplied()
	{
		// A second of the restored obligations: the lease check must be evaluated BEFORE any other effect. A
		// checkpoint whose lease has been reassigned must change nothing at all — not append history, not consume
		// messages, not publish state — because fencing after the first write has already corrupted the execution
		// by the time it rejects.
		//
		// This started life as "apply the same checkpoint twice, expect no duplicate history", asserting the
		// ON CONFLICT DO NOTHING guarantee. It failed with LeaseLostException, which turned out to be the
		// implementation being right and the test being wrong: a successful checkpoint clears the lease, so a
		// second application is not a replay, it is a stale writer — and the fence rejects it first, exactly as
		// the contract says. Rewritten to assert what the code actually guarantees and what matters more.
		CancellationToken ct = TestContext.Current.CancellationToken;
		PostgreSqlWorkflowStore store = await NewStoreAsync(ct).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable storeScope = store.ConfigureAwait(true);
		IWorkflowStore engine = store;

		string instanceId = $"inst-{Guid.NewGuid():N}";
		string executionId = $"exec-{Guid.NewGuid():N}";
		DateTime createdAt = DateTime.UtcNow;

		await engine.CreateWorkflowAsync(NewCreateRequest(instanceId, executionId, createdAt), ct).ConfigureAwait(true);
		WorkflowClaim claim = (await engine.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(10), ct).ConfigureAwait(true))!;

		WorkflowStoreCheckpoint checkpoint = new()
		{
			InstanceId = instanceId,
			ExecutionId = executionId,
			ExecutionCreatedAt = createdAt,
			LockToken = claim.LockToken,
			NewHistoryEvents =
			[
				new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = """{"eventType":"TurnStarted","eventId":-1}""" },
				new WorkflowHistoryEnvelope { SequenceNumber = 1, Payload = """{"eventType":"ExecutionStarted","eventId":-1}""" },
			],
			ConsumedMessageIds = [.. claim.Messages.Select(m => m.MessageId)],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [],
			State = new WorkflowSnapshot
			{
				Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = executionId },
				Name = "EquivalenceWorkflow",
				Version = "1.0",
				Status = WorkflowStatus.Running,
				CreatedTime = createdAt,
				LastUpdatedTime = DateTime.UtcNow,
			},
		};

		await engine.CheckpointWorkflowAsync(checkpoint, ct).ConfigureAwait(true);

		// The lease is gone now, so the identical checkpoint is a stale writer rather than a replay.
		await Assert.ThrowsAsync<LeaseLostException>(() => engine.CheckpointWorkflowAsync(checkpoint, ct)).ConfigureAwait(true);

		// Rejected before anything was applied: still exactly the two rows the first checkpoint wrote.
		IReadOnlyList<WorkflowHistoryEnvelope> history = await ((IWorkflowStateStore)store).GetHistoryEventsAsync(instanceId, executionId, ct).ConfigureAwait(true);
		Assert.Equal(2, history.Count);
	}

	private async Task<PostgreSqlWorkflowStore> NewStoreAsync(CancellationToken cancellationToken)
	{
		PostgreSqlWorkflowStoreOptions options = new()
		{
			HubName = $"wf-equivalence-{Guid.NewGuid():N}",
			EnableListenNotify = false,
		};

		PostgreSqlWorkflowStore store = new(fixture.DataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance);
		await store.CreateIfNotExistsAsync(cancellationToken).ConfigureAwait(false);

		return store;
	}

	private static CreateWorkflowRequest NewCreateRequest(string instanceId, string executionId, DateTime? createdAt = null) => new()
	{
		InstanceId = instanceId,
		ExecutionId = executionId,
		ExecutionCreatedAt = createdAt ?? DateTime.UtcNow,
		Name = "EquivalenceWorkflow",
		Version = "1.0",
		StartMessagePayload = string.Concat(
			"{\"event\":{\"eventType\":\"ExecutionStarted\",\"eventId\":-1,\"name\":\"EquivalenceWorkflow\",\"version\":\"1.0\"},",
			"\"orchestrationInstance\":{\"instanceId\":\"", instanceId, "\",\"executionId\":\"", executionId, "\"}}"),

		// Empty is the non-overwriting default: no existing status is permitted, so any existing instance blocks.
		DedupeStatuses = [],
	};
}
