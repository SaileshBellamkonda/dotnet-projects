// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Tests of the named pattern fragments of format version 3: the declaration line <c>fragment NAME `pattern`</c>, the reference
/// <c>{{@NAME}}</c> in the patterns of fragments, fields and rules, the expansion, the checks with their diagnostics (<c>TX07nn</c>),
/// and the proof that versions 1 and 2 read the same texts as before.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines.")]
public sealed partial class FragmentTests
{
	private const string HEADER = "textextract 3";

	private const string ADDRESS_TEMPLATE =
		"textextract 3\n"
		+ "fragment octet `\\d{1,3}`\n"
		+ "fragment ip `(?:{{@octet}}\\.){3}{{@octet}}`\n"
		+ "field SRC `{{@ip}}`\n"
		+ "field DST `{{@ip}}`\n"
		+ "state S\n"
		+ "  match `{{SRC}}\\s+->\\s+{{DST}}$` then emit\n";

	private const string EXPANDED_ADDRESS = "(?:(?:(?:\\d{1,3})\\.){3}(?:\\d{1,3}))";

	/// <summary>Reading diagnostics as <c>CODE line:column Severity</c>, so that the warning is told apart from the errors.</summary>
	private static string[] Findings(TemplateParseResult result) =>
		[.. result.Diagnostics.Select(static diagnostic => Position(diagnostic) + " " + diagnostic.Severity)];

	private static string Error(string position) => position + " Error";

	private static string Warning(string position) => position + " Warning";

	/// <summary>The template of the specification table: the inserted lines stand between the header and the field of the base template.</summary>
	private static string Inserted(params ReadOnlySpan<string> lines)
	{
		List<string> all = [HEADER, .. lines, "field OK `y`", "state S", "  match `{{OK}}`"];
		return Lines([.. all]);
	}

	private static void AssertFindings(string source, TemplateOptions? options = null, params IReadOnlyList<string> expected)
	{
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		Assert.Equal(expected, Findings(result));
		AssertOutcome(result);
	}

	private static string Message(string source, string code, TemplateOptions? options = null) =>
		Single(TextExtractTemplate.Parse(source, options), code).Message;

	private static string Records(string template, string input)
	{
		ExtractResult result = ParseValid(template).Extract(input);
		Assert.True(result.Succeeded);
		return string.Join(
			"|",
			result.Records.Select(static record => string.Join(",", Enumerable.Range(0, record.Count).Select(i => record.FieldNames[i] + "=" + record[i].Text))));
	}

	/// <summary>The two-address vector reads clean, expands into the pattern of the two fields and extracts the addresses.</summary>
	[Fact]
	public void Parse_FragmentsUsedByFields_ExpandIntoTheFieldPatterns()
	{
		// Arrange & Act
		TextExtractTemplate template = ParseClean(ADDRESS_TEMPLATE);

		// Assert
		Assert.Equal(3, template.FormatVersion);
		Assert.Equal(EXPANDED_ADDRESS, template.Fields[0].Pattern);
		Assert.Equal(EXPANDED_ADDRESS, template.Fields[1].Pattern);
		Assert.Equal("SRC=10.0.0.1,DST=10.0.0.2", Records(ADDRESS_TEMPLATE, "10.0.0.1 -> 10.0.0.2\n"));
	}

	/// <summary>A field without a reference keeps the pattern as written.</summary>
	[Fact]
	public void Parse_FieldWithoutAReference_KeepsThePatternAsWritten()
	{
		// Arrange & Act
		TextExtractTemplate template = ParseClean(Lines(HEADER, "fragment w `x`", "field A `a{2}[{{@w]`", "state S", "  match `{{A}} {{@w}}`"));

		// Assert
		Assert.Equal("a{2}[{{@w]", template.Fields[0].Pattern);
	}

