// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Claims, leases and enqueues the messages that drive execution.
/// </summary>
/// <remarks>
/// The transport half of the state/transport split and the engine's hot path. Every claim is
/// leased rather than removed, so a worker that dies mid-turn loses its lease and the work becomes claimable
/// again instead of being lost — which is what makes at-least-once delivery, and therefore replay, work at all.
/// </remarks>
public interface IWorkflowMessageTransport
{
	/// <summary>Claims the next available batch of workflow messages.</summary>
	/// <param name="kind">Which queue to claim from.</param>
	/// <param name="receiveTimeout">How long to wait for work before returning empty-handed.</param>
	/// <param name="cancellationToken">A token to observe while claiming.</param>
	/// <returns>A task completing with the claim, or <see langword="null"/> if nothing became available in time.</returns>
	/// <remarks>Returning <see langword="null"/> is the normal idle outcome, not a failure — a dispatcher simply asks again.</remarks>
	Task<WorkflowClaim?> TryClaimWorkflowAsync(WorkflowWorkItemKind kind, TimeSpan receiveTimeout, CancellationToken cancellationToken = default);

	/// <summary>Extends a workflow claim's lease.</summary>
	/// <param name="instanceId">The claimed instance.</param>
	/// <param name="lockToken">The lease token proving ownership.</param>
	/// <param name="cancellationToken">A token to observe while renewing.</param>
	/// <returns>A task completing with the new expiry.</returns>
	/// <exception cref="Exceptions.LeaseLostException">The lease had already expired or been reassigned.</exception>
	Task<DateTime> RenewWorkflowLockAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default);

	/// <summary>Gives up a workflow claim so it becomes immediately claimable again.</summary>
	/// <param name="instanceId">The claimed instance.</param>
	/// <param name="lockToken">The lease token proving ownership.</param>
	/// <param name="cancellationToken">A token to observe while abandoning.</param>
	/// <returns>A task that completes once the claim is released.</returns>
	/// <remarks>
	/// For work that failed and should be retried. Never throws
	/// <see cref="Exceptions.LeaseLostException"/>: giving up a lease one no longer holds is already the
	/// intended outcome, so a mismatch is a no-op rather than an error.
	/// </remarks>
	Task AbandonWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default);

	/// <summary>Gives up a workflow claim, holding it unclaimable for a delay before it becomes reclaimable again.</summary>
	/// <param name="instanceId">The claimed instance.</param>
	/// <param name="lockToken">The lease token proving ownership.</param>
	/// <param name="retryDelay">How long to hold the instance unclaimable before it becomes reclaimable again.</param>
	/// <param name="cancellationToken">A token to observe while abandoning.</param>
	/// <returns>A task that completes once the claim is released.</returns>
	/// <remarks>
	/// For work that failed and should back off before its next attempt, rather than being immediately reclaimed
	/// and likely failing the same way again. Same no-throw-on-mismatch contract as the three-argument overload.
	/// <para>
	/// <strong>Defaults to the three-argument overload, ignoring <paramref name="retryDelay"/>.</strong> A
	/// provider added before this member existed is still correct without any change — it just never backs off.
	/// A provider that wants a real hold overrides this member instead of relying on the default.
	/// </para>
	/// </remarks>
	Task AbandonWorkflowAsync(string instanceId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken = default)
		=> AbandonWorkflowAsync(instanceId, lockToken, cancellationToken);

	/// <summary>Gives up a workflow claim because the caller has intentionally stopped processing it.</summary>
	/// <param name="instanceId">The claimed instance.</param>
	/// <param name="lockToken">The lease token proving ownership.</param>
	/// <param name="cancellationToken">A token to observe while releasing.</param>
	/// <returns>A task that completes once the claim is released.</returns>
	/// <remarks>
	/// For a graceful shutdown, or a batch the dispatcher decided not to act on — <strong>not</strong> a report
	/// that the work succeeded. Like <see cref="AbandonWorkflowAsync(string, string, CancellationToken)"/> it
	/// makes the instance immediately claimable again and never throws <see cref="Exceptions.LeaseLostException"/>; the two differ in intent,
	/// and a store is not required to distinguish them. Work is only ever recorded as done by
	/// <see cref="IWorkflowStore.CheckpointWorkflowAsync"/>.
	/// </remarks>
	Task ReleaseWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default);

	/// <summary>Claims the next available step message.</summary>
	/// <param name="receiveTimeout">How long to wait for work before returning empty-handed.</param>
	/// <param name="cancellationToken">A token to observe while claiming.</param>
	/// <returns>A task completing with the claim, or <see langword="null"/> if nothing became available in time.</returns>
	Task<StepClaim?> TryClaimStepAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default);

	/// <summary>Extends a step claim's lease.</summary>
	/// <param name="messageId">The claimed message.</param>
	/// <param name="lockToken">The lease token proving ownership.</param>
	/// <param name="cancellationToken">A token to observe while renewing.</param>
	/// <returns>A task completing with the new expiry.</returns>
	/// <exception cref="Exceptions.LeaseLostException">The lease had already expired or been reassigned.</exception>
	/// <remarks>Long-running steps depend on this: without renewal, a step outliving its lease has its message redelivered and runs twice.</remarks>
	Task<DateTime> RenewStepLockAsync(string messageId, string lockToken, CancellationToken cancellationToken = default);

	/// <summary>Gives up a step claim so it becomes immediately claimable again.</summary>
	/// <param name="messageId">The claimed message.</param>
	/// <param name="lockToken">The lease token proving ownership.</param>
	/// <param name="cancellationToken">A token to observe while abandoning.</param>
	/// <returns>A task that completes once the claim is released.</returns>
	/// <remarks>Never throws <see cref="Exceptions.LeaseLostException"/>, for the reason given on <see cref="AbandonWorkflowAsync(string, string, CancellationToken)"/>.</remarks>
	Task AbandonStepAsync(string messageId, string lockToken, CancellationToken cancellationToken = default);

	/// <summary>Gives up a step claim, holding it unclaimable for a delay before it becomes reclaimable again.</summary>
	/// <param name="messageId">The claimed message.</param>
	/// <param name="lockToken">The lease token proving ownership.</param>
	/// <param name="retryDelay">How long to hold the message unclaimable before it becomes reclaimable again.</param>
	/// <param name="cancellationToken">A token to observe while abandoning.</param>
	/// <returns>A task that completes once the claim is released.</returns>
	/// <remarks>
	/// See <see cref="AbandonWorkflowAsync(string, string, TimeSpan, CancellationToken)"/>'s remarks — identical
	/// reasoning, applied to a step message instead of a workflow instance. Defaults to the three-argument overload.
	/// </remarks>
	Task AbandonStepAsync(string messageId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken = default)
		=> AbandonStepAsync(messageId, lockToken, cancellationToken);

	/// <summary>Enqueues messages that are not tied to a claim.</summary>
	/// <param name="messages">The messages to enqueue.</param>
	/// <param name="cancellationToken">A token to observe while enqueuing.</param>
	/// <returns>A task that completes once every message is durably queued.</returns>
	/// <remarks>
	/// The client-side send path — raising an external event, terminating, suspending, rewinding, running again.
	/// Messages a dispatched turn produced travel on <see cref="WorkflowStoreCheckpoint"/> instead, so they commit
	/// atomically with the history that decided to send them.
	/// <para>
	/// A message to an id that has no instance and carries no <see cref="WorkflowOutboundMessage.TargetInstanceBootstrap"/>
	/// is neither an error nor reported. Whether the store keeps it is its own business, but it must never reach an
	/// instance created under that id later if it was already due when that instance was created: see
	/// <see cref="IWorkflowStore.CreateWorkflowAsync"/>. The same holds when the instance is created by the bootstrap of
	/// a message (a sub-workflow started under a caller-chosen id): the store drops what is already due for a non-entity
	/// id the bootstrap has just created, and nothing for an id that already existed or for an entity.
	/// </para>
	/// </remarks>
	Task SendMessagesAsync(IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken = default);

	/// <summary>Gets whether this store delivers a message marked <see cref="WorkflowOutboundMessage.RevivesForRerun"/> to a finished instance.</summary>
	/// <remarks>
	/// Defaults to <see langword="false"/>, so a provider written before running again existed has the request refused
	/// rather than accepting a message it would never deliver. A provider that returns <see langword="true"/> guarantees:
	/// <list type="bullet">
	/// <item><description>Such a message makes a completed, failed or terminated instance claimable, and every other message to a finished instance stays a dead letter.</description></item>
	/// <item><description>The instance stays claimable until a checkpoint consumes the message. Nothing else it is sent changes that, and a revival that arrives while the instance is claimed survives that claim's checkpoint if the instance is still finished.</description></item>
	/// <item><description>A claim of a finished instance delivers every message that is due, dead letters included.</description></item>
	/// <item><description>A checkpoint that names the execution it continues from succeeds when that execution completed or terminated, with everything else it carries.</description></item>
	/// <item><description>A checkpoint with no state and no history on a finished instance only consumes messages.</description></item>
	/// <item><description><see cref="IWorkflowStateStore.PurgeInstancesAsync"/> keeps an instance with a revival still waiting.</description></item>
	/// </list>
	/// </remarks>
	bool CanReviveForRerun => false;

	/// <summary>Gets whether this store enforces step limits, priority and fairness keys.</summary>
	/// <remarks>
	/// Defaults to <see langword="false"/>, so that a provider written before limits existed has such a step refused
	/// rather than run without them. A message with a <see cref="WorkflowOutboundMessage.Limit"/>, a
	/// <see cref="WorkflowOutboundMessage.Priority"/> other than <see cref="WorkflowStepPriority.Normal"/> or a
	/// <see cref="WorkflowOutboundMessage.FairnessKey"/> sent to a store that returns <see langword="false"/> fails as
	/// <see cref="Exceptions.WorkflowStoreConfigurationException"/>. A provider that returns <see langword="true"/> either
	/// implements <see cref="IWorkflowLimitStore"/> or forwards such steps to a server that enforces them.
	/// </remarks>
	bool SupportsStepLimits => false;
}
