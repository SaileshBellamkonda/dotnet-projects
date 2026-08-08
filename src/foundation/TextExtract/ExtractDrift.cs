// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// Signals that the input no longer fits the templates: the lines that no rule matched and, for a template set, the records of the
/// later templates that no output row takes.
/// </summary>
/// <remarks>
/// <para>
/// The signals hold line numbers, record numbers and template names only, never input text. A stopped or finished run reports only the
/// lines it examined; a failed run keeps the entries it had collected. The dropped records of a set are known only when every template
/// succeeded and the records are joined, and a set of one template drops none. The records of a later template are judged by their keys,
/// so they are reported also when that template adds no column to the set.
/// </para>
/// <para>
/// All lists are read-only for the caller.
/// </para>
/// </remarks>
/// <seealso cref="ExtractOptions.Drift"/>
/// <seealso cref="ExtractResult.Drift"/>
public sealed class ExtractDrift
{
	/// <summary>
	/// Initializes the signals.
	/// </summary>
	/// <param name="unmatchedLines">The unmatched lines; the list is kept as it is, so it must be read-only.</param>
	/// <param name="droppedJoinRecords">The dropped records; the list is kept as it is, so it must be read-only.</param>
	/// <param name="droppedJoinRecordCount">The number of dropped records, whatever the limit of entries.</param>
	/// <param name="isTruncated">Whether an entry of either list is missing because of the limit of entries.</param>
	internal ExtractDrift(
		IReadOnlyList<UnmatchedLine> unmatchedLines,
		IReadOnlyList<DroppedJoinRecord> droppedJoinRecords,
		long droppedJoinRecordCount,
		bool isTruncated)
	{
		UnmatchedLines = unmatchedLines;
		DroppedJoinRecords = droppedJoinRecords;
		DroppedJoinRecordCount = droppedJoinRecordCount;
		IsTruncated = isTruncated;
	}

	/// <summary>
	/// Gets the lines for which no rule fired, in the order they were examined, template by template for a set.
	/// </summary>
	/// <value>A read-only list; <see cref="ExtractStatistics.LinesUnmatched"/> counts all such lines, whatever the limit of entries.</value>
	public IReadOnlyList<UnmatchedLine> UnmatchedLines { get; }

	/// <summary>
	/// Gets the records of the later templates of a set that no output row takes, template by template and record by record.
	/// </summary>
	/// <value>A read-only list; empty for a single template and for a failed run.</value>
	public IReadOnlyList<DroppedJoinRecord> DroppedJoinRecords { get; }

	/// <summary>
	/// Gets the number of records that no output row takes, including those that have no entry because of the limit.
	/// </summary>
	/// <value>The count; <c>0</c> for a single template and for a failed run.</value>
	public long DroppedJoinRecordCount { get; }

	/// <summary>
	/// Gets a value indicating whether a list is missing entries because <see cref="ExtractDriftOptions.MaxEntries"/> was reached.
	/// </summary>
	/// <value><see langword="true"/> when at least one entry of either list was left out.</value>
	public bool IsTruncated { get; }
}