	/// <summary>A fragment is a non-capturing group: a rule may use it any number of times, and it captures nothing.</summary>
	[Fact]
	public void Parse_RuleUsingAFragmentTwice_IsValidAndCapturesNothing()
	{
		// Arrange
		string template = ADDRESS_TEMPLATE.Replace("  match `{{SRC}}\\s+->\\s+{{DST}}$` then emit\n", "  match `{{@ip}} {{@ip}} {{SRC}}$` then emit\n", StringComparison.Ordinal);

		// Act & Assert
		TemplateParseResult result = TextExtractTemplate.Parse(template);
		Assert.Equal(["TX0112 5:7 Warning"], Findings(result));
		Assert.Equal("SRC=3.3.3.3,DST=", Records(template, "1.1.1.1 2.2.2.2 3.3.3.3\n"));
	}

	/// <summary>A quantifier after a reference applies to the whole group of the fragment, and an alternation stays inside it.</summary>
	[Fact]
	public void Extract_QuantifierAfterAReference_AppliesToTheWholeFragment()
	{
		// Arrange
		const string TEMPLATE = "textextract 3\nfragment ab `a|b`\nfield F `\\d`\nstate S\n  match `{{@ab}}+x{{F}}$` then emit\n";

		// Act & Assert
		Assert.Equal("F=1", Records(TEMPLATE, "abbax1\n"));
		Assert.Equal(string.Empty, Records(TEMPLATE, "xx1\n"));
		Assert.Equal(string.Empty, Records(TEMPLATE, "abcx1\n"));
	}

	/// <summary>An inline option inside a fragment does not reach the text after the reference.</summary>
	[Fact]
	public void Extract_InlineOptionInAFragment_StaysInsideIt()
	{
		// Arrange
		const string TEMPLATE = "textextract 3\nfragment k `(?i)host`\nfield F `[a-z]+`\nstate S\n  match `{{@k}} {{F}} end$` then emit\n";

		// Act & Assert
		Assert.Equal("F=a", Records(TEMPLATE, "HOST a end\n"));
		Assert.Equal(string.Empty, Records(TEMPLATE, "host a END\n"));
	}

	/// <summary>A field or a state may be named <c>fragment</c> in a template of version 3: the word is a keyword at the start of a line only.</summary>
	[Fact]
	public void Parse_FieldAndStateNamedFragment_AreValid()
	{
		// Arrange & Act
		TextExtractTemplate template = ParseClean(Lines(HEADER, "field fragment `y`", "state fragment", "  match `{{fragment}}`"));

		// Assert
		Assert.Equal(["fragment"], template.FieldNames);
		Assert.Equal(["fragment"], template.StateNames);
	}

	/// <summary>The word <c>fragment</c> is not reserved in the older versions either.</summary>
	/// <param name="version">The format version.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public void Parse_FieldAndStateNamedFragmentInAnOlderVersion_AreValid(int version)
	{
		// Arrange & Act
		TextExtractTemplate template = ParseClean(Lines("textextract " + Inv(version), "field fragment `y`", "state fragment", "  match `{{fragment}}`"));

		// Assert
		Assert.Equal(["fragment"], template.FieldNames);
	}

	/// <summary>Fragment names and field names are separate namespaces.</summary>
	[Fact]
	public void Parse_FragmentAndFieldOfTheSameName_BothExist()
	{
		// Arrange
		const string TEMPLATE = "textextract 3\nfragment VLAN `\\d+`\nfield VLAN `v`\nstate S\n  match `{{VLAN}}{{@VLAN}}$` then emit\n";

		// Act & Assert
		_ = ParseClean(TEMPLATE);
		Assert.Equal("VLAN=v", Records(TEMPLATE, "v12\n"));
	}

	/// <summary>A fragment may be declared between the fields and the end-of-input policy.</summary>
	[Fact]
	public void Parse_FragmentAmongFieldsAndAtEnd_IsAccepted()
	{
		// Arrange & Act
		_ = ParseClean(Lines(HEADER, "field A `a`", "at-end discard", "fragment w `x`", "state S", "  match `{{A}}{{@w}}`"));
	}

	/// <summary>A fragment may use an earlier fragment, and the reference counts as a use.</summary>
	[Fact]
	public void Parse_FragmentUsingAnEarlierFragment_IsAccepted()
	{
		// Arrange
		string source = Lines(HEADER, "fragment a `x`", "fragment b `{{@a}}y`", "field F `{{@b}}`", "state S", "  match `{{F}}$` then emit");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal("(?:(?:x)y)", template.Fields[0].Pattern);
		Assert.Equal("F=xy", Records(source, "xy\n"));
	}

