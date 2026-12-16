// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>Asks the API which entities need cleaning up. A report, not an instruction — see <see cref="EntityCleanupResponse"/>.</summary>
public sealed record EntityCleanupRequest
{
	/// <summary>Gets a value indicating whether entities holding locks whose owner no longer exists are reported.</summary>
	public required bool ReleaseOrphanedLocks { get; init; }

	/// <summary>Gets a value indicating whether entities with no state and no pending work are reported.</summary>
	public required bool RemoveEmptyEntities { get; init; }

	/// <summary>Gets how long an empty entity must have been idle before it is reported, or <see langword="null"/> to apply no minimum.</summary>
	public TimeSpan? EmptyEntityIdleWindow { get; init; }
}
