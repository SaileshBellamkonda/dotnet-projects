// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Translates between the dispatchers' in-memory types and an <see cref="IWorkflowStore"/>, and supplies the
/// delegates both dispatchers are constructed from.
/// </summary>
/// <remarks>
/// This is the layer that lives in the engine, rather than in each provider, between the dispatchers and the store
/// SPI. The dispatchers
/// deal in live objects and know nothing about storage; the store deals in serialized envelopes and knows nothing
/// about replay. Everything in between happens here, in one place, so a provider never serializes and the
/// dispatchers never see a lock token.
/// <para>
/// Almost nothing here is a pass-through. Sequence numbers, the consumed-message set, message visibility times,
/// sub-workflow bootstraps, the published snapshot and the superseded-execution link are all <em>derived</em>,
/// and a wrong derivation produces a checkpoint the store accepts and silently mis-applies rather than an error.
/// The individual rules are documented where they are computed.
/// </para>
/// <para>
/// History events and message envelopes are always written and read as the engine's fixed JSON
/// (<see cref="JsonPayloadSerializer.Default"/>). The binding deliberately has no serializer setting: the host's
/// <see cref="IPayloadSerializer"/> covers user payloads only, so choosing another payload format can neither change
/// what a store holds nor make a claim unreadable by another worker, and two providers stay byte-compatible with each
/// other and with the histories already persisted.
/// </para>
/// </remarks>
public sealed class WorkflowStoreBinding
{
	private const int BACKOFF_SECONDS = 5;
	private const int RETRY_DELAY_BASE_SECONDS = 1;
	private const int RETRY_DELAY_MAX_SECONDS = 300;

	// The engine's own history events and message envelopes are a fixed JSON wire format. They are deliberately NOT
	// read or written through the host's IPayloadSerializer: a custom payload serializer (any text format the host
	// likes for its workflow inputs and outputs) must never be able to change what a store holds as history, or
	// two workers sharing a store would stop being able to read each other's claims.
	private static readonly JsonPayloadSerializer _envelopeSerializer = JsonPayloadSerializer.Default;

	private readonly IWorkflowStore _store;

	/// <summary>Initializes a new instance of the <see cref="WorkflowStoreBinding"/> class.</summary>
	/// <param name="store">The store to translate to and from.</param>
	/// <exception cref="ArgumentNullException"><paramref name="store"/> is <see langword="null"/>.</exception>
	public WorkflowStoreBinding(IWorkflowStore store)
	{
		ArgumentNullException.ThrowIfNull(store);
		this._store = store;
	}

	/// <summary>Gets the time provider used to stamp new executions and snapshot updates.</summary>
	/// <remarks>Injected because a store may partition on the execution creation times it is given, which makes them routing keys rather than diagnostics.</remarks>
	public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

	/// <summary>Gets which queue this binding claims from. Defaults to ordinary workflow work.</summary>
	/// <remarks>
	/// Workflow and entity work are queued separately, and a worker with no entity dispatcher must leave entity
	/// work untouched rather than claiming work it cannot run. A binding therefore claims from exactly one pool,
	/// and a worker that runs both wires one binding per pool.
	/// </remarks>
	public WorkflowWorkItemKind WorkItemKind { get; init; } = WorkflowWorkItemKind.Workflow;

	/// <summary>Gets the maximum number of times a claim whose payload cannot be read may be reclaimed before it is given up on outright. Defaults to ten; zero disables the cutoff (retries forever).</summary>
	/// <remarks>
	/// See <see cref="FetchWorkflowAsync"/>'s deserialize-failure branch: below this ceiling the claim still backs
	/// off and retries (a provider or serializer upgrade mid-rollout can resolve this on its own), and at the
	/// ceiling it is given up instead of retried forever. A workflow-kind claim of an execution still going fails it;
	/// one of a finished execution, and every entity-kind claim, is discarded. The exception is an entity claim whose
	/// history reads and which holds a lock release that does too: that one is returned with only its releases, so they
	/// are applied rather than lost.
	/// </remarks>
	public int MaxDeliveryAttempts { get; init; } = 10;

	/// <summary>Gets the starting delay before a failing item's first retry. Defaults to one second.</summary>
	/// <remarks>See <see cref="ComputeConfiguredRetryDelay"/> for how this doubles per consecutive failure up to <see cref="RetryDelayMax"/>.</remarks>
	public TimeSpan RetryDelayBase { get; init; } = TimeSpan.FromSeconds(RETRY_DELAY_BASE_SECONDS);

	/// <summary>Gets the longest a failing item's retry delay is allowed to grow to. Defaults to five minutes.</summary>
	public TimeSpan RetryDelayMax { get; init; } = TimeSpan.FromSeconds(RETRY_DELAY_MAX_SECONDS);

