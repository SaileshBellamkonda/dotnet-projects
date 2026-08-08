// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Model;

namespace GoldBull.TextExtract;

/// <summary>
/// The outcome of an extraction: the records, the diagnostics and the statistics.
/// </summary>
/// <remarks>
/// <para>
/// An extraction succeeds when it produced no error diagnostic. A failed extraction (an <c>abort</c> rule, a limit or
/// a timeout) returns no records at all, so that a consumer that forgets to check <see cref="Succeeded"/> cannot
/// mistake partial data for complete data; its statistics, and its trace and drift signals when they were asked for, still
/// describe the work done up to the failure.
/// </para>
/// <para>
/// All lists are read-only for the caller.
/// </para>
/// </remarks>
public sealed class ExtractResult
{
	/// <summary>
	/// Initializes a result.
	/// </summary>
	/// <param name="fieldNames">The field names shared by the records; also the names of a failed run.</param>
	/// <param name="records">The records; empty for a failed run.</param>
	/// <param name="diagnostics">The diagnostics of the run.</param>
	/// <param name="statistics">The statistics of the run.</param>
	internal ExtractResult(
		FieldNameIndex fieldNames,
		IReadOnlyList<ExtractRecord> records,
		IReadOnlyList<Diagnostic> diagnostics,
		ExtractStatistics statistics)
	{
		FieldNames = fieldNames.Names;
		Records = records;
		Diagnostics = diagnostics;
		Statistics = statistics;
		Succeeded = true;
		foreach (Diagnostic diagnostic in diagnostics)
		{
			if (diagnostic.Severity == DiagnosticSeverity.Error)
			{
				Succeeded = false;
				break;
			}
		}
	}

	/// <summary>
	/// Gets a value indicating whether the extraction produced no error diagnostic.
	/// </summary>
	/// <value><see langword="true"/> when the run succeeded; <see langword="false"/> when it failed.</value>
	public bool Succeeded { get; }

	/// <summary>
	/// Gets the declared field names, in declaration order, also when the run failed.
	/// </summary>
	/// <value>A read-only list; for a template set the joined columns.</value>
	public IReadOnlyList<string> FieldNames { get; }

	/// <summary>
	/// Gets the emitted records.
	/// </summary>
	/// <value>A read-only list; empty when the run failed or produced no record.</value>
	public IReadOnlyList<ExtractRecord> Records { get; }

	/// <summary>
	/// Gets the diagnostics of the run.
	/// </summary>
	/// <value>A read-only list; a failed run ends with its error diagnostic.</value>
	public IReadOnlyList<Diagnostic> Diagnostics { get; }

	/// <summary>
	/// Gets the statistics of the run.
	/// </summary>
	/// <value>The counters of the run, which describe the work done up to a failure.</value>
	public ExtractStatistics Statistics { get; }

	/// <summary>
	/// Gets the per-line trace of the run.
	/// </summary>
	/// <value>
	/// <see langword="null"/> unless <see cref="ExtractOptions.Trace"/> was set; a failed run keeps the entries of the lines it
	/// examined.
	/// </value>
	/// <remarks>
	/// <para>
	/// The trace holds device text (the captured values of the input); it must be handled like the input.
	/// </para>
	/// </remarks>
	public ExtractTrace? Trace { get; internal init; }

	/// <summary>
	/// Gets the drift signals of the run.
	/// </summary>
	/// <value>
	/// <see langword="null"/> unless <see cref="ExtractOptions.Drift"/> was set; a failed run keeps the entries it had collected.
	/// </value>
	public ExtractDrift? Drift { get; internal init; }

	/// <summary>
	/// Gets the line of the template of the rule that failed the run.
	/// </summary>
	/// <value>
	/// The 1-based template line of the rule behind <c>TX1001</c> (the <c>abort</c> rule) and <c>TX1005</c> (the rule whose match timed
	/// out); <c>0</c> for every other outcome. A template set reports the line in the template that failed. In a set created with template
	/// names the source of its error diagnostic names that template; in an unnamed set that source is <see langword="null"/>.
	/// </value>
	/// <remarks>
	/// <para>
	/// The line is set whether or not drift signals were asked for, so that a consumer does not have to read the message of a diagnostic,
	/// which holds device text.
	/// </para>
	/// </remarks>
	public int FailureRuleLine { get; internal init; }

	/// <summary>
	/// Gets a value indicating whether a rule matched a line that is not blank.
	/// </summary>
	/// <value>
	/// <see langword="true"/> when at least one rule matched a line that holds a character other than white space. A match of an empty
	/// line or of a line of white space only does not count. A template set answers for its first template, which provides the rows.
	/// A failed run says what it had seen when it failed.
	/// </value>
	public bool MatchedNonBlankLine { get; internal init; }
}
