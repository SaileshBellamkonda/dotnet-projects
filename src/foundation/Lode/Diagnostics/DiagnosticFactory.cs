// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Diagnostics;

/// <summary>
/// Makes diagnostics from the catalogue of codes.
/// </summary>
internal static class DiagnosticFactory
{
	/// <summary>The number of UTF-16 code units that a placeholder of a message keeps.</summary>
	private const int PLACEHOLDER_LIMIT = 64;

	/// <summary>Makes a diagnostic with the severity and the message of its code.</summary>
	/// <param name="code">A constant of <see cref="DiagnosticCodes"/>.</param>
	/// <param name="line">The 1-based line, or <c>0</c> without a position.</param>
	/// <param name="column">The 1-based column, or <c>0</c> without a position.</param>
	/// <param name="byteOffset">The offset in the input, or <c>-1</c> without a position.</param>
	/// <param name="excerpt">The excerpt of the input, already cut and cleaned.</param>
	/// <param name="source">The name of the document, when known.</param>
	/// <param name="values">The values of the placeholders of the template, in their order. Each is cut and cleaned.</param>
	/// <returns>The diagnostic.</returns>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="code"/> is unknown or <paramref name="values"/> does not match the placeholders.
	/// </exception>
	internal static LodeDiagnostic Create(string code, int line, int column, int byteOffset, string excerpt, string? source, params ReadOnlySpan<string> values)
	{
		(LodeDiagnosticSeverity severity, string template) = Describe(code);
		return new LodeDiagnostic(code, severity, Fill(template, values), line, column, byteOffset, excerpt, Source: source);
	}

	/// <summary>
	/// Cuts text taken from a document to a number of code units, without splitting a surrogate pair, and replaces
	/// control characters, bidirectional control characters and the line and paragraph separators by <c>?</c>.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="limit">The largest number of code units to keep.</param>
	/// <returns>The text that is safe to show.</returns>
	internal static string Clean(ReadOnlySpan<char> text, int limit)
	{
		int length = Math.Min(text.Length, limit);
		if (length > 0 && length < text.Length && char.IsHighSurrogate(text[length - 1]))
		{
			length--;
		}

		char[] cleaned = text[..length].ToArray();
		for (int index = 0; index < cleaned.Length; index++)
		{
			if (char.IsControl(cleaned[index]) || IsBidiControl(cleaned[index]) || cleaned[index] is '\u2028' or '\u2029')
			{
				cleaned[index] = '?';
			}
		}

		return new string(cleaned);
	}

	/// <summary>Gets the text of a number for a message.</summary>
	/// <param name="value">The number.</param>
	/// <returns>The digits, independent of the culture.</returns>
	internal static string Text(long value)
		=> value.ToString(CultureInfo.InvariantCulture);

	/// <summary>Says whether a character is a bidirectional control character.</summary>
	/// <param name="value">The character.</param>
	/// <returns><see langword="true"/> for such a character.</returns>
	internal static bool IsBidiControl(char value)
		=> value is '\u061C' or '\u200E' or '\u200F' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069');

