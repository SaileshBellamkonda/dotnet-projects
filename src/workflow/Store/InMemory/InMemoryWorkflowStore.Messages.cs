// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <content>Creating instances and delivering messages.</content>
internal sealed partial class InMemoryWorkflowStore
{
	/// <inheritdoc />
	public bool CanReviveForRerun => true;

	/// <inheritdoc />
	public async Task CreateWorkflowAsync(CreateWorkflowRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		await ExecuteAsync((hub, now) =>
		{
			CreateWorkflow(hub, request, now);
			// A replacement removed the steps of the instance.
			AdmitWaiting(hub, now);
			SignalWork([request.InstanceId]);
			Publish(WorkflowChangeKind.Created, request.InstanceId, request.ExecutionId);
			return true;
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task SendMessagesAsync(IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(messages);

		await ExecuteAsync((hub, now) =>
		{
			CheckTargets(messages);
			HashSet<string> bootstrapTargets = [.. messages.Where(message => message.TargetInstanceBootstrap is not null).Select(message => message.TargetInstanceId)];
			List<WorkflowChange> created = CreateBootstrappedInstances(hub, messages, now);

			List<Delivery> deliveries = new(messages.Count);
			foreach (WorkflowOutboundMessage message in messages)
			{
				// A signal to an entity that does not exist, from a sender that did not ask for it to be created, would
				// wait in an inbox nothing reads. It is dropped.
				if (!InMemoryInstance.IsEntityId(message.TargetInstanceId)
					|| hub.Instances.ContainsKey(message.TargetInstanceId)
					|| bootstrapTargets.Contains(message.TargetInstanceId))
				{
					deliveries.Add(Queue(hub, message, now));
				}
			}

			Wake(hub, deliveries);
			SignalWork(messages.Select(message => message.TargetInstanceId));
			foreach (WorkflowChange change in created)
			{
				Publish(change);
			}

			return true;
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Refuses messages that name no instance. Called before the first write, so that such a write applies nothing.</summary>
	/// <exception cref="WorkflowStoreException">A message has no target.</exception>
	private static void CheckTargets(IEnumerable<WorkflowOutboundMessage> messages)
	{
		if (messages.Any(message => message.TargetInstanceId is null))
		{
			throw new WorkflowStoreException("A message has no target instance id.");
		}
	}

	/// <summary>Creates an instance, or replaces a finished one the request allows to be replaced, and queues its start message.</summary>
	private static void CreateWorkflow(InMemoryHub hub, CreateWorkflowRequest request, DateTime now)
	{
		if (request.DedupeStatuses.Any(status => !IsTerminal(status)))
		{
			throw new InvalidDedupeStatusException("Only terminal statuses can be named as statuses that allow an instance to be replaced.");
		}

		string instanceId = request.InstanceId;
		DateTime executionCreatedAt = AsUtc(request.ExecutionCreatedAt);
		DateTime? scheduledStart = AsUtc(request.ScheduledStartTime);
		DateTime startAt = scheduledStart > now ? scheduledStart.Value : now;

		if (hub.Instances.TryGetValue(instanceId, out InMemoryInstance? instance))
		{
			if (!request.DedupeStatuses.Contains(instance.Status))
			{
				throw new WorkflowInstanceAlreadyExistsException($"Workflow instance {instanceId} already exists with status {instance.Status}.");
			}

			RemoveWorkOf(hub, [instanceId]);
			instance.CurrentExecutionId = request.ExecutionId;
			instance.CurrentExecutionCreatedAt = executionCreatedAt;
			instance.Status = WorkflowStatus.Pending;
			instance.LockToken = null;
			instance.LockedUntil = null;
			instance.DequeueCount = 0;
		}
		else
		{
			instance = new InMemoryInstance(instanceId)
			{
				CurrentExecutionId = request.ExecutionId,
				CurrentExecutionCreatedAt = executionCreatedAt,
			};
			hub.Instances.Add(instanceId, instance);

			// What was sent to the id while no instance had it, and is due by the start, would be delivered before it.
			hub.RemoveMessages(instanceId, message => message.AvailableAt <= startAt);
		}

		instance.IsHidden = request.IsHidden;
		instance.FairnessKey = request.FairnessKey;
		instance.PendingAt = startAt;
		instance.VisibleAt = startAt;

		hub.TryAddExecution(new InMemoryExecution
		{
			InstanceId = instanceId,
			ExecutionId = request.ExecutionId,
			CreatedAt = executionCreatedAt,
			Name = request.Name,
			Version = request.Version,
			Status = WorkflowStatus.Pending,
			LastUpdatedAt = now,
			IsHidden = request.IsHidden,
			Tags = CopyTags(request.Tags),
			ScheduledStartTime = scheduledStart,
		});
		hub.Enqueue(instanceId, request.StartMessagePayload, startAt, now);
	}

	/// <summary>Removes the history, messages, steps, logs and approvals of instances that are replaced or purged. Their executions stay.</summary>
	private static void RemoveWorkOf(InMemoryHub hub, HashSet<string> instanceIds)
	{
		foreach ((string InstanceId, string ExecutionId) key in hub.History.Keys.Where(key => instanceIds.Contains(key.InstanceId)).ToArray())
		{
			hub.History.Remove(key);
		}

		foreach (string instanceId in instanceIds)
		{
			hub.Inboxes.Remove(instanceId);
		}

		foreach (Guid id in hub.StepMessages.Values.Where(step => instanceIds.Contains(step.InstanceId)).Select(step => step.Id).ToArray())
		{
			hub.StepMessages.Remove(id);
		}

		foreach ((string InstanceId, string ExecutionId) key in hub.Logs.Keys.Where(key => instanceIds.Contains(key.InstanceId)).ToArray())
		{
			hub.Logs.Remove(key);
		}

		RemoveApprovalsOf(hub, instanceIds);
	}

	/// <summary>
	/// Creates the instances that messages ask to have created and that do not exist. The first message that asks for an
	/// id decides what it is created with.
	/// </summary>
	/// <returns>The signal of each creation, for the change feed.</returns>
	private static List<WorkflowChange> CreateBootstrappedInstances(InMemoryHub hub, IReadOnlyList<WorkflowOutboundMessage> messages, DateTime now)
	{
		HashSet<string> created = new(StringComparer.Ordinal);
		List<WorkflowChange> changes = [];
		foreach (WorkflowOutboundMessage message in messages)
		{
			if (message.TargetInstanceBootstrap is not { } bootstrap || hub.Instances.ContainsKey(message.TargetInstanceId))
			{
				continue;
			}

			DateTime executionCreatedAt = AsUtc(bootstrap.ExecutionCreatedAt);
			hub.Instances.Add(message.TargetInstanceId, new InMemoryInstance(message.TargetInstanceId)
			{
				CurrentExecutionId = bootstrap.ExecutionId,
				CurrentExecutionCreatedAt = executionCreatedAt,
				IsHidden = bootstrap.IsHidden,
				FairnessKey = bootstrap.FairnessKey,
			});
			hub.TryAddExecution(new InMemoryExecution
			{
				InstanceId = message.TargetInstanceId,
				ExecutionId = bootstrap.ExecutionId,
				CreatedAt = executionCreatedAt,
				Name = bootstrap.Name,
				Version = bootstrap.Version,
				Status = WorkflowStatus.Pending,
				LastUpdatedAt = now,
				IsHidden = bootstrap.IsHidden,
				ParentInstanceId = bootstrap.Parent?.Instance.InstanceId,
				ParentExecutionId = bootstrap.Parent?.Instance.ExecutionId,
				ParentTaskScheduleId = bootstrap.Parent?.TaskScheduleId,
			});
			created.Add(message.TargetInstanceId);
			changes.Add(new WorkflowChange { InstanceId = message.TargetInstanceId, ExecutionId = bootstrap.ExecutionId, Kind = WorkflowChangeKind.Created });
		}

		// A new instance opens with its start message, so what was sent to its id before and is due by then is removed.
		// An entity has no start message and loses nothing.
		foreach (string instanceId in created.Where(id => !InMemoryInstance.IsEntityId(id)))
		{
			DateTime startAt = messages
				.Where(message => message.TargetInstanceBootstrap is not null && message.TargetInstanceId == instanceId)
				.Min(message => AsUtc(message.AvailableAt) is { } availableAt && availableAt > now ? availableAt : now);
			hub.RemoveMessages(instanceId, message => message.AvailableAt <= startAt);
		}

		return changes;
	}

	/// <summary>
	/// Queues a message one instance sends to another. It is due no earlier than the scheduled start of its target, so
	/// that a deferred instance gets its start message first.
	/// </summary>
	private static Delivery Queue(InMemoryHub hub, WorkflowOutboundMessage message, DateTime now)
	{
		DateTime availableAt = AsUtc(message.AvailableAt) ?? now;
		DateTime? scheduledStart = ScheduledStartOf(hub, message.TargetInstanceId);
		hub.Enqueue(
			message.TargetInstanceId,
			message.Payload,
			scheduledStart > availableAt ? scheduledStart.Value : availableAt,
			now,
			message.RevivesTerminalInstance,
			message.RevivesForRerun);

		return new Delivery(message.TargetInstanceId, availableAt, message.RevivesTerminalInstance, message.RevivesForRerun);
	}

	/// <summary>Gets the time the current execution of an instance was deferred to, or <see langword="null"/>.</summary>
	private static DateTime? ScheduledStartOf(InMemoryHub hub, string instanceId)
		=> hub.Instances.TryGetValue(instanceId, out InMemoryInstance? instance)
			? hub.FindExecution(instanceId, instance.CurrentExecutionId)?.ScheduledStartTime
			: null;

	/// <summary>Makes the targets of queued messages claimable when those messages are due.</summary>
	/// <remarks>
	/// A leased instance stays hidden until its lease ends, and the operation that ends it looks at what is pending
	/// then. A finished instance becomes claimable only for a message that revives it.
	/// </remarks>
	/// <param name="hub">The data of the hub.</param>
	/// <param name="deliveries">The queued messages.</param>
	/// <param name="holdsForScheduledStart">Whether a deferred target stays hidden until its scheduled start.</param>
	private static void Wake(InMemoryHub hub, IEnumerable<Delivery> deliveries, bool holdsForScheduledStart = true)
	{
		foreach (IGrouping<string, Delivery> target in deliveries.GroupBy(delivery => delivery.TargetInstanceId, StringComparer.Ordinal))
		{
			if (!hub.Instances.TryGetValue(target.Key, out InMemoryInstance? instance))
			{
				continue;
			}

			DateTime earliest = target.Min(delivery => delivery.AvailableAt);
			instance.PendingAt = instance.PendingAt < earliest ? instance.PendingAt : earliest;

			if (instance.LockToken is not null)
			{
				instance.VisibleAt = instance.LockedUntil;
			}
			else if (IsTerminal(instance.Status))
			{
				DateTime? revival = target
					.Where(delivery => (delivery.RevivesTerminalInstance && instance.Status == WorkflowStatus.Failed)
						|| (delivery.RevivesForRerun && CanRerun(instance.Status)))
					.Min(delivery => (DateTime?)delivery.AvailableAt);
				if (revival is not null && !(instance.VisibleAt < revival))
				{
					instance.VisibleAt = revival;
				}
			}
			else
			{
				DateTime visibleAt = instance.VisibleAt < earliest ? instance.VisibleAt.Value : earliest;
				DateTime? scheduledStart = holdsForScheduledStart ? ScheduledStartOf(hub, target.Key) : null;
				instance.VisibleAt = scheduledStart > visibleAt ? scheduledStart : visibleAt;
			}
		}
	}

	/// <summary>One queued message, as far as the visibility of its target depends on it.</summary>
	private readonly record struct Delivery(string TargetInstanceId, DateTime AvailableAt, bool RevivesTerminalInstance, bool RevivesForRerun);
}
