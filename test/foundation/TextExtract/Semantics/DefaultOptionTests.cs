// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Semantics;

/// <summary>
/// Tests of the scalar <c>default</c> option of format version 3: its reading with the codes <c>TX0106</c>, <c>TX0108</c>,
/// <c>TX0711</c> and <c>TX0712</c>, and its effect on the records, the examples and the sets of a template.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class DefaultOptionTests
{
	private const string VRF_TEMPLATE = """
		textextract 3
		field IF `\S+`
		field VRF `\S+` default "global"
		state S
			match `{{IF}}(?:\s+{{VRF}})?$` then emit
		example "default"
			input `Gi0/1`
			expect IF "Gi0/1"
		""";

	private static string[] Findings(string source)
	{
		TemplateParseResult result = TextExtractTemplate.Parse(Fence(source));
		return [.. result.Diagnostics.Select(static diagnostic => Position(diagnostic) + " " + diagnostic.Severity)];
	}

	private static TemplateParseResult Read(string line, string version = "3") =>
		TextExtractTemplate.Parse(Lines("textextract " + version, line, "state S", "  match `{{A}}`"));

	private static string[] Rows(TemplateParseResult result) => [.. result.Diagnostics.Select(Position)];

	private static void AssertRecords(string template, string input, string records, ExtractStatistics statistics) =>
		AssertSuccess(Compile(template).Extract(Fence(input)), records, statistics);

	/// <summary>The default fills the cell that stayed empty, and a captured text keeps its text.</summary>
	[Fact]
	public void Extract_EmptyCellOfAFieldWithADefault_GivesTheDefault()
	{
		AssertRecords(
			VRF_TEMPLATE,
			"""
			Gi0/1
			Gi0/2 blue
			""",
			"""
			{"IF": "Gi0/1", "VRF": "global"}
			{"IF": "Gi0/2", "VRF": "blue"}
			""",
			Stats(2, 0, 2, 2, 0));
	}

	/// <summary>A capture that is empty is as empty as a cell never assigned.</summary>
	[Fact]
	public void Extract_EmptyCapture_GivesTheDefault()
	{
		AssertRecords(
			"""
			textextract 3
			field A `\S*` default "x"
			field K `k`
			state S
				match `{{K}}{{A}}$` then emit
			""",
			"k",
			"""
			{"A": "x", "K": "k"}
			""",
			Stats(1, 0, 1, 1, 0));
	}

	/// <summary>The default is not content: an empty line that matches gives no record.</summary>
	[Fact]
	public void Extract_RecordWithoutContent_IsNotEmittedForItsDefault()
	{
		AssertRecords(
			"""
			textextract 3
			field A `a` default "x"
			state S
				match `{{A}}?$` then emit
			""",
			"\n",
			string.Empty,
			Stats(1, 0, 1, 0, 0));
	}

	/// <summary>The default is applied after back-filling, so it never replaces a value that a later line gives.</summary>
	[Fact]
	public void Extract_BackfillFieldWithADefault_PrefersTheBackfilledText()
	{
		AssertRecords(
			"""
			textextract 3
			field HOST `\S+` backfill default "?"
			field PORT `\d+`
			state S
				match `port {{PORT}}$` then emit
				match `host {{HOST}}$`
			""",
			"""
			port 1
			host a
			port 2
			port 3
			""",
			"""
			{"HOST": "a", "PORT": "1"}
			{"HOST": "a", "PORT": "2"}
			{"HOST": "?", "PORT": "3"}
			""",
			Stats(4, 0, 4, 3, 0));
	}

	/// <summary>
	/// The default is applied to the rows only: a carried cell stays empty until it is assigned, so an emit with nothing assigned
	/// gives no record.
	/// </summary>
	[Fact]
	public void Extract_CarryFieldWithADefault_DoesNotCarryTheDefault()
	{
		AssertRecords(
			"""
			textextract 3
			field C `\S+` carry default "z"
			field R `\d+`
			at-end discard
			state S
				match `emit$` then emit
				match `c {{C}}$`
				match `row {{R}}$` then emit
			""",
			"""
			emit
			row 1
			emit
			c y
			row 2
			row 3
			""",
			"""
			{"C": "z", "R": "1"}
			{"C": "y", "R": "2"}
			{"C": "y", "R": "3"}
			""",
			Stats(6, 0, 6, 3, 0));
	}

	/// <summary>The record that the end of the input emits gets the default as well.</summary>
	[Fact]
	public void Extract_RecordEmittedAtTheEnd_GetsTheDefault()
	{
		AssertRecords(
			"""
			textextract 3
			field K `\d+`
			field D `d` default "none"
			state S
				match `{{K}}$`
			""",
			"7",
			"""
			{"K": "7", "D": "none"}
			""",
			Stats(1, 0, 1, 1, 0));
	}

	/// <summary>The empty default changes nothing.</summary>
	[Fact]
	public void Extract_EmptyDefault_LeavesTheCellEmpty()
	{
		AssertRecords(
			"""
			textextract 3
			field K `\d+`
			field D `d` default ""
			state S
				match `{{K}}(?:{{D}})?$` then emit
			""",
			"7",
			"""
			{"K": "7", "D": ""}
			""",
			Stats(1, 0, 1, 1, 0));
	}

	/// <summary>A typed field converts the default like any captured text, and no warning is raised.</summary>
	[Fact]
	public void Extract_TypedFieldWithADefault_HasTheTypedValueOfTheDefault()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 3
			field NAME `\S+`
			field MTU `\d+` as int default "1500"
			state S
				match `{{NAME}}(?:\s+{{MTU}})?$` then emit
			""");

		// Act
		ExtractResult result = template.Extract("a\nb 9000\n", ExtractOptions.Default with { StrictTypes = true });

		// Assert
		Assert.True(result.Succeeded);
		Assert.Empty(result.Diagnostics);
		Assert.Equal("1500", result.Records[0]["MTU"].Text);
		Assert.True(result.Records[0]["MTU"].TryGetInt64(out long first));
		Assert.Equal(1500, first);
		Assert.True(result.Records[1]["MTU"].TryGetInt64(out long second));
		Assert.Equal(9000, second);
	}

	/// <summary>A default is given to every input form, a reader and an asynchronous reader included.</summary>
	[Fact]
	public void Extract_ThroughEveryInputForm_AppliesTheDefault()
	{
		// Arrange
		TextExtractTemplate template = Compile(VRF_TEMPLATE);

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			Assert.Equal("global", Assert.Single(RunForm(template, "Gi0/1\n", form).Records)["VRF"].Text);
		}
	}

	/// <summary>Each template of a set applies its own defaults to its own records before the join; a base row without a partner keeps the empty text.</summary>
	[Fact]
	public void Extract_SetWithDefaults_AppliesThemBeforeTheJoin()
	{
		// Arrange
		TextExtractTemplate first = Compile(
			"""
			textextract 3
			field ID `\d+` key
			state S
				match `id {{ID}}$` then emit
			""");
		TextExtractTemplate second = Compile(
			"""
			textextract 3
			field ID `\d+` key
			field MTU `\d+` as int default "1500"
			state S
				match `mtu {{ID}}(?:\s+{{MTU}})?$` then emit
			""");
		TemplateSetResult created = TemplateSet.Create("set", [first, second], ["a", "b"]);
		Assert.True(created.Succeeded);

		// Act
		ExtractResult result = created.Set!.Extract("id 1\nid 2\nmtu 1\n");

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(
			[
				"{\"ID\": \"1\", \"MTU\": \"1500\"}",
				"{\"ID\": \"2\", \"MTU\": \"\"}",
			],
			Render(result));
		Assert.True(result.Records[0]["MTU"].TryGetInt64(out long mtu));
		Assert.Equal(1500, mtu);
	}

	/// <summary>An example that leaves out a field with a default, or names it empty, expects the default.</summary>
	/// <param name="expectation">The text of the expect line after <c>expect IF "Gi0/1"</c>.</param>
	[Theory]
	[InlineData("")]
	[InlineData(", VRF \"\"")]
	[InlineData(", VRF \"global\"")]
	public void CheckExamples_ExpectingTheDefault_Passes(string expectation)
	{
		// Arrange
		TextExtractTemplate template = Compile(VRF_TEMPLATE.Replace("expect IF \"Gi0/1\"", "expect IF \"Gi0/1\"" + expectation, StringComparison.Ordinal));

		// Act & Assert
		Assert.Empty(template.CheckExamples());
	}

	/// <summary>A difference from the default is reported with the default as the expected value.</summary>
	/// <param name="expectation">The text of the expect line after <c>expect IF "Gi0/1"</c>.</param>
	/// <param name="shown">The expected value as the message shows it.</param>
	[Theory]
	[InlineData("", "\"global\"")]
	[InlineData(", VRF \"\"", "\"global\"")]
	[InlineData(", VRF \"red\"", "\"red\"")]
	public void CheckExamples_ACapturedValueUnlikeTheExpected_ShowsTheDefaultAsExpected(string expectation, string shown)
	{
		// Arrange
		TextExtractTemplate template = Compile(VRF_TEMPLATE
			.Replace("input `Gi0/1`", "input `Gi0/1 blue`", StringComparison.Ordinal)
			.Replace("expect IF \"Gi0/1\"", "expect IF \"Gi0/1\"" + expectation, StringComparison.Ordinal));

		// Act
		Diagnostic failure = Assert.Single(template.CheckExamples());

		// Assert
		Assert.Equal(DiagnosticCodes.TX1111, failure.Code);
		Assert.EndsWith("field 'VRF' expects " + shown + " and the input gives \"blue\".", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>A typed field with a default expects it in text and in the typed form.</summary>
	[Fact]
	public void CheckExamples_TypedFieldWithADefault_ExpectsTheDefault()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 3
			field NAME `\S+`
			field MTU `\d+` as int default "1500"
			state S
				match `{{NAME}}(?:\s+{{MTU}})?$` then emit
			example "typed"
				input `a`
				input `b 1500`
				expect NAME "a"
				expect NAME "b", MTU 1500
			""");

		// Act & Assert
		Assert.Empty(template.CheckExamples());
	}

	/// <summary>The definition of a field carries the default as written: none, the empty text or a text.</summary>
	[Fact]
	public void Parse_Default_IsExposedOnTheFieldDefinition()
	{
		// Arrange & Act
		TextExtractTemplate template = Compile(
			"""
			textextract 3
			field A `a`
			field B `b` default ""
			field C `c` default "x y \"z\" \\"
			state S
				match `{{A}}{{B}}{{C}}`
			""");

		// Assert
		Assert.Null(template.Fields[0].Default);
		Assert.Equal(string.Empty, template.Fields[1].Default);
		Assert.Equal("x y \"z\" \\", template.Fields[2].Default);
	}

	/// <summary>A field of an older version has no default.</summary>
	/// <param name="version">The format version.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public void Parse_FieldOfAnOlderVersion_HasNoDefault(int version)
	{
		// Arrange & Act
		TextExtractTemplate template = Compile("textextract " + Inv(version) + "\nfield A `a`\nstate S\n  match `{{A}}`\n");

		// Assert
		Assert.Null(template.Fields[0].Default);
	}

	/// <summary>The options that may stand beside <c>default</c> stay valid, in any order.</summary>
	/// <param name="options">The options after the pattern.</param>
	[Theory]
	[InlineData("carry default \"5\"")]
	[InlineData("default \"5\" carry")]
	[InlineData("backfill default \"5\"")]
	[InlineData("as int default \"5\"")]
	[InlineData("default \"5\" as int")]
	[InlineData("carry as int default \"5\"")]
	[InlineData("as int default \"\"")]
	public void Parse_DefaultBesideAllowedOptions_IsValid(string options)
	{
		// Arrange & Act
		TemplateParseResult result = Read("field A `\\d+` " + options);

		// Assert
		Assert.Empty(result.Diagnostics);
		Assert.True(result.Succeeded);
	}

	/// <summary>The rows of the specification table of reading errors.</summary>
	/// <param name="line">The field line, which is line 2.</param>
	/// <param name="expected">The diagnostics, joined by <c>|</c>.</param>
	[Theory]
	[InlineData("field A `x` collect default \"d\"", "TX0108 2:21")]
	[InlineData("field A `x` key default \"d\"", "TX0108 2:17")]
	[InlineData("field A `x` required default \"d\"", "TX0108 2:22")]
	[InlineData("field A `x` default", "TX0711 2:13")]
	[InlineData("field A `x` default carry", "TX0711 2:13")]
	[InlineData("field A `x` default \"a\" default \"b\"", "TX0106 2:25")]
	[InlineData("field A `x` default \"a\" default", "TX0106 2:25")]
	[InlineData("field A `\\d+` as int default \"x\"", "TX0712 2:30")]
	[InlineData("field A `\\d+` as bool default \"2\"", "TX0712 2:31")]
	[InlineData("field A `x` collect default", "TX0711 2:21")]
	[InlineData("field A `x` default \"a\" default \"b\" default \"c\"", "TX0106 2:25|TX0106 2:37")]
	[InlineData("field A `x` default \"x\" as int", "TX0712 2:21")]
	public void Parse_BadDefault_IsReported(string line, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expected);

		// Act
		TemplateParseResult result = Read(line);

		// Assert
		Assert.Equal(expected.Split('|'), Rows(result));
		Assert.False(result.Succeeded);
	}

	/// <summary>The messages of the reading errors are those of the specification.</summary>
	[Fact]
	public void Parse_BadDefault_CarriesItsMessage()
	{
		// Arrange & Act & Assert
		Assert.Equal("'default' cannot be combined with 'collect'.", Assert.Single(Read("field A `x` collect default \"d\"").Diagnostics).Message);
		Assert.Equal("'default' cannot be combined with 'key'.", Assert.Single(Read("field A `x` key default \"d\"").Diagnostics).Message);
		Assert.Equal("'default' cannot be combined with 'required'.", Assert.Single(Read("field A `x` required default \"d\"").Diagnostics).Message);
		Assert.Equal("'default' must be followed by a double-quoted string.", Assert.Single(Read("field A `x` default").Diagnostics).Message);
		Assert.Equal("The default of field 'A' is not a valid int.", Assert.Single(Read("field A `\\d+` as int default \"x\"").Diagnostics).Message);
		Assert.Equal("Option 'default' is given twice.", Assert.Single(Read("field A `x` default \"a\" default \"b\"").Diagnostics).Message);
	}

	/// <summary>The combinations are checked after the others, in the order collect, key, required.</summary>
	[Fact]
	public void Parse_DefaultBesideSeveralIncompatibleOptions_ReportsThemInOrder()
	{
		// Arrange & Act
		TemplateParseResult result = Read("field A `x` required key collect default \"d\"");

		// Assert
		string[] messages = [.. result.Diagnostics.Where(static diagnostic => diagnostic.Column == 34).Select(static diagnostic => diagnostic.Message)];
		Assert.Equal(
			[
				"'default' cannot be combined with 'collect'.",
				"'default' cannot be combined with 'key'.",
				"'default' cannot be combined with 'required'.",
			],
			messages);
	}

	/// <summary>Before version 3 the word <c>default</c> is an unknown option and its string an unexpected token.</summary>
	/// <param name="version">The format version.</param>
	[Theory]
	[InlineData("1")]
	[InlineData("2")]
	public void Parse_DefaultInAnOlderVersion_IsAnUnknownOption(string version)
	{
		// Arrange & Act
		TemplateParseResult result = Read("field A `x` default \"d\"", version);

		// Assert
		Assert.Equal(["TX0105 2:13", "TX0012 2:21"], Rows(result));
	}

	/// <summary>The word <c>default</c> is a reserved name in every version.</summary>
	/// <param name="version">The format version.</param>
	[Theory]
	[InlineData("1")]
	[InlineData("2")]
	[InlineData("3")]
	public void Parse_FieldNamedDefault_IsReserved(string version)
	{
		// Arrange & Act
		TemplateParseResult result = TextExtractTemplate.Parse(Lines("textextract " + version, "field default `x`", "field A `a`", "state S", "  match `{{A}}`"));

		// Assert
		Assert.Equal(["TX0111 2:7"], Rows(result));
	}

	/// <summary>A field that no rule references but that has a default says so in its warning.</summary>
	/// <param name="options">The options of the unreferenced field.</param>
	/// <param name="message">The message of the warning.</param>
	[Theory]
	[InlineData("default \"d\"", "Field 'B' is never referenced by a rule; its value is always its default.")]
	[InlineData("default \"\"", "Field 'B' is never referenced by a rule; its value is always empty.")]
	[InlineData("", "Field 'B' is never referenced by a rule; its value is always empty.")]
	public void Parse_UnreferencedFieldWithADefault_WarnsAccordingly(string options, string message)
	{
		// Arrange
		string source = Lines("textextract 3", "field A `a`", "field B `b` " + options, "state S", "  match `{{A}}`");

		// Act
		Diagnostic warning = Assert.Single(TextExtractTemplate.Parse(source).Diagnostics);

		// Assert
		Assert.Equal(DiagnosticCodes.TX0112, warning.Code);
		Assert.Equal(message, warning.Message);
		Assert.Equal(["TX0112 3:7 Warning"], Findings(source));
	}

	/// <summary>The default of a typed field is checked with the spellings of version 3, and gives the typed value of its text.</summary>
	/// <param name="type">The type word.</param>
	/// <param name="pattern">The field pattern.</param>
	/// <param name="value">The default.</param>
	/// <param name="canonical">The canonical text of the cell.</param>
	[Theory]
	[InlineData("bytes", @"\S+", "1.5G", "1610612736")]
	[InlineData("duration", ".+", "1 week, 2 days", "9.00:00:00")]
	[InlineData("mac", @"\S+", "aabb-ccdd-eeff", "aa:bb:cc:dd:ee:ff")]
	[InlineData("decimal", @"\S+", "0.50", "0.5")]
	[InlineData("cidr4", @"\S+", "10.0.0.1/8", "10.0.0.1/8")]
	[InlineData("cidr6", @"\S+", "2001:DB8::/32", "2001:db8::/32")]
	public void Extract_DefaultInASpellingOfVersion3_IsTypedLikeACapture(string type, string pattern, string value, string canonical)
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"textextract 3\nfield K `k`\nfield V `" + pattern + "` as " + type + " default \"" + value + "\"\nstate S\n  match `{{K}}(?:\\s+{{V}})?$` then emit\n");

		// Act
		ExtractResult result = template.Extract("k\n", ExtractOptions.Default with { StrictTypes = true });

		// Assert
		FieldValue cell = Assert.Single(result.Records)["V"];
		Assert.Equal(value, cell.Text);
		Assert.Equal(canonical, cell.Canonical);
		Assert.NotEqual(FieldType.Text, cell.Type);
	}

	/// <summary>A default that is not a value of the type of version 3 is refused.</summary>
	[Fact]
	public void Parse_DefaultThatIsNoDecimal_IsRefused()
	{
		// Arrange & Act
		TemplateParseResult result = Read("field A `x` as decimal default \"1e3\"");

		// Assert
		Assert.Equal(["TX0712 2:32"], Rows(result));
		Assert.Equal("The default of field 'A' is not a valid decimal.", result.Diagnostics[0].Message);
	}
}
