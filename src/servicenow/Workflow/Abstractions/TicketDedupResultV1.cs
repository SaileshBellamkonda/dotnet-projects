// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Represents the result of the <see cref="ServiceNowWorkflowConstants.WORKFLOW_TICKET_DEDUP_NAME"/> workflow.
/// </summary>
/// <param name="Succeeded">
/// <see langword="true"/> when the find completed and, unless the run was a dry run, every duplicate was handed to the resolve step; <see langword="false"/> when the find failed or
/// was partial (see <see cref="ErrorCode"/>). A duplicate that could not be resolved does not make this <see langword="false"/>; it is reported in <see cref="Resolutions"/>.
/// </param>
/// <param name="EffectiveScope">The scope the run used (<see cref="TicketDedupScopes.Resolve"/>), which is the input's scope or the default for the number of groups.</param>
/// <remarks>
/// <para>
/// The result is a value, not an exception. A find that failed, or that stopped early, is reported with an <see cref="ErrorCode"/> and, for a partial find,
/// what was found; nothing is resolved from a partial find. Only an invalid input faults the workflow, before any step runs.
/// </para>
/// </remarks>
public record TicketDedupResultV1(bool Succeeded, TicketDedupScope EffectiveScope) : BaseResult
{
	/// <summary>
	/// Gets or sets whether the run was a dry run.
	/// </summary>
	/// <value><see langword="true"/> when no ticket was changed because <see cref="TicketDedupInputV1.DryRun"/> was set.</value>
	public bool DryRun { get; init; }

	/// <summary>
	/// Gets or sets the duplicates, by primary.
	/// </summary>
	/// <value>The shape of <see cref="TicketDuplicateFindResultV1.Duplicates"/>. Empty when nothing duplicates or the find failed.</value>
	public Dictionary<string, Dictionary<string, Dictionary<string, IReadOnlyList<TicketRecordV1>>>> Duplicates { get; init; } = [];

	/// <summary>
	/// Gets or sets the primary tickets the scope reports.
	/// </summary>
	/// <value>
	/// The content of <see cref="TicketDuplicateFindResultV1.Primaries"/>: a dictionary of ticket number to ticket. With <see cref="TicketDedupScope.CrossGroup"/> or
	/// <see cref="TicketDedupScope.All"/> it includes the primaries without duplicates; use <see cref="Duplicates"/> to tell which have duplicates.
	/// </value>
	public Dictionary<string, TicketRecordV1> Primaries { get; init; } = [];

	/// <summary>
	/// Gets or sets a summary for each assignment group.
	/// </summary>
	/// <value>One entry per group, in the order of the input; empty when the find failed.</value>
	public IReadOnlyList<TicketDedupGroupSummaryV1> Groups { get; init; } = [];

	/// <summary>
	/// Gets or sets what became of each duplicate that was handed to the resolve step.
	/// </summary>
	/// <value>One outcome per duplicate; empty for a dry run, a partial find, or when there were no duplicates.</value>
	public IReadOnlyList<TicketResolveOutcomeV1> Resolutions { get; init; } = [];

	/// <summary>
	/// Gets or sets the <see cref="ServiceNowWorkflowConstants"/> <c>ERROR_*</c> code that describes why <see cref="Succeeded"/> is <see langword="false"/>.
	/// </summary>
	/// <value>A code, or <see langword="null"/> when the run succeeded.</value>
	public string? ErrorCode { get; init; }

	/// <summary>
	/// Gets or sets a short, bounded description of the failure. It never contains ticket content.
	/// </summary>
	/// <value>A message of at most <see cref="ServiceNowWorkflowConstants.MAX_ERROR_LENGTH"/> characters, or <see langword="null"/> when there was no failure.</value>
	public string? Error { get; init; }
}
