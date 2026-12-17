// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

internal static partial class DiagnosticFactory
{
	/// <summary>
	/// Creates the diagnostic for an <c>abort</c> rule that fired; it is positioned at the input line.
	/// </summary>
	/// <param name="line">The 1-based number of the input line.</param>
	/// <param name="ruleLine">The 1-based line of the rule in the template.</param>
	/// <param name="state">The name of the state the rule belongs to.</param>
	/// <param name="text">The text of the <c>abort</c> action, or <see langword="null"/> or empty when it has none.</param>
	/// <param name="lineText">The text of the input line, of which the message shows an excerpt.</param>
	/// <returns>The <c>TX1001</c> diagnostic.</returns>
	internal static Diagnostic Aborted(int line, int ruleLine, string state, string? text, string lineText)
	{
		string detail = string.IsNullOrEmpty(text) ? string.Empty : " (" + TextCutter.Cut(text) + ")";
		string message = "Extraction aborted by the rule at template line " + Format(ruleLine) + " in state '" + TextCutter.Cut(state) + "'" + detail
			+ ": input line " + Format(line) + " is '" + TextCutter.Cut(lineText) + "'.";
		return Create(DiagnosticCodes.TX1001, DiagnosticSeverity.Error, message, line, 0);
	}

	/// <summary>
	/// Creates the diagnostic for an input longer than the input limit.
	/// </summary>
	/// <param name="line">The 1-based number of the input line that exceeded the limit, or <c>0</c> for a text checked as a whole.</param>
	/// <param name="limit">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX1002</c> diagnostic.</returns>
	internal static Diagnostic InputTooLarge(int line, int limit) =>
		Create(DiagnosticCodes.TX1002, DiagnosticSeverity.Error, "The input exceeds " + Format(limit) + " characters.", line, 0);

	/// <summary>
	/// Creates the diagnostic for an input line longer than the line limit.
	/// </summary>
	/// <param name="line">The 1-based number of the input line.</param>
	/// <param name="length">The value that fills the placeholder of the message.</param>
	/// <param name="limit">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX1003</c> diagnostic.</returns>
	internal static Diagnostic LineTooLong(int line, int length, int limit) =>
		Create(DiagnosticCodes.TX1003, DiagnosticSeverity.Error, "Input line " + Format(line) + " has " + Format(length) + " characters; the limit is " + Format(limit) + ".", line, 0);

	/// <summary>
	/// Creates the diagnostic for a line of a reader longer than the line limit; the engine does not as a rule read such a line to
	/// its end, so the message gives no length.
	/// </summary>
	/// <param name="line">The 1-based number of the input line.</param>
	/// <param name="limit">The value that fills both placeholders of the message that name the limit.</param>
	/// <returns>The <c>TX1003</c> diagnostic.</returns>
	internal static Diagnostic ReaderLineTooLong(int line, int limit) =>
		Create(DiagnosticCodes.TX1003, DiagnosticSeverity.Error, "Input line " + Format(line) + " has more than " + Format(limit) + " characters; the limit is " + Format(limit) + ".", line, 0);

	/// <summary>
	/// Creates the diagnostic for an <c>emit</c> that would exceed the record limit.
	/// </summary>
	/// <param name="line">The 1-based number of the input line, or <c>0</c> for the <c>emit</c> of the end-of-input handling.</param>
	/// <param name="limit">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX1004</c> diagnostic.</returns>
	internal static Diagnostic TooManyRecords(int line, int limit) =>
		Create(DiagnosticCodes.TX1004, DiagnosticSeverity.Error, "More than " + Format(limit) + " records were produced.", line, 0);

	/// <summary>
	/// Creates the diagnostic for a regular-expression match that exceeded the match timeout.
	/// </summary>
	/// <param name="line">The 1-based number of the input line.</param>
	/// <param name="ruleLine">The 1-based line of the rule in the template.</param>
	/// <param name="timeout">The match timeout, shown in milliseconds.</param>
	/// <returns>The <c>TX1005</c> diagnostic.</returns>
	internal static Diagnostic MatchTimeout(int line, int ruleLine, TimeSpan timeout) =>
		Create(
			DiagnosticCodes.TX1005,
			DiagnosticSeverity.Error,
			"Matching input line " + Format(line) + " against the rule at template line " + Format(ruleLine) + " exceeded " + FormatMilliseconds(timeout) + " ms.",
			line,
			0);

