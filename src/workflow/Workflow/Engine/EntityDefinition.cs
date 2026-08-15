// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// The abstract base of user durable-entity logic — a named, keyed piece of state and the operations that change it.
/// </summary>
/// <remarks>
/// The third member of the programming model, alongside <see cref="WorkflowDefinition"/> and
/// <see cref="StepDefinition"/>, and it is the one that owns state. A workflow orchestrates and is replayed; a
/// step acts on the outside world and is not; an entity holds a value and applies operations to it one at a time.
/// <c>Workflow</c>'s <c>EntityBase&lt;TState&gt;</c> derives from this to supply the typed serialization
/// surface, so no typed overload is duplicated here.
/// <para>
/// <strong>One operation at a time, and that is the entity's whole concurrency story.</strong> The dispatcher
/// applies a claimed batch sequentially against one instance under one lease, so an operation never races
/// another operation on the same entity and needs no locking of its own. Two <em>different</em> entities are
/// unordered with respect to each other, which is why a workflow that must change several atomically locks them
/// first rather than signalling each in turn.
/// </para>
/// </remarks>
public abstract class EntityDefinition
{
	/// <summary>Applies one operation to the entity's state.</summary>
	/// <param name="context">What was asked, of which entity, against what state.</param>
	/// <returns>A task completing with the state to commit and the reply to return.</returns>
	/// <remarks>
	/// Returning a result whose state is <see langword="null"/> deletes the entity. Throwing is also allowed and
	/// is reported as a failure with the entity's state left untouched — an author does not have to catch on the
	/// engine's behalf, exactly as a step does not.
	/// </remarks>
	public abstract Task<EntityOperationResult> RunOperation(EntityOperationContext context);
}
