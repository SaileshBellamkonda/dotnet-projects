// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// The context one operation in a dispatched entity batch runs against: it answers what was asked and of which
/// entity, and records the effects the operation requests instead of performing them.
/// </summary>
/// <remarks>
/// <strong>Effects are recorded, not performed, because they commit with the state change or not at all.</strong>
/// An operation that signalled another entity directly would have sent it even if the operation went on to throw
/// and roll its own state back — the entity would then have caused something the durable record says never
/// happened. Collecting them here lets one checkpoint carry the new state and every message it implies into a
/// single transaction.
/// <para>
/// One instance per operation rather than one per batch, so <see cref="State"/> can be the state as it stood
/// <em>before that operation</em> — the input to the operation, not to the batch.
/// </para>
/// </remarks>
/// <param name="instance">The entity instance and execution this operation runs against.</param>
/// <param name="entityName">The entity's registered name.</param>
/// <param name="entityKey">The entity's key.</param>
/// <param name="operationName">The operation being applied.</param>
/// <param name="input">The operation's serialized input, or <see langword="null"/>.</param>
/// <param name="state">The entity's serialized state before this operation, or <see langword="null"/> if it does not exist yet.</param>
/// <param name="serializer">Serializes the payloads of any effects requested, and is exposed to the entity as <see cref="PayloadSerializer"/>.</param>
/// <param name="effects">The batch-wide list every requested effect is appended to.</param>
internal sealed class BatchEntityOperationContext(
	WorkflowInstanceId instance,
	string entityName,
	string entityKey,
	string operationName,
	string? input,
	string? state,
	IPayloadSerializer serializer,
	List<WorkflowMessage> effects) : EntityOperationContext
{
	/// <inheritdoc/>
	public override WorkflowInstanceId Instance { get; } = instance;

	/// <inheritdoc/>
	public override IPayloadSerializer PayloadSerializer { get; } = serializer;

	/// <inheritdoc/>
	public override string EntityName { get; } = entityName;

	/// <inheritdoc/>
	public override string EntityKey { get; } = entityKey;

	/// <inheritdoc/>
	public override string OperationName { get; } = operationName;

	/// <inheritdoc/>
	public override string? Input { get; } = input;

	/// <inheritdoc/>
	public override string? State { get; } = state;

	/// <inheritdoc/>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> breaks <see cref="InstanceIdRule"/> or is not entity-addressed, or <paramref name="operationName"/> is blank.</exception>
	/// <remarks>
	/// The target is validated here rather than at the store, because a signal to a non-entity instance id would
	/// otherwise be delivered to the workflow pool as an external event nothing is waiting for — a silent
	/// misdelivery instead of a rejected call.
	/// <para>
	/// An id the rule refuses is thrown for inside the operation, which then fails alone. The store would refuse it only
	/// when the checkpoint commits, and a batch whose commit fails is delivered again.
	/// </para>
	/// </remarks>
	public override void SignalEntity(string instanceId, string operationName, object? input, DateTime? deliverAt = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(operationName);
		// Ahead of the entity check, whose message quotes the id.
		InstanceIdRule.ThrowIfInvalid(instanceId, nameof(instanceId));
		if (!EntityInstanceId.IsEntity(instanceId))
		{
			throw new ArgumentException($"'{instanceId}' is not an entity instance id; expected '@name@key'.", nameof(instanceId));
		}

		effects.Add(new WorkflowMessage
		{
			Event = new EventRaisedRecord
			{
				EventId = -1,
				Name = operationName,
				Input = PayloadSerializer.Serialize(input),
				DeliverAt = deliverAt,
			},
			Instance = new WorkflowInstanceId { InstanceId = instanceId },
		});
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty, or white space, or <paramref name="instanceId"/> is given and breaks <see cref="InstanceIdRule"/>.</exception>
	/// <remarks>
	/// The new instance's id is generated with <see cref="Guid.NewGuid"/> when the caller supplies none, which is
	/// safe here and would not be in a workflow: an entity operation is applied exactly once and never replayed,
	/// so there is no second execution that would have to derive the same id again.
	/// </remarks>
	public override void StartWorkflow(string name, string? version, string? instanceId, object? input)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		if (instanceId is not null)
		{
			InstanceIdRule.ThrowIfInvalid(instanceId, nameof(instanceId));
		}

		WorkflowInstanceId child = new()
		{
			InstanceId = instanceId ?? Guid.NewGuid().ToString("N"),
			ExecutionId = Guid.NewGuid().ToString("N"),
		};

		effects.Add(new WorkflowMessage
		{
			Event = new ExecutionStartedRecord
			{
				EventId = -1,
				Name = name,
				Version = version,
				Input = PayloadSerializer.Serialize(input),
				Instance = child,
			},
			Instance = child,
		});
	}
}
