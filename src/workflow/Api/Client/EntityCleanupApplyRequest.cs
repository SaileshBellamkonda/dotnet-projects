// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>Asks the API to delete the entities it names that currently match an empty-entity cleanup filter. Unrecoverable.</summary>
public sealed record EntityCleanupApplyRequest
{
	/// <summary>Gets the only entities that may be deleted.</summary>
	/// <remarks>
	/// It narrows and never widens: a named entity is deleted only if it still qualifies, and one not named is never
	/// deleted. The API answers <c>400</c> to a request without the list or with an empty one, and never falls back to
	/// every entity that qualifies. Send it only where <see cref="EntrypointResponse.Features"/> reports
	/// <see cref="WorkflowApiFeatureNames.ENTITY_CLEANUP_BY_ID"/>.
	/// </remarks>
	public required IReadOnlyList<string> InstanceIds { get; init; }

	/// <summary>Gets how long an empty entity must have been idle before it is deleted, or <see langword="null"/> to apply no minimum.</summary>
	public TimeSpan? EmptyEntityIdleWindow { get; init; }

	/// <summary>Gets the maximum number of entities to delete in this call, or <see langword="null"/> for unbounded.</summary>
	public int? Limit { get; init; }
}
