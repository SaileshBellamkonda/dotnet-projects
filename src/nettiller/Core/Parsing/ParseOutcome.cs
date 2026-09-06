// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// The outcome of <see cref="ICliOutputParser.TryParse"/>.
/// </summary>
/// <param name="Status">The result category.</param>
/// <param name="Records">The records when <paramref name="Status"/> is <see cref="ParseStatus.Parsed"/>; otherwise empty.</param>
/// <param name="Error">A description when parsing did not succeed; <see langword="null"/> for <see cref="ParseStatus.Parsed"/> and <see cref="ParseStatus.Empty"/>.</param>
/// <remarks>
/// <para>
/// Returned by <see cref="ICliOutputParser.TryParse"/>. <see cref="ParseStatus"/> tells which case applies: <see cref="ParseStatus.Parsed"/>, <see cref="ParseStatus.Empty"/>,
/// <see cref="ParseStatus.TemplateNotFound"/>, or <see cref="ParseStatus.Failed"/>. <c>Records</c> is empty unless the status is <see cref="ParseStatus.Parsed"/>.
/// </para>
/// <para>
/// <see cref="Failure"/>, <see cref="Warnings"/>, <see cref="Statistics"/> and <see cref="KeyFields"/> say what happened in codes, numbers and template or field names only, never with text of
/// the output, so they can be logged and returned to a caller. A parser fills what it knows; a parser that knows none of it leaves them as they are.
/// </para>
/// <para>
/// <c>Error</c> can quote a line of the device output and is therefore sensitive; the session stores it in <see cref="CommandResult.ParseError"/> and does not put it
/// into exception messages.
/// </para>
/// </remarks>
public sealed record ParseOutcome(ParseStatus Status, IReadOnlyList<ParsedRecord> Records, string? Error = null)
{
	/// <summary>
	/// Gets where and why the parse failed.
	/// </summary>
	/// <value>
	/// <see langword="null"/> unless the status is <see cref="ParseStatus.Failed"/> and the parser has a diagnostic code for the cause. A failure without one (a template source that cannot be used,
	/// an output without a line) has no value.
	/// </value>
	public ParseFailure? Failure { get; init; }

	/// <summary>
	/// Gets the warnings of the run.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value being set is <see langword="null"/>.</exception>
	/// <value>The warnings in the order the parser found them; empty when there are none and when no template ran.</value>
	public IReadOnlyList<ParseWarning> Warnings
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			field = value;
		}
	} = [];

	/// <summary>
	/// Gets the counters of the run.
	/// </summary>
	/// <value><see langword="null"/> when no template ran, also for a parser that counts nothing.</value>
	public ParseStatistics? Statistics { get; init; }

	/// <summary>
	/// Gets the names of the columns that identify a record.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value being set is <see langword="null"/>.</exception>
	/// <value>
	/// The key columns of the template, written as the keys of <see cref="ParsedRecord.Values"/> are; filled for <see cref="ParseStatus.Parsed"/> and <see cref="ParseStatus.Empty"/>, and empty when
	/// the template declares no key column.
	/// </value>
	public IReadOnlyList<string> KeyFields
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			field = value;
		}
	} = [];
}
