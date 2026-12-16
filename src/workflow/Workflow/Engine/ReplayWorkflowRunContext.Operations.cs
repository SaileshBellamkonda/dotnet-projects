// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

internal sealed partial class ReplayWorkflowRunContext
{
	/// <inheritdoc/>
	/// <remarks>
	/// Parked like a timer, and counted by <see cref="HasOpenTasks"/> like one, so it holds completion the same way.
	/// Unlike a timer, cancelling it after it has been recorded is not a no-op: the store has it open, so
	/// <see cref="CancelApproval"/> records the withdrawal. The expiry is not computed here — the dispatcher takes it
	/// from the turn that first records the request, which is not the turn replay is passing through when a request set
	/// aside by a suspension is finally emitted.
	/// </remarks>
	public override async Task<ApprovalResult> RequestApproval(string groupName, string description, TimeSpan timeout, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(groupName);
		ArgumentException.ThrowIfNullOrWhiteSpace(description);
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);

		if (!TryTakeTaskId($"an approval from group '{groupName}'", out int taskId))
		{
			return await Never<ApprovalResult>().ConfigureAwait(true);
		}

		_pendingActions[taskId] = new RequestApprovalAction { Id = taskId, GroupName = groupName, Description = description, Timeout = timeout };

		OpenApproval approval = new();
		_openApprovals[taskId] = approval;

		using CancellationTokenRegistration registration = cancellationToken.CanBeCanceled
			? cancellationToken.Register(() => CancelApproval(taskId, cancellationToken))
			: default;

