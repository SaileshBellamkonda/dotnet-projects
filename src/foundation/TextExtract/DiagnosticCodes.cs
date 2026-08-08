// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// Catalogue of the stable diagnostic codes produced by the TextExtract engine and its template-set, catalog and library
/// types, with the name of each code.
/// </summary>
/// <remarks>
/// <para>
/// Every code has the form <c>TXnnnn</c>, never changes meaning and is never reused. The number TX2017 is intentionally
/// unassigned. Each constant documents the name of its code, its severity and the message template that the engine
/// fills in, where <c>&lt;x&gt;</c> stands for a value.
/// </para>
/// <para>
/// The constants are grouped by the hundreds digit of the number: TX00nn and TX01nn are lexical and declaration
/// problems of a template, TX02nn are problems of states and rules, TX03nn are problems of patterns, TX04nn are problems
/// of the type of a field and TX05nn are problems of the embedded examples (both format version 2 or later), TX07nn are problems of fragments and of the <c>default</c> option (format version 3), TX06nn are the findings of the template linter (<see cref="TemplateLinter"/>), TX10nn and TX11nn
/// are run-time and example-check diagnostics and TX20nn are template-set, catalog and library diagnostics. The number TX0502 is
/// intentionally unassigned: example names need not be unique, so no code names a repeated name. The range TX3nnn is reserved for the diagnostics of the converter application's importer of the
/// legacy format, which owns those codes and their names; this catalogue does not know them and
/// <see cref="GetName(string)"/> returns <see langword="null"/> for them.
/// </para>
/// </remarks>
/// <seealso cref="Diagnostic"/>
public static class DiagnosticCodes
{
	/// <summary>
	/// <c>TextTooLarge</c> (error): The text has &lt;length&gt; characters; the limit is &lt;limit&gt;.
	/// </summary>
	public const string TX0001 = "TX0001";

	/// <summary>
	/// <c>MissingHeader</c> (error): The first directive must be 'textextract 1', 'textextract 2' or 'textextract 3'.
	/// </summary>
	public const string TX0002 = "TX0002";

	/// <summary>
	/// <c>UnsupportedVersion</c> (error): Format version '&lt;version&gt;' is not supported; this engine reads versions 1 to 3.
	/// </summary>
	public const string TX0003 = "TX0003";

	/// <summary>
	/// <c>InvalidCharacter</c> (error): Unexpected character '&lt;char&gt;' (U+&lt;code&gt;); patterns go in backticks and strings in double quotes.
	/// </summary>
	public const string TX0004 = "TX0004";

	/// <summary>
	/// <c>ControlCharacter</c> (error): Control character U+&lt;code&gt; is not allowed in a pattern or string.
	/// </summary>
	public const string TX0005 = "TX0005";

	/// <summary>
	/// <c>UnterminatedPattern</c> (error): The pattern starting here is not closed by a backtick on the same line.
	/// </summary>
	public const string TX0006 = "TX0006";

	/// <summary>
	/// <c>UnterminatedString</c> (error): The string starting here is not closed by a double quote on the same line.
	/// </summary>
	public const string TX0007 = "TX0007";

	/// <summary>
	/// <c>InvalidStringEscape</c> (error): Only \" and \\ may follow a backslash in a string.
	/// </summary>
	public const string TX0008 = "TX0008";

	/// <summary>
	/// <c>DuplicateHeader</c> (error): The header '&lt;header&gt;' appears more than once.
	/// </summary>
	public const string TX0009 = "TX0009";

	/// <summary>
	/// <c>ExpectedKeyword</c> (error): A line must start with a keyword: &lt;keywords&gt;.
	/// </summary>
	public const string TX0010 = "TX0010";

	/// <summary>
	/// <c>UnknownKeyword</c> (error): Unknown keyword '&lt;word&gt;'.
	/// </summary>
	public const string TX0011 = "TX0011";

	/// <summary>
	/// <c>UnexpectedToken</c> (error): Unexpected '&lt;text&gt;'; the line should end here.
	/// </summary>
	public const string TX0012 = "TX0012";

	/// <summary>
	/// <c>FieldAfterState</c> (error): Fields must be declared before the first state.
	/// </summary>
	public const string TX0101 = "TX0101";

	/// <summary>
	/// <c>MalformedField</c> (error): Expected: field NAME PATTERN [options].
	/// </summary>
	public const string TX0102 = "TX0102";