	/// <summary>The references inside a character class, after a backslash, and in the texts that are not patterns are not references.</summary>
	[Fact]
	public void Parse_ReferencesThatAreNotScanned_AreOrdinaryText()
	{
		// Arrange
		string source = Lines(
			HEADER,
			"field A `[{{@x]`",
			"field B `\\{{@nope}}`",
			"field C `c` collect placeholder \"{{@nope}}\"",
			"field D `d` default \"{{@nope}}\"",
			"state S",
			"  match `{{A}}{{B}}{{C}}{{D}}` then abort \"{{@nope}}\"",
			"example \"e\"",
			"  input `{{@nope}}`");

		// Act & Assert
		_ = ParseClean(source);
	}

	/// <summary>Each row of the table of the specification: one or two inserted lines and the diagnostics.</summary>
	/// <param name="first">The first inserted line.</param>
	/// <param name="second">The second inserted line, or the empty text.</param>
	/// <param name="expected">The diagnostics, joined by <c>|</c>.</param>
	[Theory]
	[InlineData("fragment w `x`", "", "TX0710 2:10 Warning")]
	[InlineData("fragment", "", "TX0701 2:1 Error")]
	[InlineData("fragment w", "", "TX0701 2:1 Error")]
	[InlineData("fragment w \"x\"", "", "TX0701 2:1 Error")]
	[InlineData("fragment `x` w", "", "TX0701 2:1 Error")]
	[InlineData("fragment w `x` y", "", "TX0710 2:10 Warning|TX0012 2:16 Error")]
	[InlineData("fragment 1w `x`", "", "TX0703 2:10 Error")]
	[InlineData("fragment w-1 `x`", "", "TX0703 2:10 Error")]
	[InlineData("fragment key `x`", "", "TX0111 2:10 Error")]
	[InlineData("fragment default `x`", "", "TX0111 2:10 Error")]
	[InlineData("fragment w `x`", "fragment W `x`", "TX0710 2:10 Warning|TX0704 3:10 Error")]
	[InlineData("fragment w `x`", "fragment w `x`", "TX0710 2:10 Warning|TX0704 3:10 Error")]
	[InlineData("fragment w ``", "", "TX0710 2:10 Warning|TX0705 2:12 Error")]
	[InlineData("fragment w `(`", "", "TX0710 2:10 Warning|TX0706 2:12 Error")]
	[InlineData("fragment w `a)|(b`", "", "TX0710 2:10 Warning|TX0706 2:12 Error")]
	[InlineData("fragment w `(?x)a#`", "", "TX0710 2:10 Warning|TX0706 2:12 Error")]
	[InlineData("fragment w `(?<n>x)`", "", "TX0710 2:10 Warning|TX0304 2:12 Error")]
	[InlineData("fragment w `{{OK}}`", "", "TX0710 2:10 Warning|TX0707 2:12 Error")]
	[InlineData("fragment w `{{@w}}`", "", "TX0708 2:12 Error")]
	[InlineData("fragment w `{{@ x}}`", "", "TX0710 2:10 Warning|TX0305 2:12 Error")]
	[InlineData("fragment w `{{@}}`", "", "TX0710 2:10 Warning|TX0305 2:12 Error")]
	[InlineData("fragment w `{{@1}}`", "", "TX0710 2:10 Warning|TX0305 2:12 Error")]
	[InlineData("fragment w `{{@x}`", "", "TX0710 2:10 Warning|TX0305 2:12 Error")]
	[InlineData("fragment w `{{@nope}}`", "", "TX0710 2:10 Warning|TX0708 2:12 Error")]
	[InlineData("field A `{{@nope}}`", "", "TX0112 2:7 Warning|TX0708 2:9 Error")]
	[InlineData("field A `{{@w}}`", "fragment w `x`", "TX0112 2:7 Warning|TX0708 2:9 Error")]
	[InlineData("fragment a `{{@b}}`", "fragment b `x`", "TX0710 2:10 Warning|TX0708 2:12 Error")]
	[InlineData("fragment W `x`", "field A `{{@w}}`", "TX0710 2:10 Warning|TX0112 3:7 Warning|TX0708 3:9 Error")]
	public void Parse_RowOfTheFragmentTable_GivesItsDiagnostics(string first, string second, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(second);
		ArgumentNullException.ThrowIfNull(expected);
		string source = second.Length == 0 ? Inserted(first) : Inserted(first, second);

		// Act & Assert
		AssertFindings(source, null, expected.Split('|'));
	}

