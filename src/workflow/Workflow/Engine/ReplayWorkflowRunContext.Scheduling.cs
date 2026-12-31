// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

internal sealed partial class ReplayWorkflowRunContext
{
	/// <inheritdoc/>
	public override Task<TResult> ScheduleStep<TResult>(string name, string? version, params object?[] parameters)
		=> ScheduleStep<TResult>(name, version, _defaultStepScheduleOptions, parameters);

	/// <inheritdoc/>
	public override async Task<TResult> ScheduleStep<TResult>(string name, string? version, StepScheduleOptions options, params object?[] parameters)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(options);

		if (WorkflowGlobalSteps.IsReserved(name))
		{
			return await ScheduleGlobalStep<TResult>(name, options, parameters).ConfigureAwait(true);
		}

		// Checked before a task id is taken, so that every replay of a refused call throws the same exception.
		if (options.FairnessKey is { } fairnessKey)
		{
			WorkflowLimitConstants.ValidateFairnessKey(fairnessKey, nameof(options));
		}

		options.Limit?.Validate();
		if (!Enum.IsDefined(options.Priority))
		{
			throw new ArgumentOutOfRangeException(nameof(options), options.Priority, "The priority is not one of the levels.");
		}

		if (!TryTakeTaskId($"step '{name}'", out int taskId))
		{
			return await Never<TResult>().ConfigureAwait(true);
		}

		string? serializedInput = _payloadSerializer.Serialize(parameters);
		RetryScope? retry = Retry.Value;
		_pendingActions[taskId] = new ScheduleStepAction { Id = taskId, Name = name, Version = version, Input = serializedInput, AttemptTimeout = options.AttemptTimeout, Attempt = retry?.Attempt, Limit = options.Limit, Priority = options.Priority, FairnessKey = options.FairnessKey };
		if (retry is not null)
		{
			_retriedSteps[taskId] = retry;
		}

		TaskCompletionSource<string?> tcs = new();
		_openTasks[taskId] = new OpenTask(name, version, tcs);

		if (options.AbandonToken is { CanBeCanceled: true } abandonToken)
		{
			abandonToken.Register(() =>
			{
				if (tcs.TrySetCanceled(abandonToken))
				{
					// Only the local wait ends here; see StepScheduleOptions.AbandonToken's own remarks for why
					// the pending action is never withdrawn the way a same-turn timer cancellation withdraws its own.
					_openTasks.Remove(taskId);
				}
			});
		}

