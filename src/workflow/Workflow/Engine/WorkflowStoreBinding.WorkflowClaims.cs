// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowStoreBinding
{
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
			// A store failure, not an unreadable payload: always backs off and retries, never poisoned, since retrying
			// is exactly what might fix it, unlike the deserialize failure handled below.
			await _store.AbandonWorkflowAsync(claim.InstanceId, claim.LockToken, ComputeConfiguredRetryDelay(claim.DequeueCount), CancellationToken.None).ConfigureAwait(false);
			throw;
		}

		try
		{
			// History payloads are bare events; only queued messages are addressed envelopes. The asymmetry is not
			// incidental: a history event belongs to the execution it is stored under and needs no addressing,
			// whereas a message has to say where it is going.
			//
			// Store order is the contract. Sorting here would paper over a provider that returned history out of
			// order, which is a corruption the dispatcher's own validity check should surface instead.
			List<WorkflowEvent> pastEvents = [.. history.Select(envelope => DeserializeEvent(envelope.Payload))];

			return BuildWorkItem(claim, new WorkflowReplayState(pastEvents), [.. claim.Messages.Select(message => Deserialize(message.Payload))]);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			// The claim already succeeded and its payload is unreadable: a genuinely different problem from a
			// store failure above, and one retrying can never fix on its own. Below MaxDeliveryAttempts this still
			// backs off and retries (a provider or serializer upgrade mid-rollout can still resolve it); at the
			// ceiling it is treated as poisoned instead of retried forever: without this, the claim would sit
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
	/// without knowing what is already there risks corrupting it further for no benefit: a poisoned instance is
	/// not going to be usefully rewound regardless. <see cref="WorkflowSnapshot.Name"/> is a placeholder; the store
	/// leaves the real, already-persisted name alone for an execution row that already exists (confirmed against
	/// <c>SP_CHECKPOINT_WORKFLOW</c> in the workflow scripts: its insert column list only matters the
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
				FairnessKey = published?.FairnessKey,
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
	/// <exception cref="WorkflowStoreConfigurationException">
	/// The batch opens an approval and the store does not implement <see cref="IWorkflowApprovalStore"/>, or schedules a step
	/// with a limit, priority or fairness key and <see cref="IWorkflowMessageTransport.SupportsStepLimits"/> is
	/// <see langword="false"/>; nothing was written.
	/// </exception>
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

		// Such a store would run the step as if it asked for nothing. A record holds null for the Normal level.
		if (!_store.SupportsStepLimits
			&& request.StepMessages.Any(static message => message.Event is StepScheduledRecord { Limit: not null } or StepScheduledRecord { Priority: not null } or StepScheduledRecord { FairnessKey: not null }))
		{
			throw new WorkflowStoreConfigurationException(
				$"Instance '{request.WorkItem.InstanceId}' cannot be checkpointed: a step has a limit, a priority or a fairness key, and the workflow store '{_store.GetType().Name}' enforces none of them.");
		}

		WorkflowWorkItem workItem = request.WorkItem;
		DateTime now = TimeProvider.GetUtcNow().UtcDateTime;
		bool isNewExecution = request.NewExecution is not null;

		// A new execution (continue-as-new or rewind) is seeded from ITS OWN history, starting at sequence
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
	/// the explicit <see cref="AbandonWorkflowAsync(WorkflowWorkItem, TimeSpan)"/> overload: an item that keeps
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
}