		ApprovalResolvedRecord resolved = await approval.Decision.Task.ConfigureAwait(true);
		return new ApprovalResult(resolved.Decision, resolved.Reason);
	}

	/// <inheritdoc/>
	public override async Task<TResult> CallEntity<TResult>(string instanceId, string operationName, object? input)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		InstanceIdRule.ThrowIfInvalid(instanceId, nameof(instanceId));
		ArgumentException.ThrowIfNullOrWhiteSpace(operationName);

		string? result = await ScheduleEntityCall(instanceId, operationName, () => _payloadSerializer.Serialize(input)).ConfigureAwait(true);
		return DeserializeResult<TResult>(result);
	}

	/// <inheritdoc/>
	internal override Task<string?> CallEntitySerialized(string instanceId, string operationName, string? input)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		InstanceIdRule.ThrowIfInvalid(instanceId, nameof(instanceId));
		ArgumentException.ThrowIfNullOrWhiteSpace(operationName);

		return ScheduleEntityCall(instanceId, operationName, () => input);
	}

	/// <summary>Records an entity call as the next task and parks on its reply.</summary>
	/// <remarks>The input is read after the task id is taken, so a serializer that throws still uses up the id, which replay relies on.</remarks>
	private Task<string?> ScheduleEntityCall(string instanceId, string operationName, Func<string?> readInput)
	{
		if (!TryTakeTaskId($"a call of '{operationName}' on entity '{instanceId}'", out int taskId))
		{
			return Never<string?>();
		}

		_pendingActions[taskId] = new CallEntityAction
		{
			Id = taskId,
			InstanceId = instanceId,
			OperationName = operationName,
			Input = readInput(),
		};

		// Parked exactly as a step is. The entity id and operation ride in OpenTask's Name/Version slots purely
		// so the failure exception can name them without a second dictionary.
		TaskCompletionSource<string?> tcs = new();
		_openTasks[taskId] = new OpenTask(instanceId, operationName, tcs);

		return tcs.Task;
	}

	/// <inheritdoc/>
	public override async Task<IAsyncDisposable> LockEntities(IReadOnlyList<string> instanceIds)
	{
		ArgumentNullException.ThrowIfNull(instanceIds);

		// Sorted and de-duplicated HERE, once, and forwarded in that order from entity to entity. Every caller
		// therefore acquires an overlapping set in the same order, which is the whole deadlock-freedom argument;
		// leaving the caller's order intact would let two workflows each hold what the other needs next.
		List<string> sorted = [.. instanceIds.Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal)];
		if (sorted.Count == 0)
		{
			throw new ArgumentException("At least one entity must be locked.", nameof(instanceIds));
		}

		foreach (string instanceId in sorted)
		{
			InstanceIdRule.ThrowIfInvalid(instanceId, nameof(instanceIds));

			// The blank NAME is checked separately, because EntityInstanceId deliberately admits "@@key" as
			// well-formed. Nothing can ever be registered under an empty name, so a lock on one would be parked
			// by the dispatcher and the caller would wait for a grant that cannot come.
			if (!EntityInstanceId.TryParse(instanceId, out string? entityName, out _) || string.IsNullOrWhiteSpace(entityName))
			{
				throw new ArgumentException($"'{instanceId}' is not an entity instance id; expected '@name@key'.", nameof(instanceIds));
			}
		}

		if (!TryTakeTaskId("an entity lock", out int taskId))
		{
			return await Never<IAsyncDisposable>().ConfigureAwait(true);
		}

		_pendingActions[taskId] = new LockEntitiesAction { Id = taskId, InstanceIds = sorted };

		TaskCompletionSource<string?> tcs = new();
		_openTasks[taskId] = new OpenTask(string.Join(',', sorted), null, tcs);

		await tcs.Task.ConfigureAwait(true);
		return new EntityLockScope(this, sorted);
	}

	/// <inheritdoc/>
	public override void SendEvent(string instanceId, string eventName, object? eventData, DateTime? deliverAt = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		InstanceIdRule.ThrowIfInvalid(instanceId, nameof(instanceId));
		ArgumentException.ThrowIfNullOrWhiteSpace(eventName);

		if (!TryTakeTaskId($"event '{eventName}'", out int taskId))
		{
			return;
		}

		string? serializedEventData = _payloadSerializer.Serialize(eventData);
		_pendingActions[taskId] = new SendEventAction { Id = taskId, InstanceId = instanceId, EventName = eventName, EventData = serializedEventData, DeliverAt = deliverAt };
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Returns synchronously and records at most one <see cref="RecordVersionAction"/> per key: a key already in
	/// <see cref="_pinnedVersions"/> — either from <see cref="WorkflowReplayExecutor"/>'s pre-scan of persisted
	/// history and carried-over records, or from an earlier call this same turn — returns its pinned value
	/// immediately, ignoring <paramref name="currentVersion"/> entirely. Only a genuine first evaluation pins one,
	/// fire-and-forget like <see cref="SendEvent"/> — no <see cref="OpenTask"/>, since there is nothing to await.
	/// <para>
	/// That first evaluation takes a task id, so the first call for the key in a later replay takes one too, although
	/// it records nothing; otherwise everything scheduled after the call would be one id lower than history has it.
	/// A repeat call takes none.
	/// </para>
	/// </remarks>
	public override string GetVersion(string versionKey, string currentVersion)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(versionKey);
		ArgumentException.ThrowIfNullOrWhiteSpace(currentVersion);

		if (_pinnedVersions.TryGetValue(versionKey, out string? pinned))
		{
			if (_versionKeysOwedTaskId.Remove(versionKey))
			{
				_ = TryTakeTaskId($"version '{versionKey}'", out _);
			}

			return pinned;
		}

		_pinnedVersions[versionKey] = currentVersion;
		if (TryTakeTaskId($"version '{versionKey}'", out int taskId))
		{
			_pendingActions[taskId] = new RecordVersionAction { Id = taskId, VersionKey = versionKey, Value = currentVersion };
		}

		return currentVersion;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Fire-and-forget like <see cref="SendEvent"/> — no <see cref="OpenTask"/>, since there is nothing to await; the
	/// deadline fires independently of whatever the body is doing, or blocked on, when it does. Calling this a
	/// second time simply overwrites <see cref="_deadlineTimerId"/>: the superseded timer, if it still fires later,
	/// is checkpointed into history like any other timer but finds no match in <see cref="HandleTimerFiredEvent"/>
	/// and is a no-op.
	/// </remarks>
	public override void SetDeadline(DateTime deadline)
	{
		if (!TryTakeTaskId("the execution deadline", out int taskId))
		{
			return;
		}

		_pendingActions[taskId] = new CreateTimerAction { Id = taskId, FireAt = deadline, IsExecutionDeadline = true };
		_deadlineTimerId = taskId;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <paramref name="carryUnreceivedEvents"/> only drains what is currently buffered — an event that arrives
	/// after this call, in the same turn, follows the existing carryover path in
	/// <see cref="HandleEventRaisedEvent"/> regardless of this flag; a <see cref="ReceiveEvent{T}"/> call still
	/// waiting on a name is unaffected either way, since it holds no buffered event to drain.
	/// </remarks>
	public override void ContinueAsNew(object? input, string? newVersion = null, bool carryUnreceivedEvents = false, bool carryVersions = false)
	{
		string? serializedInput = _payloadSerializer.Serialize(input);
		CompleteWorkflowAction action = new()
		{
			Id = 0,
			Status = WorkflowStatus.ContinuedAsNew,
			Result = serializedInput,
			NewVersion = newVersion,
		};

		if (carryUnreceivedEvents)
		{
			foreach (Queue<EventRaisedRecord> buffer in _eventBuffers.Values)
			{
				while (buffer.TryDequeue(out EventRaisedRecord? eventRaised))
				{
					action.CarryoverEvents.Add(eventRaised);
				}
			}
		}

		if (carryVersions)
		{
			foreach ((string versionKey, string value) in _pinnedVersions)
			{
				action.CarryoverEvents.Add(new VersionRecordedRecord { EventId = -1, VersionKey = versionKey, Value = value });
			}
		}

		_pendingContinueAsNew = action;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Derived from the execution id plus a counter incremented on each call, so the Nth call of a given execution
	/// always yields the same GUID. The counter is what makes successive calls differ; the execution id is what
	/// keeps two executions — including two generations of the same instance — from colliding. A rewound execution, and
	/// one that runs another again from one of its tasks, derives from the original's id instead
	/// (<see cref="ExecutionStartedRecord.GuidSeed"/>), so that replaying the kept history yields the values it recorded.
	/// <para>
	/// Not thread-safe, and deliberately so: workflow code runs on a single-threaded scheduler, and a GUID whose
	/// value depended on thread interleaving would not be deterministic in the first place.
	/// </para>
	/// </remarks>
	public override Guid NewGuid() => NameBasedGuid.Create(_guidNamespace, $"{_guidSeed ?? Instance.ExecutionId}/{++_guidCount}");
}
