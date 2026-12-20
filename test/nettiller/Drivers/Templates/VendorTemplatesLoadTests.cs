// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// Tests that the reader of a template folder reads what the aggregate checks rely on: the platforms, the catalog rows with their lines, the template files, the version file and the licence, and the places where a platform file may lie, the shared platform file of the template engine included.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VendorTemplatesLoadTests
{
	/// <summary>Verifies that the reader returns the platforms, the rows with their lines and templates, the template files, the version text and the licence bytes of a folder, and ignores the files that are not templates.</summary>
	[Fact]
	public void Load_ReadsPlatformsRowsTemplatesVersionAndLicense()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		VendorTemplateFolder folder = SyntheticVendors.WriteFolder(
			directory,
			"alpha",
			"alpha",
			["# a comment", "acme_os", "acme_ng no-templates   # a fallback"],
			[new SeedRow("acme_os", ["acme_os_one", "acme_os_two"]), new SeedRow("acme_(os|ng)", ["acme_os_two"])],
			["acme_os_two", "acme_os_one"]);
		_ = directory.WriteText("alpha/templates/notes-about-the-folder.txt", "not a template");

		// Act
		VendorTemplates loaded = VendorTemplates.Load(folder);

		// Assert
		Assert.Equal("alpha", loaded.Name);
		Assert.Equal("Synthetic.Drivers.alpha", loaded.DriverAssembly);
		Assert.False(loaded.IsShared);
		Assert.Equal([new ListedPlatform("acme_os", false), new ListedPlatform("acme_ng", true)], loaded.Platforms);
		Assert.Equal([3, 4], loaded.Rows.Select(static row => row.Line));
		Assert.Equal(["acme_os", "acme_(os|ng)"], loaded.Rows.Select(static row => row.PlatformPattern));
		Assert.Equal(["acme_os_one", "acme_os_two"], loaded.Rows[0].TemplateNames);
		Assert.Equal(["acme_os_two"], loaded.Rows[1].TemplateNames);
		Assert.Equal(["acme_os_one", "acme_os_two"], loaded.TemplateFiles.Order(StringComparer.Ordinal));
		Assert.Equal(SyntheticVendors.VERSION, loaded.Version);
		Assert.Equal(Encoding.UTF8.GetBytes(SyntheticVendors.LICENSE), loaded.License);
	}

	/// <summary>Verifies that a folder without a version file or a licence loads with <see langword="null"/> for each, so the parity checks report it instead of the reader failing.</summary>
	[Fact]
	public void Load_AFolderWithoutAVersionFileOrALicense_LoadsNullForEach()
	{
		// Arrange
		using TemporaryDirectory directory = new();

		// Act
		VendorTemplates loaded = SyntheticVendors.Disk(directory, "alpha", ["acme_os"], [new SeedRow("acme_os", ["acme_os_one"])], ["acme_os_one"], version: null, license: null);

		// Assert
		Assert.Null(loaded.Version);
		Assert.Null(loaded.License);
	}

	/// <summary>Verifies that a folder that has no catalog does not load.</summary>
	[Fact]
	public void Load_AFolderWithoutACatalog_Fails()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		VendorTemplateFolder folder = SyntheticVendors.WriteFolder(directory, "alpha", "alpha", ["acme_os"], [], []);
		File.Delete(Path.Combine(folder.TemplatesDirectory, VendorFolderLayout.CATALOG_FILE));

		// Act
		Xunit.Sdk.XunitException error = Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => VendorTemplates.Load(folder));

		// Assert
		Assert.Contains("holds no catalog file", error.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that a catalog that does not parse does not load, and that the message names the vendor.</summary>
	[Fact]
	public void Load_ACatalogThatDoesNotParse_Fails()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		VendorTemplateFolder folder = SyntheticVendors.WriteFolder(directory, "alpha", "alpha", ["acme_os"], [], []);
		_ = directory.WriteText("alpha/templates/" + VendorFolderLayout.CATALOG_FILE, "this is not a catalog\n");

		// Act
		Xunit.Sdk.XunitException error = Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => VendorTemplates.Load(folder));

		// Assert
		Assert.Contains("The catalog of vendor 'alpha' does not parse", error.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that the platform file of a vendor lies inside its template folder.</summary>
	[Fact]
	public void PlatformFileOfVendor_IsTheFileInsideTheFolder()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		VendorTemplateFolder folder = SyntheticVendors.WriteFolder(directory, "Acme", "Acme", ["acme_os"], [], []);

		// Act
		string path = VendorFolderLayout.PlatformFileOfVendor("Acme", folder.TemplatesDirectory);

		// Assert
		Assert.Equal(Path.Combine(directory.FullPath, "Acme", "templates", "bundle-platforms.txt"), path);
		Assert.Equal(path, folder.PlatformFile);
	}

	/// <summary>Verifies that a platform file beside the template folder of a vendor is not read: the error names the vendor and the folder.</summary>
	[Fact]
	public void PlatformFileOfVendor_AFileBesideTheFolderOnly_ThrowsNamingTheVendor()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		VendorTemplateFolder folder = SyntheticVendors.WriteFolder(directory, "Acme", "Acme", ["acme_os"], [], []);
		File.Delete(folder.PlatformFile);
		_ = directory.WriteText("Acme/" + VendorPlatformFile.FILE_NAME, "acme_os\n");

		// Act
		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => VendorFolderLayout.PlatformFileOfVendor("Acme", folder.TemplatesDirectory));

		// Assert
		Assert.Equal(
			"Vendor 'Acme': the template folder '" + Path.Combine(directory.FullPath, "Acme", "templates") + "' has no bundle-platforms.txt inside it; a platform file beside the folder is not read.",
			error.Message);
	}

	/// <summary>Verifies that the shared platform file lies directly in the folder of the template engine project.</summary>
	[Fact]
	public void PlatformFileOfShared_IsTheFileDirectlyInsideTheFolder()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		string engine = SyntheticVendors.WriteShared(directory, "Engine", ["linux"]);

		// Act
		string path = VendorFolderLayout.PlatformFileOfShared(engine);

		// Assert
		Assert.Equal(Path.Combine(directory.FullPath, "Engine", "bundle-platforms.txt"), path);
	}

	/// <summary>Verifies that a platform file inside a <c>templates</c> folder below the folder of the template engine project is not read as the shared platform file: the error names the folder.</summary>
	[Fact]
	public void PlatformFileOfShared_AFileInsideATemplatesFolderOnly_Throws()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		_ = SyntheticVendors.WriteFolder(directory, "Engine", "Engine", ["linux"], [], []);

		// Act
		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => VendorFolderLayout.PlatformFileOfShared(Path.Combine(directory.FullPath, "Engine")));

		// Assert
		Assert.Equal("The shared platform folder '" + Path.Combine(directory.FullPath, "Engine") + "' has no bundle-platforms.txt directly inside it.", error.Message);
	}

	/// <summary>Verifies that the shared platform file loads as a folder that holds the platforms of the file and no row, no template, no version and no licence, and that it belongs to no vendor assembly.</summary>
	[Fact]
	public void Shared_ReadsThePlatformsOfTheFileAndNothingElse()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		_ = SyntheticVendors.WriteShared(directory, VendorFolderLayout.SHARED_DIRECTORY, ["# a comment", "generic no-templates", "nokia_srl no-templates   # no templates folder"]);

		// Act
		VendorTemplates loaded = VendorFolders.Shared(directory.FullPath);

		// Assert
		Assert.Equal("shared", loaded.Name);
		Assert.Null(loaded.DriverAssembly);
		Assert.True(loaded.IsShared);
		Assert.Equal([new ListedPlatform("generic", true), new ListedPlatform("nokia_srl", true)], loaded.Platforms);
		Assert.Empty(loaded.Rows);
		Assert.Empty(loaded.TemplateFiles);
		Assert.Null(loaded.Version);
		Assert.Null(loaded.License);
	}

	/// <summary>Verifies that a malformed shared platform file fails the load with a message that names the file and the line.</summary>
	[Fact]
	public void Shared_AMalformedPlatformFile_ThrowsNamingTheFileAndTheLine()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		_ = SyntheticVendors.WriteShared(directory, VendorFolderLayout.SHARED_DIRECTORY, ["generic no-templates", "nokia_srl typo"]);
		string file = Path.Combine(directory.FullPath, "src", "nettiller", "Templates", "TextExtract", "bundle-platforms.txt");

		// Act
		FormatException error = Assert.Throws<FormatException>(() => VendorFolders.Shared(directory.FullPath));

		// Assert
		Assert.Equal("Vendor 'shared': The platform file '" + file + "' is malformed: Not a platform line: 'nokia_srl typo'.", error.Message);
	}

	/// <summary>Verifies that a malformed platform file fails the load with a message that names the vendor, the file and the line, so that every test that reads the real folders fails with a message that says where to look.</summary>
	[Fact]
	public void Load_AMalformedPlatformFile_ThrowsNamingTheVendorTheFileAndTheLine()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		VendorTemplateFolder folder = SyntheticVendors.WriteFolder(directory, "alpha", "alpha", ["acme_os", "acme_ng typo"], [], []);

		// Act
		FormatException error = Assert.Throws<FormatException>(() => VendorTemplates.Load(folder));

		// Assert
		Assert.Equal("Vendor 'alpha': The platform file '" + folder.PlatformFile + "' is malformed: Not a platform line: 'acme_ng typo'.", error.Message);
	}

	/// <summary>
	/// Verifies that the places that the layout constants name exist in this repository: the aggregate test project, the umbrella project below the vendor root, and the folder of the template engine project with its platform file, and that the engine holds no template folder,
	/// so that a wrong constant cannot make the discovery find nothing and pass.
	/// </summary>
	[Fact]
	public void LayoutConstants_PointAtTheFilesOfThisRepository()
	{
		// Arrange
		string root = VendorFolderLayout.FindRepositoryRoot();
		string shared = VendorFolderLayout.Combine(root, VendorFolderLayout.SHARED_DIRECTORY);

		// Assert
		Assert.True(File.Exists(VendorFolderLayout.Combine(root, VendorFolderLayout.AGGREGATE_TEST_PROJECT)), VendorFolderLayout.AGGREGATE_TEST_PROJECT);
		Assert.True(File.Exists(VendorFolderLayout.Combine(root, VendorFolderLayout.VENDOR_ROOT + "/NetTiller.Drivers.csproj")), VendorFolderLayout.VENDOR_ROOT);
		Assert.True(Directory.Exists(shared), VendorFolderLayout.SHARED_DIRECTORY);
		Assert.True(File.Exists(VendorFolderLayout.PlatformFileOfShared(shared)));
		Assert.False(Directory.Exists(Path.Combine(shared, VendorFolderLayout.TEMPLATES_FOLDER)), "The template engine holds no templates folder.");
	}

	/// <summary>Verifies that a vendor project without a <c>templates</c> folder ships no templates and has no folder, and that a vendor project with one gets a folder whose drivers are those of its assembly.</summary>
	[Fact]
	public void ForVendors_SkipsAProjectWithoutATemplatesFolder_AndNamesTheAssemblyOfTheOthers()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		_ = directory.WriteText("Acme/NetTiller.Drivers.Acme.csproj", "<Project />");
		_ = directory.WriteText("Zeta/NetTiller.Drivers.Zeta.csproj", "<Project />");
		_ = SyntheticVendors.WriteFolder(directory, "Zeta", "Zeta", ["zeta_os"], [], []);
		VendorProject[] projects = [new VendorProject("Acme", Path.Combine(directory.FullPath, "Acme", "NetTiller.Drivers.Acme.csproj")), new VendorProject("Zeta", Path.Combine(directory.FullPath, "Zeta", "NetTiller.Drivers.Zeta.csproj"))];

		// Act
		IReadOnlyList<VendorTemplateFolder> folders = VendorFolders.ForVendors(projects);

		// Assert
		VendorTemplateFolder only = Assert.Single(folders);
		Assert.Equal("Zeta", only.Name);
		Assert.Equal("GoldBull.NetTiller.Drivers.Zeta", only.DriverAssembly);
		Assert.Equal(Path.Combine(directory.FullPath, "Zeta", "templates"), only.TemplatesDirectory);
	}

	/// <summary>Verifies that the real folders are the nine vendor folders that hold templates (MikroTik, PaloAlto, Juniper, Fortinet, Huawei, Linux, Vyos, Arista and Cisco), each with the assembly of its vendor and none of them the shared platform file.</summary>
	[Fact]
	public void RealFolders_AreTheNineVendorFolders_EachWithItsVendorAssembly()
	{
		// Act
		IReadOnlyList<VendorTemplates> real = VendorFolders.Real;

		// Assert
		Assert.Equal(["Arista", "Cisco", "Fortinet", "Huawei", "Juniper", "Linux", "MikroTik", "PaloAlto", "Vyos"], real.Select(static vendor => vendor.Name).Order(StringComparer.Ordinal));
		Assert.All(real, static vendor => Assert.False(vendor.IsShared));
		Assert.All(real, static vendor => Assert.Equal("GoldBull.NetTiller.Drivers." + vendor.Name, vendor.DriverAssembly));
	}

	/// <summary>Verifies that the real folders with the shared platform file hold exactly one shared entry, named <c>shared</c>, that holds no row, no template, no version and no licence, because the template engine holds no template.</summary>
	[Fact]
	public void RealFoldersWithShared_HoldOneSharedEntry_ThatHoldsNoTemplate()
	{
		// Act
		IReadOnlyList<VendorTemplates> all = VendorFolders.RealWithShared;

		// Assert
		VendorTemplates shared = Assert.Single(all, static vendor => vendor.IsShared);
		Assert.Equal("shared", shared.Name);
		Assert.Empty(shared.Rows);
		Assert.Empty(shared.TemplateFiles);
		Assert.Null(shared.Version);
		Assert.Null(shared.License);
		Assert.Equal(VendorFolders.Real.Count + 1, all.Count);
	}

	/// <summary>Verifies that the real shared platform file lists only names marked <c>no-templates</c>, which are the six that no vendor package serves (endpoint_only, frr, generic, generic_termserver, nokia_srl and terminal_server), because the platforms that have templates are listed in the platform file of their vendor folder.</summary>
	[Fact]
	public void RealSharedPlatformFile_ListsOnlyTheSixNoTemplatesNames()
	{
		// Act
		VendorTemplates shared = Assert.Single(VendorFolders.RealWithShared, static vendor => vendor.IsShared);

		// Assert
		Assert.All(shared.Platforms, static platform => Assert.True(platform.NoTemplates, platform.Name));
		Assert.Equal(["endpoint_only", "frr", "generic", "generic_termserver", "nokia_srl", "terminal_server"], shared.Platforms.Select(static platform => platform.Name).Order(StringComparer.Ordinal));
	}
}
