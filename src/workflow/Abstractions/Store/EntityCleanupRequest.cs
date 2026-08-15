// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Asks a store which entities need cleaning up.
/// </summary>
/// <remarks>
/// A <em>report</em>, not an instruction: the store identifies candidates and the caller decides what to do with
/// them. Releasing a lock or deleting an entity is a workflow-level act with ordering requirements a store
/// cannot see, so it is never performed as a side effect of asking.
/// </remarks>
public sealed record EntityCleanupRequest
{
	/// <summary>Gets a value indicating whether entities holding locks whose owner no longer exists are reported.</summary>
	public required bool ReleaseOrphanedLocks { get; init; }

	/// <summary>Gets a value indicating whether entities with no state and no pending work are reported.</summary>
	public required bool RemoveEmptyEntities { get; init; }

	/// <summary>Gets how long an empty entity must have been idle before it is reported, or <see langword="null"/> to apply no minimum.</summary>
	/// <remarks><see langword="null"/> reports every empty entity regardless of how recently it changed — it is not a request for a provider-chosen default.</remarks>
	public TimeSpan? EmptyEntityIdleWindow { get; init; }
}
