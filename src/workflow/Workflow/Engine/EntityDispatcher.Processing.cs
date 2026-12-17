// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

public sealed partial class EntityDispatcher
{
	/// <summary>Builds the custom status an entity publishes, from the tokens the store's queries match on.</summary>
	/// <param name="state">The entity's state after the batch, or <see langword="null"/> if it has none.</param>
	/// <param name="lockedBy">The instance holding the entity's critical section, or <see langword="null"/> if unlocked.</param>
	/// <param name="backlog">The number of operations still waiting, or zero if none are.</param>
	/// <returns>The serialized custom status.</returns>
	/// <remarks>
	/// Written by hand rather than through a serializer, deliberately: the field names are a contract with the store
	/// routines that read them, and a naming policy applied by a serializer would make every entity in the deployment
	/// invisible to every query at once. The holder's id is escaped, so any instance id leaves the status readable.
	/// Each field is emitted only when it is meaningful, which is what lets "empty entity" be the absence of all three.
	/// See <see cref="EntityStatusTokens"/>.
	/// </remarks>
	internal static string BuildCustomStatus(string? state, string? lockedBy, int backlog)
	{
		StringBuilder builder = new("{");

		if (state is not null)
		{
			builder.Append(EntityStatusTokens.EXISTS);
		}

		if (lockedBy is not null)
		{
			AppendSeparator(builder);
			builder.Append(EntityStatusTokens.LOCKED_BY).Append(JsonEncodedText.Encode(lockedBy, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).Value).Append('"');
		}

		if (backlog > 0)
		{
			AppendSeparator(builder);
			builder.Append(EntityStatusTokens.BACKLOG).Append(backlog.ToString(CultureInfo.InvariantCulture));
		}

		return builder.Append('}').ToString();

		static void AppendSeparator(StringBuilder builder)
		{
			if (builder.Length > 1)
			{
				builder.Append(',');
			}
		}
	}

	private WorkItemPump<WorkflowWorkItem> BuildPump() => new(_name, static workItem => workItem.InstanceId, _fetch, ProcessAsync)
	{
		MaxConcurrentWorkItems = MaxConcurrentWorkItems,
		DispatcherCount = DispatcherCount,
		ReleaseWorkItem = ReleaseWorkItem,
		AbandonWorkItem = AbandonWorkItem,
		GetFetchBackoffSeconds = GetFetchBackoffSeconds,
		GetProcessBackoffSeconds = GetProcessBackoffSeconds,
		MaxBackoff = MaxBackoff,
		FetchTimeout = FetchTimeout,
		GracefulStopTimeout = GracefulStopTimeout,
		TimeProvider = TimeProvider,
		Logger = Logger,
		Meter = Meter,
	};

