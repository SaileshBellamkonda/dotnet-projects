// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Providers;

/// <summary>
/// Tests of <see cref="DirectoryTemplateProvider"/> over a valid template directory: its construction, its lookups and the templates it reads by name.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DirectoryTemplateProviderTests : IDisposable
{
	private static readonly Dictionary<string, string> _widgets = new() { [WIDGET_TEMPLATE_NAME] = WIDGET_TEMPLATE };

	private readonly TemporaryTemplateDirectory _directory = new();

	/// <summary>Deletes the temporary directory.</summary>
	public void Dispose() => _directory.Dispose();

	/// <summary>A null directory is rejected, and the exception names the parameter.</summary>
	[Fact]
	public void Constructor_NullDirectory_ThrowsArgumentNullException()
	{
		// Arrange & Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(static () => new DirectoryTemplateProvider(null!));

		// Assert
		Assert.Equal("directory", exception.ParamName);
	}

	/// <summary>An empty or blank directory is rejected, and the exception names the parameter.</summary>
	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("\t")]
	public void Constructor_BlankDirectory_ThrowsArgumentException(string directory)
	{
		// Arrange & Act
		ArgumentException exception = Assert.ThrowsAny<ArgumentException>(() => new DirectoryTemplateProvider(directory));

		// Assert
		Assert.Equal("directory", exception.ParamName);
	}

	/// <summary>A directory that does not exist is reported when the provider is created.</summary>
	[Fact]
	public void Constructor_MissingDirectory_ThrowsDirectoryNotFoundException()
	{
		// Arrange
		string missing = Path.Combine(_directory.FullPath, "absent");

		// Act & Assert
		_ = Assert.Throws<DirectoryNotFoundException>(() => new DirectoryTemplateProvider(missing));
	}

	/// <summary>A match timeout that the engine refuses is reported when the provider is created, and the exception names the property.</summary>
	[Theory]
	[InlineData(0)]
	[InlineData(-5)]
	[InlineData(-1)]
	[InlineData(int.MaxValue)]
	public void Constructor_RefusedMatchTimeout_ThrowsArgumentOutOfRangeException(int milliseconds)
	{
		// Arrange
		TemplateOptions options = TemplateOptions.Default with { MatchTimeout = TimeSpan.FromMilliseconds(milliseconds) };

		// Act
		ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => new DirectoryTemplateProvider(_directory.FullPath, options));

		// Assert
		Assert.Equal("MatchTimeout", exception.ParamName);
	}

	/// <summary>A limit that is not positive is reported when the provider is created, and the exception names the limit.</summary>
	[Fact]
	public void Constructor_NonPositiveLimit_ThrowsArgumentOutOfRangeException()
	{
		// Arrange
		TemplateOptions options = TemplateOptions.Default with { Limits = TemplateLimits.Default with { MaxFields = 0 } };

		// Act
		ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => new DirectoryTemplateProvider(_directory.FullPath, options));

		// Assert
		Assert.Contains("MaxFields", exception.ParamName, StringComparison.Ordinal);
	}

	/// <summary>The constructor reads no file: a directory without a catalog is accepted until the first lookup.</summary>
	[Fact]
	public void Constructor_DirectoryWithoutFiles_DoesNotThrow()
	{
		// Arrange & Act
		DirectoryTemplateProvider provider = new(_directory.FullPath);

		// Assert
		Assert.NotNull(provider);
	}

	/// <summary>A null platform is rejected, and the exception names the parameter.</summary>
	[Fact]
	public void Find_NullPlatform_ThrowsArgumentNullException()
	{
		// Arrange
		DirectoryTemplateProvider provider = new(_directory.FullPath);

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
		DirectoryTemplateProvider provider = new(_directory.FullPath);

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
		DirectoryTemplateProvider provider = new(_directory.FullPath);

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => provider.GetTemplate(null!));

		// Assert
		Assert.Equal("name", exception.ParamName);
	}

	/// <summary>A pair that the catalog covers gives a succeeded lookup whose set reads device output into records.</summary>
	[Fact]
	public void Find_PairOfAnEntry_ReturnsASetThatExtractsTheRecords()
	{
		// Arrange
		_ = _directory.WriteCollection(WIDGET_CATALOG, _widgets);
		DirectoryTemplateProvider provider = new(_directory.FullPath);

		// Act
		LibraryLookup? lookup = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.True(lookup.Succeeded);
		Assert.Equal([WIDGET_TEMPLATE_NAME], lookup.Entry.TemplateNames);
		ExtractResult result = lookup.Set!.Extract(Lf(WIDGET_OUTPUT), cancellationToken: TestContext.Current.CancellationToken);
		Assert.Equal(2, result.Records.Count);
		Assert.Equal("beta", result.Records[1]["NAME"].Text);
	}

	/// <summary>A pair that no entry covers gives null.</summary>
	[Theory]
	[InlineData("other_os", "show widgets")]
	[InlineData("acme_os", "show other")]
	public void Find_PairWithoutAnEntry_ReturnsNull(string platform, string command)
	{
		// Arrange
		_ = _directory.WriteCollection(WIDGET_CATALOG, _widgets);
		DirectoryTemplateProvider provider = new(_directory.FullPath);

		// Act
		LibraryLookup? lookup = provider.Find(platform, command);

		// Assert
		Assert.Null(lookup);
	}

	/// <summary>An entry may name several templates, which are read from several files and form one set.</summary>
	[Fact]
	public void Find_EntryWithSeveralTemplates_ReturnsTheSetOfAllOfThem()
	{
		// Arrange
		string catalog = "catalog 1\nentry `lab_os` `show pair` uses first_part, second_part\n";
		_ = _directory.WriteCollection(
			catalog,
			new Dictionary<string, string>
			{
				["first_part"] = "textextract 1\nfield ID `\\d+` key\nfield NAME `\\S+`\nstate Start\n\tmatch `{{ID}}\\s+{{NAME}}` then emit\n",
				["second_part"] = "textextract 1\nfield ID `\\d+` key\nfield ROLE `\\S+`\nstate Start\n\tmatch `{{ID}}\\s+{{ROLE}}` then emit\n",
			});
		DirectoryTemplateProvider provider = new(_directory.FullPath);

		// Act
		LibraryLookup? lookup = provider.Find("lab_os", "show pair");

		// Assert
		Assert.NotNull(lookup);
		Assert.True(lookup.Succeeded);
		Assert.Equal(["first_part", "second_part"], lookup.Entry.TemplateNames);
		Assert.Equal(["ID", "NAME", "ROLE"], lookup.Set!.FieldNames);
	}

	/// <summary>The files are read as UTF-8: a template that holds a non-ASCII character in a pattern matches that character.</summary>
	[Fact]
	public void Find_TemplateWithNonAsciiText_ReadsItAsUtf8()
	{
		// Arrange
		string template = "textextract 1\nfield CITY `Zürich|Basel`\nstate Start\n\tmatch `City\\s+{{CITY}}` then emit\n";
		_ = _directory.WriteCollection("catalog 1\nentry `lab_os` `show city` uses city\n", new Dictionary<string, string> { ["city"] = template });
		DirectoryTemplateProvider provider = new(_directory.FullPath);

		// Act
		ExtractResult result = provider.Find("lab_os", "show city")!.Set!.Extract("City Zürich\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		ExtractRecord record = Assert.Single(result.Records);
		Assert.Equal("Zürich", record["CITY"].Text);
	}

	/// <summary>A template file reads by name, and the parse result carries the template.</summary>
	[Fact]
	public void GetTemplate_KnownFile_ReturnsTheParsedTemplate()
	{
		// Arrange
		_ = _directory.WriteCollection(WIDGET_CATALOG, _widgets);
		DirectoryTemplateProvider provider = new(_directory.FullPath);

		// Act
		TemplateParseResult result = provider.GetTemplate(WIDGET_TEMPLATE_NAME);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(["NAME", "SIZE", "TAGS"], result.Template!.FieldNames);
	}

	/// <summary>A file that no catalog entry uses is still a template that can be read by its name.</summary>
	[Fact]
	public void GetTemplate_FileOutsideTheCatalog_ReturnsTheParsedTemplate()
	{
		// Arrange
		_ = _directory.WriteCollection(EMPTY_CATALOG, _widgets);
		DirectoryTemplateProvider provider = new(_directory.FullPath);

		// Act
		TemplateParseResult result = provider.GetTemplate(WIDGET_TEMPLATE_NAME);

		// Assert
		Assert.True(result.Succeeded);
	}

	/// <summary>A name without a file gives the failed result whose only diagnostic is TX2014.</summary>
	[Fact]
	public void GetTemplate_NameWithoutAFile_ReturnsTheFailedResultWithOnlyTx2014()
	{
		// Arrange
		_ = _directory.WriteCollection(WIDGET_CATALOG, _widgets);
		DirectoryTemplateProvider provider = new(_directory.FullPath);

		// Act
		TemplateParseResult result = provider.GetTemplate("absent");

		// Assert
		Assert.False(result.Succeeded);
		Assert.Equal(DiagnosticCodes.TX2014, Assert.Single(result.Diagnostics).Code);
	}

	/// <summary>A name that is not a plain template name never reaches a file outside the directory: it is unknown, although the file exists.</summary>
	[Theory]
	[InlineData("../secret")]
	[InlineData("..\\secret")]
	[InlineData("sub/secret")]
	[InlineData("..")]
	[InlineData("")]
	public void GetTemplate_NameOutsideTheNameSyntax_ReturnsTheFailedResultWithOnlyTx2014(string name)
	{
		// Arrange
		string folder = _directory.WriteCollection(WIDGET_CATALOG, _widgets, "templates");
		_ = _directory.WriteText("secret.textextract", WIDGET_TEMPLATE);
		_ = _directory.WriteText("templates/sub/secret.textextract", WIDGET_TEMPLATE);
		DirectoryTemplateProvider provider = new(folder);

		// Act
		TemplateParseResult result = provider.GetTemplate(name);

		// Assert
		Assert.False(result.Succeeded);
		Assert.Equal(DiagnosticCodes.TX2014, Assert.Single(result.Diagnostics).Code);
	}

	/// <summary>A file with errors gives a failed result that carries the diagnostics of the template and not the unknown-template one.</summary>
	[Fact]
	public void GetTemplate_FileWithErrors_ReturnsTheDiagnosticsOfTheTemplate()
	{
		// Arrange
		_ = _directory.WriteCollection(WIDGET_CATALOG, new Dictionary<string, string> { [WIDGET_TEMPLATE_NAME] = BROKEN_TEMPLATE });
		DirectoryTemplateProvider provider = new(_directory.FullPath);

		// Act
		TemplateParseResult result = provider.GetTemplate(WIDGET_TEMPLATE_NAME);

		// Assert
		Assert.False(result.Succeeded);
		Assert.NotEmpty(result.Diagnostics);
		Assert.DoesNotContain(result.Diagnostics, static diagnostic => diagnostic.Code == DiagnosticCodes.TX2014);
	}

	/// <summary>An entry whose template file has errors gives a failed lookup with the diagnostic of a failed template, not an exception.</summary>
	[Fact]
	public void Find_EntryWithAFileWithErrors_ReturnsAFailedLookup()
	{
		// Arrange
		_ = _directory.WriteCollection(WIDGET_CATALOG, new Dictionary<string, string> { [WIDGET_TEMPLATE_NAME] = BROKEN_TEMPLATE });
		DirectoryTemplateProvider provider = new(_directory.FullPath);

		// Act
		LibraryLookup? lookup = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.False(lookup.Succeeded);
		Assert.Null(lookup.Set);
		Assert.Contains(lookup.Diagnostics, static diagnostic => diagnostic.Code == DiagnosticCodes.TX2015);
	}

	/// <summary>An entry whose template file is missing gives a failed lookup with the unknown-template diagnostic, not an exception.</summary>
	[Fact]
	public void Find_EntryWithAMissingFile_ReturnsAFailedLookup()
	{
		// Arrange
		_ = _directory.WriteCollection(WIDGET_CATALOG, new Dictionary<string, string>());
		DirectoryTemplateProvider provider = new(_directory.FullPath);

		// Act
		LibraryLookup? lookup = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.False(lookup.Succeeded);
		Assert.Contains(lookup.Diagnostics, static diagnostic => diagnostic.Code == DiagnosticCodes.TX2014);
	}
}
