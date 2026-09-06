// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// Counters of what a parse read and produced, also when it failed.
/// </summary>
/// <param name="LinesRead">The lines of the output the templates examined; the templates of a set each count the lines they examine.</param>
/// <param name="LinesUnmatched">The examined lines that no rule matched.</param>
/// <param name="RuleMatches">The rule firings in total.</param>
/// <param name="RecordsEmitted">The rows the templates added to their output.</param>
/// <param name="RecordsSuppressed">The rows left out because a required field was empty.</param>
/// <remarks>
/// <para>
/// The counters are those of the template engine. For a set of several templates they are the sums over the templates that ran, so <paramref name="RecordsEmitted"/>
/// can be larger than the number of records of the outcome, which are joined.
/// </para>
/// </remarks>
/// <seealso cref="ParseOutcome.Statistics"/>
public sealed record ParseStatistics(long LinesRead, long LinesUnmatched, long RuleMatches, long RecordsEmitted, long RecordsSuppressed);
