// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// Catalogue of the stable diagnostic codes of the importer of the legacy format, with the name of each code.
/// </summary>
/// <remarks>
/// <para>
/// Every code has the form <c>TX3nnn</c>, never changes meaning and is never reused. The range TX3nnn belongs to the
/// importer; the engine catalogue (<see cref="DiagnosticCodes"/>) holds all other numbers and returns no name for these. The
/// numbers TX3001 and TX3027 are intentionally unassigned. Each constant documents the name of its code, its severity and the
/// message template that the importer fills in, where <c>&lt;x&gt;</c> stands for a value.
/// </para>
/// <para>
/// The constants are grouped by the tens digit of the number: TX300n and TX301n are problems of Value lines and state
/// headers, TX302n are problems of rule lines and actions, TX305n are notes about constructs the importer rewrote and TX31nn are
/// problems of the index.
/// </para>
/// </remarks>
internal static class ImportDiagnosticCodes
{
	/// <summary>
	/// <c>ValueAfterState</c> (error): Value lines must come before the first state.
	/// </summary>
	internal const string TX3002 = "TX3002";

	/// <summary>
	/// <c>MalformedValue</c> (error): Expected: Value [options] NAME (regex).
	/// </summary>
	internal const string TX3003 = "TX3003";

	/// <summary>
	/// <c>UnknownValueOption</c> (error): Unknown value option '&lt;word&gt;'; options are Filldown, Fillup, Key, List and Required, separated by commas without spaces.
	/// </summary>
	internal const string TX3004 = "TX3004";

	/// <summary>
	/// <c>DuplicateValueOption</c> (error): Option '&lt;word&gt;' is given twice.
	/// </summary>
	internal const string TX3005 = "TX3005";

	/// <summary>
	/// <c>InvalidValueRegex</c> (error): The value regex must start with a plain capturing group and end with ')', and that group must be balanced.
	/// </summary>
	internal const string TX3006 = "TX3006";

	/// <summary>
	/// <c>DuplicateValue</c> (error): Value '&lt;name&gt;' is declared twice (names are compared ignoring case).
	/// </summary>
	internal const string TX3007 = "TX3007";

	/// <summary>
	/// <c>InvalidValueName</c> (error): '&lt;name&gt;' cannot be used as a field name in a TextExtract template.
	/// </summary>
	internal const string TX3008 = "TX3008";

	/// <summary>
	/// <c>StateHeaderWithoutBlankLine</c> (error): A state header must be separated from the previous state by a blank line.
	/// </summary>
	internal const string TX3010 = "TX3010";

	/// <summary>
	/// <c>InvalidStateHeader</c> (error): '&lt;name&gt;' is not a valid state name.
	/// </summary>
	internal const string TX3011 = "TX3011";

	/// <summary>
	/// <c>DuplicateStateHeader</c> (error): State '&lt;name&gt;' is declared twice.
	/// </summary>
	internal const string TX3012 = "TX3012";

	/// <summary>
	/// <c>ReservedStateWithRules</c> (error): The state '&lt;name&gt;' is reserved and cannot contain rules.
	/// </summary>
	internal const string TX3013 = "TX3013";

	/// <summary>
	/// <c>MissingStartState</c> (error): The template has no 'Start' state.
	/// </summary>
	internal const string TX3014 = "TX3014";

	/// <summary>
	/// <c>StartNotFirst</c> (error): 'Start' must be the first state of the template.
	/// </summary>
	internal const string TX3015 = "TX3015";

	/// <summary>
	/// <c>NoValues</c> (error): The template declares no Value lines.
	/// </summary>
	internal const string TX3016 = "TX3016";

	/// <summary>
	/// <c>RuleOutsideBlock</c> (error): A rule line must follow a state header (or another rule) without a blank line in between.
	/// </summary>
	internal const string TX3020 = "TX3020";

	/// <summary>
	/// <c>MalformedRuleLine</c> (error): A rule line must start with '^' after its indentation.
	/// </summary>
	internal const string TX3021 = "TX3021";

	/// <summary>
	/// <c>MalformedArrow</c> (error): A '-&gt;' preceded by whitespace must be followed by whitespace or the end of the line.
	/// </summary>
	internal const string TX3022 = "TX3022";

	/// <summary>
	/// <c>AmbiguousArrow</c> (error): The rule has several '-&gt;' preceded by whitespace; the action cannot be told apart from the pattern.
	/// </summary>
	internal const string TX3023 = "TX3023";

	/// <summary>
	/// <c>MalformedAction</c> (error): Cannot read the action '&lt;text&gt;'.
	/// </summary>
	internal const string TX3024 = "TX3024";

	/// <summary>
	/// <c>UnsupportedDollar</c> (error): A '$' must be followed by '$' or by '{NAME}', and a reference must not follow a backslash.
	/// </summary>
	internal const string TX3025 = "TX3025";

