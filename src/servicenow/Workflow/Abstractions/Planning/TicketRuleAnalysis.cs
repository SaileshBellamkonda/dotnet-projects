// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Planning;

/// <summary>
/// Describes what a comparison rule reads, as found by <see cref="TicketComparisonRule"/>.
/// </summary>
/// <param name="FieldPaths">The distinct ticket fields the rule reads through <c>primary.</c> and <c>candidate.</c> (a dotted path such as <c>cmdb_ci.name</c> is one field), in the order of first use. Derived values are not listed.</param>
/// <param name="DerivedNames">The derived fields the rule reads through <c>primary.derived.</c> and <c>candidate.derived.</c>.</param>
/// <param name="RequiresComparisonFields">
/// <see langword="true"/> when the rule reads data that cannot be named from the rule alone: a <c>var</c> whose path is not a literal, <c>missing</c> and <c>missing_some</c>,
/// the whole record, a <c>var</c> inside <c>all</c>, <c>some</c>, <c>none</c>, <c>map</c>, <c>filter</c> or <c>reduce</c> (where the data context changes), or a custom operator that reads the current data. The caller then has to name the fields.
/// </param>
/// <param name="UsesTextOperators"><see langword="true"/> when the rule applies a regular expression, a text operator or a custom operator, which scan whole descriptions or cost an unknown amount on every pair.</param>
/// <remarks>
/// The analysis is conservative: a field that is missing from the fetched set reads as null on both sides of a pair, and two nulls are equal, so the rule would match every pair. When the
/// analysis cannot be sure it has found every field, it says so through <see cref="RequiresComparisonFields"/> instead of guessing.
/// </remarks>
internal sealed record TicketRuleAnalysis(
	IReadOnlyList<string> FieldPaths,
	IReadOnlySet<string> DerivedNames,
	bool RequiresComparisonFields,
	bool UsesTextOperators);