	/// <summary>
	/// <c>InvalidFieldName</c> (error): '&lt;name&gt;' is not a valid field name: use letters, digits and underscores, do not start with a digit, at most &lt;limit&gt; characters.
	/// </summary>
	public const string TX0103 = "TX0103";

	/// <summary>
	/// <c>DuplicateField</c> (error): Field '&lt;name&gt;' duplicates the field declared at line &lt;first&gt; (names are compared ignoring case).
	/// </summary>
	public const string TX0104 = "TX0104";

	/// <summary>
	/// <c>UnknownFieldOption</c> (error): '&lt;word&gt;' is not a field option; the options are carry, backfill, collect, required, key and placeholder. In a template of format version 2 the message ends: ..., key, placeholder and as. In version 3 it ends: ..., key, placeholder, as and default.
	/// </summary>
	public const string TX0105 = "TX0105";

	/// <summary>
	/// <c>DuplicateFieldOption</c> (error): Option '&lt;word&gt;' is given twice.
	/// </summary>
	public const string TX0106 = "TX0106";

	/// <summary>
	/// <c>PlaceholderNeedsText</c> (error): 'placeholder' must be followed by a double-quoted string.
	/// </summary>
	public const string TX0107 = "TX0107";

	/// <summary>
	/// <c>IncompatibleOptions</c> (error): '&lt;a&gt;' cannot be combined with '&lt;b&gt;'.
	/// </summary>
	public const string TX0108 = "TX0108";

	/// <summary>
	/// <c>NoFields</c> (error): The template declares no fields.
	/// </summary>
	public const string TX0109 = "TX0109";

	/// <summary>
	/// <c>TooManyFields</c> (error): More than &lt;limit&gt; fields are declared.
	/// </summary>
	public const string TX0110 = "TX0110";

	/// <summary>
	/// <c>ReservedName</c> (error): '&lt;name&gt;' is a reserved word and cannot be used as a name.
	/// </summary>
	public const string TX0111 = "TX0111";

	/// <summary>
	/// <c>UnusedField</c> (warning): Field '&lt;name&gt;' is never referenced by a rule; its value is always empty. For a field with a non-empty default the message ends: its value is always its default.
	/// </summary>
	public const string TX0112 = "TX0112";

	/// <summary>
	/// <c>EmptyFieldPattern</c> (error): A field pattern must not be empty.
	/// </summary>
	public const string TX0113 = "TX0113";

	/// <summary>
	/// <c>MalformedAtEnd</c> (error): Expected: at-end emit  or  at-end discard.
	/// </summary>
	public const string TX0114 = "TX0114";

	/// <summary>
	/// <c>DuplicateAtEnd</c> (error): at-end is already set at line &lt;first&gt;.
	/// </summary>
	public const string TX0115 = "TX0115";

	/// <summary>
	/// <c>MalformedState</c> (error): Expected: state NAME.
	/// </summary>
	public const string TX0201 = "TX0201";

	/// <summary>
	/// <c>InvalidStateName</c> (error): '&lt;name&gt;' is not a valid state name: use letters, digits and underscores, at most &lt;limit&gt; characters.
	/// </summary>
	public const string TX0202 = "TX0202";

	/// <summary>
	/// <c>DuplicateState</c> (error): State '&lt;name&gt;' is already declared at line &lt;first&gt;.
	/// </summary>
	public const string TX0203 = "TX0203";

	/// <summary>
	/// <c>NoStates</c> (error): The template declares no states.
	/// </summary>
	public const string TX0204 = "TX0204";

	/// <summary>
	/// <c>TooManyStates</c> (error): More than &lt;limit&gt; states are declared.
	/// </summary>
	public const string TX0205 = "TX0205";

	/// <summary>
	/// <c>UnreachableState</c> (warning): State '&lt;name&gt;' is never the target of goto and is not the first state.
	/// </summary>
	public const string TX0206 = "TX0206";

	/// <summary>
	/// <c>RuleOutsideState</c> (error): A match line must follow a state line.
	/// </summary>
	public const string TX0210 = "TX0210";

	/// <summary>
	/// <c>MalformedRule</c> (error): Expected: match PATTERN [then ACTION, ACTION, ...].
	/// </summary>
	public const string TX0211 = "TX0211";

	/// <summary>
	/// <c>ExpectedThen</c> (error): Expected 'then' before the actions.
	/// </summary>
	public const string TX0212 = "TX0212";

