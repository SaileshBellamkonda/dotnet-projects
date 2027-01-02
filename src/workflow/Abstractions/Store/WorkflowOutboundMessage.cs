// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;

namespace GoldBull.Workflow.Store;

/// <summary>
/// A message to enqueue: where it goes, what it says, and when it becomes visible.
/// </summary>
/// <remarks>
/// The single outbound shape for every direction a message travels — workflow-to-step, step response, timer,
/// external event, sub-workflow start, and parent notification — because a store queues them the same way
/// regardless of which the engine meant.
/// </remarks>
public sealed record WorkflowOutboundMessage
{
	/// <summary>Gets the instance this message is addressed to.</summary>
	public required string TargetInstanceId { get; init; }

	/// <summary>Gets the serialized message, opaque to the store.</summary>
	public required string Payload { get; init; }

	/// <summary>Gets the instant before which this message must not be delivered, or <see langword="null"/> to deliver immediately.</summary>
	/// <remarks>This is how durable timers are expressed: a message to self, invisible until it fires.</remarks>
	public DateTime? AvailableAt { get; init; }

	/// <summary>Gets the instance record to create atomically alongside this message, or <see langword="null"/> when the target already exists.</summary>
	public WorkflowInstanceBootstrap? TargetInstanceBootstrap { get; init; }

	/// <summary>Gets whether this message must make its target claimable even if the target is currently <see cref="WorkflowStatus.Failed"/>.</summary>
	/// <remarks>
	/// Every ordinary message to a terminal instance is a dead letter by design — nobody is listening, and reviving
	/// the instance to deliver it would resurrect work nothing asked for. A request that <em>is</em> the revival is the
	/// exception: a rewind sets this, a run again from a task sets <see cref="RevivesForRerun"/>, and a store must
	/// bypass its own dead-letter guard for those two bits and no other. This one revives a failed instance only; a
	/// completed or terminated one still dead-letters the message.
	/// Defaults to <see langword="false"/>, which preserves the dead-letter behavior for every other message kind.
	/// </remarks>
	public bool RevivesTerminalInstance { get; init; }

	/// <summary>
	/// Gets whether this message asks for its target to run again, so it must make the target claimable even if it is
	/// <see cref="WorkflowStatus.Completed"/>, <see cref="WorkflowStatus.Failed"/> or <see cref="WorkflowStatus.Terminated"/>.
	/// </summary>
	/// <remarks>
	/// A canceled instance still dead-letters it. Only a store whose
	/// <see cref="IWorkflowMessageTransport.CanReviveForRerun"/> is <see langword="true"/> honors it; see there for what
	/// such a store guarantees. Any other store ignores it, which would leave the message undelivered, so a sender
	/// checks that member first. Defaults to <see langword="false"/>.
	/// </remarks>
	public bool RevivesForRerun { get; init; }

	/// <summary>Gets the named limit of the step this message schedules, or <see langword="null"/> when it names none.</summary>
	/// <remarks>
	/// This, <see cref="Priority"/> and <see cref="FairnessKey"/> are set only on a message that schedules a step, and
	/// only a store whose <see cref="IWorkflowMessageTransport.SupportsStepLimits"/> is <see langword="true"/> honors
	/// them; see there.
	/// </remarks>
	public WorkflowStepLimit? Limit { get; init; }

	/// <summary>Gets the level the step waits in once it is ready.</summary>
	/// <value>Defaults to <see cref="WorkflowStepPriority.Normal"/>.</value>
	public WorkflowStepPriority Priority { get; init; } = WorkflowStepPriority.Normal;

	/// <summary>Gets the fairness key the step is counted and ordered by, or <see langword="null"/> when it has none.</summary>
	/// <remarks>It is stored and shown in clear text, also when payload encryption is on, so it must hold no personal data or secret. The empty string reads as <see langword="null"/>.</remarks>
	public string? FairnessKey { get; init => field = string.IsNullOrEmpty(value) ? null : value; }
}
