// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Represents the request of the <see cref="ServiceNowWorkflowConstants.STEP_TICKET_FIND_DUPLICATES_NAME"/> step: the part of a
/// <see cref="TicketDedupInputV1"/> that decides which tickets are read and how they are compared.
/// </summary>
/// <param name="TicketType">The kind of ticket to read (<see cref="TicketDedupInputV1.TicketType"/>).</param>
/// <param name="AssignmentGroups">The ordered assignment groups (<see cref="TicketDedupInputV1.AssignmentGroups"/>).</param>
/// <param name="ComparisonRule">The JSON Logic rule as a JSON object (<see cref="TicketDedupInputV1.ComparisonRule"/>); build one with <see cref="TicketComparisonRules"/>.</param>
/// <remarks>
/// <para>
/// Build it with <see cref="TicketDedupInputV1.ToFindRequest"/>. The members have the same meaning and limits as the members of the same name of the input.
/// It carries no resolution, no retry policy and no service key: the workflow uses the service key to choose the step client.
/// </para>
/// <para>
/// As in <see cref="TicketDedupInputV1"/>, the rule keeps its literals exactly as written (a string literal that looks like a date, or <c>1.10</c>) on its way through the workflow history
/// to the step, so the step evaluates the rule the caller wrote.
/// </para>
/// </remarks>
public record TicketDuplicateFindRequestV1(string TicketType, IReadOnlyList<string> AssignmentGroups, JsonObject ComparisonRule) : BaseInput
{
	/// <summary>Gets or sets a filter on the tickets that are read, in the ITSM product's own syntax.</summary>
	/// <value>A filter, or <see langword="null"/> for none.</value>
	/// <remarks>
	/// The filter is trusted input in the syntax of the provider: it is checked for its length and for control characters only, so a value
	/// can add conditions of its own (for example with <c>^</c>). Do not build it from text that an untrusted caller controls.
	/// </remarks>
	public string? TicketFilter { get; init; }

	/// <summary>Gets or sets the ticket fields that the result returns.</summary>
	/// <value>Field names. Defaults to none.</value>
	public IReadOnlyList<string> Fields { get; init; } = [];

	/// <summary>Gets or sets extra ticket fields to fetch for the comparison.</summary>
	/// <value>Field names. Defaults to none.</value>
	public IReadOnlyList<string> ComparisonFields { get; init; } = [];

	/// <summary>Gets or sets fields whose values must be equal for two tickets to be compared.</summary>
	/// <value>Field names. Defaults to none.</value>
	public IReadOnlyList<string> ExactMatchFields { get; init; } = [];

	/// <summary>Gets or sets the values computed once per ticket for the rule to compare.</summary>
	/// <value>Derived fields. Defaults to none.</value>
	public IReadOnlyList<TicketDerivedFieldV1> DerivedFields { get; init; } = [];

	/// <summary>Gets or sets which tickets a ticket is compared with.</summary>
	/// <value>
	/// The effective scope. <see cref="TicketDedupInputV1.ToFindRequest"/> always fills it in; when it is <see langword="null"/>, the step applies
	/// <see cref="TicketDedupScopes.Resolve"/> itself.
	/// </value>
	public TicketDedupScope? Scope { get; init; }

	/// <summary>Gets or sets the field that orders the tickets of each group.</summary>
	/// <value>A field name, or <see langword="null"/> for the ITSM product's creation time.</value>
	public string? OrderBy { get; init; }

	/// <summary>Gets or sets whether <see cref="OrderBy"/> sorts from the highest value down.</summary>
	/// <value><see langword="false"/> (the default) sorts ascending.</value>
	public bool OrderDescending { get; init; }

	/// <summary>Gets or sets the most tickets read from each group.</summary>
	/// <value>Defaults to <see cref="ServiceNowWorkflowConstants.DEFAULT_MAX_TICKETS_PER_GROUP"/>.</value>
	public int MaxTicketsPerGroup { get; init; } = ServiceNowWorkflowConstants.DEFAULT_MAX_TICKETS_PER_GROUP;

	/// <summary>Gets or sets whether field values are read as display values.</summary>
	/// <value><see langword="false"/> (the default) reads the stored values.</value>
	public bool UseDisplayValues { get; init; }
}
