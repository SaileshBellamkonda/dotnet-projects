// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// How many workflows match a filter, broken down by run status.
/// </summary>
/// <remarks>
/// Counted against the <em>same</em> filter a query would use, minus the two properties that describe a page
/// rather than a filter — <see cref="WorkflowQuery.PageSize"/> and <see cref="WorkflowQuery.ContinuationToken"/>.
/// A count honouring a different filter than the query beside it is worse than no count: a dashboard would show
/// totals that disagree with the rows underneath them, and nothing would look broken.
/// </remarks>
public sealed record WorkflowCountResult
{
	/// <summary>Gets the count for each status that has at least one match.</summary>
	/// <remarks>
	/// A status with no matches is <strong>absent, not zero</strong>. The caller knows the full status set and can
	/// fill the gaps; inventing zeroes here would mean the store asserting which statuses exist, which is the
	/// engine's business rather than storage's.
	/// </remarks>
	public required IReadOnlyDictionary<WorkflowStatus, long> CountsByStatus { get; init; }

	/// <summary>Gets the total number of matches across every status.</summary>
	public long Total => CountsByStatus.Values.Sum();
}
