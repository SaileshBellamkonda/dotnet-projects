// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// What one durable-entity operation produced: the state to commit, the reply to return, and whether it failed.
/// </summary>
/// <remarks>
/// <strong>A <see langword="null"/> <see cref="State"/> deletes the entity.</strong> There is no separate delete
/// flag, because "has no state" and "does not exist" are the same condition for an entity — that is what makes
/// the existence token in its custom status writable from the state alone, and what lets an entity that has
/// nothing left to remember be reclaimed without anyone asking.
/// </remarks>
public sealed record EntityOperationResult
{
	/// <summary>Gets the serialized reply to return to whoever called this operation, or <see langword="null"/> for none.</summary>
	/// <remarks>Only a caller that awaited a reply ever sees this; a plain signal discards it.</remarks>
	public string? Result { get; init; }

	/// <summary>Gets the entity's serialized state after this operation, or <see langword="null"/> to delete the entity.</summary>
	public string? State { get; init; }

	/// <summary>Gets the failure this operation reported, or <see langword="null"/> if it succeeded.</summary>
	/// <remarks>
	/// A failed operation leaves the entity's state exactly as it found it. Committing a half-applied mutation
	/// would be worse than losing the operation: the entity is the durable record, and an author who threw
	/// part-way through did not intend what had been written by then.
	/// </remarks>
	public FailureDetails? FailureDetails { get; init; }
}
