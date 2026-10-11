// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Conformance;
using GoldBull.TextExtract.Model;
using GoldBull.TextExtract.Shared;

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Tests of the strict options of reading: <see cref="TemplateOptions.RequireScreens"/> (<c>TX0311</c>) and
/// <see cref="TemplateOptions.RejectBacktrackingRisk"/> (<c>TX0312</c>). Both are off by default, and neither changes what a
/// template that is accepted means. Every rule under test is the fifth line of the base template, so it is reported at 5:9.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StrictAdmissionTests
{
	private const string LINTER_PREFIX = "The pattern of this rule may backtrack catastrophically: ";
	private const string REJECTION_PREFIX = "This rule is rejected because its pattern may backtrack catastrophically: ";
	private const string NOT_EXAMINED_REASON = "the check cannot rule it out, because the pattern has a construct or a size that the check does not examine.";

	// A pattern that is far over the size of automaton that the platform builds a screen for, although it has no unsupported construct.
	private const string OVERSIZE_FOR_A_SCREEN = "(?:[ab]{1000}){1000}";

	private static TemplateOptions Screens => TemplateOptions.Default with { RequireScreens = true };

	private static TemplateOptions Risks => TemplateOptions.Default with { RejectBacktrackingRisk = true };

	private static TemplateOptions Both => TemplateOptions.Default with { RequireScreens = true, RejectBacktrackingRisk = true };

	/// <summary>Rule patterns that the engine accepts and the check cannot examine in full, in each of the ways that there are.</summary>
	public static TheoryData<string> UnexaminedPatterns =>
		new()
		{
			// No model of the pattern.
			@"\p{L}{{OK}}",
			@"\P{L}{{OK}}",
			"(?x){{OK}}",
			@"\cA{{OK}}",
			"(?(a)b|c){{OK}}",
			"[a-z-[aeiou]]{{OK}}",

			// Deeper than the check reads: the anchor of the rule adds one group to these.
			new string('(', 32) + "a" + new string(')', 32) + "{{OK}}",

			// A model that does not describe the pattern.
			"[a-[b]]{{OK}}",
			"[[:a:]]{{OK}}",
			"a(?#c)+{{OK}}",

			// A quantifier inside a look-around or an atomic group.
			"(?=a+){{OK}}",
			"(?!a*b){{OK}}",
			"(?<=a{2}){{OK}}",
			"(?<!a?){{OK}}",
			"(?>a+){{OK}}",
			"(?=(?:(a){1,9}){1,9}b){{OK}}",

			// Passed over inside a repeated group.
			"(?:(?>a)+)+{{OK}}x",
			"(?:" + Words(33) + ")+z{{OK}}",
		};

	/// <summary>Rule patterns close to the unexamined ones that the check examines in full and finds no risk in.</summary>
	public static TheoryData<string> ExaminedPatterns =>
		new()
		{
			"(?=a){{OK}}",
			"(?<!ab){{OK}}",
			"(?>a|bc){{OK}}",
			"(?>a)+{{OK}}",
			"(?:(?>a)b)+{{OK}}",
			"(?=a)b+{{OK}}",
			"a(?#c)b+{{OK}}",
			@"[\[:]{{OK}}",
			new string('(', 31) + "a" + new string(')', 31) + "{{OK}}",
			"(?:" + Words(32) + ")+z{{OK}}",
			"(?:" + Words(40) + ")z{{OK}}",
		};

	/// <summary>Each option is a public, init-only Boolean property of the options.</summary>
	/// <param name="name">The property name.</param>
	[Theory]
	[InlineData("RequireScreens")]
	[InlineData("RejectBacktrackingRisk")]
	public void TemplateOptions_StrictOption_IsAnInitOnlyBoolean(string name)
	{
		// Arrange & Act
		PropertyInfo? property = typeof(TemplateOptions).GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

		// Assert
		Assert.NotNull(property);
		Assert.Equal(typeof(bool), property.PropertyType);
		Assert.True(
			property.SetMethod is { IsPublic: true } setter && setter.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit)),
			name + " is not init-only.");
	}

	/// <summary>The options are off by default and take part in the equality of the record.</summary>
	[Fact]
	public void TemplateOptions_StrictOptions_AreOffByDefaultAndTakePartInEquality()
	{
		// Arrange & Act
		TemplateOptions options = new();

		// Assert
		Assert.False(options.RequireScreens);
		Assert.False(options.RejectBacktrackingRisk);
		Assert.True(Screens.RequireScreens);
		Assert.True(Risks.RejectBacktrackingRisk);
		Assert.NotEqual(TemplateOptions.Default, Screens);
		Assert.NotEqual(TemplateOptions.Default, Risks);
		Assert.NotEqual(Screens, Risks);
	}

	/// <summary>A rule with a construct that the non-backtracking engine lacks stays an information, and is an error too when screens are required.</summary>
	/// <param name="pattern">The rule pattern.</param>
	[Theory]
	[MemberData(nameof(PatternDiagnosticTests.BacktrackingPatterns), MemberType = typeof(PatternDiagnosticTests))]
	public void Parse_RuleWithAnUnsupportedConstructWhenScreensAreRequired_IsRejected(string pattern)
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `" + pattern + "`\n";

		// Act
		TemplateParseResult byDefault = TextExtractTemplate.Parse(source);
		TemplateParseResult strict = TextExtractTemplate.Parse(source, Screens);

		// Assert
		AssertDiagnostics(byDefault, "TX0310 5:9");
		Assert.True(byDefault.Succeeded);
		AssertDiagnostics(strict, "TX0310 5:9", "TX0311 5:9");
		Assert.False(strict.Succeeded);
		Assert.Equal(
			"This rule has no screen and screens are required: its pattern uses a construct the non-backtracking engine does not support.",
			Single(strict, "TX0311").Message);
	}

	/// <summary>A rule for which the platform refuses to build a screen reads cleanly by default and is rejected when screens are required.</summary>
	[Fact]
	public void Parse_RuleTheScreenCannotBeBuiltForWhenScreensAreRequired_IsRejected()
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `" + OVERSIZE_FOR_A_SCREEN + "`\n";

		// Act
		TemplateParseResult byDefault = TextExtractTemplate.Parse(source);
		TemplateParseResult strict = TextExtractTemplate.Parse(source, Screens);

		// Assert
		AssertDiagnostics(byDefault);
		AssertDiagnostics(strict, "TX0311 5:9");
		Assert.Equal("This rule has no screen and screens are required: the platform refuses to build one for its pattern.", Single(strict, "TX0311").Message);
	}

	/// <summary>When screens are required, reading builds the screen of every rule; by default none is built by reading.</summary>
	[Fact]
	public void Parse_ScreensRequired_BuildsEveryScreenWhileReading()
	{
		// Arrange
		string source = Lines("textextract 1", "field A `\\S+`", "state Start", "  match `{{A}}` then goto Next", "  match `x`", "state Next", "  match `y {{A}}` then emit");

		// Act
		TextExtractTemplate byDefault = ParseClean(source);
		TextExtractTemplate strict = ParseClean(source, Screens);

		// Assert
		Assert.Equal([false, false, false], ScreensBuilt(byDefault));
		Assert.Equal([true, true, true], ScreensBuilt(strict));
	}

	/// <summary>Requiring screens does not look for the backtracking risk: a risky rule that has a screen is accepted.</summary>
	[Fact]
	public void Parse_ScreensRequiredAlone_AcceptsARiskyRuleThatHasAScreen()
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `(a+)+{{OK}}`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, Screens);

		// Assert
		AssertDiagnostics(result);
		Assert.True(result.Succeeded);
	}

	/// <summary>Rejecting the risk does not require screens: a screenless rule without a risk is accepted with its information.</summary>
	[Fact]
	public void Parse_RiskRejectedAlone_AcceptsAScreenlessRuleWithoutARisk()
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `{{OK}}(?=a)`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, Risks);

		// Assert
		AssertDiagnostics(result, "TX0310 5:9");
		Assert.True(result.Succeeded);
	}

	/// <summary>A risky rule is an error when the risk is rejected, with the reason that the linter gives for the same template.</summary>
	/// <param name="pattern">The rule pattern.</param>
	[Theory]
	[InlineData("(a+)+{{OK}}")]
	[InlineData("(a|aa)+{{OK}}")]
	public void Parse_RiskyRuleWhenTheRiskIsRejected_GivesTheReasonOfTheLinter(string pattern)
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `" + pattern + "`\n";
		IReadOnlyList<Diagnostic> findings = TemplateLinter.Lint(ParseClean(source), TestContext.Current.CancellationToken);
		string linted = Assert.Single(findings, static finding => finding.Code == DiagnosticCodes.TX0604).Message;

		// Act
		TemplateParseResult strict = TextExtractTemplate.Parse(source, Risks);

		// Assert
		AssertDiagnostics(strict, "TX0312 5:9");
		Assert.False(strict.Succeeded);
		Assert.StartsWith(LINTER_PREFIX, linted, StringComparison.Ordinal);
		Assert.Equal(REJECTION_PREFIX + linted[LINTER_PREFIX.Length..], Single(strict, "TX0312").Message);
	}

	/// <summary>The risk of a field pattern is reported at each rule that uses the field.</summary>
	[Fact]
	public void Parse_RiskyFieldPatternWhenTheRiskIsRejected_IsReportedAtEveryRuleThatUsesIt()
	{
		// Arrange
		string source = Lines("textextract 1", "field R `(?:a+)+`", "state Start", "  match `{{R}};` then emit", "  match `x{{R}};`");

		// Act
		TemplateParseResult byDefault = TextExtractTemplate.Parse(source);
		TemplateParseResult strict = TextExtractTemplate.Parse(source, Risks);

		// Assert
		AssertDiagnostics(byDefault);
		AssertDiagnostics(strict, "TX0312 4:9", "TX0312 5:9");
	}

	/// <summary>A rule that fails both checks gets both errors, after the information of reading.</summary>
	[Fact]
	public void Parse_RuleFailingBothChecks_ReportsBothAtItsPosition()
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `(?=a)(a+)+{{OK}}`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, Both);

		// Assert
		AssertDiagnostics(result, "TX0310 5:9", "TX0311 5:9", "TX0312 5:9");
	}

	/// <summary>A rule that another check of reading rejects is not examined by the strict checks.</summary>
	/// <param name="pattern">The rule pattern.</param>
	/// <param name="code">The one diagnostic expected.</param>
	[Theory]
	[InlineData("(a+)+{{OK}}(", "TX0301 5:9")]
	[InlineData("(a+)+{{OK}}(?=x){{NOPE}}", "TX0306 5:9")]
	public void Parse_RuleRejectedByAnotherCheck_IsNotExaminedByTheStrictChecks(string pattern, string code)
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `" + pattern + "`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, Both);

		// Assert
		AssertDiagnostics(result, code);
	}

	/// <summary>A template that passes both checks is read as without them and extracts the same records.</summary>
	[Fact]
	public void Parse_TemplatePassingBothChecks_IsReadAsWithoutThem()
	{
		// Arrange
		string source = Lines("textextract 1", "field IFACE `\\S+`", "field MTU `\\d+`", "state Start", "  match `{{IFACE}}\\s+{{MTU}}` then emit", "  match `\\s*$`");
		string input = "Gi0/1 1500\n\nGi0/2 9000\n";

		// Act
		TemplateParseResult byDefault = TextExtractTemplate.Parse(source);
		TemplateParseResult strict = TextExtractTemplate.Parse(source, Both);

		// Assert
		Assert.Equal(TemplateDump.Render(byDefault), TemplateDump.Render(strict));
		ExtractResult expected = byDefault.Template!.Extract(input, cancellationToken: TestContext.Current.CancellationToken);
		ExtractResult actual = strict.Template!.Extract(input, cancellationToken: TestContext.Current.CancellationToken);
		Assert.Equal(2, actual.Records.Count);
		Assert.Equal(expected.Records, actual.Records);
	}

	/// <summary>A rule that the check cannot examine in full is rejected when the risk is rejected, although it reads by default and the linter reports no risk.</summary>
	/// <param name="pattern">The rule pattern.</param>
	[Theory]
	[MemberData(nameof(UnexaminedPatterns))]
	public void Parse_RuleTheCheckCannotExamineWhenTheRiskIsRejected_IsRejected(string pattern)
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `" + pattern + "`\n";

		// Act & Assert
		AssertRejectedAsNotExamined(source, 5);
	}

	/// <summary>A chain of fragments nests one group per reference; deeper than the check reads, a rule that uses it is rejected as not examined.</summary>
	[Fact]
	public void Parse_DeepFragmentChainWhenTheRiskIsRejected_IsRejected()
	{
		// Arrange
		List<string> lines = ["textextract 3", "fragment f0 `x`"];
		for (int i = 1; i < 40; i++)
		{
			lines.Add("fragment f" + i.ToString(CultureInfo.InvariantCulture) + " `{{@f" + (i - 1).ToString(CultureInfo.InvariantCulture) + "}}`");
		}

		lines.AddRange(["field A `{{@f39}}`", "state S", "  match `{{A}}`"]);

		// Act & Assert
		AssertRejectedAsNotExamined(Lines([.. lines]), 44);
	}

	/// <summary>A rule with more elements than the check reads is rejected; two long fields make one, and two shorter ones do not.</summary>
	[Fact]
	public void Parse_RuleWithMoreElementsThanTheCheckReads_IsRejected()
	{
		// Arrange
		string over = TwoLongFields(2_500);
		string within = TwoLongFields(2_000);

		// Act
		TemplateParseResult admitted = TextExtractTemplate.Parse(within, Risks);

		// Assert
		Assert.True(admitted.Succeeded);
		AssertRejectedAsNotExamined(over, 5);
	}

	/// <summary>A rule of which the check examines everything is admitted, with the diagnostics that it has by default.</summary>
	/// <param name="pattern">The rule pattern.</param>
	[Theory]
	[MemberData(nameof(ExaminedPatterns))]
	public void Parse_RuleTheCheckExaminesInFullWhenTheRiskIsRejected_IsAdmitted(string pattern)
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `" + pattern + "`\n";

		// Act
		TemplateParseResult byDefault = TextExtractTemplate.Parse(source);
		TemplateParseResult strict = TextExtractTemplate.Parse(source, Risks);

		// Assert
		Assert.True(strict.Succeeded);
		Assert.Equal(byDefault.Diagnostics, strict.Diagnostics);
	}

	/// <summary>A risk that the check sees beside a part that it cannot examine keeps its own reason, and the linter still reports it.</summary>
	[Fact]
	public void Parse_RiskSeenBesideAnUnexaminedPart_KeepsTheReasonOfTheLinter()
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `(?=\\s+)(a+)+{{OK}}`\n";
		TemplateParseResult byDefault = TextExtractTemplate.Parse(source);
		IReadOnlyList<Diagnostic> findings = TemplateLinter.Lint(byDefault.Template!, TestContext.Current.CancellationToken);
		string linted = Assert.Single(findings, static finding => finding.Code == DiagnosticCodes.TX0604).Message;

		// Act
		TemplateParseResult strict = TextExtractTemplate.Parse(source, Risks);

		// Assert
		Assert.StartsWith(LINTER_PREFIX, linted, StringComparison.Ordinal);
		Assert.Equal(REJECTION_PREFIX + linted[LINTER_PREFIX.Length..], Single(strict, "TX0312").Message);
	}

	/// <summary>The shapes that the remarks of the option list as not caught are admitted: the option is not a proof of safety.</summary>
	/// <param name="pattern">The rule pattern.</param>
	[Theory]
	[InlineData("(a+){20}{{OK}}")]
	[InlineData("(a{1,2})+{{OK}}")]
	[InlineData(@"\d*\d*\d*{{OK}}")]
	[InlineData("(?:a|a)(?:a|a){{OK}}")]
	[InlineData("(?:(?:a)|a)+{{OK}}")]
	[InlineData(@"(?:\d+x|\d\d+x)+{{OK}}")]
	[InlineData("(a+)+(?:$)")]
	[InlineData(@"(?:[\u0100-\u0200]+)+{{OK}}")]
	public void Parse_ShapeThatTheRemarksListAsNotCaught_IsAdmitted(string pattern)
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `" + pattern + "`\n";

		// Act
		TemplateParseResult strict = TextExtractTemplate.Parse(source, Risks);

		// Assert
		AssertDiagnostics(strict);
		Assert.True(strict.Succeeded);
	}

	/// <summary>A library reads every template with the strict options it was given.</summary>
	[Fact]
	public void Library_StrictOptions_ApplyToEveryTemplateItReads()
	{
		// Arrange
		RecordingSource source = new RecordingSource()
			.Add("risky", Lines("textextract 1", "field OK `y`", "state S", "  match `(a+)+{{OK}}` then emit"))
			.Add("ahead", Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}(?=a)` then emit"));
		const string Catalog = "catalog 1\nentry `p` `c` uses risky\nentry `p` `d` uses ahead";
		TemplateLibrary byDefault = source.CreateLibrary(Catalog);
		TemplateLibrary strict = source.CreateLibrary(Catalog, Both);

		// Act
		LibraryLookup? lookup = strict.Find("p", "c");
		TemplateParseResult ahead = strict.GetTemplate("ahead");

		// Assert
		Assert.True(byDefault.GetTemplate("risky").Succeeded);
		Assert.True(byDefault.GetTemplate("ahead").Succeeded);
		Assert.NotNull(lookup);
		Assert.False(lookup.Succeeded);
		Assert.Equal(["TX2015", "TX0312"], lookup.Diagnostics.Select(static diagnostic => diagnostic.Code));
		Assert.All(lookup.Diagnostics, static diagnostic => Assert.Equal("risky", diagnostic.Source));
		Assert.False(ahead.Succeeded);
		Assert.Equal(["TX0310", "TX0311"], ahead.Diagnostics.Select(static diagnostic => diagnostic.Code));
		Assert.All(ahead.Diagnostics, static diagnostic => Assert.Equal("ahead", diagnostic.Source));
	}

	// The rule at the given line is accepted by default and gets no finding of the linter for the risk; the option rejects it
	// with the reason of its own, beside the diagnostics that it has by default.
	private static void AssertRejectedAsNotExamined(string source, int line)
	{
		TemplateParseResult byDefault = TextExtractTemplate.Parse(source);
		TemplateParseResult strict = TextExtractTemplate.Parse(source, Risks);

		Assert.True(byDefault.Succeeded);
		Assert.DoesNotContain(TemplateLinter.Lint(byDefault.Template!, TestContext.Current.CancellationToken), static finding => finding.Code == DiagnosticCodes.TX0604);
		Assert.False(strict.Succeeded);
		Assert.Equal(byDefault.Diagnostics, strict.Diagnostics.Where(static diagnostic => diagnostic.Code != DiagnosticCodes.TX0312));
		Diagnostic rejection = Single(strict, "TX0312");
		Assert.Equal((line, 9), (rejection.Line, rejection.Column));
		Assert.Equal(REJECTION_PREFIX + NOT_EXAMINED_REASON, rejection.Message);
	}

	// Alternatives of which no two can match the same text.
	private static string Words(int count) =>
		string.Join('|', Enumerable.Range(0, count).Select(static index => "x" + index.ToString(CultureInfo.InvariantCulture) + "y"));

	private static string TwoLongFields(int length) =>
		Lines("textextract 1", "field A `" + new string('a', length) + "`", "field B `" + new string('b', length) + "`", "state S", "  match `{{A}}{{B}}`");

	// Whether the screen of each rule exists already, in the order of the states and rules. The screen is built on first use
	// and nothing but its lazy value tells whether reading built it.
	private static bool[] ScreensBuilt(TextExtractTemplate template)
	{
		FieldInfo? screen = typeof(CompiledRule).GetField("_screen", BindingFlags.NonPublic | BindingFlags.Instance);
		Assert.NotNull(screen);
		return [.. template.States.SelectMany(static state => state.Rules).Select(rule => ((Lazy<Regex?>)screen.GetValue(rule)!).IsValueCreated)];
	}
}