	/// <summary>
	/// <c>UnknownAction</c> (error): Unknown action '&lt;word&gt;'; actions are emit, reset, reset-all, fall-through, goto, stop, finish and abort.
	/// </summary>
	public const string TX0213 = "TX0213";

	/// <summary>
	/// <c>MissingGotoTarget</c> (error): goto must be followed by a state name.
	/// </summary>
	public const string TX0214 = "TX0214";

	/// <summary>
	/// <c>MalformedActionList</c> (error): Actions are separated by single commas and the list must not end with a comma.
	/// </summary>
	public const string TX0215 = "TX0215";

	/// <summary>
	/// <c>ConflictingActions</c> (error): '&lt;a&gt;' conflicts with '&lt;b&gt;': a rule has at most one record action (emit, reset, reset-all) and at most one flow action (fall-through, goto, stop, finish, abort).
	/// </summary>
	public const string TX0216 = "TX0216";

	/// <summary>
	/// <c>AbortCombined</c> (error): abort cannot be combined with other actions.
	/// </summary>
	public const string TX0217 = "TX0217";

	/// <summary>
	/// <c>TooManyRules</c> (error): More than &lt;limit&gt; rules are declared.
	/// </summary>
	public const string TX0218 = "TX0218";

	/// <summary>
	/// <c>TooManyRulesInState</c> (error): State '&lt;name&gt;' has more than &lt;limit&gt; rules.
	/// </summary>
	public const string TX0219 = "TX0219";

	/// <summary>
	/// <c>UnknownState</c> (error): State '&lt;name&gt;' is not declared.
	/// </summary>
	public const string TX0220 = "TX0220";

	/// <summary>
	/// <c>InvalidPattern</c> (error): The pattern cannot be compiled (&lt;reason&gt;).
	/// </summary>
	public const string TX0301 = "TX0301";

	/// <summary>
	/// <c>PatternTooLong</c> (error): The pattern has &lt;length&gt; characters; the limit is &lt;limit&gt;.
	/// </summary>
	public const string TX0302 = "TX0302";

	/// <summary>
	/// <c>ExpandedPatternTooLong</c> (error): The pattern has &lt;length&gt; characters after field patterns are inserted; the limit is &lt;limit&gt;. In format version 3 it reads: ... after fragments and field patterns are inserted.
	/// </summary>
	public const string TX0303 = "TX0303";

	/// <summary>
	/// <c>ForeignCapture</c> (error): The pattern defines a capture group named '&lt;name&gt;'; only {{NAME}} references may capture.
	/// </summary>
	public const string TX0304 = "TX0304";

	/// <summary>
	/// <c>MalformedReference</c> (error): '{{' must start a reference of the form {{NAME}}; write \{ for a literal brace. In format version 3 it reads: ... of the form {{NAME}} or {{@NAME}}.
	/// </summary>
	public const string TX0305 = "TX0305";

	/// <summary>
	/// <c>UnknownFieldReference</c> (error): Field '&lt;name&gt;' is not declared.
	/// </summary>
	public const string TX0306 = "TX0306";

	/// <summary>
	/// <c>DuplicateReference</c> (error): Field '&lt;name&gt;' is referenced twice in one pattern.
	/// </summary>
	public const string TX0307 = "TX0307";

	/// <summary>
	/// <c>ReferenceInFieldPattern</c> (error): A field pattern cannot reference other fields.
	/// </summary>
	public const string TX0308 = "TX0308";

	/// <summary>
	/// <c>InvalidFieldPattern</c> (error): The field pattern cannot be compiled (&lt;reason&gt;).
	/// </summary>
	public const string TX0309 = "TX0309";

	/// <summary>
	/// <c>BacktrackingRule</c> (information): This rule runs on the backtracking engine because its pattern uses a construct the non-backtracking engine does not support.
	/// </summary>
	public const string TX0310 = "TX0310";

	/// <summary>
	/// <c>ScreenlessRuleRejected</c> (error): This rule has no screen and screens are required: &lt;reason&gt;. Reported only when <see cref="TemplateOptions.RequireScreens"/> is set.
	/// </summary>
	public const string TX0311 = "TX0311";

	/// <summary>
	/// <c>BacktrackingRiskRejected</c> (error): This rule is rejected because its pattern may backtrack catastrophically: &lt;reason&gt;. Reported only when <see cref="TemplateOptions.RejectBacktrackingRisk"/> is set. The reason is a risk that the check found, or that it cannot examine the pattern.
	/// </summary>
	public const string TX0312 = "TX0312";