	/// <summary>The first problem of a literal, left to right, ends its examination.</summary>
	/// <param name="line">The inserted line.</param>
	/// <param name="expected">The diagnostics, joined by <c>|</c>.</param>
	[Theory]
	[InlineData("field A `{{@nope}}{{ x}}`", "TX0112 2:7 Warning|TX0708 2:9 Error")]
	[InlineData("field A `{{ x}}{{@nope}}`", "TX0112 2:7 Warning|TX0305 2:9 Error")]
	[InlineData("field A `{{OK}}{{@nope}}`", "TX0112 2:7 Warning|TX0308 2:9 Error")]
	[InlineData("field A `{{@nope}}{{OK}}`", "TX0112 2:7 Warning|TX0708 2:9 Error")]
	public void Parse_SeveralProblemsInOneLiteral_ReportTheFirstFromTheLeft(string line, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expected);

		// Act & Assert
		AssertFindings(Inserted(line), null, expected.Split('|'));
	}

	/// <summary>The same rule applies to a rule: a field problem and a fragment problem are reported in the order of the pattern.</summary>
	/// <param name="pattern">The rule pattern.</param>
	/// <param name="code">The code reported.</param>
	[Theory]
	[InlineData("{{@nope}}{{NO}}{{OK}}", "TX0708")]
	[InlineData("{{NO}}{{@nope}}{{OK}}", "TX0306")]
	[InlineData("{{OK}}{{OK}}{{@nope}}", "TX0307")]
	[InlineData("{{@nope}}{{OK}}{{OK}}", "TX0708")]
	[InlineData("{{@ x}}{{@nope}}", "TX0305")]
	public void Parse_SeveralProblemsInOneRule_ReportTheFirstFromTheLeft(string pattern, string code)
	{
		// Arrange
		string source = Lines(HEADER, "field OK `y`", "state S", "  match `" + pattern + "`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.Equal([code + " 4:9 Error"], Findings(result).Where(static finding => !finding.StartsWith("TX0112", StringComparison.Ordinal)).ToArray());
	}

	/// <summary>The malformed double brace of a field pattern is TX0305 in version 3, and stays TX0308 in versions 1 and 2.</summary>
	/// <param name="version">The format version.</param>
	/// <param name="pattern">The field pattern.</param>
	/// <param name="code">The code expected.</param>
	[Theory]
	[InlineData(1, "{{ x}}", "TX0308")]
	[InlineData(2, "{{ x}}", "TX0308")]
	[InlineData(3, "{{ x}}", "TX0305")]
	[InlineData(1, "{{@w}}", "TX0308")]
	[InlineData(2, "{{@w}}", "TX0308")]
	[InlineData(3, "{{OK}}", "TX0308")]
	[InlineData(2, "{{OK}}", "TX0308")]
	public void Parse_DoubleBraceInAFieldPattern_IsReportedByTheVersion(int version, string pattern, string code)
	{
		// Arrange
		string source = Lines("textextract " + Inv(version), "field A `" + pattern + "`", "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.Equal(["TX0112 2:7 Warning", code + " 2:9 Error"], Findings(result));
	}

	/// <summary>In versions 1 and 2 a <c>{{@</c> of a rule is the malformed reference it was, with the message of those versions.</summary>
	/// <param name="version">The format version.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public void Parse_FragmentReferenceInARuleOfAnOlderVersion_IsAMalformedReference(int version)
	{
		// Arrange
		string source = Lines("textextract " + Inv(version), "field OK `y`", "state S", "  match `{{@w}}{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.Equal(["TX0305 4:9 Error"], Findings(result));
		Assert.Equal("'{{' must start a reference of the form {{NAME}}; write \\{ for a literal brace.", Assert.Single(result.Diagnostics).Message);
	}

	/// <summary>The fragment line is an unknown keyword before version 3.</summary>
	/// <param name="version">The format version.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public void Parse_FragmentLineInAnOlderVersion_IsAnUnknownKeyword(int version)
	{
		// Arrange
		string source = Lines("textextract " + Inv(version), "fragment w `x`", "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.Equal(["TX0011 2:1 Error"], Findings(result));
	}

	/// <summary>A fragment after the first state is refused at the keyword.</summary>
	[Fact]
	public void Parse_FragmentAfterTheFirstState_IsRefused()
	{
		// Arrange
		string source = Lines(HEADER, "field OK `y`", "state S", "fragment w `x`", "  match `{{OK}}`");

		// Act & Assert
		AssertFindings(source, null, Error("TX0702 4:1"));
		Assert.Equal("Fragments must be declared before the first state.", Message(source, "TX0702"));
	}

	/// <summary>A fragment after an example is refused like any other directive that cannot follow an example.</summary>
	[Fact]
	public void Parse_FragmentAfterAnExample_IsRefused()
	{
		// Arrange
		string source = Lines(HEADER, "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "fragment w `x`");

		// Act & Assert
		AssertFindings(source, null, Error("TX0510 6:1"));
		Assert.Equal("A fragment line cannot follow an example.", Message(source, "TX0510"));
	}

	/// <summary>The messages of the new codes are those of the specification.</summary>
	[Fact]
	public void Parse_FragmentDiagnostics_CarryTheirMessages()
	{
		// Arrange & Act & Assert
		Assert.Equal("A fragment line must be: fragment NAME `pattern`.", Message(Inserted("fragment w"), "TX0701"));
		Assert.Equal("'1w' is not a valid fragment name: use letters, digits and underscores, do not start with a digit, at most 64 characters.", Message(Inserted("fragment 1w `x`"), "TX0703"));
		Assert.Equal("Fragment 'W' duplicates the fragment declared at line 2 (names are compared ignoring case).", Message(Inserted("fragment w `x`", "fragment W `x`"), "TX0704"));
		Assert.Equal("A fragment pattern must not be empty.", Message(Inserted("fragment w ``"), "TX0705"));
		Assert.Equal("The fragment cannot be compiled (Insufficient closing parentheses at offset 1).", Message(Inserted("fragment w `(`"), "TX0706"));
		Assert.Equal("A fragment cannot reference fields.", Message(Inserted("fragment w `{{OK}}`"), "TX0707"));
		Assert.Equal("Fragment 'nope' is not declared on an earlier line.", Message(Inserted("fragment w `{{@nope}}`"), "TX0708"));
		Assert.Equal("Fragment 'w' is never referenced.", Message(Inserted("fragment w `x`"), "TX0710"));
	}

	/// <summary>The messages that name the second form of a reference, or the fragments, are those of version 3.</summary>
	[Fact]
	public void Parse_SharedCodesInVersion3_CarryTheVersion3Messages()
	{
		// Arrange
		TemplateOptions tight = Limited(TemplateLimits.Default with { MaxExpandedPatternChars = 4 });

		// Act & Assert
		Assert.Equal(
			"'{{' must start a reference of the form {{NAME}} or {{@NAME}}; write \\{ for a literal brace.",
			Message(Lines(HEADER, "field OK `y`", "state S", "  match `{{ x}}{{OK}}`"), "TX0305"));
		Assert.Equal(
			"The pattern has 8 characters after fragments and field patterns are inserted; the limit is 4.",
			Message(Lines(HEADER, "field OK `y`", "state S", "  match `{{OK}}`"), "TX0303", tight));
		Assert.Equal(
			"'zz' is not a field option; the options are carry, backfill, collect, required, key, placeholder, as and default.",
			Message(Lines(HEADER, "field OK `y` zz", "state S", "  match `{{OK}}`"), "TX0105"));
	}
}
