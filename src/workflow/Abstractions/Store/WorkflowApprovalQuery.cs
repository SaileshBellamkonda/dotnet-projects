// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Filters and paging for an approval query.
/// </summary>
/// <remarks>
/// Every filter is optional and they combine with AND. As with <see cref="WorkflowQuery"/>, a provider must never
/// return more than was asked for.
/// </remarks>
public sealed record WorkflowApprovalQuery
{
	/// <summary>The page size used when a caller does not set one.</summary>
	private const int DEFAULT_PAGE_SIZE = 100;

	/// <summary>Gets the groups to include, compared without regard to case, or <see langword="null"/> for every group.</summary>
	/// <remarks>An empty list includes nothing, so that a caller who may decide for no group sees no approval.</remarks>
	public IReadOnlyList<string>? GroupNames { get; init; }

	/// <summary>Gets the instance whose approvals to include, or <see langword="null"/> for every instance.</summary>
	public string? InstanceId { get; init; }

	/// <summary>Gets the statuses to include, or <see langword="null"/> for all of them.</summary>
	public IReadOnlyList<WorkflowApprovalStatus>? Statuses { get; init; }

	/// <summary>Gets the maximum number of approvals to return in one page.</summary>
	public int PageSize { get; init; } = DEFAULT_PAGE_SIZE;

	/// <summary>Gets the opaque token continuing a previous page, or <see langword="null"/> to start at the first.</summary>
	/// <remarks>Opaque to callers: its encoding is the provider's business and must not be parsed or constructed.</remarks>
	public string? ContinuationToken { get; init; }

	/// <summary>Gets the name patterns the approvals are limited to, or <see langword="null"/> for no restriction.</summary>
	/// <remarks>
	/// The patterns are read as <see cref="WorkflowNamePatterns"/> describes, and an empty list selects nothing.
	/// The names are those of the execution that requested the approval. Under a restriction, an approval whose execution
	/// no longer exists is left out.
	/// Only the server sets this, from what the caller may see. It is not part of the JSON form, so a request body cannot.
	/// A store applies it only if it implements <see cref="IWorkflowNameFilteringStore"/>.
	/// </remarks>
	[JsonIgnore]
	public IReadOnlyList<string>? AllowedNamePatterns { get; init; }
}
