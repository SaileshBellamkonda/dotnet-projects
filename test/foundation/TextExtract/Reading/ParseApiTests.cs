// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Tests of what the API promises about reading a template (sections 8.1, 8.5 and 8.9): <c>Parse</c>, <c>ParseOrThrow</c>,
/// <see cref="TemplateException"/>, the result type, the read-only lists, independence of the culture and use from several threads.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParseApiTests
{
	private const string RICH_TEMPLATE_SOURCE =
		"textextract 1\n"
		+ "field IFACE `\\S+` key required\n"
		+ "field ADDR `\\d+` collect placeholder \"-\"\n"
		+ "field TOTAL `\\d+` backfill\n"
		+ "at-end discard\n"
		+ "state Start\n"
		+ "  match `Interface {{IFACE}}` then goto Body\n"
		+ "state Body\n"
		+ "  match `Addr {{ADDR}}`\n"
		+ "  match `Total {{TOTAL}}` then emit\n";

	// ---------------------------------------------------------------- Parse and ParseOrThrow

	/// <summary>Parse throws ArgumentNullException for a null source, naming the parameter (section 8.5 of the TextExtract specification).</summary>
	[Fact]
	public void Parse_NullSource_ThrowsArgumentNullException()
	{
		// Arrange & Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => TextExtractTemplate.Parse(null!));

		// Assert
		Assert.Equal("source", exception.ParamName);
	}

	/// <summary>ParseOrThrow throws ArgumentNullException for a null source, naming the parameter (section 8.5).</summary>
	[Fact]
	public void ParseOrThrow_NullSource_ThrowsArgumentNullException()
	{
		// Arrange & Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => TextExtractTemplate.ParseOrThrow(null!));

		// Assert
		Assert.Equal("source", exception.ParamName);
	}

	/// <summary>An empty text is not an exception: it is a template with errors (section 8.1: strings).</summary>
	[Fact]
	public void Parse_EmptyText_ReturnsFailedResult()
	{
		// Arrange & Act
		TemplateParseResult result = TextExtractTemplate.Parse(string.Empty);

		// Assert
		Assert.False(result.Succeeded);
		Assert.Null(result.Template);
		Assert.NotEmpty(result.Diagnostics);
	}

	/// <summary>Parse never throws for template problems, however broken the text (section 8.5).</summary>
	/// <param name="source">The text.</param>
	[Theory]
	[InlineData("\0")]
	[InlineData("`")]
	[InlineData("\"")]
	[InlineData("textextract 1\nfield\nfield\nstate\nstate\nmatch\nmatch")]
	[InlineData("﻿")]
	[InlineData("\r\r\r\n\n")]
	[InlineData("textextract 1\nfield A `x` placeholder placeholder placeholder")]
	[InlineData("textextract 1\nfield A `x\nstate S\n  match `(((`")]
	[InlineData("{{{{{{{{")]
	[InlineData("\\\\\\\\")]
	public void Parse_BrokenText_ReturnsDiagnosticsWithoutThrowing(string source)
	{
		// Arrange & Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.False(result.Succeeded);
		Assert.Null(result.Template);
		Assert.Contains(result.Diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}

	/// <summary>A valid template has a model, and Succeeded and the diagnostics agree (section 8.5).</summary>
	[Fact]
	public void Parse_ValidTemplate_ReturnsTheModel()
	{
		// Arrange & Act
		TemplateParseResult result = TextExtractTemplate.Parse(RICH_TEMPLATE_SOURCE);

		// Assert
		Assert.True(result.Succeeded);
		Assert.NotNull(result.Template);
		Assert.Empty(result.Diagnostics);
	}

	/// <summary>ParseOrThrow returns the template of a valid text, also when warnings accompany it (section 8.5).</summary>
	[Fact]
	public void ParseOrThrow_ValidTemplateWithWarnings_ReturnsTheTemplate()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field Spare `x`", "state S", "  match `{{OK}}`");

		// Act
		TextExtractTemplate template = TextExtractTemplate.ParseOrThrow(source);

		// Assert
		AssertNames(template.FieldNames, "OK", "Spare");
	}

	/// <summary>ParseOrThrow throws a TemplateException that carries every diagnostic and whose message is the first error's text form (section 8.5).</summary>
	[Fact]
	public void ParseOrThrow_InvalidTemplate_ThrowsWithAllDiagnostics()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field Spare `x`", "state S", "  match `{{OK}}` then goto Nowhere", "  match `(`");
		TemplateParseResult expected = TextExtractTemplate.Parse(source);

		// Act
		TemplateException exception = Assert.Throws<TemplateException>(() => TextExtractTemplate.ParseOrThrow(source));

		// Assert
		Assert.Equal(expected.Diagnostics.ToArray(), exception.Diagnostics.ToArray());
		Diagnostic firstError = expected.Diagnostics.First(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Equal(firstError.ToString(), exception.Message);
		Assert.Equal(DiagnosticSeverity.Warning, expected.Diagnostics[0].Severity);
		Assert.NotEqual(expected.Diagnostics[0].ToString(), exception.Message);
	}

	/// <summary>ParseOrThrow throws ArgumentOutOfRangeException for invalid options, like Parse (section 8.4).</summary>
	[Fact]
	public void ParseOrThrow_InvalidOptions_ThrowsArgumentOutOfRange()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxRules = 0 });

		// Act & Assert
		Assert.Throws<ArgumentOutOfRangeException>(() => TextExtractTemplate.ParseOrThrow(BASE_TEMPLATE, options));
	}

	/// <summary>ParseOrThrow honours the options it is given (section 8.5).</summary>
	[Fact]
	public void ParseOrThrow_OptionsWithASmallLimit_ThrowsTooLarge()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxTemplateChars = 10 });

		// Act
		TemplateException exception = Assert.Throws<TemplateException>(() => TextExtractTemplate.ParseOrThrow(BASE_TEMPLATE, options));

		// Assert
		Diagnostic diagnostic = Assert.Single(exception.Diagnostics);
		Assert.Equal("TX0001", diagnostic.Code);
	}

	// ---------------------------------------------------------------- TemplateException

	/// <summary>The parameterless constructor leaves the diagnostics empty (section 8.5).</summary>
	[Fact]
	public void TemplateException_ParameterlessConstructor_HasNoDiagnostics()
	{
		// Arrange & Act
		TemplateException exception = new();

		// Assert
		Assert.Empty(exception.Diagnostics);
	}

	/// <summary>The message constructor keeps the message and leaves the diagnostics empty (section 8.5).</summary>
	[Fact]
	public void TemplateException_MessageConstructor_KeepsTheMessage()
	{
		// Arrange & Act
		TemplateException exception = new("something happened");

		// Assert
		Assert.Equal("something happened", exception.Message);
		Assert.Empty(exception.Diagnostics);
	}

	/// <summary>The message and inner exception constructor keeps both and leaves the diagnostics empty (section 8.5).</summary>
	[Fact]
	public void TemplateException_MessageAndInnerConstructor_KeepsBoth()
	{
		// Arrange
		InvalidOperationException inner = new("inner");

		// Act
		TemplateException exception = new("outer", inner);

		// Assert
		Assert.Equal("outer", exception.Message);
		Assert.Same(inner, exception.InnerException);
		Assert.Empty(exception.Diagnostics);
	}

	/// <summary>The diagnostics constructor uses the first error's text form as the message and keeps the list (section 8.5).</summary>
	[Fact]
	public void TemplateException_DiagnosticsConstructor_UsesTheFirstErrorAsTheMessage()
	{
		// Arrange
		Diagnostic warning = new("TX0112", DiagnosticSeverity.Warning, "unused", 3, 7);
		Diagnostic first = new("TX0104", DiagnosticSeverity.Error, "duplicate", 4, 7);
		Diagnostic second = new("TX0301", DiagnosticSeverity.Error, "invalid", 5, 9);

		// Act
		TemplateException exception = new(new List<Diagnostic> { warning, first, second });

		// Assert
		Diagnostic[] expected = [warning, first, second];
		Assert.Equal(first.ToString(), exception.Message);
		Assert.Equal(expected, exception.Diagnostics.ToArray());
	}

	/// <summary>The diagnostics constructor throws ArgumentNullException for null (section 8.5).</summary>
	[Fact]
	public void TemplateException_DiagnosticsConstructor_NullThrowsArgumentNull()
	{
		// Arrange & Act & Assert
		Assert.Throws<ArgumentNullException>(() => new TemplateException((IReadOnlyList<Diagnostic>)null!));
	}

	/// <summary>The diagnostics constructor throws ArgumentException when the list holds no error (section 8.5).</summary>
	[Fact]
	public void TemplateException_DiagnosticsConstructor_ListWithoutAnErrorThrowsArgument()
	{
		// Arrange
		List<Diagnostic> empty = [];
		List<Diagnostic> warningsOnly = [new Diagnostic("TX0112", DiagnosticSeverity.Warning, "unused", 3, 7), new Diagnostic("TX0310", DiagnosticSeverity.Info, "i", 5, 9)];

		// Act & Assert
		Assert.Throws<ArgumentException>(() => new TemplateException(empty));
		Assert.Throws<ArgumentException>(() => new TemplateException(warningsOnly));
	}

	/// <summary>The exception is an Exception, so a catch of the base type sees it.</summary>
	[Fact]
	public void TemplateException_IsAnException()
	{
		// Arrange & Act
		TemplateException exception = new("x");

		// Assert
		Assert.IsAssignableFrom<Exception>(exception);
	}

	// ---------------------------------------------------------------- the template and its lists

	/// <summary>The template compiles to the members of section 8.5.</summary>
	[Fact]
	public void Template_Members_DescribeTheCompiledTemplate()
	{
		// Arrange & Act
		TextExtractTemplate template = ParseClean(RICH_TEMPLATE_SOURCE);

		// Assert
		AssertNames(template.FieldNames, "IFACE", "ADDR", "TOTAL");
		AssertNames(template.KeyFieldNames, "IFACE");
		AssertNames(template.StateNames, "Start", "Body");
		Assert.Equal(AtEndBehavior.Discard, template.AtEnd);
		Assert.Equal(3, template.RuleCount);
		Assert.Equal(0, template.BacktrackingRuleCount);
		Assert.Equal(3, template.Fields.Count);
		Assert.True(template.Fields[0].IsKey && template.Fields[0].IsRequired);
		Assert.True(template.Fields[1].IsCollect);
		Assert.Equal("-", template.Fields[1].Placeholder);
		Assert.True(template.Fields[2].IsBackfill);
		Assert.Equal("\\d+", template.Fields[2].Pattern);
	}

	/// <summary>A template is an extractor, and its field names are those of the extractor interface (section 8.5).</summary>
	[Fact]
	public void Template_IsAnExtractor_WithTheSameFieldNames()
	{
		// Arrange
		TextExtractTemplate template = ParseClean(RICH_TEMPLATE_SOURCE);

		// Act
		IExtractor extractor = Assert.IsAssignableFrom<IExtractor>(template);

		// Assert
		AssertNames(extractor.FieldNames, "IFACE", "ADDR", "TOTAL");
	}

	/// <summary>The lists that the template and the results expose cannot be modified through the interface (section 8.1).</summary>
	[Fact]
	public void Lists_HandedOutByTheApi_AreReadOnly()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y` key", "field Spare `x`", "state S", "  match `{{OK}}`");
		TemplateParseResult result = TextExtractTemplate.Parse(source);
		TextExtractTemplate template = result.Template!;
		IExtractor extractor = Assert.IsAssignableFrom<IExtractor>(template);

		// Act & Assert
		AssertReadOnly(template.FieldNames, "x");
		AssertReadOnly(template.KeyFieldNames, "x");
		AssertReadOnly(template.StateNames, "x");
		AssertReadOnly(extractor.FieldNames, "x");
		AssertReadOnly(template.Fields, template.Fields[0]);
		AssertReadOnly(result.Diagnostics, result.Diagnostics[0]);
	}

	/// <summary>The diagnostics of a failed result are read-only too.</summary>
	[Fact]
	public void Diagnostics_OfAFailedResult_AreReadOnly()
	{
		// Arrange
		TemplateParseResult result = TextExtractTemplate.Parse(string.Empty);

		// Act & Assert
		AssertReadOnly(result.Diagnostics, result.Diagnostics[0]);
	}

	/// <summary>The members of a template return the same content every time they are read (section 8.1: immutable).</summary>
	[Fact]
	public void Template_RepeatedReads_ReturnTheSameContent()
	{
		// Arrange
		TextExtractTemplate template = ParseClean(RICH_TEMPLATE_SOURCE);

		// Act
		string[] firstNames = [.. template.FieldNames];
		string[] secondNames = [.. template.FieldNames];

		// Assert
		Assert.Equal(firstNames, secondNames);
		Assert.Equal(template.Fields.Count, template.Fields.Count);
		Assert.Equal(template.Fields[1].Pattern, template.Fields[1].Pattern);
		Assert.Equal(template.RuleCount, template.RuleCount);
	}

	/// <summary>Reading the same text twice yields two independent templates with the same shape.</summary>
	[Fact]
	public void Parse_SameTextTwice_YieldsTemplatesOfTheSameShape()
	{
		// Arrange & Act
		TextExtractTemplate first = ParseClean(RICH_TEMPLATE_SOURCE);
		TextExtractTemplate second = ParseClean(RICH_TEMPLATE_SOURCE);

		// Assert
		Assert.NotSame(first, second);
		AssertNames(first.FieldNames, [.. second.FieldNames]);
		AssertNames(first.StateNames, [.. second.StateNames]);
		Assert.Equal(first.RuleCount, second.RuleCount);
		Assert.Equal(first.AtEnd, second.AtEnd);
	}

	// ---------------------------------------------------------------- culture and threads

	/// <summary>Reading does not consult the current culture: under a Turkish culture names that differ in the case of an I are still duplicates (section 4.6).</summary>
	[Fact]
	public void Parse_UnderATurkishCulture_ComparesNamesOrdinally()
	{
		// Arrange
		if (!TryGetCulture("tr-TR", out CultureInfo? turkish))
		{
			Assert.Skip("The culture tr-TR is not available on this platform.");
		}

		string source = Lines("textextract 1", "field Id `x`", "field ID `y`", "state S", "  match `{{Id}}`");
		CultureInfo previous = CultureInfo.CurrentCulture;
		try
		{
			CultureInfo.CurrentCulture = turkish!;

			// Act
			TemplateParseResult result = TextExtractTemplate.Parse(source);

			// Assert
			AssertDiagnostics(result, "TX0104 3:7");
		}
		finally
		{
			CultureInfo.CurrentCulture = previous;
		}
	}

	/// <summary>Reading does not consult the current culture: the keywords that contain an i are read the same under a Turkish culture (section 4.6).</summary>
	[Fact]
	public void Parse_UnderATurkishCulture_ReadsKeywordsWithAnIOrdinally()
	{
		// Arrange
		if (!TryGetCulture("tr-TR", out CultureInfo? turkish))
		{
			Assert.Skip("The culture tr-TR is not available on this platform.");
		}

		string source = Lines(
			"textextract 1",
			"field ID `x` required",
			"field FINISH `y` backfill",
			"at-end discard",
			"state Start",
			"  match `{{ID}}` then emit, goto Done",
			"  match `{{FINISH}}` then reset, fall-through",
			"  match `x` then finish",
			"state Done",
			"  match `` then goto Start");
		CultureInfo previous = CultureInfo.CurrentCulture;
		try
		{
			CultureInfo.CurrentCulture = turkish!;

			// Act
			TextExtractTemplate template = ParseClean(source);

			// Assert
			AssertNames(template.FieldNames, "ID", "FINISH");
			Assert.Equal(4, template.RuleCount);
		}
		finally
		{
			CultureInfo.CurrentCulture = previous;
		}
	}

	/// <summary>Templates are read from many threads at once with identical results (section 8.1).</summary>
	[Fact]
	public void Parse_FromManyThreads_GivesIdenticalResults()
	{
		// Arrange
		string source = RICH_TEMPLATE_SOURCE + "  match `x{{ADDR}}(?=y)`\n";
		string[] expected = Positions(TextExtractTemplate.Parse(source));
		string[][] results = new string[32][];

		// Act
		Parallel.For(0, results.Length, index => results[index] = Positions(TextExtractTemplate.Parse(source)));

		// Assert
		string[] onlyInfo = ["TX0310 11:9"];
		Assert.All(results, actual => Assert.Equal(expected, actual));
		Assert.Equal(onlyInfo, expected);
	}

	/// <summary>One template is read from many threads at once (section 8.1: compiled templates are immutable and shareable).</summary>
	[Fact]
	public void Template_SharedAcrossThreads_ReadsConsistently()
	{
		// Arrange
		TextExtractTemplate template = ParseClean(RICH_TEMPLATE_SOURCE);
		string[] expectedFields = [.. template.FieldNames];
		int[] counts = new int[64];

		// Act
		Parallel.For(
			0,
			counts.Length,
			index =>
			{
				string[] fields = [.. template.FieldNames];
				counts[index] = fields.SequenceEqual(expectedFields, StringComparer.Ordinal)
					&& template.RuleCount == 3
					&& template.StateNames.Count == 2
					&& template.Fields[1].Placeholder == "-"
					? 1
					: 0;
			});

		// Assert
		Assert.All(counts, static count => Assert.Equal(1, count));
	}
}
