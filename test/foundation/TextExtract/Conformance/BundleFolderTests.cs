// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// The readers of the baked bundle directories: the baked value is split into the folders that the test project lists, and a bundle over several folders
/// opens every one of them, so that a folder added to the list is exercised and never ignored. The tests that open two folders write them into the temporary
/// folder of the machine and delete them again.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BundleFolderTests
{
	private const string TEMPLATE_TEXT = "textextract 1\n\nfield ID `\\d+`\n\nstate Start\n  match `{{ID}}` then emit\n";

	/// <summary>The baked value of one or several directories is split at the semicolons, in order, without blanks around an entry and without empty entries.</summary>
	/// <param name="baked">The baked value.</param>
	/// <param name="expected">The expected directories, joined with a vertical bar.</param>
	[Theory]
	[InlineData("/one", "/one")]
	[InlineData("/one;/two", "/one|/two")]
	[InlineData(" /one ; /two ", "/one|/two")]
	[InlineData("/one;;/two;", "/one|/two")]
	[InlineData("/one;/two;/three", "/one|/two|/three")]
	public void SplitDirectories_BakedValue_GivesTheDirectoriesInOrder(string baked, string expected)
	{
		// Arrange & Act
		IReadOnlyList<string> directories = ConformanceLocations.SplitDirectories(baked);

		// Assert
		Assert.Equal(expected, string.Join('|', directories));
	}

	/// <summary>A baked value without a directory is an error, because a bundle over nothing would pass every test with nothing to run.</summary>
	/// <param name="baked">The baked value.</param>
	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData(";")]
	[InlineData(" ; ")]
	public void SplitDirectories_ValueWithoutADirectory_Throws(string baked)
	{
		// Arrange & Act
		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => ConformanceLocations.SplitDirectories(baked));

		// Assert
		Assert.Contains("names no directory", error.Message, StringComparison.Ordinal);
	}

	/// <summary>Every directory that the test project bakes exists, so that a listed folder that was moved fails here and not only where it is read.</summary>
	[Fact]
	public void BundleDirectories_OfTheTestProject_AllExist()
	{
		// Arrange & Act
		IReadOnlyList<string> directories = ConformanceLocations.BundleDirectories;

		// Assert
		Assert.NotEmpty(directories);
		Assert.All(directories, static directory => Assert.True(Directory.Exists(directory), "The baked bundle directory '" + directory + "' does not exist."));
	}

	/// <summary>A bundle over two folders opens both, in the order of the list.</summary>
	[Fact]
	public void Bundle_OverTwoFolders_OpensBothInOrder()
	{
		// Arrange
		using TemporaryDirectory alpha = Folder("alpha", "show x", "alpha_show_x");
		using TemporaryDirectory beta = Folder("beta", "show y", "beta_show_y");

		// Act
		ConformanceBundle bundle = new([alpha.FullPath, beta.FullPath]);

		// Assert
		Assert.Equal([alpha.FullPath, beta.FullPath], bundle.BundleDirectories);
		Assert.Equal([alpha.FullPath, beta.FullPath], bundle.Folders.Select(static folder => folder.Directory));
	}

	/// <summary>A bundle over no folder is refused.</summary>
	[Fact]
	public void Bundle_OverNoFolder_Throws()
	{
		// Arrange & Act
		ArgumentException error = Assert.Throws<ArgumentException>(() => new ConformanceBundle([]));

		// Assert
		Assert.Contains("at least one directory", error.Message, StringComparison.Ordinal);
	}

	/// <summary>The lookup by platform and command asks the folders in order: the platform of the second folder is found there, and a platform of no folder is not found.</summary>
	[Fact]
	public void Find_PlatformOfTheSecondFolder_IsFoundThere()
	{
		// Arrange
		using TemporaryDirectory alpha = Folder("alpha", "show x", "alpha_show_x");
		using TemporaryDirectory beta = Folder("beta", "show y", "beta_show_y");
		ConformanceBundle bundle = new([alpha.FullPath, beta.FullPath]);

		// Act
		LibraryLookup? first = bundle.Find("alpha", "show x");
		LibraryLookup? second = bundle.Find("beta", "show y");
		LibraryLookup? none = bundle.Find("gamma", "show z");
		CatalogEntry? firstEntry = bundle.FindEntry("alpha", "show x");
		CatalogEntry? secondEntry = bundle.FindEntry("beta", "show y");
		CatalogEntry? noEntry = bundle.FindEntry("gamma", "show z");

		// Assert
		Assert.NotNull(first);
		Assert.Equal(["alpha_show_x"], first.Entry.TemplateNames);
		Assert.NotNull(second);
		Assert.Equal(["beta_show_y"], second.Entry.TemplateNames);
		Assert.Null(none);
		Assert.NotNull(firstEntry);
		Assert.Equal(["alpha_show_x"], firstEntry.TemplateNames);
		Assert.NotNull(secondEntry);
		Assert.Equal(["beta_show_y"], secondEntry.TemplateNames);
		Assert.Null(noEntry);
	}

	/// <summary>
	/// A platform and a command that two folders both have an entry for are answered by the first folder only, by the lookups, by the lookup of the entry and by the library a fixture runs against: the order of the list decides, and the
	/// aggregate tests of the umbrella package keep the real folders apart, so the order never decides for the real folders.
	/// </summary>
	[Fact]
	public void Find_PlatformAndCommandInBothFolders_IsAnsweredByTheFirstFolder()
	{
		// Arrange
		using TemporaryDirectory first = Folder("gamma", "show x", "first_show_x");
		using TemporaryDirectory second = Folder("gamma", "show x", "second_show_x");
		ConformanceBundle bundle = new([first.FullPath, second.FullPath]);

		// Act
		LibraryLookup? lookup = bundle.Find("gamma", "show x");
		CatalogEntry? entry = bundle.FindEntry("gamma", "show x");
		TemplateLibrary library = bundle.LibraryFor(new ConformanceFixture("root", "gamma", "show_x", "one"));

		// Assert
		Assert.NotNull(lookup);
		Assert.Equal(["first_show_x"], lookup.Entry.TemplateNames);
		Assert.NotNull(entry);
		Assert.Equal(["first_show_x"], entry.TemplateNames);
		Assert.Same(bundle.Folders[0].Library, library);
	}

	/// <summary>A template is read from the first folder that has a file for it, so the templates of the second folder are read, and an unknown template is not.</summary>
	[Fact]
	public void Source_TemplateOfTheSecondFolder_IsRead()
	{
		// Arrange
		using TemporaryDirectory alpha = Folder("alpha", "show x", "alpha_show_x");
		using TemporaryDirectory beta = Folder("beta", "show y", "beta_show_y");
		ConformanceBundle bundle = new([alpha.FullPath, beta.FullPath]);

		// Act
		string? first = bundle.Source("alpha_show_x");
		string? second = bundle.Source("beta_show_y");
		string? none = bundle.Source("gamma_show_z");

		// Assert
		Assert.Equal(TEMPLATE_TEXT, first);
		Assert.Equal(TEMPLATE_TEXT, second);
		Assert.Null(none);
	}

	/// <summary>A fixture runs against the library of the folder that carries its platform; a fixture that no folder carries gets the library of the first folder, so the runner reports the missing entry.</summary>
	[Fact]
	public void LibraryFor_Fixture_IsTheLibraryOfTheFolderThatCarriesThePlatform()
	{
		// Arrange
		using TemporaryDirectory alpha = Folder("alpha", "show x", "alpha_show_x");
		using TemporaryDirectory beta = Folder("beta", "show y", "beta_show_y");
		ConformanceBundle bundle = new([alpha.FullPath, beta.FullPath]);

		// Act
		TemplateLibrary first = bundle.LibraryFor(new ConformanceFixture("root", "alpha", "show_x", "one"));
		TemplateLibrary second = bundle.LibraryFor(new ConformanceFixture("root", "beta", "show_y", "one"));
		TemplateLibrary none = bundle.LibraryFor(new ConformanceFixture("root", "gamma", "show_z", "one"));

		// Assert
		Assert.Same(bundle.Folders[0].Library, first);
		Assert.Same(bundle.Folders[1].Library, second);
		Assert.Same(bundle.Folders[0].Library, none);
	}

	/// <summary>The templates of every folder are listed together, in ordinal order of the name.</summary>
	[Fact]
	public void Enumerate_OverTwoFolders_ListsTheTemplatesOfBoth()
	{
		// Arrange
		using TemporaryDirectory alpha = Folder("alpha", "show x", "alpha_show_x");
		using TemporaryDirectory beta = Folder("beta", "show y", "beta_show_y");
		ConformanceBundle bundle = new([beta.FullPath, alpha.FullPath]);

		// Act
		IReadOnlyList<BundledTemplate> templates = BundledTemplates.Enumerate(bundle);

		// Assert
		Assert.Equal(["alpha_show_x", "beta_show_y"], templates.Select(static template => template.Name));
		Assert.All(templates, static template => Assert.Equal(TEMPLATE_TEXT, template.Text));
	}

	/// <summary>A template name that two folders hold is an error, because the lookups by name would answer from the first folder only.</summary>
	[Fact]
	public void Enumerate_TemplateNameInTwoFolders_Throws()
	{
		// Arrange
		using TemporaryDirectory alpha = Folder("alpha", "show x", "shared_show");
		using TemporaryDirectory beta = Folder("beta", "show y", "shared_show");
		ConformanceBundle bundle = new([alpha.FullPath, beta.FullPath]);

		// Act
		InvalidDataException error = Assert.Throws<InvalidDataException>(() => BundledTemplates.Enumerate(bundle));

		// Assert
		Assert.Contains("'shared_show' is in more than one bundle folder", error.Message, StringComparison.Ordinal);
	}

	private static TemporaryDirectory Folder(string platform, string command, string template)
	{
		TemporaryDirectory folder = new();
		folder.WriteText(ConformanceBundle.CATALOG_FILE, "catalog 1\n\nentry `" + platform + "` `" + command + "` uses " + template + "\n");
		folder.WriteText(template + ConformanceBundle.TEMPLATE_EXTENSION, TEMPLATE_TEXT);
		return folder;
	}
}
