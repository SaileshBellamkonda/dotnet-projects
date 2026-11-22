// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Templates.TemplateImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

/// <summary>
/// Tests of <see cref="ImportOptions"/> and <see cref="ImportResult"/> as the template importer uses them (section 2 of docs/dev/textextract/converter-spec.md): the defaults,
/// the <c>with</c> expression and value equality of the options, and the relation between <c>Succeeded</c>, <c>Text</c> and
/// <c>Diagnostics</c> of a result.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateImportOptionsTests
{
	private const string VALID_LEGACY = "Value A (\\S+)\n\nStart\n  ^a ${A}\n";

	// ---------------------------------------------------------------- ImportOptions

	/// <summary>The options created with the two required strings carry the notice by default and the default limits.</summary>
	[Fact]
	public void ImportOptions_New_HasTheDocumentedDefaults()
	{
		// Arrange & Act
		ImportOptions options = new() { SourcePath = "p", UpstreamTag = "t" };

		// Assert
		Assert.Equal("p", options.SourcePath);
		Assert.Equal("t", options.UpstreamTag);
		Assert.True(options.IncludeNotice);
		Assert.Equal(TemplateLimits.Default, options.Limits);
		Assert.Equal(CatalogOptions.Default, options.CatalogLimits);
	}

	/// <summary>The options are a record: the <c>with</c> expression copies them and changes only the named property.</summary>
	[Fact]
	public void ImportOptions_With_ChangesOnlyTheNamedProperty()
	{
		// Arrange
		ImportOptions original = new() { SourcePath = "p", UpstreamTag = "t" };

		// Act
		ImportOptions changed = original with { IncludeNotice = false };
		ImportOptions limited = original with { Limits = TemplateLimits.Default with { MaxFields = 7 } };
		ImportOptions catalogued = original with { CatalogLimits = CatalogOptions.Default with { MaxEntries = 9 } };

		// Assert
		Assert.True(original.IncludeNotice);
		Assert.False(changed.IncludeNotice);
		Assert.Equal("p", changed.SourcePath);
		Assert.Equal("t", changed.UpstreamTag);
		Assert.Equal(7, limited.Limits.MaxFields);
		Assert.Equal(TemplateLimits.Default, original.Limits);
		Assert.Equal(9, catalogued.CatalogLimits.MaxEntries);
		Assert.Equal(CatalogOptions.Default, original.CatalogLimits);
	}

	/// <summary>Two options with the same values are equal and have the same hash code; any difference makes them unequal.</summary>
	[Fact]
	public void ImportOptions_Equality_IsByValue()
	{
		// Arrange
		ImportOptions first = new() { SourcePath = "p", UpstreamTag = "t" };
		ImportOptions second = new() { SourcePath = "p", UpstreamTag = "t" };

		// Act & Assert
		Assert.Equal(first, second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
		Assert.NotEqual(first, second with { SourcePath = "q" });
		Assert.NotEqual(first, second with { UpstreamTag = "u" });
		Assert.NotEqual(first, second with { IncludeNotice = false });
		Assert.NotEqual(first, second with { Limits = TemplateLimits.Default with { MaxRules = 1 } });
		Assert.NotEqual(first, second with { CatalogLimits = CatalogOptions.Default with { MaxEntries = 1 } });
	}

	/// <summary>Options that were not given set <c>IncludeNotice</c> are converted with the notice: the default is the safe one for a licence obligation.</summary>
	[Fact]
	public void Convert_DefaultOptions_WriteTheNotice()
	{
		// Arrange
		ImportOptions options = new() { SourcePath = "dir/file.textfsm", UpstreamTag = "v1.0.0" };

		// Act
		string text = ConvertText(VALID_LEGACY, options);

		// Assert
		Assert.StartsWith(Notice("dir/file.textfsm", "v1.0.0"), text, StringComparison.Ordinal);
	}

	/// <summary>The default limits of the options are the default limits of the engine: a template that the reader accepts by default converts by default.</summary>
	[Fact]
	public void Convert_DefaultLimits_AreTheEngineDefaults()
	{
		// Arrange
		ImportOptions explicitDefaults = Plain() with { Limits = TemplateLimits.Default, CatalogLimits = CatalogOptions.Default };

		// Act
		string withDefaults = ConvertText(VALID_LEGACY, Plain());
		string withExplicit = ConvertText(VALID_LEGACY, explicitDefaults);

		// Assert
		Assert.Equal(withExplicit, withDefaults);
	}

	// ---------------------------------------------------------------- ImportResult

	/// <summary>A conversion that succeeds: <c>Succeeded</c> is true, <c>Text</c> is the converted text and <c>Diagnostics</c> is an empty list, not null.</summary>
	[Fact]
	public void ImportResult_Succeeded_HasTextAndNoDiagnostics()
	{
		// Arrange & Act
		ImportResult result = ConvertLegacy(VALID_LEGACY);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(Converted(@"field A `\S+`", "", "state Start", "  match `a {{A}}`"), result.Text);
		Assert.NotNull(result.Diagnostics);
		Assert.Empty(result.Diagnostics);
	}

	/// <summary>A conversion that fails: <c>Succeeded</c> is false, <c>Text</c> is null and there is at least one error.</summary>
	[Fact]
	public void ImportResult_Failed_HasNoTextAndAnError()
	{
		// Arrange & Act
		ImportResult result = ConvertLegacy("Start\n");

		// Assert
		Assert.False(result.Succeeded);
		Assert.Null(result.Text);
		Assert.Contains(result.Diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}

	/// <summary>Warnings and informations do not make a result fail: it has its text and keeps them, and <c>Succeeded</c> holds exactly when there is no error.</summary>
	[Fact]
	public void ImportResult_WithWarningsOnly_Succeeded()
	{
		// Arrange
		string legacy = Lines(@"Value A (\S+)", @"Value B (\S+)", "", "Start", "  ^a{,2} ${A}-> x");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		Assert.NotNull(result.Text);
		Assert.Contains(result.Diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Warning);
		Assert.Contains(result.Diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Info);
		Assert.DoesNotContain(result.Diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		AssertOutcome(result);
	}

	/// <summary>The list of diagnostics is handed out read-only.</summary>
	[Fact]
	public void ImportResult_Diagnostics_IsReadOnly()
	{
		// Arrange
		ImportResult result = ConvertLegacy(Lines(@"Value A (\S+)", @"Value B (\S+)", "", "Start", "  ^a ${A}"));

		// Act
		IReadOnlyList<Diagnostic> diagnostics = result.Diagnostics;

		// Assert
		Assert.NotEmpty(diagnostics);
		AssertReadOnly(diagnostics);
	}

	/// <summary>The relation between the outcome and the diagnostics holds for every kind of input: a success, a failure of the importer, a failure of the verification parse and an over-limit text.</summary>
	[Fact]
	public void ImportResult_ForEveryKindOfInput_KeepsTheOutcomeInvariant()
	{
		// Arrange
		string[] inputs =
		[
			VALID_LEGACY,
			string.Empty,
			"Value A (\\S+\n\nStart\n  ^a\n",
			"Value A (\\S+)\n\nStart\n  ^a ${A} -> Nowhere\n",
			TemplateImportGoldenTests.GoldenLegacy(),
		];

		// Act & Assert
		foreach (string input in inputs)
		{
			AssertOutcome(ConvertLegacy(input));
			AssertOutcome(ConvertLegacy(input, Noticed()));
			AssertOutcome(ConvertLegacy(input, Plain(TemplateLimits.Default with { MaxTemplateChars = 10 })));
		}
	}
}
