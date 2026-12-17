// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

public static partial class DiagnosticCodes
{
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
