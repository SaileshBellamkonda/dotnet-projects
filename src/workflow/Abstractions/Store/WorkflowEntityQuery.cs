// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Filters and paging for a durable-entity query.
/// </summary>
public sealed record WorkflowEntityQuery
{
	/// <summary>The page size used when a caller does not set one. Private for the reason given on <see cref="WorkflowQuery"/>.</summary>
	private const int DEFAULT_PAGE_SIZE = 100;

	/// <summary>Gets the prefix an entity's instance id must start with.</summary>
	public string? InstanceIdStartsWith { get; init; }

	/// <summary>Gets a value indicating whether each entity's serialized state is returned alongside its metadata.</summary>
	public bool IncludeState { get; init; }

	/// <summary>Gets the maximum number of entities to return in one page.</summary>
	public int PageSize { get; init; } = DEFAULT_PAGE_SIZE;

	/// <summary>Gets the opaque token continuing a previous page.</summary>
	public string? ContinuationToken { get; init; }

	/// <summary>Gets the lock-state filter: <see langword="null"/> for every entity, or <see langword="true"/>/<see langword="false"/> to narrow to locked/unlocked only.</summary>
	public bool? LockedOnly { get; init; }
}
