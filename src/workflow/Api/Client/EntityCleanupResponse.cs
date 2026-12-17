// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>The entities a cleanup sweep reported as candidates.</summary>
/// <remarks>Advisory only: nothing is deleted or unlocked by asking. See <see cref="IWorkflowApiClient.ApplyEntityCleanupAsync"/> to act on the report.</remarks>
public sealed record EntityCleanupResponse
{
	/// <summary>Gets the entities holding a lock whose owner may be gone.</summary>
	public required IReadOnlyList<string> InstanceIdsWithOrphanedLocks { get; init; }

	/// <summary>Gets the entities with no state, no lock, no backlog and no mail waiting.</summary>
	public required IReadOnlyList<string> EmptyEntityInstanceIds { get; init; }
}