	/// <summary>
	/// <c>UnknownFieldType</c> (error): '&lt;word&gt;' is not a field type; the types are int, uint, bool, ipv4, ipv6, mac, duration and bytes. In format version 3 the message ends: ..., duration, bytes, decimal, cidr4 and cidr6.
	/// </summary>
	public const string TX0401 = "TX0401";

	/// <summary>
	/// <c>TypeNeedsName</c> (error): 'as' must be followed by a type name.
	/// </summary>
	public const string TX0402 = "TX0402";

	/// <summary>
	/// <c>MalformedExample</c> (error): Expected: example "NAME".
	/// </summary>
	public const string TX0501 = "TX0501";

	/// <summary>
	/// <c>ClauseOutsideExample</c> (error): An input or expect line must follow an example line.
	/// </summary>
	public const string TX0503 = "TX0503";

	/// <summary>
	/// <c>MalformedInput</c> (error): Expected: input `TEXT`.
	/// </summary>
	public const string TX0504 = "TX0504";

	/// <summary>
	/// <c>MalformedExpectation</c> (error): Expected: expect NAME VALUE[, NAME VALUE ...]; a VALUE is an integer, true, false or a "string".
	/// </summary>
	public const string TX0505 = "TX0505";

	/// <summary>
	/// <c>MalformedCellList</c> (error): Cells are separated by single commas, and the line must not start or end with a comma.
	/// </summary>
	public const string TX0506 = "TX0506";

	/// <summary>
	/// <c>UnknownExampleField</c> (error): Field '&lt;name&gt;' is not declared.
	/// </summary>
	public const string TX0507 = "TX0507";

	/// <summary>
	/// <c>DuplicateExampleCell</c> (error): Field '&lt;name&gt;' is given twice in one expect line; only a list field takes several items.
	/// </summary>
	public const string TX0508 = "TX0508";

	/// <summary>
	/// <c>InvalidExampleValue</c> (error): The text for field '&lt;name&gt;' is not a valid &lt;type&gt;.
	/// </summary>
	public const string TX0509 = "TX0509";

	/// <summary>
	/// <c>DirectiveAfterExamples</c> (error): A &lt;keyword&gt; line cannot follow an example.
	/// </summary>
	public const string TX0510 = "TX0510";

	/// <summary>
	/// <c>StateNeverEntered</c> (warning): State '&lt;name&gt;' can never be entered: every goto that names it is in a state that can never be entered.
	/// </summary>
	public const string TX0601 = "TX0601";

	/// <summary>
	/// <c>FieldNeverRecorded</c> (warning): Field '&lt;name&gt;' is never recorded: every rule that references it is in a state that can never be entered or aborts the extraction.
	/// </summary>
	public const string TX0602 = "TX0602";

	/// <summary>
	/// <c>DuplicateRule</c> (warning): This rule repeats the rule at line &lt;line&gt; of state '&lt;state&gt;': same pattern and same actions.
	/// </summary>
	public const string TX0603 = "TX0603";

	/// <summary>
	/// <c>BacktrackingRisk</c> (warning): The pattern of this rule may backtrack catastrophically: &lt;reason&gt;.
	/// </summary>
	public const string TX0604 = "TX0604";

	/// <summary>
	/// <c>StateNameDiffersInCase</c> (information): State '&lt;name&gt;' differs only in case from state '&lt;other&gt;' declared earlier; state names are case-sensitive, so they are two states.
	/// </summary>
	public const string TX0605 = "TX0605";

	/// <summary>
	/// <c>VersionTwoKeywordName</c> (information): &lt;kind&gt; '&lt;name&gt;' is spelled like a keyword of format version 2; the name stays valid, but another name avoids confusion if the template moves to format version 2.
	/// </summary>
	public const string TX0606 = "TX0606";

	/// <summary>
	/// <c>DeadRuleAfterCatchAll</c> (information): This rule can never fire: the rule at line &lt;line&gt; of state '&lt;state&gt;' matches every line and does not fall through.
	/// </summary>
	public const string TX0607 = "TX0607";

	/// <summary>
	/// <c>CarryEmitsAtEnd</c> (information): Field '&lt;name&gt;' is carried, the pending record is emitted at the end of the input and no field is required, so a record that holds only carried values can be emitted.
	/// </summary>
	public const string TX0608 = "TX0608";

