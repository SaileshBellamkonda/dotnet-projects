// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowStoreBinding
{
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
}
