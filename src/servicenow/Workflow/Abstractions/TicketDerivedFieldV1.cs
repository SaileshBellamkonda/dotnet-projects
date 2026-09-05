// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Describes a value that is computed once for each ticket from one of its fields, and that the comparison rule reads as
/// <c>primary.derived.&lt;Name&gt;</c> and <c>candidate.derived.&lt;Name&gt;</c>.
/// </summary>
/// <param name="Name">
/// The name of the derived value: unique within the input, starting with a letter or underscore and holding only letters, digits and underscores.
/// </param>
/// <param name="Source">The name of the ticket field that the first step reads. It is fetched even when it is not in <see cref="TicketDedupInputV1.Fields"/>; a dotted name such as <c>cmdb_ci.name</c> is allowed.</param>
/// <param name="Steps">
/// The steps, applied in order, each to the output of the one before. At least one and at most
/// <see cref="ServiceNowWorkflowConstants.MAX_STEPS_PER_DERIVED_FIELD"/>.
/// </param>
/// <remarks>
/// <para>
/// Derived values are computed once per ticket, not once per pair, so a rule that compares only derived values keeps the normal comparison
/// ceiling (<see cref="ServiceNowWorkflowConstants.MAX_COMPARISONS"/>). They are never returned in the result. Use them for descriptions in which some lines
/// must be ignored or only some data matters; the same operations are available inside a rule as JSON Logic operators.
/// </para>
/// </remarks>
public record TicketDerivedFieldV1(string Name, string Source, IReadOnlyList<TicketTextStepV1> Steps)
{
	/// <summary>
	/// Gets or sets whether a ticket whose derived value is empty is left out of the matching.
	/// </summary>
	/// <value>
	/// <see langword="true"/> (the default) excludes such a ticket entirely: it is never compared, never a primary and never a duplicate. That is the
	/// safe choice, because two empty values are equal and would otherwise make every ticket without the data match every other.
	/// <see langword="false"/> lets an empty value be compared like any other.
	/// </value>
	public bool SkipIfEmpty { get; init; } = true;
}
