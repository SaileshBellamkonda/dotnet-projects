// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Represents the result of the <see cref="ServiceNowWorkflowConstants.STEP_TICKET_FIND_DUPLICATES_NAME"/> step: the primary tickets and their
/// duplicates.
/// </summary>
/// <remarks>
/// <para>
/// A <em>primary</em> is a ticket that is not a duplicate of another. <see cref="Duplicates"/> names only the primaries that have duplicates. What <see cref="Primaries"/> lists depends on the
/// scope: with <see cref="TicketDedupScope.WithinGroup"/>, the primaries that have at least one duplicate; with <see cref="TicketDedupScope.CrossGroup"/> or
/// <see cref="TicketDedupScope.All"/>, every primary of every group, with or without duplicates, so use <see cref="Duplicates"/> to tell which have duplicates. The tickets carry only the
/// fields that were asked for (see <see cref="TicketRecordV1"/>).
/// </para>
/// </remarks>
public record TicketDuplicateFindResultV1 : BaseResult
{
	/// <summary>
	/// Gets or sets the duplicates, by primary.
	/// </summary>
	/// <value>
	/// A dictionary of the primary's assignment group to a dictionary of the primary's ticket number to a dictionary of the duplicates' assignment group to the
	/// duplicate tickets in that group, for example <c>{ "Network": { "INC001": { "Network": [ INC007 ], "Storage": [ INC012 ] } } }</c>. Empty when nothing duplicates.
	/// </value>
	public Dictionary<string, Dictionary<string, Dictionary<string, IReadOnlyList<TicketRecordV1>>>> Duplicates { get; init; } = [];

	/// <summary>
	/// Gets or sets the primary tickets the scope reports.
	/// </summary>
	/// <value>
	/// A dictionary of ticket number to ticket, covering every primary named in <see cref="Duplicates"/>. With <see cref="TicketDedupScope.CrossGroup"/> or <see cref="TicketDedupScope.All"/> it
	/// also holds the primaries without duplicates; it does not hold duplicates, skipped tickets, tickets beyond <see cref="TicketDedupInputV1.MaxTicketsPerGroup"/>, or tickets that were not fully
	/// compared before the comparison budget ran out.
	/// </value>
	public Dictionary<string, TicketRecordV1> Primaries { get; init; } = [];

	/// <summary>
	/// Gets or sets a summary for each assignment group.
	/// </summary>
	/// <value>One entry per group, in the order of the input.</value>
	public IReadOnlyList<TicketDedupGroupSummaryV1> Groups { get; init; } = [];

	/// <summary>
	/// Gets or sets the number of times the comparison rule was evaluated.
	/// </summary>
	/// <value>A count of zero or more. Never more than the comparison budget.</value>
	public long Comparisons { get; init; }

	/// <summary>
	/// Gets or sets whether the comparison stopped because the budget (<see cref="ServiceNowWorkflowConstants.MAX_COMPARISONS"/> or
	/// <see cref="ServiceNowWorkflowConstants.MAX_COMPARISONS_TEXT_RULES"/>) was used up.
	/// </summary>
	/// <value><see langword="true"/> when the duplicates listed are only part of the duplicates there are.</value>
	public bool ComparisonsTruncated { get; init; }

	/// <summary>
	/// Reports whether the find is partial: a group held more tickets than were read, or the comparison budget ran out.
	/// </summary>
	/// <returns><see langword="true"/> when the result must not be used to resolve tickets.</returns>
	public bool IsTruncated() => ComparisonsTruncated || Groups.Any(static group => group.Truncated);
}
