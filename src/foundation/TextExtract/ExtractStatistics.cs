// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// Counters that describe the work done by an extraction, also when it failed.
/// </summary>
/// <param name="LinesRead">The lines examined, including the line that ended reading with <c>finish</c>.</param>
/// <param name="LinesUnmatched">The lines for which no rule fired.</param>
/// <param name="RuleMatches">The rule firings in total, counting each firing in a <c>fall-through</c> chain.</param>
/// <param name="RecordsEmitted">The rows added to the output.</param>
/// <param name="RecordsSuppressed">
/// The <c>emit</c> actions that found content in the pending record but an unsatisfied <c>required</c> field.
/// </param>
/// <remarks>
/// <para>
/// Equality is the structural equality of the record. For a failed extraction the counters describe the work done up
/// to the failure.
/// </para>
/// </remarks>
public readonly record struct ExtractStatistics(
	long LinesRead,
	long LinesUnmatched,
	long RuleMatches,
	long RecordsEmitted,
	long RecordsSuppressed);