	/// <summary>
	/// <c>TypeNeverConverts</c> (information): The pattern of field '&lt;name&gt;' cannot match any text of type &lt;type&gt;, so no captured text of the field has a typed value.
	/// </summary>
	public const string TX0609 = "TX0609";

	/// <summary>
	/// <c>MalformedFragment</c> (error): A fragment line must be: fragment NAME `pattern`.
	/// </summary>
	public const string TX0701 = "TX0701";

	/// <summary>
	/// <c>FragmentAfterState</c> (error): Fragments must be declared before the first state.
	/// </summary>
	public const string TX0702 = "TX0702";

	/// <summary>
	/// <c>InvalidFragmentName</c> (error): '&lt;name&gt;' is not a valid fragment name: use letters, digits and underscores, do not start with a digit, at most &lt;limit&gt; characters.
	/// </summary>
	public const string TX0703 = "TX0703";

	/// <summary>
	/// <c>DuplicateFragment</c> (error): Fragment '&lt;name&gt;' duplicates the fragment declared at line &lt;first&gt; (names are compared ignoring case).
	/// </summary>
	public const string TX0704 = "TX0704";

	/// <summary>
	/// <c>EmptyFragmentPattern</c> (error): A fragment pattern must not be empty.
	/// </summary>
	public const string TX0705 = "TX0705";

	/// <summary>
	/// <c>InvalidFragmentPattern</c> (error): The fragment cannot be compiled (&lt;reason&gt;).
	/// </summary>
	public const string TX0706 = "TX0706";

	/// <summary>
	/// <c>FieldReferenceInFragment</c> (error): A fragment cannot reference fields.
	/// </summary>
	public const string TX0707 = "TX0707";

	/// <summary>
	/// <c>UnknownFragment</c> (error): Fragment '&lt;name&gt;' is not declared on an earlier line.
	/// </summary>
	public const string TX0708 = "TX0708";

	/// <summary>
	/// <c>UnusedFragment</c> (warning): Fragment '&lt;name&gt;' is never referenced.
	/// </summary>
	public const string TX0710 = "TX0710";

	/// <summary>
	/// <c>DefaultNeedsText</c> (error): 'default' must be followed by a double-quoted string.
	/// </summary>
	public const string TX0711 = "TX0711";

	/// <summary>
	/// <c>InvalidDefaultValue</c> (error): The default of field '&lt;name&gt;' is not a valid &lt;type&gt;.
	/// </summary>
	public const string TX0712 = "TX0712";

	/// <summary>
	/// <c>Aborted</c> (error): Extraction aborted by the rule at template line &lt;ruleLine&gt; in state '&lt;state&gt;'&lt;text&gt;: input line &lt;line&gt; is '&lt;excerpt&gt;'.
	/// </summary>
	public const string TX1001 = "TX1001";

	/// <summary>
	/// <c>InputTooLarge</c> (error): The input exceeds &lt;limit&gt; characters.
	/// </summary>
	public const string TX1002 = "TX1002";

	/// <summary>
	/// <c>LineTooLong</c> (error): Input line &lt;line&gt; has &lt;length&gt; characters; the limit is &lt;limit&gt;. For a line of a
	/// reader, whose length is not reported, &lt;length&gt; reads "more than &lt;limit&gt;".
	/// </summary>
	public const string TX1003 = "TX1003";

	/// <summary>
	/// <c>TooManyRecords</c> (error): More than &lt;limit&gt; records were produced.
	/// </summary>
	public const string TX1004 = "TX1004";

	/// <summary>
	/// <c>MatchTimeout</c> (error): Matching input line &lt;line&gt; against the rule at template line &lt;ruleLine&gt; exceeded &lt;timeout&gt; ms.
	/// </summary>
	public const string TX1005 = "TX1005";

	/// <summary>
	/// <c>NoRuleMatched</c> (warning): &lt;lines&gt; lines were read but no rule matched any of them.
	/// </summary>
	public const string TX1010 = "TX1010";

	/// <summary>
	/// <c>InvalidTypedValue</c> (warning): Field '&lt;name&gt;' has &lt;count&gt; values that are not a valid &lt;type&gt;; they stay texts, the first in record &lt;record&gt;.
	/// </summary>
	public const string TX1101 = "TX1101";

	/// <summary>
	/// <c>TypedValueRejected</c> (error): Record &lt;record&gt; holds a value that is not a valid &lt;type&gt; for field '&lt;name&gt;'.
	/// </summary>
	public const string TX1102 = "TX1102";