	/// <summary>Claims the next workflow batch and rebuilds it as a work item.</summary>
	/// <param name="receiveTimeout">How long to wait for work before returning empty-handed.</param>
	/// <param name="cancellationToken">A token to observe while claiming.</param>
	/// <returns>A task completing with the work item, or <see langword="null"/> if nothing was available.</returns>
	/// <remarks>
	/// History is fetched for the claim's <em>own</em> execution id rather than the instance's current one: the
	/// claim is the authority on which generation this batch belongs to, and asking for "latest" would race a
	/// continue-as-new committed between the claim and the read.
	/// <para>
	/// Persisted history is replayed as past events and the claimed messages arrive as new ones. Folding the
	/// claimed messages into history here would make the dispatcher treat them as already applied.
	/// </para>
	/// </remarks>
	public async Task<WorkflowWorkItem?> FetchWorkflowAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
	{
		WorkflowClaim? claim = await _store.TryClaimWorkflowAsync(WorkItemKind, receiveTimeout, cancellationToken).ConfigureAwait(false);
		if (claim is null)
		{
			return null;
		}

		IReadOnlyList<WorkflowHistoryEnvelope> history;
		try
		{
			history = await _store.GetHistoryEventsAsync(claim.InstanceId, claim.ExecutionId, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			// A store failure, not an unreadable payload — always backs off and retries, never poisoned: retrying
			// is exactly what might fix it, unlike the deserialize failure handled below.
			await _store.AbandonWorkflowAsync(claim.InstanceId, claim.LockToken, ComputeConfiguredRetryDelay(claim.DequeueCount), CancellationToken.None).ConfigureAwait(false);
			throw;
		}

		try
		{
			// History payloads are bare events; only queued messages are addressed envelopes. The asymmetry is not
			// incidental — a history event belongs to the execution it is stored under and needs no addressing,
			// whereas a message has to say where it is going.
			//
			// Store order is the contract. Sorting here would paper over a provider that returned history out of
			// order, which is a corruption the dispatcher's own validity check should surface instead.
			List<WorkflowEvent> pastEvents = [.. history.Select(envelope => DeserializeEvent(envelope.Payload))];

			return BuildWorkItem(claim, new WorkflowReplayState(pastEvents), [.. claim.Messages.Select(message => Deserialize(message.Payload))]);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			// The claim already succeeded and its payload is unreadable — a genuinely different problem from a
			// store failure above, and one retrying can never fix on its own. Below MaxDeliveryAttempts this still
			// backs off and retries (a provider or serializer upgrade mid-rollout can still resolve it); at the
			// ceiling it is treated as poisoned instead of retried forever — without this, the claim would sit
			// locked until its lease expired on its own, then repeat identically forever.
			if (MaxDeliveryAttempts > 0 && claim.DequeueCount >= MaxDeliveryAttempts)
			{
				if (WorkItemKind == WorkflowWorkItemKind.Entity)
				{
					// A lock release that can still be read is not dropped with the rest: nothing sends it again, so the
					// entity would stay locked. The dispatcher applies it, and its checkpoint consumes the whole claim.
					if (ReadLockReleases(claim, history) is { } releases)
					{
						return releases;
					}

					await DiscardUnreadableClaimAsync(claim, CancellationToken.None).ConfigureAwait(false);
				}
				else
				{
					await GiveUpUnreadableWorkflowClaimAsync(claim, exception, CancellationToken.None).ConfigureAwait(false);
				}

				return null;
			}

			await _store.AbandonWorkflowAsync(claim.InstanceId, claim.LockToken, ComputeConfiguredRetryDelay(claim.DequeueCount), CancellationToken.None).ConfigureAwait(false);
			throw;
		}
	}

	/// <summary>Rebuilds a claimed batch as the work item a dispatcher runs.</summary>
	/// <remarks>Every claimed message is consumed by the work item's checkpoint, whether or not it is among <paramref name="newMessages"/>.</remarks>
	private static WorkflowWorkItem BuildWorkItem(WorkflowClaim claim, WorkflowReplayState replayState, IList<WorkflowMessage> newMessages) => new()
	{
		InstanceId = claim.InstanceId,
		ExecutionId = claim.ExecutionId,
		ExecutionCreatedAt = claim.ExecutionCreatedAt,
		LockToken = claim.LockToken,
		LockedUntilUtc = claim.LockedUntil,
		DequeueCount = claim.DequeueCount,
		ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
		ReplayState = replayState,
		NewMessages = newMessages,
	};

	/// <summary>Rebuilds an unreadable entity claim as the lock releases that can still be read from it.</summary>
	/// <returns>A work item holding only those releases, or <see langword="null"/> when there is none to apply.</returns>
	/// <remarks>
	/// A release can be applied only when the history reads, because that is where the entity's state and the holder of
	/// its lock are. When it does not, nothing may be rewritten from it: the claim is discarded, releases included, and
	/// the entity keeps what it published, its lock too. Leaving a release queued instead would not help, since the
	/// history would read no better the next time and the claim would repeat forever.
	/// </remarks>
	private static WorkflowWorkItem? ReadLockReleases(WorkflowClaim claim, IReadOnlyList<WorkflowHistoryEnvelope> history)
	{
		WorkflowReplayState replayState;
		try
		{
			replayState = new WorkflowReplayState(history.Select(envelope => DeserializeEvent(envelope.Payload)));
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			return null;
		}

		List<WorkflowMessage> releases =
		[
			.. claim.Messages
				.Select(message => TryDeserialize(message.Payload))
				.OfType<WorkflowMessage>()
				.Where(static message => message.Event is EntityLockReleasedRecord or EntityLockForceReleasedRecord),
		];

		return releases.Count == 0 ? null : BuildWorkItem(claim, replayState, releases);
	}

	/// <summary>Gives up on a workflow claim whose payload could not be read after <see cref="MaxDeliveryAttempts"/>: fails an execution still going, and leaves a finished one as it was.</summary>
	/// <remarks>
	/// A finished execution is claimable only to rewind it or run it again. Failing it would replace its outcome, output
	/// and custom status because that request could not be processed, so the request is consumed instead. What the claim
	/// delivered cannot say which case this is, so the published state is read; if that read fails, the claim is
	/// abandoned and retried rather than given up blind.
	/// </remarks>
	private async Task GiveUpUnreadableWorkflowClaimAsync(WorkflowClaim claim, Exception cause, CancellationToken cancellationToken)
	{
		WorkflowSnapshot? published;
		try
		{
			published = await _store.GetWorkflowStateAsync(claim.InstanceId, claim.ExecutionId, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			await _store.AbandonWorkflowAsync(claim.InstanceId, claim.LockToken, ComputeConfiguredRetryDelay(claim.DequeueCount), CancellationToken.None).ConfigureAwait(false);
			throw;
		}

		if (published?.Status.IsTerminal() == true)
		{
			await DiscardUnreadableClaimAsync(claim, cancellationToken).ConfigureAwait(false);
		}
		else
		{
			await PublishUnreadableClaimAsFailedAsync(claim, published, cause, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Fails an instance outright at the store level when its claim's payload could not be read after <see cref="MaxDeliveryAttempts"/>, with no in-memory <see cref="WorkflowReplayState"/> to route through the ordinary checkpoint path.</summary>
	/// <remarks>
	/// Deliberately writes no new history: the existing history is what is unreadable, and appending on top of it
	/// without knowing what is already there risks corrupting it further for no benefit — a poisoned instance is
	/// not going to be usefully rewound regardless. <see cref="WorkflowSnapshot.Name"/> is a placeholder; the store
	/// leaves the real, already-persisted name alone for an execution row that already exists (confirmed against
	/// <c>SP_CHECKPOINT_WORKFLOW</c> in <c>workflow.pgsql</c> — its insert column list is only load-bearing the
	/// first time a given execution is ever checkpointed, which an already-claimable instance never is). The
	/// same holds for the input and the parent linkage, which this state leaves <see langword="null"/>: the
	/// conflict branch fills them only while they are still <c>NULL</c>, so the persisted values stay. The custom
	/// status and the tags are replaced by every published state, so the published ones are carried over.
	/// </remarks>
	private async Task PublishUnreadableClaimAsFailedAsync(WorkflowClaim claim, WorkflowSnapshot? published, Exception cause, CancellationToken cancellationToken)
	{
		DateTime now = TimeProvider.GetUtcNow().UtcDateTime;
		PoisonedWorkItemException poisonException = new(
			$"Instance '{claim.InstanceId}' exceeded its maximum of {MaxDeliveryAttempts} delivery attempts with an unreadable claim and was failed outright.");

		FailureDetails failureDetails = new(
			errorType: poisonException.GetType().FullName!,
			errorMessage: poisonException.Message,
			innerFailure: FailureDetails.FromException(cause),
			isNonRetriable: true,
			properties: new Dictionary<string, string>(StringComparer.Ordinal)
			{
				["attempts"] = claim.DequeueCount.ToString(CultureInfo.InvariantCulture),
				["phase"] = "fetch",
			});

		WorkflowStoreCheckpoint checkpoint = new()
		{
			InstanceId = claim.InstanceId,
			ExecutionId = claim.ExecutionId,
			ExecutionCreatedAt = claim.ExecutionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [],
			ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [],
			State = new WorkflowSnapshot
			{
				Instance = new WorkflowInstanceId { InstanceId = claim.InstanceId, ExecutionId = claim.ExecutionId },
				Name = string.Empty,
				Status = WorkflowStatus.Failed,
				CreatedTime = claim.ExecutionCreatedAt,
				LastUpdatedTime = now,
				CompletedTime = now,
				FailureDetails = failureDetails,
				PendingEvents = [],
				CustomStatus = published?.CustomStatus,
				Tags = published?.Tags,
			},
		};

		await _store.CheckpointWorkflowAsync(checkpoint, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Discards a claim whose payload could not be read after <see cref="MaxDeliveryAttempts"/>, consuming its messages without publishing a state.</summary>
	/// <remarks>
	/// For an entity, which has no user-facing Failed terminal state the way a workflow does, and for a finished workflow
	/// execution, which keeps what it published. Mirrors the ordinary DR-1/DR-2 discard checkpoint (a
	/// <see langword="null"/> <see cref="WorkflowStoreCheckpoint.State"/>).
	/// </remarks>
	private async Task DiscardUnreadableClaimAsync(WorkflowClaim claim, CancellationToken cancellationToken)
	{
		WorkflowStoreCheckpoint checkpoint = new()
		{
			InstanceId = claim.InstanceId,
			ExecutionId = claim.ExecutionId,
			ExecutionCreatedAt = claim.ExecutionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [],
			ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [],
			State = null,
		};

		await _store.CheckpointWorkflowAsync(checkpoint, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Applies one dispatched batch to the store.</summary>
	/// <param name="request">What the batch decided.</param>
	/// <param name="cancellationToken">A token to observe while checkpointing.</param>
	/// <returns>A task that completes once the checkpoint is durable.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="WorkflowStoreConfigurationException">The batch opens an approval and the store does not implement <see cref="IWorkflowApprovalStore"/>; nothing was written.</exception>
	/// <remarks>
	/// A worker's dispatcher fails such a workflow before it gets here (<see cref="WorkflowDispatcher.SupportsApprovals"/>).
	/// This refusal covers what that does not: a rewind asking again, and a dispatcher wired by hand.
	/// </remarks>
	public async Task CheckpointAsync(WorkflowCheckpointRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (request.OpenedApprovals.Count > 0 && _store is not IWorkflowApprovalStore)
		{
			throw new WorkflowStoreConfigurationException(
				$"Instance '{request.WorkItem.InstanceId}' cannot be checkpointed: it opens an approval, and the workflow store '{_store.GetType().Name}' keeps none because it does not implement {nameof(IWorkflowApprovalStore)}.");
		}

		WorkflowWorkItem workItem = request.WorkItem;
		DateTime now = TimeProvider.GetUtcNow().UtcDateTime;
		bool isNewExecution = request.NewExecution is not null;

		// A new execution — continue-as-new or rewind — is seeded from ITS OWN history, starting at sequence
		// zero. The old execution's trailing events (the ContinueAsNew record and the marker before it) are
		// deliberately dropped: the checkpoint carries one execution's history, and appending the old tail under
		// the new execution id would corrupt sequence numbering for the rest of the instance's life.
		WorkflowReplayState publishedState = isNewExecution ? request.NewExecution!.SeedState : request.ReplayState;
		IReadOnlyList<WorkflowEvent> newEvents = publishedState.NewEvents;
		long firstSequenceNumber = isNewExecution ? 0 : publishedState.PastEvents.Count;

		WorkflowStoreCheckpoint checkpoint = new()
		{
			InstanceId = workItem.InstanceId,
			ExecutionId = isNewExecution ? request.NewExecution!.NewExecutionId : workItem.ExecutionId,

			// A new execution is created now; an existing one is addressed by the timestamp the claim carried.
			// Re-minting it for an ordinary checkpoint would address a different execution row.
			ExecutionCreatedAt = isNewExecution ? now : workItem.ExecutionCreatedAt,
			LockToken = workItem.LockToken,
			NewHistoryEvents = [.. newEvents.Select((workflowEvent, index) => new WorkflowHistoryEnvelope
			{
				SequenceNumber = firstSequenceNumber + index,
				Payload = _envelopeSerializer.Serialize(workflowEvent)!,
			})],

			// Every claimed message, never only the ones reconciliation kept. A dropped message that is not
			// consumed is redelivered forever, which is the loop the drop rules exist to end.
			ConsumedMessageIds = workItem.ConsumedMessageIds,
			WorkflowMessages = [.. request.WorkflowMessages.Select(BuildOutboundMessage)],
			TimerMessages = [.. request.TimerMessages.Select(BuildOutboundMessage)],
			StepMessages = [.. request.StepMessages.Select(BuildOutboundMessage)],
			Approvals = BuildApprovalChanges(request),
			State = BuildSnapshot(publishedState, workItem, now, request.CustomStatus, request.PendingEvents),
			ContinuedFrom = isNewExecution
				? new PriorWorkflowExecution { ExecutionId = workItem.ExecutionId, ExecutionCreatedAt = workItem.ExecutionCreatedAt }
				: null,
		};

		await _store.CheckpointWorkflowAsync(checkpoint, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Extends a workflow claim's lease and records the new expiry on the work item.</summary>
	/// <param name="workItem">The work item whose lease to extend.</param>
	/// <param name="cancellationToken">A token to observe while renewing.</param>
	/// <returns>A task that completes once the lease is extended.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="workItem"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The write-back is the point, not a convenience: the renewal loop re-reads the work item's expiry to
	/// compute each next delay, so without it the loop would recompute the same delay against a stale expiry
	/// forever and stop renewing in time.
	/// </remarks>
	public async Task RenewWorkflowAsync(WorkflowWorkItem workItem, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(workItem);

		workItem.LockedUntilUtc = await _store
			.RenewWorkflowLockAsync(workItem.InstanceId, workItem.LockToken, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Gives up a workflow claim, backing off by <see cref="ComputeConfiguredRetryDelay"/> before it becomes reclaimable again.</summary>
	/// <param name="workItem">The work item to abandon.</param>
	/// <returns>A task that completes once the claim is released.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="workItem"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// This is the hook a processing failure abandons through, so the delay is not optional here the way it is on
	/// the explicit <see cref="AbandonWorkflowAsync(WorkflowWorkItem, TimeSpan)"/> overload — an item that keeps
	/// failing must back off further each time, or it hot-loops the claim back onto the queue the instant it
	/// fails. Kept as a plain one-argument method, not an optional <c>retryDelay</c> parameter on this overload: a
	/// method group conversion (this is assigned directly to <c>WorkflowDispatcher.AbandonWorkItem</c>, a
	/// <c>Func&lt;WorkflowWorkItem, Task&gt;</c>) does not honor default parameter values the way an ordinary call
	/// does, so a single optional-parameter method here would stop satisfying that delegate.
	/// </remarks>
	public async Task AbandonWorkflowAsync(WorkflowWorkItem workItem)
	{
		ArgumentNullException.ThrowIfNull(workItem);
		await _store.AbandonWorkflowAsync(workItem.InstanceId, workItem.LockToken, ComputeConfiguredRetryDelay(workItem.DequeueCount)).ConfigureAwait(false);
	}

	/// <summary>Gives up a workflow claim, holding it unclaimable for a delay before it becomes reclaimable again.</summary>
	/// <param name="workItem">The work item to abandon.</param>
	/// <param name="retryDelay">How long to hold the instance unclaimable before it becomes reclaimable again.</param>
	/// <returns>A task that completes once the claim is released.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="workItem"/> is <see langword="null"/>.</exception>
	public async Task AbandonWorkflowAsync(WorkflowWorkItem workItem, TimeSpan retryDelay)
	{
		ArgumentNullException.ThrowIfNull(workItem);
		await _store.AbandonWorkflowAsync(workItem.InstanceId, workItem.LockToken, retryDelay).ConfigureAwait(false);
	}

	/// <summary>Releases a workflow claim the dispatcher stopped processing.</summary>
	/// <param name="workItem">The work item to release.</param>
	/// <returns>A task that completes once the claim is released.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="workItem"/> is <see langword="null"/>.</exception>
	public async Task ReleaseWorkflowAsync(WorkflowWorkItem workItem)
	{
		ArgumentNullException.ThrowIfNull(workItem);
		await _store.ReleaseWorkflowAsync(workItem.InstanceId, workItem.LockToken).ConfigureAwait(false);
	}

	/// <summary>Claims the next step message and rebuilds it as a work item.</summary>
	/// <param name="receiveTimeout">How long to wait for work before returning empty-handed.</param>
	/// <param name="cancellationToken">A token to observe while claiming.</param>
	/// <returns>A task completing with the work item, or <see langword="null"/> if nothing was available.</returns>
	/// <remarks>
	/// The claim's instance and execution ids are deliberately unused: the scheduling instance is recovered from
	/// inside the deserialized message, which is the value the step's response must be addressed back to.
	/// </remarks>
	public async Task<StepWorkItem?> FetchStepAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
	{
		StepClaim? claim = await _store.TryClaimStepAsync(receiveTimeout, cancellationToken).ConfigureAwait(false);
		if (claim is null)
		{
			return null;
		}

		try
		{
			return new StepWorkItem
			{
				Id = claim.MessageId,
				LockToken = claim.LockToken,
				LockedUntilUtc = claim.LockedUntil,
				DequeueCount = claim.DequeueCount,
				Message = Deserialize(claim.Payload),
			};
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			// See the matching try/catch on FetchWorkflowAsync: the claim already succeeded, so a deserialize
			// failure here must not leak it either. No MaxDeliveryAttempts cutoff here, unlike that method — the
			// scheduling instance a response would be addressed to lives inside the very payload that failed to
			// deserialize, so there is no addressable target to fail a response to even after giving up. This
			// still backs off (capped, per ComputeRetryDelay) rather than hot-looping; a permanently unreadable
			// step message is a known, accepted limitation rather than one this binding can safely resolve alone.
			await _store.AbandonStepAsync(claim.MessageId, claim.LockToken, ComputeConfiguredRetryDelay(claim.DequeueCount), CancellationToken.None).ConfigureAwait(false);
			throw;
		}
	}

	/// <summary>Records a step's response and consumes its claim.</summary>
	/// <param name="workItem">The step work item being completed.</param>
	/// <param name="response">The event the workflow will observe.</param>
	/// <param name="cancellationToken">A token to observe while completing.</param>
	/// <returns>A task that completes once the response is durable.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="workItem"/> or <paramref name="response"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The dispatcher produces a bare event, so addressing it is this layer's job — back to the instance that
	/// scheduled the step, which is the instance recorded on the claimed message.
	/// </remarks>
	public async Task RespondToStepAsync(StepWorkItem workItem, WorkflowEvent response, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(workItem);
		ArgumentNullException.ThrowIfNull(response);

		WorkflowInstanceId target = workItem.Message.Instance;

		await _store.CompleteStepAsync(
			new StepCompletion
			{
				MessageId = workItem.Id,
				LockToken = workItem.LockToken,
				Response = new WorkflowOutboundMessage
				{
					TargetInstanceId = target.InstanceId,
					Payload = _envelopeSerializer.Serialize(new WorkflowMessage { Event = response, Instance = target })!,
				},
			},
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Extends a step claim's lease and records the new expiry on the work item.</summary>
	/// <param name="workItem">The work item whose lease to extend.</param>
	/// <param name="cancellationToken">A token to observe while renewing.</param>
	/// <returns>A task that completes once the lease is extended.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="workItem"/> is <see langword="null"/>.</exception>
	/// <remarks>Writes the new expiry back, for the reason given on <see cref="RenewWorkflowAsync"/>.</remarks>
	public async Task RenewStepAsync(StepWorkItem workItem, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(workItem);

		workItem.LockedUntilUtc = await _store
			.RenewStepLockAsync(workItem.Id, workItem.LockToken, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Gives up a step claim, backing off by <see cref="ComputeConfiguredRetryDelay"/> before it becomes reclaimable again.</summary>
	/// <param name="workItem">The work item to abandon.</param>
	/// <returns>A task that completes once the claim is released.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="workItem"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Kept as a plain one-argument method for the same method-group-conversion reason given on
	/// <see cref="AbandonWorkflowAsync(WorkflowWorkItem)"/> — this is assigned directly to
	/// <c>StepDispatcher.AbandonWorkItem</c> — and backs off for the same reason: a step that keeps failing must
	/// retry further apart each time, not hot-loop back onto the queue.
	/// </remarks>
	public async Task AbandonStepAsync(StepWorkItem workItem)
	{
		ArgumentNullException.ThrowIfNull(workItem);
		await _store.AbandonStepAsync(workItem.Id, workItem.LockToken, ComputeConfiguredRetryDelay(workItem.DequeueCount)).ConfigureAwait(false);
	}

	/// <summary>Gives up a step claim, holding it unclaimable for a delay before it becomes reclaimable again.</summary>
	/// <param name="workItem">The work item to abandon.</param>
	/// <param name="retryDelay">How long to hold the message unclaimable before it becomes reclaimable again.</param>
	/// <returns>A task that completes once the claim is released.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="workItem"/> is <see langword="null"/>.</exception>
	public async Task AbandonStepAsync(StepWorkItem workItem, TimeSpan retryDelay)
	{
		ArgumentNullException.ThrowIfNull(workItem);
		await _store.AbandonStepAsync(workItem.Id, workItem.LockToken, retryDelay).ConfigureAwait(false);
	}

	/// <summary>Computes how many seconds a dispatch loop should pause after a fetch failure.</summary>
	/// <param name="exception">The failure observed.</param>
	/// <returns>The number of seconds to wait before trying again.</returns>
	/// <remarks>Delegates to <see cref="ComputeBackoffSeconds"/> — see its remarks for what backs off and why.</remarks>
	internal static int GetFetchBackoffSeconds(Exception exception) => ComputeBackoffSeconds(exception);

	/// <summary>Computes how many seconds a dispatch loop should pause after a processing failure.</summary>
	/// <param name="exception">The failure observed.</param>
	/// <returns>The number of seconds to wait before trying again.</returns>
	/// <remarks>Delegates to <see cref="ComputeBackoffSeconds"/> — see its remarks for what backs off and why.</remarks>
	internal static int GetProcessBackoffSeconds(Exception exception) => ComputeBackoffSeconds(exception);

	/// <summary>Computes the backoff a caller-supplied delay should apply for the next attempt of an item that has already failed <paramref name="dequeueCount"/> times, using the default one-second base and five-minute cap.</summary>
	/// <param name="dequeueCount">The item's current consecutive-failure streak — see <see cref="WorkflowClaim.DequeueCount"/>.</param>
	/// <returns>A delay doubling with each attempt, starting at one second and never exceeding five minutes.</returns>
	/// <remarks>
	/// Kept static, with the defaults hard-coded, for callers (tests, mainly) that want the delay a default-configured
	/// binding would compute without constructing one. <see cref="ComputeConfiguredRetryDelay"/> is what this
	/// binding's own call sites use instead, so a caller-configured <see cref="RetryDelayBase"/>/<see cref="RetryDelayMax"/>
	/// is honored rather than silently ignored.
	/// </remarks>
	internal static TimeSpan ComputeRetryDelay(int dequeueCount)
		=> ComputeRetryDelay(dequeueCount, TimeSpan.FromSeconds(RETRY_DELAY_BASE_SECONDS), TimeSpan.FromSeconds(RETRY_DELAY_MAX_SECONDS));

	/// <summary>Computes the backoff for the next attempt of an item that has already failed <paramref name="dequeueCount"/> times, doubling from <paramref name="baseDelay"/> up to <paramref name="maxDelay"/>.</summary>
	/// <param name="dequeueCount">The item's current consecutive-failure streak — see <see cref="WorkflowClaim.DequeueCount"/>.</param>
	/// <param name="baseDelay">The delay for the first attempt.</param>
	/// <param name="maxDelay">The longest the delay is allowed to grow to.</param>
	/// <returns>A delay doubling with each attempt, starting at <paramref name="baseDelay"/> and never exceeding <paramref name="maxDelay"/>.</returns>
	/// <remarks>
	/// Item-scoped, not loop-scoped: unlike <see cref="GetFetchBackoffSeconds"/>/<see cref="GetProcessBackoffSeconds"/>
	/// (which throttle how fast a dispatch loop retries against a struggling store), this throttles how fast one
	/// specific poisoned item comes back onto the queue — so a workflow whose body keeps throwing backs off on its
	/// own without slowing down every other, healthy workflow the same loop is fetching.
	/// </remarks>
	internal static TimeSpan ComputeRetryDelay(int dequeueCount, TimeSpan baseDelay, TimeSpan maxDelay)
	{
		int attempt = Math.Max(dequeueCount, 1);

		// The exponent itself is capped, not just the result, so the left shift below can never overflow even for
		// an implausibly long failure streak.
		int exponent = Math.Min(attempt - 1, 30);
		long baseSeconds = Math.Max((long)baseDelay.TotalSeconds, 0);
		long maxSeconds = Math.Max((long)maxDelay.TotalSeconds, 0);
		long seconds = Math.Min(baseSeconds << exponent, maxSeconds);
		return TimeSpan.FromSeconds(seconds);
	}

	/// <summary>Computes <see cref="ComputeRetryDelay(int, TimeSpan, TimeSpan)"/> against this binding's own configured <see cref="RetryDelayBase"/>/<see cref="RetryDelayMax"/>.</summary>
	private TimeSpan ComputeConfiguredRetryDelay(int dequeueCount) => ComputeRetryDelay(dequeueCount, RetryDelayBase, RetryDelayMax);

	/// <summary>Computes how many seconds a dispatch loop should pause after a failure.</summary>
	/// <param name="exception">The failure observed.</param>
	/// <returns>The number of seconds to wait before trying again.</returns>
	/// <remarks>
	/// Wiring the two callers above is not optional: the pump's backoff hooks default to no delay, so a binding
	/// that left them unset would hot-loop against a store that is down. Only a genuine store failure backs off at
	/// all — an ordinary body or step failure is not evidence the store is unhealthy, and already backs off on its
	/// own terms through <see cref="ComputeConfiguredRetryDelay"/> when the item is abandoned, so throttling the whole
	/// dispatch loop for it too would be a second, redundant penalty that also slows down every other, healthy
	/// item the same loop is fetching. Two store failures return zero for opposite reasons — a configuration error
	/// will never resolve by waiting, and a lost lease means another worker already owns the work, so fetching
	/// again immediately is exactly right.
	/// </remarks>
	private static int ComputeBackoffSeconds(Exception exception) => exception switch
	{
		WorkflowStoreConfigurationException => 0,
		LeaseLostException => 0,
		WorkflowStoreException => BACKOFF_SECONDS,
		_ => 0,
	};

	/// <summary>Derives the state to publish, or <see langword="null"/> when there is nothing to publish.</summary>
	/// <remarks>
	/// Returns <see langword="null"/> for a batch the dispatcher discarded — corrupt history, or a message for a
	/// purged instance. Those still consume their messages, but have no <c>ExecutionStarted</c> to derive a name,
	/// status or creation time from, and synthesizing one would resurrect an instance that was deliberately
	/// deleted.
	/// <para>
	/// Returns <see langword="null"/> too for an execution that had already ended when it was claimed and that the batch
	/// does not replace: a refused request to run it again, or a discarded batch. What else the batch claimed is still
	/// recorded, but no turn ran, so a snapshot would replace what the execution published, its custom status first,
	/// with nothing.
	/// </para>
	/// </remarks>
	private static WorkflowSnapshot? BuildSnapshot(WorkflowReplayState state, WorkflowWorkItem workItem, DateTime now, string? customStatus, IReadOnlyList<string>? pendingEvents)
	{
		// A new execution's seed holds nothing as past history, so the second test only matches an execution left in place.
		if (state.ExecutionStartedEvent is null || state.PastEvents.OfType<ExecutionCompletedRecord>().Any())
		{
			return null;
		}

		return new WorkflowSnapshot
		{
			Instance = state.Instance ?? new WorkflowInstanceId { InstanceId = workItem.InstanceId, ExecutionId = workItem.ExecutionId },
			Parent = state.Parent,
			Name = state.Name ?? string.Empty,
			Version = state.Version,
			Tags = state.Tags,
			IsHidden = state.IsHidden,
			Status = state.Status,

			// The one field the workflow authors about itself rather than the engine deriving it from history.
			CustomStatus = customStatus,

			// A finished execution waits for nothing, whatever receives its body left unanswered.
			PendingEvents = state.Status.IsTerminal() ? [] : pendingEvents,
			CreatedTime = state.CreatedTime,
			ScheduledStartTime = state.ScheduledStartTime,

			// The replay state has no source for this — history records when things happened, not when the row
			// was last written — so it comes from the clock rather than being left at default.
			LastUpdatedTime = now,
			CompletedTime = state.CompletedTime,
			Input = state.Input,
			Output = state.Output,
			FailureDetails = state.FailureDetails,
		};
	}

	private static WorkflowMessage Deserialize(string payload)
		=> (WorkflowMessage)_envelopeSerializer.Deserialize(payload, typeof(WorkflowMessage))!;

	private static WorkflowEvent DeserializeEvent(string payload)
		=> (WorkflowEvent)_envelopeSerializer.Deserialize(payload, typeof(WorkflowEvent))!;

	/// <summary>Reads one queued message, or returns <see langword="null"/> when it cannot be read.</summary>
	private static WorkflowMessage? TryDeserialize(string payload)
	{
		try
		{
			return Deserialize(payload);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			return null;
		}
	}

	/// <summary>Turns a batch's approvals into their store shape, or <see langword="null"/> when it opens and closes none.</summary>
	private static WorkflowStoreApprovalChanges? BuildApprovalChanges(WorkflowCheckpointRequest request)
		=> request.OpenedApprovals.Count == 0 && request.ClosedApprovalIds.Count == 0
			? null
			: new WorkflowStoreApprovalChanges
			{
				Opened = [.. request.OpenedApprovals.Select(BuildApprovalOpening)],
				Closed = request.ClosedApprovalIds,
			};

	/// <summary>Pairs an approval with the message that times it out: the engine alone ends an approval nobody decided.</summary>
	/// <remarks>
	/// The timeout is an ordinary decision, queued ahead of time: addressed to the execution that asked, invisible until
	/// the approval expires, and stamped with that instant so history reads as it happened.
	/// </remarks>
	private static WorkflowStoreApprovalOpening BuildApprovalOpening(WorkflowApprovalRequest approval)
	{
		WorkflowMessage timeout = new()
		{
			Event = new ApprovalResolvedRecord
			{
				EventId = -1,
				TaskScheduledId = approval.TaskScheduledId,
				ApprovalId = approval.ApprovalId,
				Decision = ApprovalDecision.TimeOut,
				Timestamp = approval.ExpiresAt,
			},
			Instance = new WorkflowInstanceId { InstanceId = approval.InstanceId, ExecutionId = approval.ExecutionId },
		};

		return new WorkflowStoreApprovalOpening
		{
			Approval = approval,
			TimeoutMessage = new WorkflowOutboundMessage
			{
				TargetInstanceId = approval.InstanceId,
				Payload = _envelopeSerializer.Serialize(timeout)!,
				AvailableAt = approval.ExpiresAt,
			},
		};
	}

	/// <summary>Turns one outbound message into its store shape, deriving visibility and bootstrap from the event.</summary>
	/// <remarks>
	/// Both derivations key off the event type rather than which list the message came in, because the same
	/// message shape travels every direction: a timer is a message to self with a future visibility time, and a
	/// sub-workflow start is a message to an instance that does not exist yet.
	/// </remarks>
	private WorkflowOutboundMessage BuildOutboundMessage(WorkflowMessage message) => new()
	{
		TargetInstanceId = message.Instance.InstanceId,
		Payload = _envelopeSerializer.Serialize(message)!,
		AvailableAt = DeriveVisibility(message.Event),
		TargetInstanceBootstrap = BuildBootstrap(message),
		RevivesTerminalInstance = RevivesTerminalInstance(message.Event),
		RevivesForRerun = RevivesForRerun(message.Event),
	};

	/// <summary>Decides whether an event's message revives a failed instance.</summary>
	/// <param name="workflowEvent">The event being sent.</param>
	/// <returns><see langword="true"/> only for an <see cref="ExecutionRewoundRecord"/>.</returns>
	/// <remarks>
	/// Rewind is the one signal whose entire purpose is reviving a <see cref="WorkflowStatus.Failed"/> instance, and
	/// a run again from a task has a flag of its own (<see cref="RevivesForRerun"/>); every other signal a terminal
	/// instance can receive — a stray raised event, a redundant terminate, a step response that arrived late — is
	/// correctly dead-lettered, so this must default to <see langword="false"/> for everything else rather than
	/// requiring each call site to remember to pass it. Shared by <see cref="BuildOutboundMessage"/> (the
	/// child-cascade path a parent rewind's <see cref="WorkflowNewExecution"/> produces) and
	/// <see cref="WorkflowClient"/>'s own client-initiated send path, so the two can never disagree about which event
	/// kind revives.
	/// </remarks>
	internal static bool RevivesTerminalInstance(WorkflowEvent workflowEvent) => workflowEvent is ExecutionRewoundRecord;

	/// <summary>Decides whether an event's message revives a finished instance to run it again.</summary>
	/// <param name="workflowEvent">The event being sent.</param>
	/// <returns><see langword="true"/> only for an <see cref="ExecutionRerunRecord"/>.</returns>
	/// <remarks>Apart from <see cref="RevivesTerminalInstance"/> so that a rewind never reaches a completed or terminated instance.</remarks>
	internal static bool RevivesForRerun(WorkflowEvent workflowEvent) => workflowEvent is ExecutionRerunRecord;

	/// <summary>Decides when a message becomes visible to a claim.</summary>
	/// <param name="workflowEvent">The event being sent.</param>
	/// <returns>The instant the message becomes claimable, or <see langword="null"/> for immediately.</returns>
	/// <remarks>
	/// Two events carry a delivery time and they are the same mechanism seen from two directions: a timer is a
	/// workflow scheduling a wake-up for itself, and a delayed signal is one instance scheduling a wake-up for
	/// another. Both become an invisible row that a claim cannot see until its instant passes.
	/// </remarks>
	private static DateTime? DeriveVisibility(WorkflowEvent workflowEvent) => workflowEvent switch
	{
		TimerFiredRecord timer => timer.FireAt,
		EventRaisedRecord { DeliverAt: { } raisedAt } => raisedAt,

		// An entity that cannot act on a message yet — because another caller holds its critical section —
		// re-sends it to itself with a delay. Without honouring that delay the deferral would be re-delivered
		// immediately and the entity would spin against its own inbox until the lock happened to clear.
		EntityCallScheduledRecord { DeliverAt: { } callAt } => callAt,
		EntityLockRequestedRecord { DeliverAt: { } lockAt } => lockAt,
		_ => null,
	};

	/// <summary>Builds the instance row a message may need created before it can be delivered.</summary>
	/// <param name="message">The message being sent.</param>
	/// <returns>The bootstrap, or <see langword="null"/> when the target is known to exist already.</returns>
	/// <remarks>
	/// <strong>Two cases, and the second is what makes durable entities work.</strong> A workflow-start message
	/// addresses an instance that does not exist yet by construction. An entity is subtler: a signal to an entity
	/// nobody has ever addressed before <em>creates</em> it — that is the auto-start rule, and without it such a
	/// signal writes a queued message against an instance with no row, which no claim can ever return and nothing
	/// ever reports. The store applies the bootstrap only if the instance is genuinely absent, so signalling an
	/// entity that already exists costs nothing and changes nothing.
	/// <para>
	/// Only an entity-addressed target is auto-started. An ordinary workflow is started deliberately, through the
	/// client, and silently conjuring one from a stray message would turn a misaddressed signal into a running
	/// instance rather than the visible dead letter it should be.
	/// </para>
	/// </remarks>
	private WorkflowInstanceBootstrap? BuildBootstrap(WorkflowMessage message)
	{
		if (message.Event is ExecutionStartedRecord started)
		{
			return new WorkflowInstanceBootstrap
			{
				// Minted by the dispatcher when it created the child, so it is carried, not generated here.
				ExecutionId = message.Instance.ExecutionId ?? throw new InvalidOperationException(
					$"A workflow-start message for instance '{message.Instance.InstanceId}' carries no execution id."),
				ExecutionCreatedAt = TimeProvider.GetUtcNow().UtcDateTime,

				// Nullable on the record, required by the store: a registration is always named, so an absent
				// name is a bug worth surfacing here rather than a row written with an empty one.
				Name = started.Name ?? throw new InvalidOperationException(
					$"A workflow-start message for instance '{message.Instance.InstanceId}' carries no workflow name."),
				Version = started.Version ?? string.Empty,
				IsHidden = started.IsHidden,

				// The dispatcher stamps the parent on the child's start record; the store writes it with the instance.
				Parent = started.Parent,
			};
		}

		if (!EntityInstanceId.TryParse(message.Instance.InstanceId, out string? entityName, out _))
		{
			return null;
		}

		return new WorkflowInstanceBootstrap
		{
			// A fresh generation, not the sender's: the entity is being created here, and the id on the message
			// addresses the instance rather than any execution of it.
			ExecutionId = Guid.NewGuid().ToString("N"),
			ExecutionCreatedAt = TimeProvider.GetUtcNow().UtcDateTime,

			// The name half of "@name@key" is exactly the registration name the entity dispatcher will resolve.
			Name = entityName,
			Version = string.Empty,
		};
	}
}
