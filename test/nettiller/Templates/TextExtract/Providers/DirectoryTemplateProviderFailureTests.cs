// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Providers;

/// <summary>
/// Tests of <see cref="DirectoryTemplateProvider"/> when the catalog cannot be used: a missing, unreadable or invalid catalog throws, and the failure is not cached, so a fixed file is picked up on the next call.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DirectoryTemplateProviderFailureTests : IDisposable
{
	private static readonly Dictionary<string, string> _widgets = new() { [WIDGET_TEMPLATE_NAME] = WIDGET_TEMPLATE };

	private readonly TemporaryTemplateDirectory _directory = new();

	/// <summary>Deletes the temporary directory.</summary>
	public void Dispose() => _directory.Dispose();

	/// <summary>A directory without a catalog throws an I/O exception from the first lookup.</summary>
	[Fact]
	public void Find_MissingCatalog_ThrowsIOException()
	{
		// Arrange
		DirectoryTemplateProvider provider = new(_directory.FullPath);

		// Act & Assert
		_ = Assert.ThrowsAny<IOException>(() => provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND));
	}

	/// <summary>A directory without a catalog throws an I/O exception when a template is read by name, too, because the library cannot be built.</summary>
	[Fact]
	public void GetTemplate_MissingCatalog_ThrowsIOException()
	{
		// Arrange
		DirectoryTemplateProvider provider = new(_directory.FullPath);

		// Act & Assert
		_ = Assert.ThrowsAny<IOException>(() => provider.GetTemplate(WIDGET_TEMPLATE_NAME));
	}

	/// <summary>A catalog that cannot be read as a file (here, a folder in its place) is reported as an I/O or an access failure, not as an empty catalog.</summary>
	[Fact]
	public void Find_UnreadableCatalog_ThrowsAnIOExceptionOrAnAccessException()
	{
		// Arrange
		_ = Directory.CreateDirectory(Path.Combine(_directory.FullPath, "index.textextract-catalog"));
		DirectoryTemplateProvider provider = new(_directory.FullPath);

		// Act
		Exception exception = Assert.ThrowsAny<Exception>(() => provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND));

		// Assert
		Assert.True(exception is IOException or UnauthorizedAccessException, "The failure was " + exception.GetType().Name + ".");
	}

	/// <summary>The failure of a missing catalog is not cached: every call fails, and the first call after the file is written succeeds.</summary>
	[Fact]
	public void Find_CatalogWrittenAfterAFailedCall_IsPickedUpOnTheNextCall()
	{
		// Arrange
		DirectoryTemplateProvider provider = new(_directory.FullPath);
		_ = Assert.ThrowsAny<IOException>(() => provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND));
		_ = Assert.ThrowsAny<IOException>(() => provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND));

		// Act
		_ = _directory.WriteCollection(WIDGET_CATALOG, _widgets);
		LibraryLookup? lookup = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.True(lookup.Succeeded);
	}

	/// <summary>A template file that cannot be read when the library is built does not stop the library: only the lookup that names it fails, and it reads the file again.</summary>
	[Fact]
	public void Find_TemplateThatCannotBeReadWhenTheLibraryIsBuilt_FailsOnlyItsLookup()
	{
		// Arrange
		string catalog = Catalog((WIDGET_PLATFORM, WIDGET_COMMAND, WIDGET_TEMPLATE_NAME), (WIDGET_PLATFORM, "show more", "more_template"));
		_ = _directory.WriteCollection(catalog, new Dictionary<string, string> { [WIDGET_TEMPLATE_NAME] = WIDGET_TEMPLATE, ["more_template"] = Identified("MORE") });
		DirectoryTemplateProvider provider = new(_directory.FullPath);

		using (new FileStream(Path.Combine(_directory.FullPath, "more_template.textextract"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
		{
			// Act & Assert
			Assert.True(provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND)!.Succeeded);
			_ = Assert.ThrowsAny<IOException>(() => provider.Find(WIDGET_PLATFORM, "show more"));
		}

		Assert.True(provider.Find(WIDGET_PLATFORM, "show more")!.Succeeded);
	}

	/// <summary>A source that refuses a template while the library captures it, either way a file system refuses, is asked again when the template is asked for.</summary>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Get_TemplateRefusedWhileItIsCaptured_IsReadAgainWhenItIsAskedFor(bool accessDenied)
	{
		// Arrange
		int reads = 0;
		LazyTemplateLibrary library = new(
			"the test source",
			static () => Catalog((WIDGET_PLATFORM, WIDGET_COMMAND, WIDGET_TEMPLATE_NAME)),
			_ => ++reads == 1 ? throw (accessDenied ? new UnauthorizedAccessException() : new IOException()) : Identified("NAME"),
			TemplateOptions.Default,
			captureTemplates: true);

		// Act
		TemplateParseResult result = library.Get().GetTemplate(WIDGET_TEMPLATE_NAME);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(2, reads);
	}

	/// <summary>A catalog with errors throws an invalid-operation exception, and its message lists the diagnostic code.</summary>
	[Fact]
	public void Find_CatalogWithASyntaxError_ThrowsInvalidOperationExceptionNamingTheCode()
	{
		// Arrange
		_ = _directory.WriteCollection(BROKEN_CATALOG, _widgets);
		DirectoryTemplateProvider provider = new(_directory.FullPath);

		// Act
		InvalidOperationException exception = Assert.ThrowsAny<InvalidOperationException>(() => provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND));

		// Assert
		Assert.Contains(DiagnosticCodes.TX2010, exception.Message, StringComparison.Ordinal);
	}

	/// <summary>The message about a catalog with errors holds neither the path of the directory nor the text of the catalog.</summary>
	[Fact]
	public void Find_CatalogWithASyntaxError_MessageHoldsNeitherThePathNorTheCatalogText()
	{
		// Arrange
		_ = _directory.WriteCollection(BROKEN_CATALOG, _widgets);
		DirectoryTemplateProvider provider = new(_directory.FullPath);

		// Act
		InvalidOperationException exception = Assert.ThrowsAny<InvalidOperationException>(() => provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND));

		// Assert
		Assert.DoesNotContain(_directory.FullPath, exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(WIDGET_TEMPLATE_NAME, exception.Message, StringComparison.Ordinal);
	}

	/// <summary>A catalog with errors throws when a template is read by name, too.</summary>
	[Fact]
	public void GetTemplate_CatalogWithASyntaxError_ThrowsInvalidOperationException()
	{
		// Arrange
		_ = _directory.WriteCollection(BROKEN_CATALOG, _widgets);
		DirectoryTemplateProvider provider = new(_directory.FullPath);

		// Act & Assert
		_ = Assert.ThrowsAny<InvalidOperationException>(() => provider.GetTemplate(WIDGET_TEMPLATE_NAME));
	}

	/// <summary>The failure of a catalog with errors is not cached: after the file is fixed the next call succeeds.</summary>
	[Fact]
	public void Find_CatalogFixedAfterAFailedCall_IsPickedUpOnTheNextCall()
	{
		// Arrange
		_ = _directory.WriteCollection(BROKEN_CATALOG, _widgets);
		DirectoryTemplateProvider provider = new(_directory.FullPath);
		_ = Assert.ThrowsAny<InvalidOperationException>(() => provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND));

		// Act
		_ = _directory.WriteText("index.textextract-catalog", WIDGET_CATALOG);
		LibraryLookup? lookup = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.True(lookup.Succeeded);
	}

	/// <summary>A catalog that stays broken keeps failing on every call.</summary>
	[Fact]
	public void Find_CatalogThatStaysBroken_ThrowsOnEveryCall()
	{
		// Arrange
		_ = _directory.WriteCollection(BROKEN_CATALOG, _widgets);
		DirectoryTemplateProvider provider = new(_directory.FullPath);
		_ = Assert.ThrowsAny<InvalidOperationException>(() => provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND));

		// Act & Assert
		_ = Assert.ThrowsAny<InvalidOperationException>(() => provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND));
		_ = Assert.ThrowsAny<InvalidOperationException>(() => provider.GetTemplate(WIDGET_TEMPLATE_NAME));
	}
}
