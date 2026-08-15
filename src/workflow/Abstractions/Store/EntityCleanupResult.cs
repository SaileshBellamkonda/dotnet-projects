// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// The cleanup candidates a store found.
/// </summary>
/// <remarks>Both lists are advisory — see <see cref="EntityCleanupRequest"/> for why nothing is acted on here.</remarks>
public sealed record EntityCleanupResult
{
	/// <summary>Gets the entities holding a lock whose owner no longer exists.</summary>
	public required IReadOnlyList<string> InstanceIdsWithOrphanedLocks { get; init; }

	/// <summary>Gets the entities that have no state and no pending work.</summary>
	public required IReadOnlyList<string> EmptyEntityInstanceIds { get; init; }
}