	/// <summary>
	/// Creates the warning for a successful extraction in which lines were read but no rule fired.
	/// </summary>
	/// <param name="lines">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX1010</c> diagnostic.</returns>
	internal static Diagnostic NoRuleMatched(long lines) =>
		Create(DiagnosticCodes.TX1010, DiagnosticSeverity.Warning, Format(lines) + " lines were read but no rule matched any of them.", 0, 0);

	/// <summary>
	/// Creates the warning for a typed field whose cells hold texts that are not valid for the type; it has no input line.
	/// </summary>
	/// <param name="name">The name of the field.</param>
	/// <param name="count">The number of cells of the result whose text is not valid.</param>
	/// <param name="record">The 1-based number of the first record that holds such a cell.</param>
	/// <param name="type">The type word of the field, in lower case.</param>
	/// <returns>The <c>TX1101</c> diagnostic.</returns>
	internal static Diagnostic InvalidTypedValue(string name, long count, long record, string type) =>
		Create(
			DiagnosticCodes.TX1101,
			DiagnosticSeverity.Warning,
			"Field '" + TextCutter.Cut(name) + "' has " + Format(count) + " values that are not a valid " + type + "; they stay texts, the first in record " + Format(record) + ".",
			0,
			0);

	/// <summary>
	/// Creates the diagnostic for the first cell that is not valid for its type when the extraction is strict; it has no input line.
	/// </summary>
	/// <param name="record">The 1-based number of the record that holds the cell.</param>
	/// <param name="type">The type word of the field, in lower case.</param>
	/// <param name="name">The name of the field.</param>
	/// <returns>The <c>TX1102</c> diagnostic.</returns>
	internal static Diagnostic TypedValueRejected(long record, string type, string name) =>
		Create(
			DiagnosticCodes.TX1102,
			DiagnosticSeverity.Error,
			"Record " + Format(record) + " holds a value that is not a valid " + type + " for field '" + TextCutter.Cut(name) + "'.",
			0,
			0);

	/// <summary>
	/// Creates the warning for an example that expects another number of records than its input gives.
	/// </summary>
	/// <param name="line">The 1-based line of the <c>example</c> keyword.</param>
	/// <param name="column">The 1-based column of the <c>example</c> keyword.</param>
	/// <param name="name">The name of the example.</param>
	/// <param name="expected">The number of <c>expect</c> lines.</param>
	/// <param name="actual">The number of records the input gives.</param>
	/// <returns>The <c>TX1110</c> diagnostic.</returns>
	internal static Diagnostic ExampleRecordCount(int line, int column, string name, int expected, int actual) =>
		Create(
			DiagnosticCodes.TX1110,
			DiagnosticSeverity.Warning,
			"Example '" + TextCutter.Cut(name) + "' expects " + Format(expected) + " records and the input gives " + Format(actual) + ".",
			line,
			column);

	/// <summary>
	/// Creates the warning for the first cell of an example that differs from the expected one.
	/// </summary>
	/// <param name="line">The 1-based line of the <c>example</c> keyword.</param>
	/// <param name="column">The 1-based column of the <c>example</c> keyword.</param>
	/// <param name="name">The name of the example.</param>
	/// <param name="record">The 1-based number of the record.</param>
	/// <param name="field">The name of the field.</param>
	/// <param name="expected">The expected value as it is shown, already shortened.</param>
	/// <param name="actual">The value of the input as it is shown, already shortened.</param>
	/// <returns>The <c>TX1111</c> diagnostic.</returns>
	internal static Diagnostic ExampleCellDiffers(int line, int column, string name, int record, string field, string expected, string actual) =>
		Create(
			DiagnosticCodes.TX1111,
			DiagnosticSeverity.Warning,
			"Example '" + TextCutter.Cut(name) + "': record " + Format(record) + ", field '" + TextCutter.Cut(field) + "' expects " + expected + " and the input gives " + actual + ".",
			line,
			column);

	/// <summary>
	/// Creates the warning for an example whose input could not be extracted.
	/// </summary>
	/// <param name="line">The 1-based line of the <c>example</c> keyword.</param>
	/// <param name="column">The 1-based column of the <c>example</c> keyword.</param>
	/// <param name="name">The name of the example.</param>
	/// <param name="code">The code of the error diagnostic of the extraction.</param>
	/// <returns>The <c>TX1112</c> diagnostic.</returns>
	internal static Diagnostic ExampleRunFailed(int line, int column, string name, string code) =>
		Create(
			DiagnosticCodes.TX1112,
			DiagnosticSeverity.Warning,
			"Example '" + TextCutter.Cut(name) + "': the extraction failed with " + code + ".",
			line,
			column);
}