	/// <summary>
	/// <c>UndeclaredValue</c> (error): Value '&lt;name&gt;' is not declared.
	/// </summary>
	internal const string TX3026 = "TX3026";

	/// <summary>
	/// <c>ContinueWithState</c> (error): Continue cannot be combined with a new state.
	/// </summary>
	internal const string TX3028 = "TX3028";

	/// <summary>
	/// <c>UntranslatablePattern</c> (error): The pattern uses &lt;construct&gt;, which is not translated.
	/// </summary>
	internal const string TX3029 = "TX3029";

	/// <summary>
	/// <c>ArrowKeptAsPattern</c> (warning): '-&gt;' without whitespace before it stays part of the pattern; the rule has no action.
	/// </summary>
	internal const string TX3050 = "TX3050";

	/// <summary>
	/// <c>BraceRewritten</c> (information): '{,&lt;n&gt;}' was rewritten to '{0,&lt;n&gt;}'.
	/// </summary>
	internal const string TX3051 = "TX3051";

	/// <summary>
	/// <c>ValueSuffixRepeated</c> (information): Text after the first group of value '&lt;name&gt;' is repeated after each reference.
	/// </summary>
	internal const string TX3052 = "TX3052";

	/// <summary>
	/// <c>IndexHeaderMissing</c> (error): The first non-comment line must be the column header 'Template, Hostname, Platform, Command'.
	/// </summary>
	internal const string TX3101 = "TX3101";

	/// <summary>
	/// <c>MalformedIndexEntry</c> (error): Expected four fields separated by commas: Template, Hostname, Platform, Command.
	/// </summary>
	internal const string TX3102 = "TX3102";

	/// <summary>
	/// <c>UnsupportedHostname</c> (error): The hostname column '&lt;value&gt;' is not a match-all pattern; hostname filters are not supported.
	/// </summary>
	internal const string TX3103 = "TX3103";

	/// <summary>
	/// <c>InvalidIndexTemplateName</c> (error): '&lt;name&gt;' is not a valid template name.
	/// </summary>
	internal const string TX3104 = "TX3104";

	/// <summary>
	/// <c>InvalidCompletion</c> (error): The command contains an empty, nested or unbalanced '[[ ]]' group.
	/// </summary>
	internal const string TX3105 = "TX3105";

	/// <summary>
	/// <c>UntranslatableIndexPattern</c> (error): The &lt;which&gt; pattern uses &lt;construct&gt;, which is not translated.
	/// </summary>
	internal const string TX3106 = "TX3106";

	/// <summary>
	/// Gets the name of an importer diagnostic code.
	/// </summary>
	/// <param name="code">The diagnostic code, for example <c>TX3003</c>.</param>
	/// <returns>
	/// The name of the code as it appears in the specification (for example <c>MalformedValue</c>), or
	/// <see langword="null"/> when the code is unknown or intentionally unassigned.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="code"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The lookup is a pure table lookup: it consults no culture and allocates nothing beyond the result.
	/// </remarks>
	internal static string? GetName(string code)
	{
		ArgumentNullException.ThrowIfNull(code);

		return code switch
		{
			TX3002 => "ValueAfterState",
			TX3003 => "MalformedValue",
			TX3004 => "UnknownValueOption",
			TX3005 => "DuplicateValueOption",
			TX3006 => "InvalidValueRegex",
			TX3007 => "DuplicateValue",
			TX3008 => "InvalidValueName",
			TX3010 => "StateHeaderWithoutBlankLine",
			TX3011 => "InvalidStateHeader",
			TX3012 => "DuplicateStateHeader",
			TX3013 => "ReservedStateWithRules",
			TX3014 => "MissingStartState",
			TX3015 => "StartNotFirst",
			TX3016 => "NoValues",
			TX3020 => "RuleOutsideBlock",
			TX3021 => "MalformedRuleLine",
			TX3022 => "MalformedArrow",
			TX3023 => "AmbiguousArrow",
			TX3024 => "MalformedAction",
			TX3025 => "UnsupportedDollar",
			TX3026 => "UndeclaredValue",
			TX3028 => "ContinueWithState",
			TX3029 => "UntranslatablePattern",
			TX3050 => "ArrowKeptAsPattern",
			TX3051 => "BraceRewritten",
			TX3052 => "ValueSuffixRepeated",
			TX3101 => "IndexHeaderMissing",
			TX3102 => "MalformedIndexEntry",
			TX3103 => "UnsupportedHostname",
			TX3104 => "InvalidIndexTemplateName",
			TX3105 => "InvalidCompletion",
			TX3106 => "UntranslatableIndexPattern",
			_ => null,
		};
	}
}
