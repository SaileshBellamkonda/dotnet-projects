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
	/// A step that can be read is answered to the instance named inside its message. A message that cannot be read is abandoned,
	/// and the failure rethrown, until the claim reaches <see cref="MaxDeliveryAttempts"/>; see
	/// <see cref="GiveUpUnreadableStepClaimAsync"/> for what happens then.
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
			// The claim already succeeded, so a message that cannot be read must not leak it.
			if (MaxDeliveryAttempts > 0 && claim.DequeueCount >= MaxDeliveryAttempts)
			{
				await GiveUpUnreadableStepClaimAsync(claim, exception).ConfigureAwait(false);
				return null;
			}

			await _store.AbandonStepAsync(claim.MessageId, claim.LockToken, ComputeConfiguredRetryDelay(claim.DequeueCount), CancellationToken.None).ConfigureAwait(false);
			throw;
		}
	}

	/// <summary>Gives up on a step message that could not be read after <see cref="MaxDeliveryAttempts"/>.</summary>
	/// <param name="claim">The claim of the message.</param>
	/// <param name="cause">Why the message could not be read.</param>
	/// <returns>A task that completes once the claim is consumed or released.</returns>
	/// <remarks>
	/// <para>
	/// The store records on the claim the instance and execution that scheduled the step, so a failure can be sent to them as long
	/// as the id of the step can still be read from the message. Without that id no response would match a step, so the message is
	/// kept, held back for <see cref="RetryDelayMax"/> and reported as an error each time it comes round.
	/// </para>
	/// </remarks>
	private async Task GiveUpUnreadableStepClaimAsync(StepClaim claim, Exception cause)
	{
		EngineMetrics.For(Meter).WorkItemPoisoned(STEP_DISPATCHER);

		if (!TryReadScheduledStep(claim.Payload, out int stepId, out string stepName))
		{
			EngineLog.UnreadableStepHeld(Logger, STEP_DISPATCHER, claim.MessageId, claim.InstanceId, claim.DequeueCount, cause);
			await _store.AbandonStepAsync(claim.MessageId, claim.LockToken, RetryDelayMax, CancellationToken.None).ConfigureAwait(false);
			return;
		}

		EngineLog.StepPoisoned(Logger, STEP_DISPATCHER, stepName, claim.MessageId, claim.DequeueCount);

		PoisonedWorkItemException poisonException = new(
			$"Step '{stepName}' could not be read after {MaxDeliveryAttempts} delivery attempts and was failed outright.");
		StepFailedRecord failure = new()
		{
			EventId = -1,
			TaskScheduledId = stepId,
			Reason = poisonException.Message,
			FailureDetails = new FailureDetails(
				errorType: poisonException.GetType().FullName!,
				errorMessage: poisonException.Message,
				isNonRetriable: true,
				properties: new Dictionary<string, string>(StringComparer.Ordinal)
				{
					["attempts"] = claim.DequeueCount.ToString(CultureInfo.InvariantCulture),
					["phase"] = "fetch",
				}),
		};

		await _store.CompleteStepAsync(
			BuildStepCompletion(claim.MessageId, claim.LockToken, new WorkflowInstanceId { InstanceId = claim.InstanceId, ExecutionId = claim.ExecutionId }, failure),
			CancellationToken.None).ConfigureAwait(false);
	}

	// Reads the id and the name of the scheduled step from a message whose typed read failed, by the names of the wire format.
	private static bool TryReadScheduledStep(string payload, out int stepId, out string stepName)
	{
		stepId = -1;
		stepName = EngineMetrics.UNRESOLVED_NAME;

		try
		{
			using JsonDocument document = JsonDocument.Parse(payload);
			if (document.RootElement.ValueKind != JsonValueKind.Object
				|| !document.RootElement.TryGetProperty("event", out JsonElement scheduled)
				|| scheduled.ValueKind != JsonValueKind.Object
				|| !scheduled.TryGetProperty("eventId", out JsonElement id)
				|| id.ValueKind != JsonValueKind.Number
				|| !id.TryGetInt32(out stepId)
				|| stepId < 0)
			{
				return false;
			}

			if (scheduled.TryGetProperty("name", out JsonElement name) && name.ValueKind == JsonValueKind.String)
			{
				stepName = name.GetString()!;
			}

			return true;
		}
		catch (JsonException)
		{
			return false;
		}
	}

	private static StepCompletion BuildStepCompletion(string messageId, string lockToken, WorkflowInstanceId target, WorkflowEvent response) => new()
	{
		MessageId = messageId,
		LockToken = lockToken,
		Response = new WorkflowOutboundMessage
		{
			TargetInstanceId = target.InstanceId,
			Payload = _envelopeSerializer.Serialize(new WorkflowMessage { Event = response, Instance = target })!,
		},
	};

	/// <summary>Records a step's response and consumes its claim.</summary>
	/// <param name="workItem">The step work item being completed.</param>
	/// <param name="response">The event the workflow will observe.</param>
	/// <param name="cancellationToken">A token to observe while completing.</param>
	/// <returns>A task that completes once the response is durable.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="workItem"/> or <paramref name="response"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The dispatcher produces a bare event, so addressing it is this layer's job, back to the instance that
	/// scheduled the step, which is the instance recorded on the claimed message.
	/// </remarks>
	public async Task RespondToStepAsync(StepWorkItem workItem, WorkflowEvent response, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(workItem);
		ArgumentNullException.ThrowIfNull(response);

		await _store.CompleteStepAsync(
			BuildStepCompletion(workItem.Id, workItem.LockToken, workItem.Message.Instance, response),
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
	/// <see cref="AbandonWorkflowAsync(WorkflowWorkItem)"/>; this is assigned directly to
	/// <c>StepDispatcher.AbandonWorkItem</c>, and backs off for the same reason: a step that keeps failing must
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