		string? result = await tcs.Task.ConfigureAwait(true);
		return DeserializeResult<TResult>(result);
	}

	/// <inheritdoc/>
	public override Task<TResult> CreateSubWorkflow<TResult>(string name, string? version, string? instanceId, object? input)
		=> CreateSubWorkflow<TResult>(name, version, instanceId, input, new SubWorkflowOptions());

	/// <inheritdoc/>
	public override async Task<TResult> CreateSubWorkflow<TResult>(string name, string? version, string? instanceId, object? input, SubWorkflowOptions options)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(options);

		// The id a caller chose is checked before a task id is taken, as the other guards are, so a refused call leaves
		// no trace and every replay of it throws the same exception.
		if (!string.IsNullOrWhiteSpace(instanceId))
		{
			InstanceIdRule.ThrowIfInvalid(instanceId, nameof(instanceId));
		}

		if (!TryTakeTaskId($"sub-workflow '{name}'", out int taskId))
		{
			return await Never<TResult>().ConfigureAwait(true);
		}

		string actualInstanceId = ResolveSubWorkflowInstanceId(instanceId, taskId);
		InstanceIdRule.ThrowIfInvalid(actualInstanceId, nameof(instanceId));
		string? serializedInput = _payloadSerializer.Serialize(input);
		_pendingActions[taskId] = new CreateSubWorkflowAction
		{
			Id = taskId,
			Name = name,
			Version = version,
			InstanceId = actualInstanceId,
			Input = serializedInput,
			IsHidden = options.IsHidden,
		};

		TaskCompletionSource<string?> tcs = new();
		_openTasks[taskId] = new OpenTask(name, version, tcs);

		string? result = await tcs.Task.ConfigureAwait(true);
		return DeserializeResult<TResult>(result);
	}

	/// <inheritdoc/>
	public override Task<T> CreateTimer<T>(DateTime fireAt, T state, CancellationToken cancellationToken = default)
		=> CreateTimerCore(fireAt, state, eventName: null, cancellationToken);

	/// <inheritdoc/>
	/// <remarks>
	/// See the base member's remarks for the overall design. A buffered event is consumed synchronously, with no
	/// action and no timer. Otherwise a waiter is registered and, for a finite <paramref name="timeout"/>, raced
	/// against an internal timer created via <see cref="CreateTimerCore{T}"/>.
	/// <para>
	/// <strong>Deliberately not a <see cref="Task.WhenAny(Task[])"/> race.</strong> Both sides instead resolve the
	/// SAME <see cref="EventWaiter.Tcs"/> directly: <see cref="ObserveTimerAsync"/> faults it if the timer wins,
	/// <see cref="DispatchToReceivers"/> resolves it (and cancels the timer) if the event wins. This is what
	/// preserves the single-threaded replay's synchronous-resumption guarantee: a plain <c>await</c> on one
	/// <see cref="TaskCompletionSource{TResult}"/>'s own task resumes inline on whichever call sets its result, the
	/// same as every other awaited task in this class, but <see cref="Task.WhenAny(Task[])"/>'s own internal
	/// combinator does not carry that guarantee through to its continuation.
	/// </para>
	/// </remarks>
	public override Task<T> ReceiveEvent<T>(string name, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		if (timeout is { } value && value < TimeSpan.Zero)
		{
			throw new ArgumentOutOfRangeException(nameof(timeout), value, "timeout must not be negative.");
		}

		if (TryDequeueBufferedEvent(name, out EventRaisedRecord? buffered))
		{
			return Task.FromResult(DeserializeResult<T>(buffered.Input));
		}

		return timeout == TimeSpan.Zero
			? Task.FromException<T>(new EventReceiveTimeoutException(name))
			: ReceiveEventAwaited<T>(name, timeout, cancellationToken);
	}

	[SuppressMessage("Reliability", "CA2025", Justification = "ObserveTimerAsync deliberately runs unawaited (see its own call site remarks) and disposes its own CancellationTokenSource once its task completes; nothing here uses timerCancel afterward.")]
	private async Task<T> ReceiveEventAwaited<T>(string name, TimeSpan? timeout, CancellationToken cancellationToken)
	{
		EventWaiter waiter = new();
		RegisterWaiter(name, waiter);

		using CancellationTokenRegistration registration = cancellationToken.CanBeCanceled
			? cancellationToken.Register(() =>
			{
				if (waiter.Tcs.TrySetCanceled(cancellationToken))
				{
					waiter.IsAbandoned = true;
					waiter.TimerCancel?.Cancel();
				}
			})
			: default;

		if (timeout is { } finiteTimeout)
		{
			CancellationTokenSource timerCancel = new();
			waiter.TimerCancel = timerCancel;

			// Not awaited here: it resolves waiter.Tcs itself if the timer wins. See the class remarks above.
			_ = ObserveTimerAsync(waiter, name, _currentUtcDateTime + finiteTimeout, timerCancel);
		}

		EventRaisedRecord received = await waiter.Tcs.Task.ConfigureAwait(true);
		return DeserializeResult<T>(received.Input);
	}

	/// <summary>Faults <paramref name="waiter"/>'s completion source with <see cref="EventReceiveTimeoutException"/> if its internal timer fires before the event does; a no-op if the event wins and cancels <paramref name="timerCancel"/> first.</summary>
	private async Task ObserveTimerAsync(EventWaiter waiter, string name, DateTime fireAt, CancellationTokenSource timerCancel)
	{
		try
		{
			await CreateTimerCore(fireAt, true, name, timerCancel.Token).ConfigureAwait(true);
		}
		catch (OperationCanceledException)
		{
			return;
		}
		finally
		{
			timerCancel.Dispose();
		}

		waiter.IsAbandoned = true;
		waiter.Tcs.TrySetException(new EventReceiveTimeoutException(name));
	}

	/// <summary>Abandons every outstanding <see cref="ReceiveEvent{T}"/> waiter, canceling any internal timeout timer it created.</summary>
	/// <remarks>
	/// Called by <see cref="WorkflowReplayExecutor.Execute"/> once this execution's body has finished: nothing it
	/// does from here on could possibly still be awaiting one of these, so any still-outstanding waiter (the
	/// losing side of an author-level <see cref="Task.WhenAny(Task[])"/>, most commonly) is safe to clear.
	/// Without this, a losing receive's still-open timeout timer would keep <see cref="HasOpenTasks"/> true and
	/// block this execution from ever checkpointing as complete.
	/// </remarks>
	internal void AbandonOutstandingReceives()
	{
		foreach (Queue<EventWaiter> queue in _eventWaiters.Values)
		{
			foreach (EventWaiter waiter in queue)
			{
				// Already resolved (timed out, canceled, or abandoned by an earlier pass); its TimerCancel, if it
				// had one, is already disposed by ObserveTimerAsync's own finally, so calling Cancel() again here
				// would throw ObjectDisposedException instead of being the harmless no-op a plain re-abandon should be.
				if (waiter.IsAbandoned)
				{
					continue;
				}

				waiter.IsAbandoned = true;
				waiter.TimerCancel?.Cancel();
			}
		}
	}

	/// <summary>The shared implementation behind <see cref="CreateTimer{T}"/> and <see cref="ReceiveEvent{T}"/>'s internal timeout timer.</summary>
	/// <param name="fireAt">The UTC instant the timer should fire.</param>
	/// <param name="state">The value to return once the timer fires.</param>
	/// <param name="eventName">The receive event name this timer is racing, carried onto <see cref="CreateTimerAction.EventName"/> for replay's own determinism check, or <see langword="null"/> for a plain <see cref="CreateTimer{T}"/> call.</param>
	/// <param name="cancellationToken">A token that, when canceled, cancels the pending timer.</param>
	private async Task<T> CreateTimerCore<T>(DateTime fireAt, T state, string? eventName, CancellationToken cancellationToken)
	{
		if (!TryTakeTaskId("a timer", out int taskId))
		{
			await Never<string?>().ConfigureAwait(true);
		}

		RetryScope? current = Retry.Value;
		RetryScope? delaying = current is not null && current.IsDelaying ? current : null;
		_pendingActions[taskId] = new CreateTimerAction { Id = taskId, FireAt = fireAt, EventName = eventName, RetryAttempt = delaying?.Attempt };
		if (delaying is not null)
		{
			_retryDelays[taskId] = delaying;
		}

		TaskCompletionSource<string?> tcs = new();
		_openTasks[taskId] = new OpenTask(Name: null, Version: null, tcs);

		if (cancellationToken != CancellationToken.None)
		{
			cancellationToken.Register(() =>
			{
				if (tcs.TrySetCanceled(cancellationToken))
				{
					_openTasks.Remove(taskId);

					// Withdraw the action before it can ever be translated into a real durable timer or history
					// row: a caller that never observed this timer (a losing WhenAny branch, say) should cost
					// the store nothing. Only possible while the action is still pending: once an earlier turn's
					// HandleTimerCreatedEvent has already confirmed and removed it, the timer is checkpointed and
					// immutable, and a later-turn cancellation here is a no-op by design.
					if (_pendingActions.TryGetValue(taskId, out WorkflowAction? pendingAction) && pendingAction is CreateTimerAction)
					{
						_pendingActions.Remove(taskId);
						_cancelledUnrecordedTimerIds.Add(taskId);
					}
				}
			});
		}

		await tcs.Task.ConfigureAwait(true);
		return state;
	}
}