	/// <summary>Renews, processes and checkpoints one claimed batch, cancelling it early on a lost lease or a pump abort.</summary>
	/// <param name="workItem">The claimed batch to process.</param>
	/// <param name="abortToken">Cancelled on a forced <see cref="StopAsync"/> or a graceful one that outran <see cref="GracefulStopTimeout"/> — see <see cref="WorkItemPump{T}"/>'s abort-aware constructor.</param>
	private async Task ProcessAsync(WorkflowWorkItem workItem, CancellationToken abortToken)
	{
		using IDisposable? dispatchScope = Logger.DispatchScope(workItem.InstanceId, workItem.ExecutionId);
		using IServiceScope? scope = ServiceScopeFactory?.CreateScope();
		using CancellationTokenSource renewCancellation = new();

		// Kept separate from abortToken, not merely linked into the combined token below, so the catch after
		// ProcessBatchAsync can tell the two apart: an abort must propagate as a plain OperationCanceledException
		// (the pump's own abort handling releases it, no backoff), while a lease loss must not — it is a failure
		// the pump should back off from immediately retrying only because ComputeBackoffSeconds special-cases
		// LeaseLostException, not because it looks like a cancellation. Shares that binding with WorkflowDispatcher
		// (WorkItemKind.Entity selects the same code path), so the same rethrow keeps this dispatcher's backoff
		// consistent with that one.
		using CancellationTokenSource leaseLostSource = new();
		using CancellationTokenSource combined = CancellationTokenSource.CreateLinkedTokenSource(abortToken, leaseLostSource.Token);

		LockRenewalLoop renewalLoop = new(_name, TimeProvider, Logger)
		{
			MinInterval = MinRenewalInterval,
			MaxInterval = MaxRenewalInterval,
			SafetyMargin = RenewalSafetyMargin,

			// Wired for the same reason the other two dispatchers wire it: without it the loop records its
			// renewals against a default instrument set rather than this dispatcher's meter, so entity lease
			// renewals silently stop appearing wherever the rest of the engine's telemetry lands.
			Metrics = Metrics,
		};

		Task? renewTask = renewalLoop.StartIfNeeded(
			() => workItem.LockedUntilUtc,
			workItem.InstanceId,
			RenewWorkItem is null ? null : ct => RenewWorkItem(workItem, ct),
			renewCancellation.Token,
			onLeaseLost: leaseLostSource.Cancel);

		try
		{
			await ProcessBatchAsync(workItem, scope?.ServiceProvider, combined.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException exception) when (leaseLostSource.IsCancellationRequested)
		{
			throw new LeaseLostException($"The lease for entity instance '{workItem.InstanceId}' was lost while its batch was being processed.", exception);
		}
		finally
		{
			if (renewTask is not null)
			{
				await renewCancellation.CancelAsync().ConfigureAwait(false);
				try
				{
					await renewTask.ConfigureAwait(false);
				}
				catch (Exception exception) when (!exception.IsFatal())
				{
					EngineLog.EntityRenewalStopFailed(Logger, _name, workItem.InstanceId, exception);
				}
			}
		}
	}

	private async Task ProcessBatchAsync(WorkflowWorkItem workItem, IServiceProvider? serviceProvider, CancellationToken cancellationToken)
	{
		long batchStartedAt = TimeProvider.GetTimestamp();

		// Parsed from the instance id, never from the replay state. An entity auto-started by a signal has an
		// INSTANCES row but no history at all, so its replay state has no ExecutionStarted event — and
		// WorkflowReplayState.Name throws rather than returning null in exactly that case. Stays outside the
		// pipeline entirely, before any Activity exists — analogous to StepDispatcher's own DequeueCount poison
		// gate living before DispatchAsync — since there is no entity name yet for middleware to key off.
		if (!EntityInstanceId.TryParse(workItem.InstanceId, out string? entityName, out string? entityKey)
			|| string.IsNullOrWhiteSpace(entityName))
		{
			EngineLog.EntityIdMalformed(Logger, _name, workItem.InstanceId);
			Metrics.RecordEntityBatch(EngineMetrics.UNRESOLVED_NAME, EngineMetrics.ENTITY_BATCH_PARKED, TimeProvider.GetElapsedTime(batchStartedAt));
			cancellationToken.ThrowIfCancellationRequested();
			await ParkAsync(workItem, entityName: null, $"'{workItem.InstanceId}' is not a valid entity instance id.").ConfigureAwait(false);
			return;
		}

		// Server: the worker side of signals raised elsewhere. Every signal that carried a context becomes a
		// LINK rather than a parent, because signalling is fire-and-forget — the sender did not wait for this
		// batch, so the two are causally related but not nested. Rooted explicitly so a batch never attaches to
		// whatever ambient activity the host happened to be in.
		using Activity? activity = EngineTracing.StartRooted(
			ActivitySource,
			EngineTracing.SpanName(EngineTracing.ENTITY_SPAN, entityName),
			ActivityKind.Server,
			default,
			CollectSignalLinks(workItem.NewMessages));

		activity?.SetTag(EngineMetrics.ENTITY_NAME_TAG, entityName);
		activity?.SetTag(EngineTracing.INSTANCE_ID_ATTRIBUTE, workItem.InstanceId);
		activity?.SetTag(EngineTracing.EXECUTION_ID_ATTRIBUTE, workItem.ExecutionId);

		DispatchContext context = new();
		context.SetProperty(workItem);

		// Named, not type-keyed: DispatchContext keys a plain SetProperty<string> call by typeof(string).FullName,
		// so entityName and entityKey would collide under the same key if both used it. See DispatchContext's own
		// remarks for the named-key overload this is the first consumer of.
		context.SetProperty(ENTITY_NAME_PROPERTY, entityName);
		context.SetProperty(ENTITY_KEY_PROPERTY, entityKey);
		if (serviceProvider is not null)
		{
			// The explicit type argument matters here too — see StepDispatcher.DispatchAsync's identical remark.
			context.SetProperty<IServiceProvider>(serviceProvider);
		}

		// Seeded from the batch's pre-fold state, before any middleware or the terminal stage below has run: a
		// middleware component that never calls its continuation leaves this exactly as it is, which is what
		// makes "commit with no operation applied" the correct default for a short-circuited batch, mirroring how
		// StepDispatcher.DispatchAsync defaults an unclaimed response to an empty StepCompletedRecord.
		EntityBatchOutcome outcome = new()
		{
			State = workItem.ReplayState.ExecutionStartedEvent?.Input,

			HeldLock = HeldLockOf(workItem),
		};

		await _pipeline.RunAsync(
			context,
			_ => RunBatchAsync(workItem, entityName, entityKey, serviceProvider, activity, outcome, cancellationToken)).ConfigureAwait(false);

		// A lease lost (or abort requested) during the pipeline run, after its own per-operation check already
		// passed, must still stop this checkpoint from racing whoever now owns it.
		cancellationToken.ThrowIfCancellationRequested();

		if (outcome.ParkReason is { } parkReason)
		{
			activity?.SetTag(EngineMetrics.OUTCOME_TAG, EngineMetrics.ENTITY_BATCH_PARKED);
			if (outcome.IsPoisoned)
			{
				Metrics.WorkItemPoisoned(_name);
			}

			Metrics.RecordEntityBatch(entityName, EngineMetrics.ENTITY_BATCH_PARKED, TimeProvider.GetElapsedTime(batchStartedAt));
			await ParkAsync(workItem, entityName, parkReason).ConfigureAwait(false);
			return;
		}

		activity?.SetTag(EngineMetrics.OUTCOME_TAG, EngineMetrics.ENTITY_BATCH_COMMITTED);
		Metrics.RecordEntityBatch(entityName, EngineMetrics.ENTITY_BATCH_COMMITTED, TimeProvider.GetElapsedTime(batchStartedAt));
		await CommitAsync(workItem, entityName, outcome.State, outcome.Messages, outcome.HeldLock).ConfigureAwait(false);
	}

	/// <summary>
	/// The pipeline's terminal stage: resolves the entity and its definition, then folds the batch's messages
	/// over its state. Everything up to but not including <see cref="ParkAsync"/>/<see cref="CommitAsync"/>,
	/// which the caller applies once after the whole pipeline — including every registered middleware — returns,
	/// mirroring <see cref="StepDispatcher.DispatchAsync"/>'s own terminal-stage split.
	/// </summary>
	private async Task RunBatchAsync(
		WorkflowWorkItem workItem,
		string entityName,
		string entityKey,
		IServiceProvider? serviceProvider,
		Activity? activity,
		EntityBatchOutcome outcome,
		CancellationToken cancellationToken)
	{
		if (!_catalog.TryGet(entityName, version: null, out InstanceFactory<EntityDefinition>? factory))
		{
			if (MaxDeliveryAttempts <= 0 || workItem.DequeueCount <= MaxDeliveryAttempts)
			{
				// Retried, NOT parked, while there is still budget left: a rolling deploy where this worker just
				// has not picked up the registration yet should resolve on its own well within MaxDeliveryAttempts.
				// Parks at DequeueCount > MaxDeliveryAttempts (attempt Max+1), matching StepDispatcher's and
				// WorkflowDispatcher's own crash-loop gates exactly, so the same configured value means the same
				// number of attempts across every dispatcher.
				// Thrown so the pump abandons it — safe now that abandon backs off by a growing delay instead of
				// resetting visibility to the oldest pending message, which is what the old park-on-first-sight
				// design existed solely to avoid (a typo'd name would otherwise sort first on every subsequent
				// claim and throttle the whole entity pool forever). Propagates through every registered
				// middleware and out of the pipeline run, exactly as an unrelated middleware exception does.
				EngineLog.EntityNotRegisteredRetrying(Logger, _name, entityName, workItem.InstanceId, workItem.DequeueCount, MaxDeliveryAttempts);
				throw new WorkAbortedException($"No entity named '{entityName}' is registered on the worker that claimed this batch.");
			}

			// Parked: MaxDeliveryAttempts worth of chances already passed without the entity ever becoming
			// registered, so this is very unlikely to still be a rolling-deploy race.
			EngineLog.EntityNotRegistered(Logger, _name, entityName, workItem.InstanceId, workItem.NewMessages.Count);
			outcome.IsPoisoned = true;
			outcome.ParkReason = $"No entity named '{entityName}' is registered on the worker that claimed this batch.";
			return;
		}

		EntityDefinition definition;
		try
		{
			definition = factory.Create(serviceProvider);
		}
		catch (Exception exception) when (!exception.IsFatal())
		{
			// A registration factory runs user code and resolves dependencies, so it can fail for reasons that
			// have nothing to do with this batch. Letting that escape would abandon the work item and re-create
			// the same starvation the unresolved-name branch above exists to avoid.
			EngineLog.EntityDefinitionFactoryFailed(Logger, _name, entityName, workItem.InstanceId, exception);
			activity?.AddException(exception);
			activity?.SetTag(EngineTracing.FAILURE_CATEGORY_ATTRIBUTE, FailureDetails.FromException(exception).Category.ToString());
			outcome.ParkReason = $"Entity '{entityName}' could not be constructed: {exception.Message}";
			return;
		}

		string? state = outcome.State;
		EntityLockRequestedRecord? heldLock = outcome.HeldLock;
		List<WorkflowMessage> effects = [];

		// Replies are kept apart from effects and never rolled back with them. An operation's effects are what
		// it CHOSE to cause and are discarded when it fails; a reply is what its caller is parked on, and is
		// owed whether the operation succeeded, failed, or was never recognized at all.
		List<WorkflowMessage> replies = [];

		foreach (WorkflowMessage message in workItem.NewMessages)
		{
			// Checked before every operation, including the first: a lease already lost (or an abort already
			// requested) must stop the fold here rather than run further operations whose eventual checkpoint
			// could race whoever now legitimately owns the claim.
			cancellationToken.ThrowIfCancellationRequested();

			switch (message.Event)
			{
				case EventRaisedRecord signal:
					// A signal carries no sender, so it cannot be attributed to the lock holder and always waits.
					// That is why a workflow inside a critical section must CALL the entities it locked.
					if (heldLock is not null)
					{
						Defer(replies, workItem, DeferredCopy(signal));
						break;
					}

					state = await ApplyAsync(
						definition, workItem, entityName, entityKey, signal.Name ?? string.Empty, signal.Input, call: null, state, effects, replies, activity).ConfigureAwait(false);
					break;

				case EntityCallScheduledRecord call:
					if (heldLock is not null && !string.Equals(heldLock.ReplyToInstanceId, call.ReplyToInstanceId, StringComparison.Ordinal))
					{
						Defer(replies, workItem, DeferredCopy(call));
						break;
					}

					state = await ApplyAsync(
						definition, workItem, entityName, entityKey, call.Name, call.Input, call, state, effects, replies, activity).ConfigureAwait(false);
					break;

				case EntityLockRequestedRecord request:
					heldLock = AcquireOrDefer(workItem, heldLock, request, replies);
					break;

				case EntityLockReleasedRecord release:
					heldLock = Release(heldLock, release.LockedBy);
					break;

				case EntityLockForceReleasedRecord forceRelease:
					heldLock = ForceRelease(workItem, heldLock, forceRelease);
					break;

				case ExecutionTerminatedRecord:
					// Terminating an entity deletes it, which is the same thing an operation setting its state to
					// null does — "has no state" and "does not exist" are one condition. Handled explicitly
					// because the alternative is the worst option available: consuming an operator's terminate,
					// reporting success, and changing nothing.
					//
					// The fold CONTINUES rather than stopping here. Messages are delivered in send order, so
					// anything after the terminate was sent after it, and a signal to a deleted entity creates it
					// again — exactly as a signal to one that never existed does. Stopping instead would consume
					// those messages (they are all in this claim's ConsumedMessageIds) without applying them,
					// which is silent operation loss rather than a decision anyone made.
					state = null;
					break;

				case ExecutionStartedRecord started:
					// Two different messages arrive as this type. The auto-start bootstrap's own genesis message
					// carries no input and needs nothing done — the instance row it asked for already exists. A
					// client that started the instance explicitly, however, carries the initial state in Input,
					// and dropping that would create the entity empty and say nothing about it.
					state = started.Input ?? state;
					break;

				default:
					EngineLog.EntityMessageUnsupported(Logger, _name, message.Event.EventType.ToString(), workItem.InstanceId);
					break;
			}
		}

		outcome.State = state;
		outcome.HeldLock = heldLock;
		outcome.Messages = [.. effects, .. replies];
	}

	/// <summary>
	/// The pipeline run's result, applied by <see cref="ProcessBatchAsync"/> once every middleware component (and
	/// the terminal stage, <see cref="RunBatchAsync"/>) has run.
	/// </summary>
	/// <remarks>
	/// Seeded with the batch's pre-fold state before the pipeline ever runs, so a middleware component that never
	/// calls its continuation leaves it unchanged — <see cref="ParkReason"/> stays <see langword="null"/>, and the
	/// batch commits exactly as it started, with no operation applied. See <see cref="EntityDispatcher.Use"/>.
	/// </remarks>
	private sealed class EntityBatchOutcome
	{
		/// <summary>Gets or sets the entity's state to commit, or <see langword="null"/> if it has none (deleted, or never existed).</summary>
		public string? State { get; set; }

		/// <summary>Gets or sets the critical section this entity is inside after the batch, or <see langword="null"/> if unlocked.</summary>
		public EntityLockRequestedRecord? HeldLock { get; set; }

		/// <summary>Gets or sets the effect and reply messages this batch produced, committed alongside the new execution.</summary>
		public List<WorkflowMessage> Messages { get; set; } = [];

		/// <summary>Gets or sets the reason this batch should be parked instead of committed, or <see langword="null"/> to commit.</summary>
		public string? ParkReason { get; set; }

		/// <summary>Gets or sets a value indicating whether parking this batch should also record a poisoned-work-item metric.</summary>
		public bool IsPoisoned { get; set; }
	}

	/// <summary>Collects a link for every message in this batch that carried a trace context.</summary>
	/// <remarks>
	/// Links rather than parents, even for a call. A batch mixes work from many senders — a caller that is
	/// genuinely waiting alongside signals that are not — so there is no single parent that would be true of the
	/// batch, and nesting under any one of them would misreport the rest. One long-lived entity would also
	/// accumulate every sender it ever heard from into a single unbounded trace.
	/// </remarks>
	private static List<ActivityLink>? CollectSignalLinks(IList<WorkflowMessage> newMessages)
	{
		List<ActivityLink>? links = null;
		foreach (WorkflowMessage message in newMessages)
		{
			(string? traceParent, string? traceState) = message.Event switch
			{
				EventRaisedRecord signal => (signal.TraceParent, signal.TraceState),
				EntityCallScheduledRecord call => (call.TraceParent, call.TraceState),
				_ => (null, null),
			};

			if (traceParent is null)
			{
				continue;
			}

			ActivityContext context = EngineTracing.ParseContext(traceParent, traceState);
			if (context != default)
			{
				links ??= [];
				links.Add(new ActivityLink(context));
			}
		}

		return links;
	}
}