	/// <summary>
	/// <c>ExampleRecordCount</c> (warning): Example '&lt;name&gt;' expects &lt;expected&gt; records and the input gives &lt;actual&gt;.
	/// </summary>
	public const string TX1110 = "TX1110";

	/// <summary>
	/// <c>ExampleCellDiffers</c> (warning): Example '&lt;name&gt;': record &lt;n&gt;, field '&lt;field&gt;' expects &lt;expected&gt; and the input gives &lt;actual&gt;.
	/// </summary>
	public const string TX1111 = "TX1111";

	/// <summary>
	/// <c>ExampleRunFailed</c> (warning): Example '&lt;name&gt;': the extraction failed with &lt;code&gt;.
	/// </summary>
	public const string TX1112 = "TX1112";

	/// <summary>
	/// <c>EmptySet</c> (error): A template set needs at least one template.
	/// </summary>
	public const string TX2001 = "TX2001";

	/// <summary>
	/// <c>SetMissingKey</c> (error): Template '&lt;name&gt;' declares no key field, but sets of several templates join their rows on key fields.
	/// </summary>
	public const string TX2002 = "TX2002";

	/// <summary>
	/// <c>SetKeyMismatch</c> (error): Template '&lt;name&gt;' has key fields (&lt;keys&gt;) that differ from those of '&lt;first&gt;' (&lt;firstKeys&gt;).
	/// </summary>
	public const string TX2003 = "TX2003";

	/// <summary>
	/// <c>SetDuplicateColumn</c> (warning): Field '&lt;name&gt;' of template '&lt;template&gt;' is hidden by the field of the same name in an earlier template.
	/// </summary>
	public const string TX2004 = "TX2004";

	/// <summary>
	/// <c>CatalogMissingHeader</c> (error): The first directive must be 'catalog 1'.
	/// </summary>
	public const string TX2010 = "TX2010";

	/// <summary>
	/// <c>CatalogUnsupportedVersion</c> (error): Catalog format version '&lt;version&gt;' is not supported; this engine reads version 1.
	/// </summary>
	public const string TX2011 = "TX2011";

	/// <summary>
	/// <c>MalformedEntry</c> (error): Expected: entry PLATFORM-PATTERN COMMAND-PATTERN uses TEMPLATE[, TEMPLATE ...].
	/// </summary>
	public const string TX2012 = "TX2012";

	/// <summary>
	/// <c>InvalidEntryPattern</c> (error): The &lt;which&gt; pattern cannot be compiled (&lt;reason&gt;).
	/// </summary>
	public const string TX2013 = "TX2013";

	/// <summary>
	/// <c>UnknownTemplate</c> (error): Template '&lt;name&gt;' was not found by the template source.
	/// </summary>
	public const string TX2014 = "TX2014";

	/// <summary>
	/// <c>TemplateFailed</c> (error): Template '&lt;name&gt;' has errors; see the diagnostics with that source.
	/// </summary>
	public const string TX2015 = "TX2015";

	/// <summary>
	/// <c>TooManyEntries</c> (error): More than &lt;limit&gt; entries are declared.
	/// </summary>
	public const string TX2016 = "TX2016";

