// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>The entities a cleanup apply call actually deleted.</summary>
/// <remarks>
/// May report fewer entities than a prior <see cref="EntityCleanupResponse"/> scan did — a message can arrive
/// for one of them in the time between the scan and this call, which apply re-checks before deleting anything.
/// </remarks>
public sealed record EntityCleanupApplyResponse
{
	/// <summary>Gets the entities that were actually deleted.</summary>
	public required IReadOnlyList<string> DeletedInstanceIds { get; init; }
}
