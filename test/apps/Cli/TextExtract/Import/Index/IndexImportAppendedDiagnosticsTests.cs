// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Index.IndexImportSupport;
using static GoldBull.Apps.Cli.TextExtract.Harness.DiagnosticFormat;

namespace GoldBull.Apps.Cli.TextExtract.Import.Index;

/// <summary>
/// Tests that the diagnostics of the verification parse are the engine reader's own, appended unchanged after the importer's
/// (section 6.5 and sections 3.6 and 3.8 of docs/dev/textextract/converter-spec.md): for an index, they equal what <see cref="TemplateCatalog.Parse(string, CatalogOptions?)"/> reports for
/// the produced text; for a template, what <see cref="TextExtractTemplate.Parse(string, TemplateOptions?)"/> reports.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IndexImportAppendedDiagnosticsTests
{
	private const string CATALOG_NOTICE = "# Converted from ntc_templates/templates/index of the ntc-templates project, release v9.3.0.\n"
		+ "# Changed: converted to the TextExtract catalog syntax; otherwise unmodified.\n"
		+ "# Original work licensed under the Apache License, Version 2.0; the full text of the licence is at https://www.apache.org/licenses/LICENSE-2.0.\n"
		+ "# The copyright notice of the original work is in the LICENSE file shipped with the converted templates.\n";

	/// <summary>With no diagnostic of its own, a rejected index returns exactly the diagnostics the catalog reader gives the produced text.</summary>
	[Fact]
	public void Convert_RejectedByThePlatformPattern_ReturnsTheReadersDiagnosticsOfTheProducedText()
	{
		// Arrange
		string legacy = HEADER_LINE + "\nx.textfsm, .*, (p, c\n";
		string produced = "catalog 1\n\nentry `(p` `c` uses x\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		CatalogParseResult reader = TemplateCatalog.Parse(produced);
		Assert.False(reader.Succeeded);
		Assert.Equal(reader.Diagnostics, result.Diagnostics);
		Assert.Single(result.Diagnostics);
	}

	/// <summary>The same with the limits of <c>CatalogLimits</c>: the reader is given the same options.</summary>
	[Fact]
	public void Convert_RejectedByTheEntryLimit_ReturnsTheReadersDiagnosticsUnderTheSameLimits()
	{
		// Arrange
		string legacy = HEADER_LINE + "\na.textfsm, .*, p, c\nb.textfsm, .*, q, d\nc.textfsm, .*, r, e\n";
		string produced = "catalog 1\n\nentry `p` `c` uses a\nentry `q` `d` uses b\nentry `r` `e` uses c\n";
		CatalogOptions limits = CatalogOptions.Default with { MaxEntries = 2 };

		// Act
		ImportResult result = ConvertIndex(legacy, Options() with { CatalogLimits = limits });

		// Assert
		CatalogParseResult reader = TemplateCatalog.Parse(produced, limits);
		Assert.Equal(["TX2016"], reader.Diagnostics.Select(static diagnostic => diagnostic.Code).ToArray());
		Assert.Equal(reader.Diagnostics, result.Diagnostics);
	}

	/// <summary>The same with the pattern limit.</summary>
	[Fact]
	public void Convert_RejectedByThePatternLimit_ReturnsTheReadersDiagnosticsUnderTheSameLimits()
	{
		// Arrange
		string legacy = HEADER_LINE + "\nx.textfsm, .*, platform, show version\n";
		string produced = "catalog 1\n\nentry `platform` `show version` uses x\n";
		CatalogOptions limits = CatalogOptions.Default with { MaxPatternChars = 5 };

		// Act
		ImportResult result = ConvertIndex(legacy, Options() with { CatalogLimits = limits });

		// Assert
		CatalogParseResult reader = TemplateCatalog.Parse(produced, limits);
		Assert.Equal(2, reader.Diagnostics.Count);
		Assert.Equal(reader.Diagnostics, result.Diagnostics);
	}

	/// <summary>With the notice the reader sees the produced text with the notice, so its positions are those of that text.</summary>
	[Fact]
	public void Convert_RejectedWithTheNotice_ReturnsTheReadersDiagnosticsOfTheTextWithTheNotice()
	{
		// Arrange
		string legacy = HEADER_LINE + "\nx.textfsm, .*, p, show (\n";
		string produced = CATALOG_NOTICE + "\ncatalog 1\n\nentry `p` `show (` uses x\n";

		// Act
		ImportResult result = ConvertIndex(legacy, Options(includeNotice: true));

		// Assert
		CatalogParseResult reader = TemplateCatalog.Parse(produced);
		Assert.Equal(reader.Diagnostics, result.Diagnostics);
		Assert.Equal(["TX2013 8:11"], Render(result.Diagnostics));
	}

	/// <summary>The reader's diagnostics follow the importer's own even when they stand at an earlier line: the list is not merged and sorted again.</summary>
	[Fact]
	public void Convert_IndexWithOwnInformationAndReaderError_ListsTheImportersDiagnosticsFirst()
	{
		// Arrange
		string legacy = HEADER_LINE + "\na.textfsm, .*, (p, c\n# one\n# two\nb.textfsm, .*, p, x{,2}\n";
		string produced = "catalog 1\n\nentry `(p` `c` uses a\n# one\n# two\nentry `p` `x{0,2}` uses b\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		CatalogParseResult reader = TemplateCatalog.Parse(produced);
		Assert.False(result.Succeeded);
		Assert.Equal(2, result.Diagnostics.Count);
		Assert.Equal("TX3051", result.Diagnostics[0].Code);
		Assert.Equal(reader.Diagnostics, result.Diagnostics.Skip(1));
		Assert.Null(result.Text);
	}

	/// <summary>For a template the importer's information comes first and the reader's warning, at an earlier line of the produced text, after it.</summary>
	[Fact]
	public void Convert_TemplateWithOwnInformationAndReaderWarning_ListsTheImportersDiagnosticsFirst()
	{
		// Arrange
		string legacy = "Value A (\\S+)\nValue B (\\S+)\n\nStart\n  ^a{,2} ${A}\n";
		string produced = "textextract 1\n\nfield A `\\S+`\nfield B `\\S+`\n\nstate Start\n  match `a{0,2} {{A}}`\n";

		// Act
		ImportResult result = ConvertTemplate(legacy);

		// Assert
		AssertConverted(result, produced, "TX3051 5:1", "TX0112 4:7");
		TemplateParseResult reader = TextExtractTemplate.Parse(produced);
		Assert.Equal(reader.Diagnostics, result.Diagnostics.Skip(1));
	}

	/// <summary>The limits of <c>Limits</c> are given to the template reader: the diagnostics are those of the reader under the same limits.</summary>
	[Fact]
	public void Convert_TemplateRejectedByTheNameLimit_ReturnsTheReadersDiagnosticsUnderTheSameLimits()
	{
		// Arrange
		const string NAME = "nnnnnnnnnnnnnnnnnnnn";
		string legacy = "Value " + NAME + " (\\S+)\n\nStart\n  ^a ${" + NAME + "}\n";
		string produced = "textextract 1\n\nfield " + NAME + " `\\S+`\n\nstate Start\n  match `a {{" + NAME + "}}`\n";
		TemplateLimits limits = TemplateLimits.Default with { MaxNameChars = 10 };

		// Act
		ImportResult result = ConvertTemplate(legacy, Options() with { Limits = limits });

		// Assert
		TemplateParseResult reader = TextExtractTemplate.Parse(produced, new TemplateOptions { Limits = limits });
		Assert.False(reader.Succeeded);
		Assert.Equal(reader.Diagnostics, result.Diagnostics);
		Assert.Null(result.Text);
	}
}
