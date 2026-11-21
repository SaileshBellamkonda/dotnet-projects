// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Conformance;
using GoldBull.NetTiller.Templates.TextExtract.Providers;

namespace GoldBull.NetTiller.Templates.TextExtract.Parsing;

/// <summary>
/// Tests of the parser over template files in a directory: a source that is missing or broken is a failed parse that names no path, a fixed file is
/// picked up by the next call, a template name cannot reach outside the directory, and an override with errors is not replaced by the pack of a vendor that follows it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParserDirectoryTests
{
	private const string CATALOG_FILE = "index.textextract-catalog";
	private const string GOOD_CATALOG = "catalog 1\nentry `lab_os` `show interfaces` uses interfaces\n";

	private static TextExtractCliOutputParser ParserOver(TemporaryDirectory directory) => new(new DirectoryTemplateProvider(directory.FullPath));

	private static ParseOutcome ParseInterfaces(TextExtractCliOutputParser parser) => parser.TryParse(ParsingTemplates.PLATFORM, "show interfaces", ParsingTemplates.INTERFACES_OUTPUT);

	/// <summary>A directory without a catalog is a failed parse that does not name the directory, and a catalog that is added afterwards is used by the next call.</summary>
	[Fact]
	public void TryParse_DirectoryWithoutACatalog_IsFailedWithoutThePathAndPicksUpTheCatalogAddedLater()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		TextExtractCliOutputParser parser = ParserOver(directory);

		// Act
		ParseOutcome before = ParseInterfaces(parser);
		_ = directory.WriteText(CATALOG_FILE, GOOD_CATALOG);
		_ = directory.WriteText("interfaces.textextract", ParsingTemplates.TEMPLATES[ParsingTemplates.INTERFACES]);
		ParseOutcome after = ParseInterfaces(parser);

		// Assert
		Assert.Equal(ParseStatus.Failed, before.Status);
		Assert.Empty(before.Records);
		Assert.NotNull(before.Error);
		Assert.DoesNotContain(directory.FullPath, before.Error, StringComparison.Ordinal);
		Assert.Equal(ParseStatus.Parsed, after.Status);
		Assert.Equal(2, after.Records.Count);
	}

	/// <summary>A catalog with errors is a failed parse that names the code of the error and not the directory.</summary>
	[Fact]
	public void TryParse_CatalogWithErrors_IsFailedNamingTheCodeAndNotThePath()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		_ = directory.WriteText(CATALOG_FILE, "entry `a` `b` uses t\n");
		TextExtractCliOutputParser parser = ParserOver(directory);

		// Act
		ParseOutcome outcome = ParseInterfaces(parser);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Empty(outcome.Records);
		Assert.NotNull(outcome.Error);
		Assert.Contains(DiagnosticCodes.TX2010, outcome.Error, StringComparison.Ordinal);
		Assert.DoesNotContain(directory.FullPath, outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>An entry whose template file is missing is a failed parse with the code of the missing template.</summary>
	[Fact]
	public void TryParse_EntryWhoseTemplateFileIsMissing_IsFailedWithTheCodeOfTheMissingTemplate()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		_ = directory.WriteText(CATALOG_FILE, GOOD_CATALOG);
		TextExtractCliOutputParser parser = ParserOver(directory);

		// Act
		ParseOutcome outcome = ParseInterfaces(parser);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.NotNull(outcome.Error);
		Assert.Contains(DiagnosticCodes.TX2014, outcome.Error, StringComparison.Ordinal);
		Assert.DoesNotContain(directory.FullPath, outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>A template name with a path in it cannot reach a file outside the directory, even when such a file exists.</summary>
	[Fact]
	public void TryParse_TemplateNameThatLeavesTheDirectory_IsTemplateNotFound()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		_ = directory.WriteText("outer.textextract", ParsingTemplates.TEMPLATES[ParsingTemplates.INTERFACES]);
		_ = directory.WriteText("inner/" + CATALOG_FILE, GOOD_CATALOG);
		_ = directory.WriteText("inner/interfaces.textextract", ParsingTemplates.TEMPLATES[ParsingTemplates.INTERFACES]);
		TextExtractCliOutputParser parser = new(new DirectoryTemplateProvider(Path.Combine(directory.FullPath, "inner")));

		// Act
		ParseOutcome escaping = parser.TryParse("p", "c", ParsingTemplates.INTERFACES_OUTPUT, templateName: "../outer", cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome inside = parser.TryParse("p", "c", ParsingTemplates.INTERFACES_OUTPUT, templateName: "interfaces", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, escaping.Status);
		Assert.Equal(ParseStatus.Parsed, inside.Status);
	}

	/// <summary>An override with errors is not replaced by the pack of the Arista package that follows it: the composite lets the first entry decide, and the failure stays visible.</summary>
	[Fact]
	public void TryParse_BrokenOverrideBeforeThePack_IsFailedAndNotReplacedByThePack()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		using ServiceProvider host = SampleTemplates.AristaPackHost();
		_ = directory.WriteText(CATALOG_FILE, "catalog 1\nentry `arista_eos` `show hostname` uses broken_override\n");
		_ = directory.WriteText("broken_override.textextract", "textextract 4\n");
		TextExtractCliOutputParser parser = new(new CompositeTemplateProvider([new DirectoryTemplateProvider(directory.FullPath), host.GetRequiredService<ITextExtractTemplateProvider>()]));

		// Act
		ParseOutcome overridden = parser.TryParse(SampleTemplates.ARISTA_PLATFORM, SampleTemplates.ARISTA_HOSTNAME_COMMAND, SampleTemplates.ARISTA_HOSTNAME_OUTPUT, cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome fallThrough = parser.TryParse(SampleTemplates.ARISTA_PLATFORM, SampleTemplates.ARISTA_ROUTE_COMMAND, SampleTemplates.RouteOutput(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, overridden.Status);
		Assert.NotNull(overridden.Error);
		Assert.Contains(DiagnosticCodes.TX2015, overridden.Error, StringComparison.Ordinal);
		Assert.Equal(ParseStatus.Parsed, fallThrough.Status);
	}

	/// <summary>A template of the directory that the catalog of the pack does not know can still be selected by name when the directory is first in the composite, and a template of the pack is selected by its name through the directory that lacks it.</summary>
	[Fact]
	public void TryParse_NameKnownToTheSecondProviderOnly_IsParsedByThatProvider()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		using ServiceProvider host = SampleTemplates.AristaPackHost();
		_ = directory.WriteText(CATALOG_FILE, GOOD_CATALOG);
		_ = directory.WriteText("interfaces.textextract", ParsingTemplates.TEMPLATES[ParsingTemplates.INTERFACES]);
		TextExtractCliOutputParser parser = new(new CompositeTemplateProvider([new DirectoryTemplateProvider(directory.FullPath), host.GetRequiredService<ITextExtractTemplateProvider>()]));

		// Act
		ParseOutcome fromDirectory = parser.TryParse("x", "x", ParsingTemplates.INTERFACES_OUTPUT, templateName: "interfaces", cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome fromPack = parser.TryParse("x", "x", SampleTemplates.ARISTA_HOSTNAME_OUTPUT, templateName: SampleTemplates.ARISTA_HOSTNAME_TEMPLATE, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, fromDirectory.Status);
		Assert.Equal(ParseStatus.Parsed, fromPack.Status);
	}
}
