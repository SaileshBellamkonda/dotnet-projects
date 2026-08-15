// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// The abstract base of the context one durable-entity operation executes against — what it was asked to do, the
/// state it was asked to do it to, and the surface it schedules further work through.
/// </summary>
/// <remarks>
/// The entity half of the same boundary <see cref="WorkflowRunContext"/> and <see cref="StepRunContext"/> draw.
/// An abstract class rather than an interface, so it matches its two siblings — an interface
/// here would be the only one of the three, and adding a member to it later would break every implementor
/// instead of none.
/// <para>
/// <strong>An operation is neither replayed nor retried the way its neighbours are.</strong> A workflow body is
/// replayed and must be deterministic; a step runs at-least-once outside any transaction. An entity operation is
/// applied exactly once to a state that is committed with its own effects, so it may read the clock freely, but
/// every effect it wants beyond its own state — signalling another entity, starting a workflow — must be
/// requested through this context rather than performed directly. Those requests commit atomically with the
/// state change, which is what an operation performing them itself would give up.
/// </para>
/// </remarks>
public abstract class EntityOperationContext
{
	/// <summary>Gets the identity of the entity instance and execution this operation is running against.</summary>
	public abstract WorkflowInstanceId Instance { get; }

	/// <summary>Gets the entity's registered name — the <c>name</c> of <c>@name@key</c>.</summary>
	public abstract string EntityName { get; }

	/// <summary>Gets the entity's key — the <c>key</c> of <c>@name@key</c>, verbatim, including any <c>@</c> it contains.</summary>
	public abstract string EntityKey { get; }

	/// <summary>Gets the name of the operation being applied.</summary>
	public abstract string OperationName { get; }

	/// <summary>Gets the operation's serialized input, or <see langword="null"/> if it carried none.</summary>
	public abstract string? Input { get; }

	/// <summary>Gets the entity's serialized state as it stands before this operation, or <see langword="null"/> if the entity does not exist yet.</summary>
	/// <remarks><see langword="null"/> is not an error: signalling an entity nobody has addressed before creates it, and the first operation to run sees no state.</remarks>
	public abstract string? State { get; }

	/// <summary>Gets the serializer this operation uses for user payloads: the entity's state, operation inputs, replies and the inputs of any requested effects.</summary>
	/// <remarks>
	/// The engine's configured <see cref="IPayloadSerializer"/> (the one registered in dependency injection, else
	/// <see cref="JsonPayloadSerializer.Default"/>). <c>EntityBase</c> reads it when the derived class did not pass a
	/// serializer to its constructor. Virtual with a default so a test double deriving from this class keeps
	/// compiling and behaves as the default deployment does.
	/// </remarks>
	public virtual IPayloadSerializer PayloadSerializer => JsonPayloadSerializer.Default;

	/// <summary>Requests that another entity be signalled once this operation's state change commits.</summary>
	/// <param name="instanceId">The target entity's instance id, in <c>@name@key</c> form.</param>
	/// <param name="operationName">The operation to invoke on it.</param>
	/// <param name="input">The operation's input, serialized by the caller's serializer.</param>
	/// <param name="deliverAt">The UTC instant before which the signal must not be delivered, or <see langword="null"/> to deliver it as soon as possible.</param>
	/// <remarks>Fire-and-forget by design: an entity that waited for a reply while holding its own state would be a distributed deadlock waiting to happen.</remarks>
	public abstract void SignalEntity(string instanceId, string operationName, object? input, DateTime? deliverAt = null);

	/// <summary>Requests that a workflow be started once this operation's state change commits.</summary>
	/// <param name="name">The workflow's registered name.</param>
	/// <param name="version">The workflow's registered version, or <see langword="null"/> for the unversioned registration.</param>
	/// <param name="instanceId">The new instance's id, or <see langword="null"/> to generate one.</param>
	/// <param name="input">The workflow's input.</param>
	public abstract void StartWorkflow(string name, string? version, string? instanceId, object? input);
}
