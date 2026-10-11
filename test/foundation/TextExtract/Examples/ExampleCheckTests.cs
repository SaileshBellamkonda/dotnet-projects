// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Examples;

/// <summary>
/// Tests of <see cref="TextExtractTemplate.CheckExamples(ExtractOptions?, CancellationToken)"/> where the vectors D.39 to D.41 leave a case open: the
/// arguments and the cancellation, the failures of the extraction, the order in which differences are found, how values are shown, typed comparison
/// across notations, and the examples of the templates of a set.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class ExampleCheckTests
{
	// The examples of the templates below start on the line after the last line of the body.
	private const string PAIR_BODY = "textextract 2\nfield IFACE `\\S+`\nfield STATUS `\\S+`\nstate Start\n  match `{{IFACE}}\\s+{{STATUS}}` then emit\n";
	private const string RAW_BODY = "textextract 2\nfield RAW `.*`\nstate Start\n  match `{{RAW}}` then emit\n";
	private const string LIST_BODY = "textextract 2\nfield HOST `\\S+`\nfield PORTS `\\S+` collect\nstate Start\n  match `host\\s+{{HOST}}`\n  match `port\\s+{{PORTS}}`\n  match `end` then emit\n";
	private const string TYPED_BODY = "textextract 2\nfield IFACE `\\S+`\nfield MTU `\\S+` as int\nstate Start\n  match `{{IFACE}}\\s+{{MTU}}` then emit\n";

	/// <summary>A value written in one notation and captured in another: the type word, the captured text and the literal of the <c>expect</c> line.</summary>
	public static TheoryData<string, string, string> SameValueInAnotherNotation => new()
	{
		{ "int", "+5", "5" },
		{ "int", "007", "\"7\"" },
		{ "uint", "007", "7" },
		{ "bool", "Enabled", "true" },
		{ "bool", "off", "\"false\"" },
		{ "ipv4", "10.0.0.1", "\"10.0.0.1\"" },
		{ "ipv6", "2001:DB8::1", "\"2001:db8:0:0:0:0:0:1\"" },
		{ "mac", "aa-bb-cc-dd-ee-ff", "\"AABB.CCDD.EEFF\"" },
		{ "duration", "1w2d", "\"9d\"" },
		{ "duration", "90s", "\"0:01:30\"" },
		{ "bytes", "10 KB", "10240" },
		{ "bytes", "1MiB", "\"1024K\"" },
	};

	private static string[] Check(TextExtractTemplate template, ExtractOptions? options = null)
	{
		return [.. template.CheckExamples(options, TestContext.Current.CancellationToken).Select(static diagnostic => Position(diagnostic) + " " + diagnostic.Message)];
	}

	/// <summary>A template of version 2 without an example has none to fail: the result is empty, and a caller cannot change it.</summary>
	[Fact]
	public void CheckExamples_NoExample_ReturnsAnEmptyReadOnlyList()
	{
		// Arrange
		TextExtractTemplate template = Compile(PAIR_BODY);

		// Act
		IReadOnlyList<Diagnostic> diagnostics = template.CheckExamples(cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(diagnostics);
		Assert.Equal(0, template.ExampleCount);
		Assert.Equal(2, template.FormatVersion);
		AssertReadOnly(diagnostics, default);
	}

	/// <summary>The list of a template with a failing example cannot be changed either.</summary>
	[Fact]
	public void CheckExamples_FailingExample_ReturnsAReadOnlyList()
	{
		// Arrange
		TextExtractTemplate template = Compile(PAIR_BODY + "example \"e\"\n  expect IFACE \"x\", STATUS \"y\"\n");

		// Act
		IReadOnlyList<Diagnostic> diagnostics = template.CheckExamples(cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Single(diagnostics);
		AssertReadOnly(diagnostics, default);
	}

	/// <summary>A token that is already cancelled throws before any example is run, also for a template that has none.</summary>
	/// <param name="body">The template text.</param>
	[Theory]
	[InlineData("textextract 1\nfield OK `y`\nstate S\n  match `{{OK}}`\n")]
	[InlineData("textextract 2\nfield OK `y`\nstate S\n  match `{{OK}}`\nexample \"e\"\n  input `y`\n  expect OK \"y\"\n")]
	public void CheckExamples_CancelledToken_ThrowsOperationCanceledException(string body)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(body);
		TextExtractTemplate template = Compile(body);
		using CancellationTokenSource source = new();
		source.Cancel();

		// Act
		Exception? thrown = Record.Exception(() => template.CheckExamples(null, source.Token));

		// Assert
		Assert.IsType<OperationCanceledException>(thrown);
	}

	/// <summary>Options that are not valid throw before any work, also when the template has no example.</summary>
	[Fact]
	public void CheckExamples_InvalidOptionsAndNoExample_ThrowsArgumentOutOfRangeException()
	{
		// Arrange
		TextExtractTemplate template = Compile("textextract 1\nfield OK `y`\nstate S\n  match `{{OK}}`\n");
		ExtractOptions options = With(ExtractLimits.Default with { MaxInputChars = 0 });

		// Act
		Exception? thrown = Record.Exception(() => template.CheckExamples(options, TestContext.Current.CancellationToken));

		// Assert
		ArgumentOutOfRangeException exception = Assert.IsType<ArgumentOutOfRangeException>(thrown);
		Assert.Contains("MaxInputChars", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>An <c>abort</c> rule that fires on the input fails the extraction of the example, which is reported by the code of the abort.</summary>
	[Fact]
	public void CheckExamples_AbortRule_ReportsTheCodeOfTheAbort()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"textextract 2\nfield A `\\S+`\nstate S\n  match `boom` then abort \"stop here\"\n  match `{{A}}` then emit\nexample \"loud\"\n  input `boom`\n  expect A \"boom\"\n");

		// Act
		string[] diagnostics = Check(template);

		// Assert
		Assert.Equal(["TX1112 6:1 Example 'loud': the extraction failed with TX1001."], diagnostics);
	}

	/// <summary>The limits of the options apply to the input of an example, so a limit that is exceeded is reported by its code.</summary>
	/// <param name="maxInput">The limit of the input.</param>
	/// <param name="maxLine">The limit of a line.</param>
	/// <param name="code">The code of the failure.</param>
	[Theory]
	[InlineData(3, 65536, "TX1002")]
	[InlineData(1000, 3, "TX1003")]
	public void CheckExamples_LimitExceededByTheInput_ReportsTheCodeOfTheLimit(int maxInput, int maxLine, string code)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(code);
		TextExtractTemplate template = Compile(PAIR_BODY + "example \"big\"\n  input `Gi0/1 up`\n  expect IFACE \"Gi0/1\", STATUS \"up\"\n");
		ExtractOptions options = With(ExtractLimits.Default with { MaxInputChars = maxInput, MaxLineChars = maxLine });

		// Act
		string[] diagnostics = Check(template, options);

		// Assert
		Assert.Equal(["TX1112 6:1 Example 'big': the extraction failed with " + code + "."], diagnostics);
	}

	/// <summary>
	/// A text that is not valid for its type stays a text, so it differs from the expected value; under <c>StrictTypes</c> the extraction fails and
	/// the example is reported by the code of that failure.
	/// </summary>
	[Fact]
	public void CheckExamples_CellNotValidForItsType_DiffersInTheDefaultModeAndFailsTheRunWhenStrict()
	{
		// Arrange
		TextExtractTemplate template = Compile(TYPED_BODY + "example \"bad\"\n  input `Gi0/1 abc`\n  expect IFACE \"Gi0/1\", MTU 5\n");
		ExtractOptions strict = ExtractOptions.Default with { StrictTypes = true };

		// Act
		string[] lenient = Check(template);
		string[] rejected = Check(template, strict);

		// Assert
		Assert.Equal(["TX1111 6:1 Example 'bad': record 1, field 'MTU' expects 5 and the input gives \"abc\"."], lenient);
		Assert.Equal(["TX1112 6:1 Example 'bad': the extraction failed with TX1102."], rejected);
	}

	/// <summary>The first cell that differs is the first in record order, and in a record the first in field order.</summary>
	[Fact]
	public void CheckExamples_SeveralDifferences_ReportsTheFirstInRecordOrderThenFieldOrder()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			PAIR_BODY
			+ "example \"x\"\n  input `a up`\n  input `b down`\n  expect IFACE \"a\", STATUS \"down\"\n  expect IFACE \"c\", STATUS \"up\"\n"
			+ "example \"y\"\n  input `a up`\n  input `b down`\n  expect IFACE \"a\", STATUS \"up\"\n  expect IFACE \"z\", STATUS \"q\"\n");

		// Act
		string[] diagnostics = Check(template);

		// Assert
		Assert.Equal(
			[
				"TX1111 6:1 Example 'x': record 1, field 'STATUS' expects \"down\" and the input gives \"up\".",
				"TX1111 11:1 Example 'y': record 2, field 'IFACE' expects \"z\" and the input gives \"b\".",
			],
			diagnostics);
	}

	/// <summary>A list is shown as its items in double quotes inside brackets, an empty list as <c>[]</c>, and an empty item as <c>""</c>.</summary>
	[Fact]
	public void CheckExamples_ListFieldDiffers_ShowsTheItemsInBrackets()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			LIST_BODY
			+ "example \"more\"\n  input `host h`\n  input `port 1`\n  input `end`\n  expect HOST \"h\", PORTS 1, PORTS 2\n"
			+ "example \"none\"\n  input `host h`\n  input `end`\n  expect HOST \"h\", PORTS \"\"\n");

		// Act
		string[] diagnostics = Check(template);

		// Assert
		Assert.Equal(
			[
				"TX1111 8:1 Example 'more': record 1, field 'PORTS' expects [\"1\", \"2\"] and the input gives [\"1\"].",
				"TX1111 13:1 Example 'none': record 1, field 'PORTS' expects [\"\"] and the input gives [].",
			],
			diagnostics);
	}

	/// <summary>Each item of a shown list is cut to 64 characters on its own, so that the list keeps its brackets and every item.</summary>
	[Fact]
	public void CheckExamples_ListOfLongItems_CutsEachItem()
	{
		// Arrange
		string first = new('a', 70);
		string second = new('b', 70);
		TextExtractTemplate template = Compile(
			LIST_BODY
			+ "example \"long\"\n  input `host h`\n  input `port 1`\n  input `end`\n  expect HOST \"h\", PORTS \"" + first + "\", PORTS \"" + second + "\"\n");

		// Act
		string[] diagnostics = Check(template);

		// Assert
		Assert.Equal(
			["TX1111 8:1 Example 'long': record 1, field 'PORTS' expects [\"" + new string('a', 64) + "...\", \"" + new string('b', 64) + "...\"] and the input gives [\"1\"]."],
			diagnostics);
	}

	/// <summary>An empty literal is an empty line of the input, and an empty string is an item that is the empty text.</summary>
	[Fact]
	public void CheckExamples_EmptyInputLineAndEmptyItem_AreKept()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"textextract 2\nfield L `.*` collect\nstate S\n  match `{{L}}`\nexample \"blank\"\n  input `a`\n  input ``\n  input `b`\n  expect L \"a\", L \"\", L \"b\"\n");

		// Act
		IReadOnlyList<Diagnostic> diagnostics = template.CheckExamples(cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(diagnostics);
	}

	/// <summary>The text of an input line is not trimmed, and a field without a type is compared ordinally, so trailing spaces and the case of letters count.</summary>
	[Fact]
	public void CheckExamples_UntypedField_IsComparedByTheExactText()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			RAW_BODY
			+ "example \"spaces\"\n  input `a  `\n  expect RAW \"a  \"\n"
			+ "example \"trimmed\"\n  input `a  `\n  expect RAW \"a\"\n"
			+ "example \"case\"\n  input `Up`\n  expect RAW \"up\"\n");

		// Act
		string[] diagnostics = Check(template);

		// Assert
		Assert.Equal(
			[
				"TX1111 8:1 Example 'trimmed': record 1, field 'RAW' expects \"a\" and the input gives \"a  \".",
				"TX1111 11:1 Example 'case': record 1, field 'RAW' expects \"up\" and the input gives \"Up\".",
			],
			diagnostics);
	}

	/// <summary>An example without an input line gives the empty input, which yields no record.</summary>
	[Fact]
	public void CheckExamples_ExampleWithoutInput_ExpectsRecordsThatTheEmptyInputDoesNotGive()
	{
		// Arrange
		TextExtractTemplate template = Compile(PAIR_BODY + "example \"e\"\n  expect IFACE \"x\", STATUS \"y\"\n");

		// Act
		string[] diagnostics = Check(template);

		// Assert
		Assert.Equal(["TX1110 6:1 Example 'e' expects 1 records and the input gives 0."], diagnostics);
	}

	/// <summary>A value written in another notation than the captured text is the same value when the field has a type.</summary>
	/// <param name="type">The word after <c>as</c>.</param>
	/// <param name="captured">The text of the input.</param>
	/// <param name="literal">The value as written in the <c>expect</c> line.</param>
	[Theory]
	[MemberData(nameof(SameValueInAnotherNotation))]
	public void CheckExamples_TypedFieldInAnotherNotation_PassesAsTheSameValue(string type, string captured, string literal)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(type);
		ArgumentNullException.ThrowIfNull(captured);
		ArgumentNullException.ThrowIfNull(literal);
		TextExtractTemplate template = Compile(
			"textextract 2\nfield V `.+` as " + type + "\nstate S\n  match `{{V}}` then emit\nexample \"e\"\n  input `" + captured + "`\n  expect V " + literal + "\n");

		// Act
		IReadOnlyList<Diagnostic> diagnostics = template.CheckExamples(cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(diagnostics);
	}

	/// <summary>
	/// A captured text that is the canonical form of a duration but is not an accepted spelling stays a text, and is not equal to the typed value even
	/// though the canonical texts are the same; the difference is shown with the canonical text of the expectation and the text of the input.
	/// </summary>
	[Fact]
	public void CheckExamples_CapturedTextThatEqualsTheCanonicalTextButIsNotValid_IsNotEqualToTheTypedValue()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"textextract 2\nfield V `.+` as duration\nstate S\n  match `{{V}}` then emit\nexample \"e\"\n  input `9.00:00:00`\n  expect V \"1w2d\"\n");

		// Act
		string[] diagnostics = Check(template);

		// Assert
		Assert.Equal(["TX1111 5:1 Example 'e': record 1, field 'V' expects 9.00:00:00 and the input gives \"9.00:00:00\"."], diagnostics);
	}

	/// <summary>The position is that of the <c>example</c> keyword, also when the line is indented, and the diagnostic has no source.</summary>
	[Fact]
	public void CheckExamples_IndentedExampleKeyword_ReportsItsColumn()
	{
		// Arrange
		TextExtractTemplate template = Compile(PAIR_BODY + "  example \"x\"\n    input `a up`\n    expect IFACE \"z\", STATUS \"up\"\n");

		// Act
		Diagnostic diagnostic = Assert.Single(template.CheckExamples(cancellationToken: TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal("TX1111", diagnostic.Code);
		Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
		Assert.Equal(6, diagnostic.Line);
		Assert.Equal(3, diagnostic.Column);
		Assert.Null(diagnostic.Source);
	}

	/// <summary>The names and the values that a message shows are cut to 64 characters, and a control character is replaced by a question mark.</summary>
	[Fact]
	public void CheckExamples_LongNamesAndValuesAndControlCharacters_AreCutAndReplaced()
	{
		// Arrange
		string longName = new('n', 70);
		string longValue = new('v', 70);
		TextExtractTemplate template = Compile(
			PAIR_BODY
			+ "example \"" + longName + "\"\n  input `a up`\n"
			+ "example \"value\"\n  input `a up`\n  expect IFACE \"" + longValue + "\", STATUS \"up\"\n"
			+ "example \"tab\"\n  input `a\tb up`\n  expect IFACE \"a\tb\", STATUS \"x\"\n");

		// Act
		string[] diagnostics = Check(template);

		// Assert
		Assert.Equal(
			[
				"TX1110 6:1 Example '" + new string('n', 64) + "...' expects 0 records and the input gives 1.",
				"TX1111 8:1 Example 'value': record 1, field 'IFACE' expects \"" + new string('v', 64) + "...\" and the input gives \"a\".",
				"TX1111 11:1 Example 'tab': record 1, field 'IFACE' expects \"a?b\" and the input gives \"a\".",
			],
			diagnostics);
	}

	/// <summary>A tab inside a shown value is replaced by a question mark.</summary>
	[Fact]
	public void CheckExamples_TabInTheInput_IsShownAsAQuestionMark()
	{
		// Arrange
		TextExtractTemplate template = Compile(RAW_BODY + "example \"tab\"\n  input `a\tb`\n  expect RAW \"x\"\n");

		// Act
		string[] diagnostics = Check(template);

		// Assert
		Assert.Equal(["TX1111 5:1 Example 'tab': record 1, field 'RAW' expects \"x\" and the input gives \"a?b\"."], diagnostics);
	}

	/// <summary>A double quote or a backslash inside a shown text is not escaped.</summary>
	[Fact]
	public void CheckExamples_QuoteAndBackslashInTheTexts_AreShownAsTheyAre()
	{
		// Arrange
		TextExtractTemplate template = Compile(RAW_BODY + "example \"q\"\n  input `say \"hi\" \\o/`\n  expect RAW \"a\\\"b\\\\c\"\n");

		// Act
		string[] diagnostics = Check(template);

		// Assert
		Assert.Equal(["TX1111 5:1 Example 'q': record 1, field 'RAW' expects \"a\"b\\c\" and the input gives \"say \"hi\" \\o/\"."], diagnostics);
	}

	/// <summary>The check changes nothing: calling it again gives the same diagnostics, and it does not change what the template extracts.</summary>
	[Fact]
	public void CheckExamples_CalledTwice_GivesTheSameDiagnosticsAndLeavesExtractionUnchanged()
	{
		// Arrange
		TextExtractTemplate template = Compile(PAIR_BODY + "example \"x\"\n  input `a up`\n  expect IFACE \"z\", STATUS \"up\"\n");
		ExtractResult before = template.Extract("a up\n");

		// Act
		IReadOnlyList<Diagnostic> first = template.CheckExamples(cancellationToken: TestContext.Current.CancellationToken);
		IReadOnlyList<Diagnostic> second = template.CheckExamples(cancellationToken: TestContext.Current.CancellationToken);
		ExtractResult after = template.Extract("a up\n");

		// Assert
		Assert.Equal(first, second);
		AssertSameResult(before, after);
	}

	/// <summary>The templates of a set keep their examples: the set extracts as before, and each template reports its own examples without a source.</summary>
	[Fact]
	public void CheckExamples_TemplatesOfASet_ReportTheirOwnExamples()
	{
		// Arrange
		TextExtractTemplate first = Compile(
			"textextract 2\nfield ID `\\S+` key\nfield X `x\\d`\nstate S\n  match `{{ID}}\\s+{{X}}` then emit\nexample \"ok\"\n  input `1 x1`\n  expect ID \"1\", X \"x1\"\n");
		TextExtractTemplate second = Compile(
			"textextract 2\nfield ID `\\S+` key\nfield Y `y\\d`\nstate S\n  match `{{ID}}\\s+{{Y}}` then emit\nexample \"bad\"\n  input `1 y1`\n  expect ID \"1\", Y \"zz\"\n");
		TemplateSetResult created = TemplateSet.Create("pair", [first, second], ["first", "second"]);
		Assert.True(created.Succeeded);
		Assert.NotNull(created.Set);

		// Act
		ExtractResult joined = created.Set.Extract("1 x1\n1 y1\n");
		IReadOnlyList<Diagnostic> ofFirst = created.Set.Templates[0].CheckExamples(cancellationToken: TestContext.Current.CancellationToken);
		IReadOnlyList<Diagnostic> ofSecond = created.Set.Templates[1].CheckExamples(cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(joined.Succeeded);
		Assert.Empty(ofFirst);
		Diagnostic diagnostic = Assert.Single(ofSecond);
		Assert.Equal("TX1111 6:1", Position(diagnostic));
		Assert.Null(diagnostic.Source);
	}
}
