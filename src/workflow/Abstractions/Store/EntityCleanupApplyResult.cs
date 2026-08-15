// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// The entities a cleanup apply call actually deleted.
/// </summary>
/// <remarks>
/// A separate type from <see cref="EntityCleanupResult"/> rather than a field on it: that type's own remark says
/// its lists are advisory, and folding an authoritative "this is what actually happened" list into an
/// advisory-only type would corrupt that meaning for every other reader of it. This list can legitimately be
/// smaller than a prior <see cref="EntityCleanupRequest"/> scan reported, if a message arrived for one of the
/// reported entities in the time between the scan and this call.
/// </remarks>
public sealed record EntityCleanupApplyResult
{
	/// <summary>Gets the entities that were actually deleted.</summary>
	public required IReadOnlyList<string> DeletedInstanceIds { get; init; }
}
