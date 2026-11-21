// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Providers;

/// <summary>
/// Tests of <see cref="LibraryTemplateProvider"/>: it answers with the lookups and the template results of the engine library it wraps.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LibraryTemplateProviderTests
{
	private static readonly Dictionary<string, string> _widgets = new() { [WIDGET_TEMPLATE_NAME] = WIDGET_TEMPLATE };

	/// <summary>A null library is rejected, and the exception names the parameter.</summary>
	[Fact]
	public void Constructor_NullLibrary_ThrowsArgumentNullException()
	{
		// Arrange & Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(static () => new LibraryTemplateProvider(null!));

		// Assert
		Assert.Equal("library", exception.ParamName);
	}

	/// <summary>A null platform is rejected, and the exception names the parameter.</summary>
	[Fact]
	public void Find_NullPlatform_ThrowsArgumentNullException()
	{
		// Arrange
		LibraryTemplateProvider provider = Provider(WIDGET_CATALOG, _widgets);

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => provider.Find(null!, WIDGET_COMMAND));

		// Assert
		Assert.Equal("platform", exception.ParamName);
	}

	/// <summary>A null command is rejected, and the exception names the parameter.</summary>
	[Fact]
	public void Find_NullCommand_ThrowsArgumentNullException()
	{
		// Arrange
		LibraryTemplateProvider provider = Provider(WIDGET_CATALOG, _widgets);

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => provider.Find(WIDGET_PLATFORM, null!));

		// Assert
		Assert.Equal("command", exception.ParamName);
	}

	/// <summary>A null template name is rejected, and the exception names the parameter.</summary>
	[Fact]
	public void GetTemplate_NullName_ThrowsArgumentNullException()
	{
		// Arrange
		LibraryTemplateProvider provider = Provider(WIDGET_CATALOG, _widgets);

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => provider.GetTemplate(null!));

		// Assert
		Assert.Equal("name", exception.ParamName);
	}

	/// <summary>A pair that the catalog covers gives the lookup of the entry, with the set of its templates.</summary>
	[Fact]
	public void Find_PairOfAnEntry_ReturnsASucceededLookup()
	{
		// Arrange
		LibraryTemplateProvider provider = Provider(WIDGET_CATALOG, _widgets);

		// Act
		LibraryLookup? lookup = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.True(lookup.Succeeded);
		Assert.Equal([WIDGET_TEMPLATE_NAME], lookup.Entry.TemplateNames);
		Assert.NotNull(lookup.Set);
	}

	/// <summary>The command pattern of an entry matches from the start of the command, so a longer command finds the entry.</summary>
	[Fact]
	public void Find_CommandWithATail_ReturnsTheEntryOfTheCommandPrefix()
	{
		// Arrange
		LibraryTemplateProvider provider = Provider(WIDGET_CATALOG, _widgets);

		// Act
		LibraryLookup? lookup = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND + " brief");

		// Assert
		Assert.NotNull(lookup);
		Assert.True(lookup.Succeeded);
	}

	/// <summary>The set of the lookup reads device output into the records of the template.</summary>
	[Fact]
	public void Find_PairOfAnEntry_ReturnsASetThatExtractsTheRecords()
	{
		// Arrange
		LibraryTemplateProvider provider = Provider(WIDGET_CATALOG, _widgets);
		LibraryLookup lookup = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND)!;

		// Act
		ExtractResult result = lookup.Set!.Extract(Lf(WIDGET_OUTPUT), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(2, result.Records.Count);
		Assert.Equal("alpha", result.Records[0]["NAME"].Text);
		Assert.Equal(["red", "blue"], result.Records[0]["TAGS"].Items);
	}

	/// <summary>A pair without an entry gives null, not a failed lookup.</summary>
	[Theory]
	[InlineData("other_os", "show widgets")]
	[InlineData("acme_os", "show other")]
	[InlineData("acme_os_extra", "show widgets")]
	public void Find_PairWithoutAnEntry_ReturnsNull(string platform, string command)
	{
		// Arrange
		LibraryTemplateProvider provider = Provider(WIDGET_CATALOG, _widgets);

		// Act
		LibraryLookup? lookup = provider.Find(platform, command);

		// Assert
		Assert.Null(lookup);
	}

	/// <summary>An entry whose template has errors gives a lookup that failed and has no set, not null.</summary>
	[Fact]
	public void Find_EntryWithABrokenTemplate_ReturnsAFailedLookup()
	{
		// Arrange
		LibraryTemplateProvider provider = Provider(WIDGET_CATALOG, new Dictionary<string, string> { [WIDGET_TEMPLATE_NAME] = BROKEN_TEMPLATE });

		// Act
		LibraryLookup? lookup = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.False(lookup.Succeeded);
		Assert.Null(lookup.Set);
		Assert.Contains(lookup.Diagnostics, static diagnostic => diagnostic.Code == DiagnosticCodes.TX2015);
	}

	/// <summary>An entry whose template the source lacks gives a failed lookup with the unknown-template diagnostic.</summary>
	[Fact]
	public void Find_EntryWithAMissingTemplate_ReturnsAFailedLookup()
	{
		// Arrange
		LibraryTemplateProvider provider = Provider(WIDGET_CATALOG, new Dictionary<string, string>());

		// Act
		LibraryLookup? lookup = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.False(lookup.Succeeded);
		Assert.Contains(lookup.Diagnostics, static diagnostic => diagnostic.Code == DiagnosticCodes.TX2014);
	}

	/// <summary>Asking twice for the same pair gives the one set that the library caches.</summary>
	[Fact]
	public void Find_SamePairTwice_ReturnsTheSameSet()
	{
		// Arrange
		LibraryTemplateProvider provider = Provider(WIDGET_CATALOG, _widgets);

		// Act
		LibraryLookup? first = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);
		LibraryLookup? second = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(first);
		Assert.NotNull(second);
		Assert.Same(first.Set, second.Set);
	}

	/// <summary>A name that the source has gives the parse result of the template.</summary>
	[Fact]
	public void GetTemplate_KnownName_ReturnsTheParsedTemplate()
	{
		// Arrange
		LibraryTemplateProvider provider = Provider(WIDGET_CATALOG, _widgets);

		// Act
		TemplateParseResult result = provider.GetTemplate(WIDGET_TEMPLATE_NAME);

		// Assert
		Assert.True(result.Succeeded);
		Assert.NotNull(result.Template);
		Assert.Equal(["NAME", "SIZE", "TAGS"], result.Template.FieldNames);
	}

	/// <summary>A name can be read although no catalog entry uses it: the library reads templates by name.</summary>
	[Fact]
	public void GetTemplate_NameOutsideTheCatalog_ReturnsTheTemplateOfTheSource()
	{
		// Arrange
		LibraryTemplateProvider provider = Provider(EMPTY_CATALOG, _widgets);

		// Act
		TemplateParseResult result = provider.GetTemplate(WIDGET_TEMPLATE_NAME);

		// Assert
		Assert.True(result.Succeeded);
	}

	/// <summary>A name that the source lacks, or that is outside the name syntax, gives a failed result whose only diagnostic is TX2014.</summary>
	[Theory]
	[InlineData("missing")]
	[InlineData("../x")]
	[InlineData("")]
	public void GetTemplate_UnknownName_ReturnsTheFailedResultWithOnlyTx2014(string name)
	{
		// Arrange
		LibraryTemplateProvider provider = Provider(WIDGET_CATALOG, _widgets);

		// Act
		TemplateParseResult result = provider.GetTemplate(name);

		// Assert
		Assert.False(result.Succeeded);
		Assert.Null(result.Template);
		Diagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal(DiagnosticCodes.TX2014, diagnostic.Code);
	}

	/// <summary>A template with errors gives a failed result that carries its own diagnostics, not the unknown-template one.</summary>
	[Fact]
	public void GetTemplate_BrokenTemplate_ReturnsTheDiagnosticsOfTheTemplate()
	{
		// Arrange
		LibraryTemplateProvider provider = Provider(WIDGET_CATALOG, new Dictionary<string, string> { [WIDGET_TEMPLATE_NAME] = BROKEN_TEMPLATE });

		// Act
		TemplateParseResult result = provider.GetTemplate(WIDGET_TEMPLATE_NAME);

		// Assert
		Assert.False(result.Succeeded);
		Assert.NotEmpty(result.Diagnostics);
		Assert.DoesNotContain(result.Diagnostics, static diagnostic => diagnostic.Code == DiagnosticCodes.TX2014);
	}
}
