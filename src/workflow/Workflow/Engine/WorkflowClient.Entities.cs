// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowClient
{
	/// <summary>Force-releases a durable entity's critical section from outside the workflow that acquired it.</summary>
	/// <param name="instanceId">The locked entity to release.</param>
	/// <param name="lockedBy">The instance id currently recorded as the lock's holder.</param>
	/// <param name="reason">Why the lock is being force-released, recorded in the entity's history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task that completes once the force-release message is durably queued.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> or <paramref name="lockedBy"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <remarks>
	/// Asynchronous, like every other control operation: a completed task means the request was accepted, not
	/// that the entity has processed it. <paramref name="lockedBy"/> is supplied by the caller rather than looked
	/// up here — the entity dispatcher applies the same holder-identity check an ordinary release gets, so a
	/// stale value simply no-ops instead of stealing a section a legitimate, newer holder now relies on.
	/// </remarks>
	public async Task ForceReleaseEntityLockAsync(string instanceId, string lockedBy, string reason, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockedBy);

		await SendToInstanceAsync(instanceId, new EntityLockForceReleasedRecord { EventId = -1, LockedBy = lockedBy, Reason = reason }, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Signals a durable entity from outside a workflow, creating the entity if it does not exist.</summary>
	/// <param name="instanceId">The target entity's id, in <c>@name@key</c> form. See <see cref="EntityInstanceId.Format"/>.</param>
	/// <param name="operationName">The operation to invoke.</param>
	/// <param name="input">The operation's input, serialized with this client's serializer, or <see langword="null"/> for none.</param>
	/// <param name="deliverAt">The UTC instant before which the signal must not be delivered, or <see langword="null"/> to deliver it as soon as possible. A value of unspecified kind is taken to be UTC.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task that completes once the signal is durably queued.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="instanceId"/> breaks <see cref="InstanceIdRule"/> or is not an entity id with a name, or
	/// <paramref name="operationName"/> is <see langword="null"/>, empty, or white space. The parameter the exception names
	/// is always <c>instanceId</c>, also when the fault is in the entity name or the key inside it, because this member takes the
	/// composed id rather than the two parts; nothing is queued.
	/// </exception>
	/// <remarks>
	/// The message carries the instance row it needs, which the store writes only if the entity is absent, as for a
	/// signal sent by a workflow. It therefore never leaves a message queued against an instance that does not exist.
	/// </remarks>
	public async Task SignalEntityAsync(string instanceId, string operationName, object? input, DateTime? deliverAt = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		InstanceIdRule.ThrowIfInvalid(instanceId, nameof(instanceId));
		ArgumentException.ThrowIfNullOrWhiteSpace(operationName);
		if (!EntityInstanceId.TryParse(instanceId, out string? entityName, out _) || string.IsNullOrWhiteSpace(entityName))
		{
			throw new ArgumentException($"'{instanceId}' is not an entity instance id; expected '@name@key'.", nameof(instanceId));
		}

		// Normalized here because it becomes a store timestamp, and a store may refuse any other kind.
		DateTime? due = deliverAt switch
		{
			null => null,
			{ Kind: DateTimeKind.Local } local => local.ToUniversalTime(),
			{ } other => DateTime.SpecifyKind(other, DateTimeKind.Utc),
		};

		(string? traceParent, string? traceState) = EngineTracing.CaptureCurrent();
		EventRaisedRecord signal = new()
		{
			EventId = -1,
			Name = operationName,
			Input = SerializeInput(input),
			DeliverAt = due,
			TraceParent = traceParent,
			TraceState = traceState,
		};

		await _store.SendMessagesAsync(
			[new WorkflowOutboundMessage
			{
				TargetInstanceId = instanceId,
				Payload = Envelope(signal, new WorkflowInstanceId { InstanceId = instanceId }),
				AvailableAt = due,
				TargetInstanceBootstrap = CreateEntityBootstrap(entityName),
			}],
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Builds the instance row a signal to an entity carries, for the store to write only if the entity is absent.</summary>
	/// <param name="entityName">The registered entity name, the first half of the <c>@name@key</c> id.</param>
	/// <returns>The bootstrap that creates the entity under a fresh execution.</returns>
	/// <remarks>
	/// The same shape the engine gives a signal sent from inside a workflow, so an entity is created the same way
	/// whoever signals it first.
	/// </remarks>
	private WorkflowInstanceBootstrap CreateEntityBootstrap(string entityName) => new()
	{
		ExecutionId = Guid.NewGuid().ToString("N"),
		ExecutionCreatedAt = TimeProvider.GetUtcNow().UtcDateTime,

		// The name half of "@name@key" is the registration name the entity dispatcher resolves.
		Name = entityName,
		Version = string.Empty,
	};
}