	/// <summary>Gets the severity and the message template of a code.</summary>
	/// <param name="code">A constant of <see cref="DiagnosticCodes"/>.</param>
	/// <returns>The severity and the template, with its placeholders in angle brackets.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="code"/> is no code of the catalogue.</exception>
	internal static (LodeDiagnosticSeverity Severity, string Template) Describe(string code)
		=> code switch
		{
			DiagnosticCodes.GBLD0001 => (LodeDiagnosticSeverity.Error, "invalid UTF-8"),
			DiagnosticCodes.GBLD0002 => (LodeDiagnosticSeverity.Error, "byte order mark is not allowed"),
			DiagnosticCodes.GBLD0003 => (LodeDiagnosticSeverity.Error, "noncharacter <code point>"),
			DiagnosticCodes.GBLD0004 => (LodeDiagnosticSeverity.Error, "control character <code point> is not allowed"),
			DiagnosticCodes.GBLD0005 => (LodeDiagnosticSeverity.Error, "carriage return without line feed"),
			DiagnosticCodes.GBLD0010 => (LodeDiagnosticSeverity.Error, "document is larger than <limit> bytes"),
			DiagnosticCodes.GBLD0011 => (LodeDiagnosticSeverity.Error, "nesting is deeper than <limit>"),
			DiagnosticCodes.GBLD0012 => (LodeDiagnosticSeverity.Error, "more than <limit> values"),
			DiagnosticCodes.GBLD0013 => (LodeDiagnosticSeverity.Error, "string or bytes value is longer than <limit> bytes"),
			DiagnosticCodes.GBLD0014 => (LodeDiagnosticSeverity.Error, "key, label or tag name is longer than <limit> bytes"),
			DiagnosticCodes.GBLD0015 => (LodeDiagnosticSeverity.Error, "number or duration is longer than <limit> characters"),
			DiagnosticCodes.GBLD0016 => (LodeDiagnosticSeverity.Error, "evaluation took more than <limit> steps"),
			DiagnosticCodes.GBLD0017 => (LodeDiagnosticSeverity.Error, "more than <limit> imports"),
			DiagnosticCodes.GBLD0018 => (LodeDiagnosticSeverity.Error, "imports are nested deeper than <limit>"),
			DiagnosticCodes.GBLD0019 => (LodeDiagnosticSeverity.Error, "inputs are larger than <limit> bytes together"),
			DiagnosticCodes.GBLD0020 => (LodeDiagnosticSeverity.Error, "expression or type has more than <limit> operators"),
			DiagnosticCodes.GBLD0021 => (LodeDiagnosticSeverity.Error, "evaluation creates more than <limit> bytes of strings"),
			DiagnosticCodes.GBLD0022 => (LodeDiagnosticSeverity.Error, "pattern is longer than <limit> bytes"),
			DiagnosticCodes.GBLD0023 => (LodeDiagnosticSeverity.Error, "validation took more than <limit> steps"),
			DiagnosticCodes.GBLD0024 => (LodeDiagnosticSeverity.Warning, "more than <limit> diagnostics; the rest are dropped"),
			DiagnosticCodes.GBLD0025 => (LodeDiagnosticSeverity.Error, "resolving took longer than <limit>"),
			DiagnosticCodes.GBLD0026 => (LodeDiagnosticSeverity.Error, "pattern size is larger than <limit>"),
			DiagnosticCodes.GBLD0027 => (LodeDiagnosticSeverity.Error, "more than <limit> patterns"),
			DiagnosticCodes.GBLD0028 => (LodeDiagnosticSeverity.Error, "evaluation is nested deeper than <limit>"),
			DiagnosticCodes.GBLD0029 => (LodeDiagnosticSeverity.Error, "host functions took longer than <limit>"),
			DiagnosticCodes.GBLD0101 => (LodeDiagnosticSeverity.Error, "unexpected character <character>"),
			DiagnosticCodes.GBLD0102 => (LodeDiagnosticSeverity.Error, "string is not terminated"),
			DiagnosticCodes.GBLD0103 => (LodeDiagnosticSeverity.Error, "tab in a quoted string"),
			DiagnosticCodes.GBLD0104 => (LodeDiagnosticSeverity.Error, "invalid escape <escape>"),
			DiagnosticCodes.GBLD0105 => (LodeDiagnosticSeverity.Error, "escape yields an unpaired surrogate or a noncharacter"),
			DiagnosticCodes.GBLD0106 => (LodeDiagnosticSeverity.Error, "raw string is not terminated"),
			DiagnosticCodes.GBLD0107 => (LodeDiagnosticSeverity.Error, "block comment is not terminated"),
			DiagnosticCodes.GBLD0108 => (LodeDiagnosticSeverity.Error, "\"\"\" must be followed by a line ending"),
			DiagnosticCodes.GBLD0109 => (LodeDiagnosticSeverity.Error, "line does not start with the margin"),
			DiagnosticCodes.GBLD0110 => (LodeDiagnosticSeverity.Error, "multi-line string is not terminated"),
			DiagnosticCodes.GBLD0111 => (LodeDiagnosticSeverity.Error, "\"\"\" after other text does not close the string"),
			DiagnosticCodes.GBLD0112 => (LodeDiagnosticSeverity.Error, "invalid number"),
			DiagnosticCodes.GBLD0113 => (LodeDiagnosticSeverity.Error, "invalid duration"),
			DiagnosticCodes.GBLD0114 => (LodeDiagnosticSeverity.Error, "duration is not a whole number of 100 nanosecond ticks"),
			DiagnosticCodes.GBLD0115 => (LodeDiagnosticSeverity.Error, "invalid date, time or timestamp form"),
			DiagnosticCodes.GBLD0116 => (LodeDiagnosticSeverity.Error, "date or time does not exist"),
			DiagnosticCodes.GBLD0117 => (LodeDiagnosticSeverity.Error, "invalid base64"),
			DiagnosticCodes.GBLD0118 => (LodeDiagnosticSeverity.Error, "invalid hexadecimal bytes"),
			DiagnosticCodes.GBLD0201 => (LodeDiagnosticSeverity.Error, "expected <expected>"),
			DiagnosticCodes.GBLD0202 => (LodeDiagnosticSeverity.Error, "unexpected end of input, expected <expected>"),
			DiagnosticCodes.GBLD0203 => (LodeDiagnosticSeverity.Error, "missing separator"),
			DiagnosticCodes.GBLD0204 => (LodeDiagnosticSeverity.Error, "empty entry or element"),
			DiagnosticCodes.GBLD0205 => (LodeDiagnosticSeverity.Error, "whitespace is not allowed around . in a key"),
			DiagnosticCodes.GBLD0206 => (LodeDiagnosticSeverity.Error, "raw and multi-line strings cannot be keys or labels"),
			DiagnosticCodes.GBLD0207 => (LodeDiagnosticSeverity.Error, "a tag takes at most one payload"),
			DiagnosticCodes.GBLD0208 => (LodeDiagnosticSeverity.Error, "binary - needs whitespace, a line ending or a comment on each side"),
			DiagnosticCodes.GBLD0220 => (LodeDiagnosticSeverity.Error, "unknown directive <name>"),
			DiagnosticCodes.GBLD0221 => (LodeDiagnosticSeverity.Error, "directive <name> appears twice"),
			DiagnosticCodes.GBLD0222 => (LodeDiagnosticSeverity.Error, "directive after the first entry"),
			DiagnosticCodes.GBLD0223 => (LodeDiagnosticSeverity.Error, "%lode must be the first directive"),
			DiagnosticCodes.GBLD0224 => (LodeDiagnosticSeverity.Error, "invalid argument of <name>"),
			DiagnosticCodes.GBLD0225 => (LodeDiagnosticSeverity.Error, "version <version> is newer than the reader's <version>"),
			DiagnosticCodes.GBLD0226 => (LodeDiagnosticSeverity.Error, "version <version> has another major version"),
			DiagnosticCodes.GBLD0301 => (LodeDiagnosticSeverity.Error, "<construct> is not allowed in the data profile"),
			DiagnosticCodes.GBLD0302 => (LodeDiagnosticSeverity.Error, "duplicate key <key>"),
			DiagnosticCodes.GBLD0303 => (LodeDiagnosticSeverity.Error, "@<tag> takes one string argument"),
			DiagnosticCodes.GBLD0304 => (LodeDiagnosticSeverity.Error, "invalid argument of @<tag>"),
			DiagnosticCodes.GBLD0305 => (LodeDiagnosticSeverity.Error, "unknown tag @<tag>"),
			DiagnosticCodes.GBLD0306 => (LodeDiagnosticSeverity.Error, "tag @<tag> is not registered for <type>"),
			DiagnosticCodes.GBLD0307 => (LodeDiagnosticSeverity.Error, "<type> needs a tag"),
			DiagnosticCodes.GBLD0308 => (LodeDiagnosticSeverity.Error, "value does not fit <type>"),
			DiagnosticCodes.GBLD0309 => (LodeDiagnosticSeverity.Error, "invalid JSON: <reason>"),
			DiagnosticCodes.GBLD0310 => (LodeDiagnosticSeverity.Error, "string cannot be written: <code point>"),
			DiagnosticCodes.GBLD0401 => (LodeDiagnosticSeverity.Error, "unknown name <name>"),
			DiagnosticCodes.GBLD0402 => (LodeDiagnosticSeverity.Error, "reference cycle: <names>"),
			DiagnosticCodes.GBLD0403 => (LodeDiagnosticSeverity.Error, "operator <operator> does not apply to <kinds>"),
			DiagnosticCodes.GBLD0404 => (LodeDiagnosticSeverity.Error, "unknown function <name>"),
			DiagnosticCodes.GBLD0405 => (LodeDiagnosticSeverity.Error, "function <name> is not allowed by this program"),
			DiagnosticCodes.GBLD0406 => (LodeDiagnosticSeverity.Error, "invalid arguments of <name>"),
			DiagnosticCodes.GBLD0407 => (LodeDiagnosticSeverity.Error, "arithmetic error: <reason>"),
			DiagnosticCodes.GBLD0408 => (LodeDiagnosticSeverity.Error, "no member or element <name>"),
			DiagnosticCodes.GBLD0409 => (LodeDiagnosticSeverity.Error, "... does not apply to <kind>"),
			DiagnosticCodes.GBLD0410 => (LodeDiagnosticSeverity.Error, "import <reference> cannot be resolved"),
			DiagnosticCodes.GBLD0411 => (LodeDiagnosticSeverity.Error, "import cycle: <references>"),
			DiagnosticCodes.GBLD0412 => (LodeDiagnosticSeverity.Error, "invalid pattern <pattern>"),
			DiagnosticCodes.GBLD0413 => (LodeDiagnosticSeverity.Error, "import <reference> is blocked by policy"),
			DiagnosticCodes.GBLD0414 => (LodeDiagnosticSeverity.Error, "name <name> is declared twice"),
			DiagnosticCodes.GBLD0415 => (LodeDiagnosticSeverity.Error, "function <name> failed or returned an invalid value"),
			DiagnosticCodes.GBLD0501 => (LodeDiagnosticSeverity.Error, "expected <type>, found <kind>"),
			DiagnosticCodes.GBLD0502 => (LodeDiagnosticSeverity.Error, "<value> is outside <range>"),
			DiagnosticCodes.GBLD0503 => (LodeDiagnosticSeverity.Error, "<value> does not match <pattern>"),
			DiagnosticCodes.GBLD0504 => (LodeDiagnosticSeverity.Error, "length <length> is outside <range>"),
			DiagnosticCodes.GBLD0505 => (LodeDiagnosticSeverity.Error, "field <name> is required"),
			DiagnosticCodes.GBLD0506 => (LodeDiagnosticSeverity.Error, "unknown field <name>"),
			DiagnosticCodes.GBLD0507 => (LodeDiagnosticSeverity.Error, "rule failed: <rule>"),
			DiagnosticCodes.GBLD0508 => (LodeDiagnosticSeverity.Error, "value matches none of <alternatives>"),
			DiagnosticCodes.GBLD0509 => (LodeDiagnosticSeverity.Error, "tag @<tag> is not one of <tags>"),
			DiagnosticCodes.GBLD0510 => (LodeDiagnosticSeverity.Error, "type <name> is not found"),
			DiagnosticCodes.GBLD0511 => (LodeDiagnosticSeverity.Error, "schema <reference> cannot be resolved"),
			DiagnosticCodes.GBLD0512 => (LodeDiagnosticSeverity.Error, "schema <reference> is blocked by policy"),
			DiagnosticCodes.GBLD0513 => (LodeDiagnosticSeverity.Error, "schema content does not match its sha256 pin"),
			DiagnosticCodes.GBLD0514 => (LodeDiagnosticSeverity.Error, "schema is larger than <limit> bytes"),
			DiagnosticCodes.GBLD0515 => (LodeDiagnosticSeverity.Warning, "%schema is ignored here"),
			DiagnosticCodes.GBLD0516 => (LodeDiagnosticSeverity.Error, "type <name> refers to itself without passing through data"),
			DiagnosticCodes.GBLD0517 => (LodeDiagnosticSeverity.Error, "range <range> is empty"),
			DiagnosticCodes.GBLD0518 => (LodeDiagnosticSeverity.Error, "invalid type term: <reason>"),
			DiagnosticCodes.GBLD0519 => (LodeDiagnosticSeverity.Error, "default of <name> completes itself without end"),
			DiagnosticCodes.GBLD0520 => (LodeDiagnosticSeverity.Error, "<value> must not equal <literal>"),
			DiagnosticCodes.GBLD0601 => (LodeDiagnosticSeverity.Warning, "bidirectional control character <code point>"),
			DiagnosticCodes.GBLD0602 => (LodeDiagnosticSeverity.Warning, "version <version> is newer than the reader's; parsed leniently"),
			DiagnosticCodes.GBLD0701 => (LodeDiagnosticSeverity.Error, "type <type> is not supported"),
			DiagnosticCodes.GBLD0702 => (LodeDiagnosticSeverity.Error, "invalid registry: <reason>"),
			DiagnosticCodes.GBLD0703 => (LodeDiagnosticSeverity.Error, "registry file <path> is missing, out of date or not needed"),
			_ => throw new ArgumentException("The code is not in the catalogue.", nameof(code)),
		};

	private static string Fill(string template, ReadOnlySpan<string> values)
	{
		StringBuilder message = new();
		int used = 0;
		int copied = 0;
		for (int open = template.IndexOf('<', StringComparison.Ordinal); open >= 0; open = template.IndexOf('<', copied))
		{
			int close = template.IndexOf('>', open);
			if (used == values.Length)
			{
				throw new ArgumentException("The message has more placeholders than there are values.", nameof(values));
			}

			string value = values[used++];
			message.Append(template, copied, open - copied).Append(Clean(value, PLACEHOLDER_LIMIT));
			if (value.Length > PLACEHOLDER_LIMIT)
			{
				message.Append("...");
			}

			copied = close + 1;
		}

		return used == values.Length
			? message.Append(template, copied, template.Length - copied).ToString()
			: throw new ArgumentException("The message has fewer placeholders than there are values.", nameof(values));
	}
}