	/// <summary>
	/// Gets the name of a diagnostic code.
	/// </summary>
	/// <param name="code">The diagnostic code, for example <c>TX0104</c>.</param>
	/// <returns>
	/// The name of the code as it appears in the specification (for example <c>DuplicateField</c>), or
	/// <see langword="null"/> when the code is unknown or intentionally unassigned.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="code"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The lookup is a pure table lookup: it consults no culture and allocates nothing beyond the result.
	/// </remarks>
	public static string? GetName(string code)
	{
		ArgumentNullException.ThrowIfNull(code);

		return code switch
		{
			TX0001 => "TextTooLarge",
			TX0002 => "MissingHeader",
			TX0003 => "UnsupportedVersion",
			TX0004 => "InvalidCharacter",
			TX0005 => "ControlCharacter",
			TX0006 => "UnterminatedPattern",
			TX0007 => "UnterminatedString",
			TX0008 => "InvalidStringEscape",
			TX0009 => "DuplicateHeader",
			TX0010 => "ExpectedKeyword",
			TX0011 => "UnknownKeyword",
			TX0012 => "UnexpectedToken",
			TX0101 => "FieldAfterState",
			TX0102 => "MalformedField",
			TX0103 => "InvalidFieldName",
			TX0104 => "DuplicateField",
			TX0105 => "UnknownFieldOption",
			TX0106 => "DuplicateFieldOption",
			TX0107 => "PlaceholderNeedsText",
			TX0108 => "IncompatibleOptions",
			TX0109 => "NoFields",
			TX0110 => "TooManyFields",
			TX0111 => "ReservedName",
			TX0112 => "UnusedField",
			TX0113 => "EmptyFieldPattern",
			TX0114 => "MalformedAtEnd",
			TX0115 => "DuplicateAtEnd",
			TX0201 => "MalformedState",
			TX0202 => "InvalidStateName",
			TX0203 => "DuplicateState",
			TX0204 => "NoStates",
			TX0205 => "TooManyStates",
			TX0206 => "UnreachableState",
			TX0210 => "RuleOutsideState",
			TX0211 => "MalformedRule",
			TX0212 => "ExpectedThen",
			TX0213 => "UnknownAction",
			TX0214 => "MissingGotoTarget",
			TX0215 => "MalformedActionList",
			TX0216 => "ConflictingActions",
			TX0217 => "AbortCombined",
			TX0218 => "TooManyRules",
			TX0219 => "TooManyRulesInState",
			TX0220 => "UnknownState",
			TX0301 => "InvalidPattern",
			TX0302 => "PatternTooLong",
			TX0303 => "ExpandedPatternTooLong",
			TX0304 => "ForeignCapture",
			TX0305 => "MalformedReference",
			TX0306 => "UnknownFieldReference",
			TX0307 => "DuplicateReference",
			TX0308 => "ReferenceInFieldPattern",
			TX0309 => "InvalidFieldPattern",
			TX0310 => "BacktrackingRule",
			TX0311 => "ScreenlessRuleRejected",
			TX0312 => "BacktrackingRiskRejected",
			TX0401 => "UnknownFieldType",
			TX0402 => "TypeNeedsName",
			TX0501 => "MalformedExample",
			TX0503 => "ClauseOutsideExample",
			TX0504 => "MalformedInput",
			TX0505 => "MalformedExpectation",
			TX0506 => "MalformedCellList",
			TX0507 => "UnknownExampleField",
			TX0508 => "DuplicateExampleCell",
			TX0509 => "InvalidExampleValue",
			TX0510 => "DirectiveAfterExamples",
			TX0601 => "StateNeverEntered",
			TX0602 => "FieldNeverRecorded",
			TX0603 => "DuplicateRule",
			TX0604 => "BacktrackingRisk",
			TX0605 => "StateNameDiffersInCase",
			TX0606 => "VersionTwoKeywordName",
			TX0607 => "DeadRuleAfterCatchAll",
			TX0608 => "CarryEmitsAtEnd",
			TX0609 => "TypeNeverConverts",
			TX0701 => "MalformedFragment",
			TX0702 => "FragmentAfterState",
			TX0703 => "InvalidFragmentName",
			TX0704 => "DuplicateFragment",
			TX0705 => "EmptyFragmentPattern",
			TX0706 => "InvalidFragmentPattern",
			TX0707 => "FieldReferenceInFragment",
			TX0708 => "UnknownFragment",
			TX0710 => "UnusedFragment",
			TX0711 => "DefaultNeedsText",
			TX0712 => "InvalidDefaultValue",
			TX1001 => "Aborted",
			TX1002 => "InputTooLarge",
			TX1003 => "LineTooLong",
			TX1004 => "TooManyRecords",
			TX1005 => "MatchTimeout",
			TX1010 => "NoRuleMatched",
			TX1101 => "InvalidTypedValue",
			TX1102 => "TypedValueRejected",
			TX1110 => "ExampleRecordCount",
			TX1111 => "ExampleCellDiffers",
			TX1112 => "ExampleRunFailed",
			TX2001 => "EmptySet",
			TX2002 => "SetMissingKey",
			TX2003 => "SetKeyMismatch",
			TX2004 => "SetDuplicateColumn",
			TX2010 => "CatalogMissingHeader",
			TX2011 => "CatalogUnsupportedVersion",
			TX2012 => "MalformedEntry",
			TX2013 => "InvalidEntryPattern",
			TX2014 => "UnknownTemplate",
			TX2015 => "TemplateFailed",
			TX2016 => "TooManyEntries",
			_ => null,
		};
	}
}
