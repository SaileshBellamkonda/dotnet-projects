// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <content>Claims of workflows and steps, and giving them up.</content>
internal sealed partial class InMemoryWorkflowStore
{
	/// <summary>How long a claim that found nothing waits before it looks again.</summary>
	private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(50);

	/// <inheritdoc />
	public Task<WorkflowClaim?> TryClaimWorkflowAsync(WorkflowWorkItemKind kind, TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
		=> PollAsync((hub, now) => TryClaimWorkflow(hub, kind == WorkflowWorkItemKind.Entity, now), receiveTimeout, cancellationToken);

	/// <inheritdoc />
	public Task<DateTime> RenewWorkflowLockAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task AbandonWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		return GiveUpWorkflowAsync(instanceId, lockToken, isFailure: true, cancellationToken);
	}

	/// <inheritdoc />
	public Task ReleaseWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		return GiveUpWorkflowAsync(instanceId, lockToken, isFailure: false, cancellationToken);
	}

	/// <inheritdoc />
	public Task<StepClaim?> TryClaimStepAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
		=> PollAsync(TryClaimStep, receiveTimeout, cancellationToken);

	/// <inheritdoc />
	public Task<DateTime> RenewStepLockAsync(string messageId, string lockToken, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task AbandonStepAsync(string messageId, string lockToken, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(messageId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);
		Guid id = ParseId(messageId, nameof(messageId));

		return ExecuteAsync((hub, _) =>
		{
			// A claim that is no longer held is left alone: this is called from error paths and never fails for that.
			if (Guid.TryParse(lockToken, out Guid token) && hub.StepMessages.TryGetValue(id, out InMemoryStepMessage? step) && step.LockToken == token)
			{
				step.LockToken = null;
				step.LockedUntil = null;
				step.VisibleAt = step.AvailableAt;
			}

			return true;
		}, cancellationToken);
	}

	/// <summary>Claims until something is found or the time the caller waits is over.</summary>
	private async Task<TClaim?> PollAsync<TClaim>(Func<InMemoryHub, DateTime, TClaim?> claim, TimeSpan receiveTimeout, CancellationToken cancellationToken)
		where TClaim : class
	{
		DateTimeOffset deadline = _timeProvider.GetUtcNow() + receiveTimeout;

		while (true)
		{
			TClaim? claimed = await ExecuteAsync(claim, cancellationToken).ConfigureAwait(false);
			if (claimed is not null)
			{
				return claimed;
			}

			TimeSpan remaining = deadline - _timeProvider.GetUtcNow();
			if (remaining <= TimeSpan.Zero)
			{
				return null;
			}

			await Task.Delay(remaining < _pollInterval ? remaining : _pollInterval, _timeProvider, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Claims the instance that has been claimable longest, with every message of it that is due.</summary>
	private WorkflowClaim? TryClaimWorkflow(InMemoryHub hub, bool isEntity, DateTime now)
	{
		InMemoryInstance? next = null;
		foreach (InMemoryInstance instance in hub.Instances.Values)
		{
			if (instance.IsEntity == isEntity
				&& instance.VisibleAt <= now
				&& (instance.LockToken is null || instance.LockedUntil <= now)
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

	/// <summary>Claims the step that has been claimable longest.</summary>
	private StepClaim? TryClaimStep(InMemoryHub hub, DateTime now)
	{
		InMemoryStepMessage? next = null;
		foreach (InMemoryStepMessage step in hub.StepMessages.Values)
		{
			if (step.VisibleAt <= now && (next is null || step.VisibleAt < next.VisibleAt))
			{
				next = step;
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
	/// <param name="lockToken">The token of the claim. One that no longer holds the instance changes nothing.</param>
	/// <param name="isFailure">
	/// Whether the claim failed. A claim given up without a failure takes one off <see cref="WorkflowClaim.DequeueCount"/>.
	/// </param>
	/// <param name="cancellationToken">A token to observe before the operation starts.</param>
	private Task<bool> GiveUpWorkflowAsync(string instanceId, string lockToken, bool isFailure, CancellationToken cancellationToken)
		=> ExecuteAsync((hub, now) =>
		{
			if (Guid.TryParse(lockToken, out Guid token) && hub.Instances.TryGetValue(instanceId, out InMemoryInstance? instance) && instance.LockToken == token)
			{
				instance.LockToken = null;
				instance.LockedUntil = null;
				instance.VisibleAt = instance.PendingAt ?? now;
				if (!isFailure)
				{
					instance.DequeueCount = Math.Max(instance.DequeueCount - 1, 0);
				}
			}

			return true;
		}, cancellationToken);
}
