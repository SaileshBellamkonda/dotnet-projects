// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <content>Checkpoints of workflows and completions of steps.</content>
internal sealed partial class InMemoryWorkflowStore
{
	/// <inheritdoc />
	public async Task CheckpointWorkflowAsync(WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(checkpoint);
		HashSet<Guid> consumed = [.. checkpoint.ConsumedMessageIds.Select(id => ParseId(id, nameof(checkpoint)))];

		await ExecuteAsync((hub, now) =>
		{
			List<WorkflowChange> created = Checkpoint(hub, checkpoint, consumed, now);
			AdmitWaiting(hub, now);

			// The instance itself too: what its lease held back is claimable now, and its steps wait in its pool.
			SignalWork([checkpoint.InstanceId, .. checkpoint.WorkflowMessages.Select(message => message.TargetInstanceId)]);
			Publish(WorkflowChangeKind.Checkpointed, checkpoint.InstanceId, checkpoint.ExecutionId);
			foreach (WorkflowChange change in created)
			{
				Publish(change);
			}

			return true;
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task CompleteStepAsync(StepCompletion completion, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(completion);
		Guid id = ParseId(completion.MessageId, nameof(completion));

		await ExecuteAsync((hub, now) =>
		{
			Guid token = ParseLockToken(completion.LockToken);
			if (!hub.StepMessages.TryGetValue(id, out InMemoryStepMessage? step))
			{
				throw new WorkflowStoreException($"No step message {completion.MessageId} found.");
			}

			if (step.LockToken != token)
			{
				throw new LeaseLostException($"Lock token mismatch for step message {completion.MessageId}.");
			}

			WorkflowOutboundMessage response = completion.Response;
			CheckTargets([response]);
			hub.StepMessages.Remove(id);
			AdmitWaiting(hub, now);

			DateTime availableAt = AsUtc(response.AvailableAt) ?? now;
			hub.Enqueue(response.TargetInstanceId, response.Payload, availableAt, now);

			// A response goes back to the instance that scheduled the step, which has started, so no scheduled start
			// holds it back.
			Wake(hub, [new Delivery(response.TargetInstanceId, availableAt, RevivesTerminalInstance: false, RevivesForRerun: false)], holdsForScheduledStart: false);
			SignalWork([response.TargetInstanceId]);
			Publish(WorkflowChangeKind.StepCompleted, step.InstanceId, step.ExecutionId);
			return true;
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Applies everything one turn changed. Whatever refuses the checkpoint is checked before the first write.</summary>
	private static List<WorkflowChange> Checkpoint(InMemoryHub hub, WorkflowStoreCheckpoint checkpoint, HashSet<Guid> consumed, DateTime now)
	{
		string instanceId = checkpoint.InstanceId;
		InMemoryInstance instance = CheckLease(hub, instanceId, checkpoint.LockToken);

		if (consumed.Count > 0 && (!hub.Inboxes.TryGetValue(instanceId, out List<InMemoryMessage>? held) || held.Count(message => consumed.Contains(message.Id)) != consumed.Count))
		{
			throw new WorkflowStoreException($"The checkpoint consumes a message that is not in the inbox of workflow instance {instanceId}.");
		}

		InMemoryExecution? previous = null;
		if (checkpoint.ContinuedFrom is { } continuedFrom)
		{
			previous = hub.FindExecution(instanceId, continuedFrom.ExecutionId);
			if (previous is null || previous.CreatedAt != AsUtc(continuedFrom.ExecutionCreatedAt))
			{
				throw new WorkflowStoreException($"The checkpoint continues from execution {continuedFrom.ExecutionId} of workflow instance {instanceId}, which does not exist.");
			}
		}

		// A step message needs no check: it is queued for the checkpoint's own instance.
		CheckTargets(checkpoint.WorkflowMessages.Concat(checkpoint.TimerMessages));
		CheckApprovals(checkpoint.Approvals);

		WorkflowStatus previousStatus = instance.Status;
		List<WorkflowChange> created = CreateBootstrappedInstances(hub, checkpoint.WorkflowMessages, now);
		AppendHistory(hub, checkpoint);

		if (checkpoint.State is { } state)
		{
			PublishState(hub, checkpoint, state, instance.IsHidden, now);
		}

		// An approval whose timeout message this turn consumes has timed out.
		string[] timedOut = [];
		if (hub.Inboxes.TryGetValue(instanceId, out List<InMemoryMessage>? inbox))
		{
			timedOut = [.. inbox.Where(message => message.ApprovalId is not null && consumed.Contains(message.Id)).Select(message => message.ApprovalId!)];
		}

		hub.RemoveMessages(instanceId, message => consumed.Contains(message.Id));

		List<Delivery> deliveries = [];
		foreach (WorkflowOutboundMessage message in checkpoint.WorkflowMessages)
		{
			deliveries.Add(Queue(hub, message, now));
		}

		foreach (WorkflowOutboundMessage timer in checkpoint.TimerMessages)
		{
			DateTime availableAt = AsUtc(timer.AvailableAt) ?? now;
			hub.Enqueue(timer.TargetInstanceId, timer.Payload, availableAt, now);
			deliveries.Add(new Delivery(timer.TargetInstanceId, availableAt, RevivesTerminalInstance: false, RevivesForRerun: false));
		}

		QueueSteps(hub, checkpoint, now);

		// Before the instance is settled, which reads the timeouts queued and removed here.
		ApplyApprovals(hub, checkpoint, timedOut, now);

		// The checkpoint's own instance is settled below, from everything in its inbox.
		Wake(hub, deliveries.Where(delivery => delivery.TargetInstanceId != instanceId));

		if (previous is not null)
		{
			previous.Status = WorkflowStatus.ContinuedAsNew;
			previous.PendingEvents = [];
			previous.LastUpdatedAt = now;
		}

		Settle(hub, instance, checkpoint, previousStatus);
		return created;
	}

	/// <summary>Gets the instance a checkpoint is for, provided its token still holds it.</summary>
	/// <exception cref="LeaseLostException">The token does not hold the instance.</exception>
	/// <exception cref="WorkflowStoreException">There is no such instance.</exception>
	private static InMemoryInstance CheckLease(InMemoryHub hub, string instanceId, string lockToken)
	{
		Guid token = ParseLockToken(lockToken);
		if (!hub.Instances.TryGetValue(instanceId, out InMemoryInstance? instance))
		{
			throw new WorkflowStoreException($"No workflow instance {instanceId} found.");
		}

		return instance.LockToken == token
			? instance
			: throw new LeaseLostException($"Lock token mismatch for workflow instance {instanceId}.");
	}

	/// <summary>Appends the new history events. One whose sequence number is already there is not written again.</summary>
	private static void AppendHistory(InMemoryHub hub, WorkflowStoreCheckpoint checkpoint)
	{
		if (checkpoint.NewHistoryEvents.Count == 0)
		{
			return;
		}

		(string, string) key = (checkpoint.InstanceId, checkpoint.ExecutionId);
		if (!hub.History.TryGetValue(key, out SortedList<long, string>? history))
		{
			history = [];
			hub.History.Add(key, history);
		}

		foreach (WorkflowHistoryEnvelope envelope in checkpoint.NewHistoryEvents)
		{
			history.TryAdd(envelope.SequenceNumber, envelope.Payload);
		}
	}

	/// <summary>Writes the state a checkpoint publishes to its execution.</summary>
	private static void PublishState(InMemoryHub hub, WorkflowStoreCheckpoint checkpoint, WorkflowSnapshot state, bool isHidden, DateTime now)
	{
		InMemoryExecution? execution = hub.FindExecution(checkpoint.InstanceId, checkpoint.ExecutionId);
		if (execution is null)
		{
			execution = new InMemoryExecution
			{
				InstanceId = checkpoint.InstanceId,
				ExecutionId = checkpoint.ExecutionId,
				CreatedAt = AsUtc(checkpoint.ExecutionCreatedAt),
				Name = state.Name,
				Version = state.Version ?? string.Empty,
				Status = state.Status,
				LastUpdatedAt = now,
				IsHidden = isHidden,
				ScheduledStartTime = AsUtc(state.ScheduledStartTime),
			};
			hub.TryAddExecution(execution);
		}

		// The first checkpoint of an execution knows its parent better than whoever created it. After that the parent
		// stays, and so does the input from the moment there is one.
		if (execution.Status == WorkflowStatus.Pending && state.Parent is not null)
		{
			execution.ParentInstanceId = state.Parent.Instance.InstanceId;
			execution.ParentExecutionId = state.Parent.Instance.ExecutionId;
			execution.ParentTaskScheduleId = state.Parent.TaskScheduleId;
		}
		else
		{
			execution.ParentInstanceId ??= state.Parent?.Instance.InstanceId;
			execution.ParentExecutionId ??= state.Parent?.Instance.ExecutionId;
			execution.ParentTaskScheduleId ??= state.Parent?.TaskScheduleId;
		}

		execution.Input ??= state.Input;
		execution.Status = state.Status;
		execution.Output = state.Output;
		execution.CustomStatus = state.CustomStatus;
		execution.FailureDetails = CopyFailure(state.FailureDetails);
		execution.Tags = CopyTags(state.Tags);
		execution.CompletedTime = AsUtc(state.CompletedTime);
		execution.Size = state.Size;
		execution.CompressedSize = state.CompressedSize;
		execution.Generation = state.Generation;
		execution.PendingEvents = state.PendingEvents is null ? null : [.. state.PendingEvents];
		execution.LastUpdatedAt = now;
	}

	/// <summary>Queues the steps a turn scheduled, all of them for the checkpoint's own execution.</summary>
	private static void QueueSteps(InMemoryHub hub, WorkflowStoreCheckpoint checkpoint, DateTime now)
	{
		foreach (WorkflowOutboundMessage message in checkpoint.StepMessages)
		{
			DateTime availableAt = AsUtc(message.AvailableAt) ?? now;
			Guid id = Guid.NewGuid();
			hub.StepMessages.Add(id, new InMemoryStepMessage
			{
				Id = id,
				Sequence = hub.NextSequence(),
				InstanceId = checkpoint.InstanceId,
				ExecutionId = checkpoint.ExecutionId,
				Payload = message.Payload,
				LimitName = message.Limit?.Name,
				LimitKey = message.Limit?.Key,
				Priority = message.Priority,
				FairnessKey = message.FairnessKey ?? string.Empty,
				QueuedAt = now,
				AvailableAt = availableAt,
				VisibleAt = InMemoryStepMessage.WAITING,
			});
		}
	}

	/// <summary>Releases the lease and decides from the rest of the inbox when the instance can be claimed again.</summary>
	private static void Settle(InMemoryHub hub, InMemoryInstance instance, WorkflowStoreCheckpoint checkpoint, WorkflowStatus previousStatus)
	{
		WorkflowStatus status = checkpoint.State?.Status ?? previousStatus;
		IReadOnlyList<InMemoryMessage> inbox = hub.Inboxes.TryGetValue(instance.InstanceId, out List<InMemoryMessage>? queued) ? queued : [];

		DateTime? nextPending = inbox.Min(message => (DateTime?)message.AvailableAt);
		DateTime? nextRevival = inbox
			.Where(message => (message.RevivesTerminalInstance && status == WorkflowStatus.Failed) || (message.RevivesForRerun && CanRerun(status)))
			.Min(message => (DateTime?)message.AvailableAt);

		// A checkpoint that publishes no state leaves the instance on the execution it was on.
		if (checkpoint.State is not null)
		{
			instance.CurrentExecutionId = checkpoint.ExecutionId;
			instance.CurrentExecutionCreatedAt = AsUtc(checkpoint.ExecutionCreatedAt);
		}

		instance.Status = status;
		instance.PendingAt = nextPending;

		// A finished instance is claimable only for a revival, and only one that was finished before this turn.
		instance.VisibleAt = !IsTerminal(status) ? nextPending
			: IsTerminal(previousStatus) ? nextRevival
			: null;

		instance.LockToken = null;
		instance.LockedUntil = null;
		instance.DequeueCount = 0;
	}
}
