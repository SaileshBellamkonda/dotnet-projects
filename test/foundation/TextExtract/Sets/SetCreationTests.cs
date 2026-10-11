// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Shared.DiagnosticFormat;
using static GoldBull.TextExtract.Shared.TemplateTexts;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Sets;

/// <summary>
/// Tests of the validation made when a template set is created (sections 3.11, 6.4 and 8.6): the vectors E.TX2001 to E.TX2004 and the
/// rules around them: which templates need keys, how key names are compared, what a set of one template is, the unnamed set and
/// the columns of the set.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class SetCreationTests
{
	private static TemplateSetResult Create(string[] templates, string[]? names, string name = "set")
	{
		TextExtractTemplate[] compiled = [.. templates.Select(static text => Compile(text))];
		return TemplateSet.Create(name, compiled, names);
	}

	private static void AssertRejected(TemplateSetResult result, params IReadOnlyList<string> diagnostics)
	{
		Assert.False(result.Succeeded, "The set was created: " + Describe(result.Diagnostics));
		Assert.Null(result.Set);
		Assert.Equal(diagnostics, Render(result.Diagnostics));
	}

	private static TemplateSet AssertCreated(TemplateSetResult result, params IReadOnlyList<string> diagnostics)
	{
		Assert.True(result.Succeeded, "The set was not created: " + Describe(result.Diagnostics));
		Assert.NotNull(result.Set);
		Assert.Equal(diagnostics, Render(result.Diagnostics));
		return result.Set;
	}

	/// <summary>E.TX2001: a set needs at least one template; this is a diagnostic, not an exception.</summary>
	[Fact]
	public void Create_ETX2001_NoTemplates_ReportsEmptySet()
	{
		// Act
		TemplateSetResult result = TemplateSet.Create("x", []);

		// Assert
		AssertRejected(result, "TX2001 0:0");
		Diagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Equal("A template set needs at least one template.", diagnostic.Message);
		Assert.Null(diagnostic.Source);
		Assert.Equal("TX2001 Error: A template set needs at least one template.", diagnostic.ToString());
	}

	/// <summary>E.TX2001: an empty list with an empty list of names is the same diagnostic.</summary>
	[Fact]
	public void Create_ETX2001_NoTemplatesAndNoNames_ReportsEmptySet()
	{
		// Act
		TemplateSetResult result = TemplateSet.Create("x", [], []);

		// Assert
		AssertRejected(result, "TX2001 0:0");
	}

	/// <summary>E.TX2002: a template without a key in a set of several templates is reported with its name as the source.</summary>
	[Fact]
	public void Create_ETX2002_SecondTemplateWithoutKey_ReportsSetMissingKey()
	{
		// Act
		TemplateSetResult result = Create([KEYED_ID_NAME, UNKEYED_CODE_IP], ["first", "second"]);

		// Assert
		AssertRejected(result, "TX2002 0:0 (Source second)");
		Diagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Equal("Template 'second' declares no key field, but sets of several templates join their rows on key fields.", diagnostic.Message);
	}

	/// <summary>E.TX2002.b: the first template has no key; it is reported, and nothing is compared with it, so TX2003 cannot arise.</summary>
	[Fact]
	public void Create_ETX2002b_FirstTemplateWithoutKey_ReportsOnlyTheFirst()
	{
		// Act
		TemplateSetResult result = Create([UNKEYED_CODE, KEYED_ID_IP], ["first", "second"]);

		// Assert
		AssertRejected(result, "TX2002 0:0 (Source first)");
		Assert.Equal(
			"Template 'first' declares no key field, but sets of several templates join their rows on key fields.",
			result.Diagnostics[0].Message);
	}

	/// <summary>E.TX2002.c: in a set created without names the source is null and the message calls the template <c>#2</c>.</summary>
	[Fact]
	public void Create_ETX2002c_NoNames_UsesThePositionInTheMessageAndNoSource()
	{
		// Act
		TemplateSetResult result = Create([KEYED_ID_NAME, UNKEYED_CODE_IP], null);

		// Assert
		AssertRejected(result, "TX2002 0:0");
		Assert.Equal(
			"Template '#2' declares no key field, but sets of several templates join their rows on key fields.",
			result.Diagnostics[0].Message);
		Assert.Null(result.Diagnostics[0].Source);
	}

	/// <summary>E.TX2002.d: when the first template has no key, no template is compared at all, so the different keys of the others are not reported.</summary>
	[Fact]
	public void Create_ETX2002d_FirstWithoutKeyAndOthersWithDifferentKeys_ReportsOnlyTheFirst()
	{
		// Act
		TemplateSetResult result = Create([UNKEYED_CODE_NAME, KEYED_ID_IP, KEYED_SLOT_PORT], ["first", "second", "third"]);

		// Assert
		AssertRejected(result, "TX2002 0:0 (Source first)");
	}

	/// <summary>E.TX2002.e: a set that fails the validation has no columns, so TX2004 is not reported for the field that the second template repeats.</summary>
	[Fact]
	public void Create_ETX2002e_ValidationFailureAndRepeatedField_ReportsNoDuplicateColumn()
	{
		// Act
		TemplateSetResult result = Create([KEYED_ID_NAME, UNKEYED_CODE_NAME], ["first", "second"]);

		// Assert
		AssertRejected(result, "TX2002 0:0 (Source second)");
	}

	/// <summary>E.TX2003: key names that differ from those of the first template are reported with both lists in declaration order.</summary>
	[Fact]
	public void Create_ETX2003_DifferentKeys_ReportsSetKeyMismatch()
	{
		// Act
		TemplateSetResult result = Create([KEYED_ID_NAME, KEYED_ID_SLOT], ["first", "second"]);

		// Assert
		AssertRejected(result, "TX2003 0:0 (Source second)");
		Diagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Equal("Template 'second' has key fields (ID, SLOT) that differ from those of 'first' (ID).", diagnostic.Message);
	}

	/// <summary>E.TX2004: a repeated non-key field is a warning, the set is created, and the warning names the later template.</summary>
	[Fact]
	public void Create_ETX2004_RepeatedNonKeyField_WarnsAndCreatesTheSet()
	{
		// Act
		TemplateSetResult result = Create([KEYED_ID_NAME, KEYED_ID_NAME], ["first", "second"]);

		// Assert
		TemplateSet set = AssertCreated(result, "TX2004 0:0 (Source second)");
		Diagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
		Assert.Equal("Field 'NAME' of template 'second' is hidden by the field of the same name in an earlier template.", diagnostic.Message);
		Assert.Equal(["ID", "NAME"], set.FieldNames.ToArray());
	}

	/// <summary>The messages of a set created without names call the templates <c>#1</c>, <c>#2</c>, ... by their position.</summary>
	[Fact]
	public void Create_NoNames_TX2003AndTX2004MessagesUsePositions()
	{
		// Act
		TemplateSetResult mismatch = Create([KEYED_ID_NAME, KEYED_ID_SLOT], null);
		TemplateSetResult duplicate = Create([KEYED_ID_NAME, KEYED_ID_NAME], null);

		// Assert
		AssertRejected(mismatch, "TX2003 0:0");
		Assert.Equal("Template '#2' has key fields (ID, SLOT) that differ from those of '#1' (ID).", mismatch.Diagnostics[0].Message);
		AssertCreated(duplicate, "TX2004 0:0");
		Assert.Equal("Field 'NAME' of template '#2' is hidden by the field of the same name in an earlier template.", duplicate.Diagnostics[0].Message);
		Assert.Null(duplicate.Diagnostics[0].Source);
	}

	/// <summary>A set of one template needs no key and reports none of TX2002 to TX2004.</summary>
	[Fact]
	public void Create_OneTemplateWithoutKey_IsCreatedWithoutDiagnostics()
	{
		// Act
		TemplateSetResult named = Create([UNKEYED_CODE_NAME], ["only"]);
		TemplateSetResult unnamed = Create([UNKEYED_CODE_NAME], null);

		// Assert
		TemplateSet set = AssertCreated(named);
		Assert.Equal(["CODE", "NAME"], set.FieldNames.ToArray());
		AssertCreated(unnamed);
	}

	/// <summary>A set of one template with a key is created without diagnostics, and its columns are the fields of the template.</summary>
	[Fact]
	public void Create_OneTemplateWithKey_HasTheColumnsOfTheTemplate()
	{
		// Act
		TemplateSet set = AssertCreated(Create([KEYED_ID_NAME], ["only"], "single"));

		// Assert
		Assert.Equal("single", set.Name);
		Assert.Single(set.Templates);
		Assert.Equal(["ID", "NAME"], set.FieldNames.ToArray());
	}

	/// <summary>Key field names are compared ignoring case: <c>Id</c> and <c>ID</c> are the same key.</summary>
	[Fact]
	public void Create_KeysThatDifferInCaseOnly_AreTheSameKeys()
	{
		// Arrange
		const string LOWER = """
			textextract 1
			field id `\d+` key
			field VALUE `\S+`
			state Start
					match `{{id}}\s+{{VALUE}}` then emit
			""";

		// Act
		TemplateSet set = AssertCreated(Create([KEYED_ID_NAME, LOWER], ["first", "second"]));

		// Assert
		Assert.Equal(["ID", "NAME", "VALUE"], set.FieldNames.ToArray());
	}

	/// <summary>The keys are compared as sets: the same names in another order are the same keys.</summary>
	[Fact]
	public void Create_SameKeysInAnotherOrder_AreTheSameKeys()
	{
		// Arrange
		const string AB = """
			textextract 1
			field A `\d+` key
			field B `\d+` key
			field X `\S+`
			state Start
					match `{{A}}\s+{{B}}\s+{{X}}` then emit
			""";
		const string BA = """
			textextract 1
			field B `\d+` key
			field A `\d+` key
			field Y `\S+`
			state Start
					match `{{B}}\s+{{A}}\s+{{Y}}` then emit
			""";

		// Act
		TemplateSet set = AssertCreated(Create([AB, BA], ["first", "second"]));

		// Assert
		Assert.Equal(["A", "B", "X", "Y"], set.FieldNames.ToArray());
	}

	/// <summary>A later template with only some of the keys of the first, or with more, is a mismatch; the lists are in declaration order.</summary>
	[Fact]
	public void Create_SubsetOfTheKeys_ReportsSetKeyMismatch()
	{
		// Arrange
		const string TWO_KEYS = """
			textextract 1
			field ID `\d+` key
			field SLOT `\d+` key
			field NAME `\S+`
			state Start
					match `{{ID}}\s+{{SLOT}}\s+{{NAME}}` then emit
			""";

		// Act
		TemplateSetResult result = Create([TWO_KEYS, KEYED_ID_IP], ["first", "second"]);

		// Assert
		AssertRejected(result, "TX2003 0:0 (Source second)");
		Assert.Equal("Template 'second' has key fields (ID) that differ from those of 'first' (ID, SLOT).", result.Diagnostics[0].Message);
	}

	/// <summary>Key names that share nothing with the first template's are a mismatch.</summary>
	[Fact]
	public void Create_CompletelyDifferentKeys_ReportsSetKeyMismatch()
	{
		// Act
		TemplateSetResult result = Create([KEYED_ID_NAME, KEYED_SLOT_PORT], ["first", "second"]);

		// Assert
		AssertRejected(result, "TX2003 0:0 (Source second)");
		Assert.Equal("Template 'second' has key fields (SLOT) that differ from those of 'first' (ID).", result.Diagnostics[0].Message);
	}

	/// <summary>Every later template that differs from the first is reported, in template order, each with its own source.</summary>
	[Fact]
	public void Create_SeveralMismatchingTemplates_AreReportedInTemplateOrder()
	{
		// Act
		TemplateSetResult result = Create([KEYED_ID_NAME, KEYED_ID_SLOT, KEYED_SLOT_PORT], ["first", "second", "third"]);

		// Assert
		AssertRejected(result, "TX2003 0:0 (Source second)", "TX2003 0:0 (Source third)");
	}

	/// <summary>A template without a key and a template with other keys are both reported; the key set of the first still applies to the others.</summary>
	[Fact]
	public void Create_MissingKeyThenMismatch_ReportsBothInTemplateOrder()
	{
		// Act
		TemplateSetResult result = Create([KEYED_ID_NAME, UNKEYED_CODE_IP, KEYED_SLOT_PORT], ["first", "second", "third"]);

		// Assert
		AssertRejected(result, "TX2002 0:0 (Source second)", "TX2003 0:0 (Source third)");
	}

	/// <summary>Every template without a key is reported, one diagnostic each.</summary>
	[Fact]
	public void Create_SeveralTemplatesWithoutKey_AreEachReported()
	{
		// Act
		TemplateSetResult result = Create([KEYED_ID_NAME, UNKEYED_CODE_IP, UNKEYED_CODE_NAME], ["first", "second", "third"]);

		// Assert
		AssertRejected(result, "TX2002 0:0 (Source second)", "TX2002 0:0 (Source third)");
	}

	/// <summary>A key field repeated in a later template adds no column and is not reported; a non-key field repeated is reported once per field.</summary>
	[Fact]
	public void Create_RepeatedKeyField_IsNotReported()
	{
		// Act
		TemplateSet set = AssertCreated(Create([KEYED_ID_NAME, KEYED_ID_IP], ["first", "second"]));

		// Assert
		Assert.Equal(["ID", "NAME", "IP"], set.FieldNames.ToArray());
	}

	/// <summary>A non-key field that repeats an earlier name ignoring case is hidden by the earlier column.</summary>
	[Fact]
	public void Create_NonKeyFieldRepeatedIgnoringCase_IsHiddenAndReported()
	{
		// Arrange
		const string LOWER_NAME = """
			textextract 1
			field ID `\d+` key
			field name `\S+`
			field IP `\S+`
			state Start
					match `{{ID}}\s+{{name}}\s+{{IP}}` then emit
			""";

		// Act
		TemplateSet set = AssertCreated(Create([KEYED_ID_NAME, LOWER_NAME], ["first", "second"]), "TX2004 0:0 (Source second)");

		// Assert
		Assert.Equal(["ID", "NAME", "IP"], set.FieldNames.ToArray());
	}

	/// <summary>The columns of a set are those of the first template followed by the new fields of each later template in order, and every hidden field is reported in template order.</summary>
	[Fact]
	public void Create_ThreeTemplates_JoinsTheColumnsInTemplateOrderAndReportsEveryHiddenField()
	{
		// Arrange
		const string FIRST = """
			textextract 1
			field K `\d+` key
			field A `\S+`
			field B `\S+`
			state Start
					match `f\s+{{K}}\s+{{A}}\s+{{B}}` then emit
			""";
		const string SECOND = """
			textextract 1
			field K `\d+` key
			field C `\S+`
			field A `\S+`
			field D `\S+`
			state Start
					match `s\s+{{K}}\s+{{C}}\s+{{A}}\s+{{D}}` then emit
			""";
		const string THIRD = """
			textextract 1
			field K `\d+` key
			field D `\S+`
			field E `\S+`
			field B `\S+`
			state Start
					match `t\s+{{K}}\s+{{D}}\s+{{E}}\s+{{B}}` then emit
			""";

		// Act
		TemplateSetResult result = Create([FIRST, SECOND, THIRD], ["first", "second", "third"]);

		// Assert
		TemplateSet set = AssertCreated(result, "TX2004 0:0 (Source second)", "TX2004 0:0 (Source third)", "TX2004 0:0 (Source third)");
		Assert.Equal(["K", "A", "B", "C", "D", "E"], set.FieldNames.ToArray());
		Assert.Contains("'A'", result.Diagnostics[0].Message, StringComparison.Ordinal);
		Assert.Contains("'D'", result.Diagnostics[1].Message, StringComparison.Ordinal);
		Assert.Contains("'B'", result.Diagnostics[2].Message, StringComparison.Ordinal);
		Assert.All(result.Diagnostics, static diagnostic => Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity));
	}

	/// <summary>The set keeps its name, its templates in order and the joined columns; the templates are the objects given.</summary>
	[Fact]
	public void Create_ValidSet_ExposesNameTemplatesAndColumns()
	{
		// Arrange
		TextExtractTemplate first = Compile(HOSTS);
		TextExtractTemplate second = Compile(ADDRESSES);

		// Act
		TemplateSetResult result = TemplateSet.Create("hosts", [first, second], ["h", "a"]);

		// Assert
		TemplateSet set = AssertCreated(result);
		Assert.Equal("hosts", set.Name);
		Assert.Equal(2, set.Templates.Count);
		Assert.Same(first, set.Templates[0]);
		Assert.Same(second, set.Templates[1]);
		Assert.Equal(["ID", "NAME", "IP"], set.FieldNames.ToArray());
	}

	/// <summary>A set is an <see cref="IExtractor"/> whose field names are its columns.</summary>
	[SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "The test is about the interface.")]
	[Fact]
	public void Create_ValidSet_IsAnExtractorWithTheSameColumns()
	{
		// Act
		TemplateSet set = AssertCreated(Create([HOSTS, ADDRESSES], null, "hosts"));
		IExtractor extractor = Assert.IsAssignableFrom<IExtractor>(set);

		// Assert
		Assert.Equal(set.FieldNames.ToArray(), extractor.FieldNames.ToArray());
	}

	/// <summary>The set does not depend on the list of templates that the caller passed: changing it afterwards changes nothing (the exposed list stays what it was).</summary>
	[Fact]
	public void Create_CallerChangesItsListsAfterwards_TheSetIsUnchanged()
	{
		// Arrange
		List<TextExtractTemplate> templates = [Compile(HOSTS), Compile(ADDRESSES)];
		List<string> names = ["h", "a"];
		TemplateSet set = AssertCreated(TemplateSet.Create("hosts", templates, names));

		// Act
		templates.Clear();
		names[0] = "changed";

		// Assert
		Assert.Equal(2, set.Templates.Count);
		Assert.Equal(["ID", "NAME", "IP"], set.FieldNames.ToArray());
		ExtractResult result = set.Extract("host 1 a\nip 1 10.0.0.1\n");
		Assert.True(result.Succeeded);
		Assert.Single(result.Records);
	}

	/// <summary>The names of the templates are used as the source of the diagnostics, in the order given, and never as the name of the set.</summary>
	[Fact]
	public void Create_NamesGiven_AreTheSourceOfTheDiagnosticsNotTheNameOfTheSet()
	{
		// Act
		TemplateSetResult result = Create([KEYED_ID_NAME, UNKEYED_CODE_IP], ["alpha", "beta"], "the set");

		// Assert
		AssertRejected(result, "TX2002 0:0 (Source beta)");
		Assert.DoesNotContain("the set", result.Diagnostics[0].Message, StringComparison.Ordinal);
	}

	/// <summary>A diagnostic of a set has position 0:0 and ToString leaves the position out.</summary>
	[Fact]
	public void Create_Diagnostics_HavePositionZero()
	{
		// Act
		TemplateSetResult result = Create([KEYED_ID_NAME, KEYED_ID_SLOT, UNKEYED_CODE_IP], ["first", "second", "third"]);

		// Assert
		Assert.NotEmpty(result.Diagnostics);
		Assert.All(
			result.Diagnostics,
			static diagnostic =>
			{
				Assert.Equal(0, diagnostic.Line);
				Assert.Equal(0, diagnostic.Column);
				Assert.DoesNotContain(" at ", diagnostic.ToString(), StringComparison.Ordinal);
			});
	}
}
