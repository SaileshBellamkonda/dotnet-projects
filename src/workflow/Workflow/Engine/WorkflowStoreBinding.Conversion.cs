// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowStoreBinding
{
	/// <summary>Derives the state to publish, or <see langword="null"/> when there is nothing to publish.</summary>
	/// <remarks>
	/// Returns <see langword="null"/> for a batch the dispatcher discarded: corrupt history, or a message for a
	/// purged instance. Those still consume their messages, but have no <c>ExecutionStarted</c> to derive a name,
	/// status or creation time from, and synthesizing one would resurrect an instance that was deliberately
	/// deleted.
	/// <para>
	/// Returns <see langword="null"/> too for an execution that had already ended when it was claimed and that the batch
	/// does not replace: a refused request to run it again, or a discarded batch. What else the batch claimed is still
	/// recorded, but no turn ran, so a snapshot would replace what the execution published, its custom status first,
	/// with nothing.
	/// </para>
	/// </remarks>
	private static WorkflowSnapshot? BuildSnapshot(WorkflowReplayState state, WorkflowWorkItem workItem, DateTime now, string? customStatus, IReadOnlyList<string>? pendingEvents)
	{
		// A new execution's seed holds nothing as past history, so the second test only matches an execution left in place.
		if (state.ExecutionStartedEvent is null || state.PastEvents.OfType<ExecutionCompletedRecord>().Any())
		{
			return null;
		}

		return new WorkflowSnapshot
		{
			Instance = state.Instance ?? new WorkflowInstanceId { InstanceId = workItem.InstanceId, ExecutionId = workItem.ExecutionId },
			Parent = state.Parent,
			Name = state.Name ?? string.Empty,
			Version = state.Version,
			Tags = state.Tags,
			IsHidden = state.IsHidden,
			FairnessKey = state.FairnessKey,
			Status = state.Status,

			// The one field the workflow authors about itself rather than the engine deriving it from history.
			CustomStatus = customStatus,

			// A finished execution waits for nothing, whatever receives its body left unanswered.
			PendingEvents = state.Status.IsTerminal() ? [] : pendingEvents,
			CreatedTime = state.CreatedTime,
			ScheduledStartTime = state.ScheduledStartTime,

			// The replay state has no source for this; history records when things happened, not when the row
			// was last written, so it comes from the clock rather than being left at default.
			LastUpdatedTime = now,
			CompletedTime = state.CompletedTime,
			Input = state.Input,
			Output = state.Output,
			FailureDetails = state.FailureDetails,
		};
	}

	private static WorkflowMessage Deserialize(string payload)
		=> (WorkflowMessage)_envelopeSerializer.Deserialize(payload, typeof(WorkflowMessage))!;

	private static WorkflowEvent DeserializeEvent(string payload)
		=> (WorkflowEvent)_envelopeSerializer.Deserialize(payload, typeof(WorkflowEvent))!;

	/// <summary>Reads one queued message, or returns <see langword="null"/> when it cannot be read.</summary>
	private static WorkflowMessage? TryDeserialize(string payload)
	{
		try
		{
			return Deserialize(payload);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			return null;
		}
	}

	/// <summary>Turns a batch's approvals into their store shape, or <see langword="null"/> when it opens and closes none.</summary>
	private static WorkflowStoreApprovalChanges? BuildApprovalChanges(WorkflowCheckpointRequest request)
		=> request.OpenedApprovals.Count == 0 && request.ClosedApprovalIds.Count == 0
			? null
			: new WorkflowStoreApprovalChanges
			{
				Opened = [.. request.OpenedApprovals.Select(BuildApprovalOpening)],
				Closed = request.ClosedApprovalIds,
			};

	/// <summary>Pairs an approval with the message that times it out: the engine alone ends an approval nobody decided.</summary>
	/// <remarks>
	/// The timeout is an ordinary decision, queued ahead of time: addressed to the execution that asked, invisible until
	/// the approval expires, and stamped with that instant so history reads as it happened.
	/// </remarks>
	private static WorkflowStoreApprovalOpening BuildApprovalOpening(WorkflowApprovalRequest approval)
	{
		WorkflowMessage timeout = new()
		{
			Event = new ApprovalResolvedRecord
			{
				EventId = -1,
				TaskScheduledId = approval.TaskScheduledId,
				ApprovalId = approval.ApprovalId,
				Decision = ApprovalDecision.TimeOut,
				Timestamp = approval.ExpiresAt,
			},
			Instance = new WorkflowInstanceId { InstanceId = approval.InstanceId, ExecutionId = approval.ExecutionId },
		};

		return new WorkflowStoreApprovalOpening
		{
			Approval = approval,
			TimeoutMessage = new WorkflowOutboundMessage
			{
				TargetInstanceId = approval.InstanceId,
				Payload = _envelopeSerializer.Serialize(timeout)!,
				AvailableAt = approval.ExpiresAt,
			},
		};
	}

	/// <summary>Turns one outbound message into its store shape, deriving visibility and bootstrap from the event.</summary>
	/// <remarks>
	/// Both derivations key off the event type rather than which list the message came in, because the same
	/// message shape travels every direction: a timer is a message to self with a future visibility time, and a
	/// sub-workflow start is a message to an instance that does not exist yet.
	/// </remarks>
	private WorkflowOutboundMessage BuildOutboundMessage(WorkflowMessage message) => new()
	{
		TargetInstanceId = message.Instance.InstanceId,
		Payload = _envelopeSerializer.Serialize(message)!,
		AvailableAt = DeriveVisibility(message.Event),
		TargetInstanceBootstrap = BuildBootstrap(message),
		RevivesTerminalInstance = RevivesTerminalInstance(message.Event),
		RevivesForRerun = RevivesForRerun(message.Event),

		// The store reads these from the message itself, not from the payload.
		Limit = (message.Event as StepScheduledRecord)?.Limit,
		Priority = (message.Event as StepScheduledRecord)?.Priority ?? WorkflowStepPriority.Normal,
		FairnessKey = (message.Event as StepScheduledRecord)?.FairnessKey,
	};

	/// <summary>Decides whether an event's message revives a failed instance.</summary>
	/// <param name="workflowEvent">The event being sent.</param>
	/// <returns><see langword="true"/> only for an <see cref="ExecutionRewoundRecord"/>.</returns>
	/// <remarks>
	/// Rewind is the one signal whose entire purpose is reviving a <see cref="WorkflowStatus.Failed"/> instance, and
	/// a run again from a task has a flag of its own (<see cref="RevivesForRerun"/>); every other signal a terminal
	/// instance can receive (a stray raised event, a redundant terminate, a step response that arrived late) is
	/// correctly dead-lettered, so this must default to <see langword="false"/> for everything else rather than
	/// requiring each call site to remember to pass it. Shared by <see cref="BuildOutboundMessage"/> (the
	/// child-cascade path a parent rewind's <see cref="WorkflowNewExecution"/> produces) and
	/// <see cref="WorkflowClient"/>'s own client-initiated send path, so the two can never disagree about which event
	/// kind revives.
	/// </remarks>
	internal static bool RevivesTerminalInstance(WorkflowEvent workflowEvent) => workflowEvent is ExecutionRewoundRecord;

	/// <summary>Decides whether an event's message revives a finished instance to run it again.</summary>
	/// <param name="workflowEvent">The event being sent.</param>
	/// <returns><see langword="true"/> only for an <see cref="ExecutionRerunRecord"/>.</returns>
	/// <remarks>Apart from <see cref="RevivesTerminalInstance"/> so that a rewind never reaches a completed or terminated instance.</remarks>
	internal static bool RevivesForRerun(WorkflowEvent workflowEvent) => workflowEvent is ExecutionRerunRecord;

	/// <summary>Decides when a message becomes visible to a claim.</summary>
	/// <param name="workflowEvent">The event being sent.</param>
	/// <returns>The instant the message becomes claimable, or <see langword="null"/> for immediately.</returns>
	/// <remarks>
	/// Two events carry a delivery time and they are the same mechanism seen from two directions: a timer is a
	/// workflow scheduling a wake-up for itself, and a delayed signal is one instance scheduling a wake-up for
	/// another. Both become an invisible row that a claim cannot see until its instant passes.
	/// </remarks>
	private static DateTime? DeriveVisibility(WorkflowEvent workflowEvent) => workflowEvent switch
	{
		TimerFiredRecord timer => timer.FireAt,
		EventRaisedRecord { DeliverAt: { } raisedAt } => raisedAt,

		// An entity that cannot act on a message yet, because another caller holds its critical section,
		// re-sends it to itself with a delay. Without honouring that delay the deferral would be re-delivered
		// immediately and the entity would spin against its own inbox until the lock happened to clear.
		EntityCallScheduledRecord { DeliverAt: { } callAt } => callAt,
		EntityLockRequestedRecord { DeliverAt: { } lockAt } => lockAt,
		_ => null,
	};

	/// <summary>Builds the instance row a message may need created before it can be delivered.</summary>
	/// <param name="message">The message being sent.</param>
	/// <returns>The bootstrap, or <see langword="null"/> when the target is known to exist already.</returns>
	/// <remarks>
	/// <strong>Two cases, and the second is what makes durable entities work.</strong> A workflow-start message
	/// addresses an instance that does not exist yet by construction. An entity is subtler: a signal to an entity
	/// nobody has ever addressed before <em>creates</em> it: that is the auto-start rule, and without it such a
	/// signal writes a queued message against an instance with no row, which no claim can ever return and nothing
	/// ever reports. The store applies the bootstrap only if the instance is genuinely absent, so signalling an
	/// entity that already exists costs nothing and changes nothing.
	/// <para>
	/// Only an entity-addressed target is auto-started. An ordinary workflow is started deliberately, through the
	/// client, and silently conjuring one from a stray message would turn a misaddressed signal into a running
	/// instance rather than the visible dead letter it should be.
	/// </para>
	/// </remarks>
	private WorkflowInstanceBootstrap? BuildBootstrap(WorkflowMessage message)
	{
		if (message.Event is ExecutionStartedRecord started)
		{
			return new WorkflowInstanceBootstrap
			{
				// Minted by the dispatcher when it created the child, so it is carried, not generated here.
				ExecutionId = message.Instance.ExecutionId ?? throw new InvalidOperationException(
					$"A workflow-start message for instance '{message.Instance.InstanceId}' carries no execution id."),
				ExecutionCreatedAt = TimeProvider.GetUtcNow().UtcDateTime,

				// Nullable on the record, required by the store: a registration is always named, so an absent
				// name is a bug worth surfacing here rather than a row written with an empty one.
				Name = started.Name ?? throw new InvalidOperationException(
					$"A workflow-start message for instance '{message.Instance.InstanceId}' carries no workflow name."),
				Version = started.Version ?? string.Empty,
				IsHidden = started.IsHidden,
				FairnessKey = started.FairnessKey,

				// The dispatcher stamps the parent on the child's start record; the store writes it with the instance.
				Parent = started.Parent,
			};
		}

		if (!EntityInstanceId.TryParse(message.Instance.InstanceId, out string? entityName, out _))
		{
			return null;
		}

		return new WorkflowInstanceBootstrap
		{
			// A fresh generation, not the sender's: the entity is being created here, and the id on the message
			// addresses the instance rather than any execution of it.
			ExecutionId = Guid.NewGuid().ToString("N"),
			ExecutionCreatedAt = TimeProvider.GetUtcNow().UtcDateTime,

			// The name half of "@name@key" is exactly the registration name the entity dispatcher will resolve.
			Name = entityName,
			Version = string.Empty,
		};
	}
}
