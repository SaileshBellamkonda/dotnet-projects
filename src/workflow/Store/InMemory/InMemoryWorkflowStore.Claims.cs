// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;
using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <content>Claims of workflows and steps, and giving them up.</content>
internal sealed partial class InMemoryWorkflowStore
{
	/// <summary>
	/// The longest a claim that found nothing waits before it looks again. No signal says that a delayed message or an
	/// expired lease has come due, so this is also how late such work is found.
	/// </summary>
	private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(50);

	/// <summary>The number of steps this store claimed, which picks the level the next claim looks at first.</summary>
	private uint _stepClaimTurn;

	/// <inheritdoc />
	public Task<WorkflowClaim?> TryClaimWorkflowAsync(WorkflowWorkItemKind kind, TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
		=> PollAsync(kind, (hub, now) => TryClaimWorkflow(hub, kind == WorkflowWorkItemKind.Entity, now), receiveTimeout, cancellationToken);

	/// <inheritdoc />
	public async Task<DateTime> RenewWorkflowLockAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		return await ExecuteAsync((hub, now) =>
		{
			Guid token = ParseLockToken(lockToken);
			if (!hub.Instances.TryGetValue(instanceId, out InMemoryInstance? instance) || instance.LockToken != token)
			{
				throw new LeaseLostException($"Lock token mismatch for workflow instance {instanceId}.");
			}

			DateTime lockedUntil = now + options.LeaseDuration;
			instance.LockedUntil = lockedUntil;
			instance.VisibleAt = lockedUntil;
			return lockedUntil;
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task AbandonWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		await GiveUpWorkflowAsync(instanceId, lockToken, retryDelay: null, isFailure: true, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task AbandonWorkflowAsync(string instanceId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		await GiveUpWorkflowAsync(instanceId, lockToken, retryDelay, isFailure: true, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task ReleaseWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		await GiveUpWorkflowAsync(instanceId, lockToken, retryDelay: null, isFailure: false, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public Task<StepClaim?> TryClaimStepAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
		=> PollAsync(WorkflowWorkItemKind.Workflow, TryClaimStep, receiveTimeout, cancellationToken);

	/// <inheritdoc />
	public async Task<DateTime> RenewStepLockAsync(string messageId, string lockToken, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(messageId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);
		Guid id = ParseId(messageId, nameof(messageId));

		return await ExecuteAsync((hub, now) =>
		{
			Guid token = ParseLockToken(lockToken);
			if (!hub.StepMessages.TryGetValue(id, out InMemoryStepMessage? step) || step.LockToken != token)
			{
				throw new LeaseLostException($"Lock token mismatch for step message {messageId}.");
			}

			DateTime lockedUntil = now + options.LeaseDuration;
			step.LockedUntil = lockedUntil;
			step.VisibleAt = lockedUntil;
			return lockedUntil;
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task AbandonStepAsync(string messageId, string lockToken, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(messageId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		await GiveUpStepAsync(ParseId(messageId, nameof(messageId)), lockToken, retryDelay: null, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task AbandonStepAsync(string messageId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(messageId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		await GiveUpStepAsync(ParseId(messageId, nameof(messageId)), lockToken, retryDelay, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Claims until something is found or the time the caller waits is over.</summary>
	private async Task<TClaim?> PollAsync<TClaim>(
		WorkflowWorkItemKind kind, Func<InMemoryHub, DateTime, TClaim?> claim, TimeSpan receiveTimeout, CancellationToken cancellationToken)
		where TClaim : class
	{
		DateTimeOffset deadline = _timeProvider.GetUtcNow() + receiveTimeout;

		while (true)
		{
			// The signal is read under the lock of the attempt, so that work arriving right after it is not missed.
			(TClaim? claimed, Task arrival) = await ExecuteAsync(
				(hub, now) => (claim(hub, now), _database.GetWorkSignal(HubName).Next(kind)), cancellationToken).ConfigureAwait(false);
			if (claimed is not null)
			{
				return claimed;
			}

			TimeSpan remaining = deadline - _timeProvider.GetUtcNow();
			if (remaining <= TimeSpan.Zero)
			{
				return null;
			}

			await WaitForArrivalAsync(arrival, remaining < _pollInterval ? remaining : _pollInterval, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Tells whether a claim of its kind would take an instance.</summary>
	private static bool IsClaimable(InMemoryInstance instance, DateTime now)
		=> instance.VisibleAt <= now && (instance.LockToken is null || instance.LockedUntil <= now);

	/// <summary>Tells whether a claim would take a step. A leased one is not visible until its lease ends.</summary>
	private static bool IsClaimable(InMemoryStepMessage step, DateTime now) => step.VisibleAt <= now;

	/// <summary>Claims the instance that has been claimable longest, with every message of it that is due.</summary>
	private WorkflowClaim? TryClaimWorkflow(InMemoryHub hub, bool isEntity, DateTime now)
	{
		InMemoryInstance? next = null;
		foreach (InMemoryInstance instance in hub.Instances.Values)
		{
			if (instance.IsEntity == isEntity
				&& IsClaimable(instance, now)
				&& (next is null || instance.VisibleAt < next.VisibleAt))
			{
				next = instance;
			}
		}

		if (next is null)
		{
			return null;
		}

		Guid token = Guid.NewGuid();
		DateTime lockedUntil = now + options.LeaseDuration;
		next.LockToken = token;
		next.LockedUntil = lockedUntil;
		next.VisibleAt = lockedUntil;
		next.DequeueCount++;

		return new WorkflowClaim
		{
			InstanceId = next.InstanceId,
			ExecutionId = next.CurrentExecutionId,
			ExecutionCreatedAt = next.CurrentExecutionCreatedAt,
			LockToken = token.ToString(),
			LockedUntil = lockedUntil,
			DequeueCount = next.DequeueCount,
			Messages = hub.Inboxes.TryGetValue(next.InstanceId, out List<InMemoryMessage>? inbox)
				? [.. inbox
					.Where(message => message.AvailableAt <= now)
					.OrderBy(message => message.AvailableAt)
					.ThenBy(message => message.CreatedAt)
					.ThenBy(message => message.Sequence)
					.Select(message => new WorkflowMessageEnvelope { MessageId = message.Id.ToString(), Payload = message.Payload })]
				: [],
		};
	}

	/// <summary>
	/// Claims a step of the level whose turn it is, or else of the highest level that has one. Of ten turns eight start at
	/// High, one at Normal and one at Low. Within the level it is the step that has been claimable longest, or the one with
	/// the smallest tag in weighted order.
	/// </summary>
	private StepClaim? TryClaimStep(InMemoryHub hub, DateTime now)
	{
		if (hub.Rates.Values.Any(rate => rate.WakeAt <= now))
		{
			AdmitWaiting(hub, now);
		}

		bool isWeighted = IsWeighted(hub);
		if (isWeighted)
		{
			// A delayed step or an expired lease comes due without an operation that would admit.
			EnterReadySet(hub, now);
		}

		WorkflowStepPriority first = (_stepClaimTurn % 10) switch
		{
			8 => WorkflowStepPriority.Normal,
			9 => WorkflowStepPriority.Low,
			_ => WorkflowStepPriority.High,
		};
		InMemoryStepMessage? next = hub.StepMessages.Values
			.Where(step => IsClaimable(step, now))
			.OrderBy(step => step.Priority == first ? 0 : (int)step.Priority)
			.ThenBy(step => isWeighted ? step.FairTag : null)
			.ThenBy(step => isWeighted ? default : step.VisibleAt)
			.ThenBy(step => step.Sequence)
			.FirstOrDefault();

		if (next is null)
		{
			return null;
		}

		Guid token = Guid.NewGuid();
		DateTime lockedUntil = now + options.LeaseDuration;
		next.LockToken = token;
		next.LockedUntil = lockedUntil;
		next.VisibleAt = lockedUntil;
		next.IsClaimed = true;
		next.IsFairReady = false;
		next.DequeueCount++;
		if (isWeighted && next.FairTag is long served)
		{
			MoveClock(hub, (next.Priority, null, null), served);
		}

		_stepClaimTurn++;
		Publish(WorkflowChangeKind.StepClaimed, next.InstanceId, next.ExecutionId);

		return new StepClaim
		{
			MessageId = next.Id.ToString(),
			InstanceId = next.InstanceId,
			ExecutionId = next.ExecutionId,
			LockToken = token.ToString(),
			LockedUntil = lockedUntil,
			DequeueCount = next.DequeueCount,
			Payload = next.Payload,
		};
	}

	/// <summary>Ends the lease of a workflow without a checkpoint.</summary>
	/// <param name="instanceId">The claimed instance.</param>
	/// <param name="lockToken">
	/// The token of the claim. One that no longer holds the instance changes nothing: this is called from error paths
	/// and never fails for that.
	/// </param>
	/// <param name="retryDelay">
	/// How long to hold the instance back, or <see langword="null"/> to make it claimable at once. A hold is a lease of
	/// its own under a token nobody has, so that a message arriving meanwhile does not end it.
	/// </param>
	/// <param name="isFailure">
	/// Whether the claim failed. A claim given up without a failure takes one off <see cref="WorkflowClaim.DequeueCount"/>.
	/// </param>
	/// <param name="cancellationToken">A token to observe before the operation starts.</param>
	private Task<bool> GiveUpWorkflowAsync(string instanceId, string lockToken, TimeSpan? retryDelay, bool isFailure, CancellationToken cancellationToken)
		=> ExecuteAsync((hub, now) =>
		{
			if (Guid.TryParse(lockToken, out Guid token) && hub.Instances.TryGetValue(instanceId, out InMemoryInstance? instance) && instance.LockToken == token)
			{
				DateTime? heldUntil = now + retryDelay;
				DateTime dueAt = instance.PendingAt ?? now;

				instance.LockToken = heldUntil is null ? null : Guid.NewGuid();
				instance.LockedUntil = heldUntil;
				instance.VisibleAt = heldUntil > dueAt ? heldUntil : dueAt;
				if (!isFailure)
				{
					instance.DequeueCount = Math.Max(instance.DequeueCount - 1, 0);
				}
			}

			return true;
		}, cancellationToken);

	/// <summary>Ends the lease of a step without completing it, as <see cref="GiveUpWorkflowAsync"/> does for a workflow.</summary>
	private Task<bool> GiveUpStepAsync(Guid id, string lockToken, TimeSpan? retryDelay, CancellationToken cancellationToken)
		=> ExecuteAsync((hub, now) =>
		{
			if (Guid.TryParse(lockToken, out Guid token) && hub.StepMessages.TryGetValue(id, out InMemoryStepMessage? step) && step.LockToken == token)
			{
				DateTime? heldUntil = now + retryDelay;

				step.LockToken = heldUntil is null ? null : Guid.NewGuid();
				step.LockedUntil = heldUntil;
				step.IsClaimed = false;
				step.VisibleAt = heldUntil > step.AvailableAt ? heldUntil.Value : step.AvailableAt;
				Publish(WorkflowChangeKind.StepAbandoned, step.InstanceId, step.ExecutionId);
			}

			return true;
		}, cancellationToken);
}
