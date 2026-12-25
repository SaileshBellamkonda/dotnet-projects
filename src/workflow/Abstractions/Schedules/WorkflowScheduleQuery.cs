// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Schedules;

/// <summary>
/// Filters and paging for a schedule query.
/// </summary>
/// <remarks>
/// Every filter is optional and they combine with AND. A pattern is read as <see cref="WorkflowNamePatterns"/> describes:
/// <c>*</c> and <c>?</c> are wildcards and the whole value has to match, with case. A provider must never return more
/// than was asked for.
/// </remarks>
public sealed record WorkflowScheduleQuery
{
	/// <summary>The page size used when a caller does not set one.</summary>
	private const int DEFAULT_PAGE_SIZE = 100;

	/// <summary>Gets the pattern a schedule id has to match, or <see langword="null"/> for every id.</summary>
	public string? IdPattern { get; init; }

	/// <summary>Gets the pattern the workflow name of a schedule has to match, or <see langword="null"/> for every name.</summary>
	public string? WorkflowNamePattern { get; init; }

	/// <summary>Gets the maximum number of schedules to return in one page.</summary>
	public int PageSize { get; init; } = DEFAULT_PAGE_SIZE;

	/// <summary>Gets the opaque token continuing a previous page, or <see langword="null"/> to start at the first.</summary>
	/// <remarks>Opaque to callers: its encoding is the provider's business and must not be parsed or constructed.</remarks>
	public string? ContinuationToken { get; init; }

	/// <summary>Gets the name patterns the results are limited to, or <see langword="null"/> for no restriction.</summary>
	/// <remarks>
	/// The patterns are read as <see cref="WorkflowNamePatterns"/> describes against the workflow name of a schedule, and
	/// an empty list selects nothing. Only the server sets this, from what the caller may see. It is not part of the JSON
	/// form, so a request body cannot. A store applies it only if it implements <see cref="IWorkflowNameFilteringStore"/>.
	/// </remarks>
	[JsonIgnore]
	public IReadOnlyList<string>? AllowedNamePatterns { get; init; }
}
