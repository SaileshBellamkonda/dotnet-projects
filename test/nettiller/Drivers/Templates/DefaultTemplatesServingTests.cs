// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// Tests that the verb that adds the default templates serves every platform that the vendor projects of the umbrella package ship, so a vendor project that is referenced and whose templates the verb does not add fails a test.
/// </summary>
/// <remarks>
/// <para>
/// The vendor projects are found in the project closure of the aggregate test project: the umbrella project that the test project references references the vendor projects. The real check runs over the nine vendor folders that hold templates (MikroTik, PaloAlto,
/// Juniper, Fortinet, Huawei, Linux, Vyos, Arista and Cisco); the seeded vendors prove that it fails when a vendor ships a platform that the verb does not serve, and that a project chain with a missing append is found end to end.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DefaultTemplatesServingTests
{
	private static readonly SeedRow[] _acmeRows = [new SeedRow("acme_os", ["acme_os_show_version"])];

	/// <summary>Verifies that the verb that adds the default templates serves every platform that the vendor projects of the real repository ship.</summary>
	[Fact]
	public void AddDefaultTemplates_ServesEveryPlatformTheReferencedVendorProjectsShip()
	{
		// Arrange
		IReadOnlyList<VendorTemplates> vendors = VendorFolders.Real;

		// Act
		string[] unserved = DefaultTemplatesServing.Unserved(vendors, static templates =>
		{
#pragma warning disable GBNP0001 // No default verb adds the experimental pack.
			return templates.AddDefaultTemplates().AddHuaweiTemplates();
#pragma warning restore GBNP0001
		});

		// Assert
		Violations.AssertNone("Platforms that vendor projects ship and neither AddDefaultTemplates nor the experimental verbs serve", unserved);
	}

	/// <summary>Verifies that the closure of the aggregate test project reaches every vendor project below the vendor root: a vendor project that the umbrella does not reference fails.</summary>
	[Fact]
	public void VendorProjectsOfTheClosure_AreAllTheVendorProjectsOnDisk()
	{
		// Arrange
		string root = VendorFolderLayout.FindRepositoryRoot();

		// Act
		string[] unreferenced = VendorProjects.Unreferenced(VendorFolderLayout.Combine(root, VendorFolderLayout.AGGREGATE_TEST_PROJECT), VendorFolderLayout.Combine(root, VendorFolderLayout.VENDOR_ROOT));

		// Assert
		Violations.AssertNone("Vendor projects that the aggregate test project does not reach", unreferenced);
	}

	/// <summary>Verifies, with a seeded project tree, that a vendor project that the umbrella project does not reference is reported, and that a tree whose vendor projects are all referenced is not.</summary>
	[Fact]
	public void AVendorProjectTheUmbrellaDoesNotReference_IsReported()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		string vendorRoot = WriteProjectChain(directory, "Acme");
		string start = VendorFolderLayout.Combine(directory.FullPath, VendorFolderLayout.AGGREGATE_TEST_PROJECT);
		string[] before = VendorProjects.Unreferenced(start, vendorRoot);
		_ = directory.WriteText(VendorFolderLayout.VENDOR_ROOT + "/Beta/NetTiller.Drivers.Beta.csproj", "<Project />");

		// Act
		string[] after = VendorProjects.Unreferenced(start, vendorRoot);

		// Assert
		Assert.Empty(before);
		Assert.Equal(["vendor project 'Beta' lies below the vendor root, and the closure of the start project does not reach it"], after);
	}

	/// <summary>Verifies that the verb of the umbrella package does not serve a platform that a seeded vendor ships, and that the check names the vendor and the platform.</summary>
	[Fact]
	public void AddDefaultTemplates_DoesNotServeAPlatformOfASeededVendor()
	{
		// Arrange
		VendorTemplates seeded = SyntheticVendors.Memory("acme", ["acme_os"], _acmeRows, ["acme_os_show_version"]);

		// Act
		string[] unserved = DefaultTemplatesServing.Unserved([seeded], static templates => templates.AddDefaultTemplates());

		// Assert
		Assert.Equal(["vendor acme ships platform 'acme_os', which no pack added by the verb serves"], unserved);
	}

	/// <summary>Verifies that a verb that adds a pack for the platform of a vendor serves it.</summary>
	[Fact]
	public void AVerbThatAddsAPackForThePlatform_ServesIt()
	{
		// Arrange
		VendorTemplates seeded = SyntheticVendors.Memory("acme", ["acme_os"], _acmeRows, ["acme_os_show_version"]);

		// Act
		string[] unserved = DefaultTemplatesServing.Unserved([seeded], static templates => templates.AddPack("Synthetic.Drivers.acme", new TemplatePack("acme-templates", ["acme_os"], [])));

		// Assert
		Assert.Empty(unserved);
	}

	/// <summary>Verifies that a platform marked <c>no-templates</c> is not shipped, that a pack for one platform leaves the other shipped platform unserved, and that a platform of another vendor does not count.</summary>
	[Fact]
	public void OnlyTheShippedPlatformsOfEachVendor_AreCheckedAgainstThePacks()
	{
		// Arrange
		VendorTemplates acme = SyntheticVendors.Memory(
			"acme",
			["acme_os", "acme_ng no-templates", "acme_xr"],
			[new SeedRow("acme_os", ["acme_os_show_version"]), new SeedRow("acme_xr", ["acme_xr_show_version"])],
			["acme_os_show_version", "acme_xr_show_version"]);
		VendorTemplates zeta = SyntheticVendors.Memory("zeta", ["zeta_os"], [new SeedRow("zeta_os", ["zeta_os_show_version"])], ["zeta_os_show_version"]);

		// Act
		string[] unserved = DefaultTemplatesServing.Unserved(
			[acme, zeta],
			static templates => templates.AddPack("Synthetic.Drivers.acme", new TemplatePack("acme-templates", ["acme_os", "zeta_os"], [])).AddPack("Synthetic.Drivers.acme", new TemplatePack("more", ["unrelated"], [])));

		// Assert
		Assert.Equal(["vendor acme ships platform 'acme_xr', which no pack added by the verb serves"], unserved);
	}

	/// <summary>
	/// Verifies, through the same call that loads the real folders, that a vendor project that the umbrella project references, whose templates the verb of the umbrella package does not add, is found from the aggregate test
	/// project and reported, and that the shared platform file is loaded too.
	/// </summary>
	[Fact]
	public void AVendorProjectReachedThroughTheUmbrella_WhoseAppendIsMissing_IsReported()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		_ = WriteProjectChain(directory, "Acme");
		_ = SyntheticVendors.WriteFolder(directory, VendorFolderLayout.VENDOR_ROOT + "/Acme", "Acme", ["acme_os"], _acmeRows, ["acme_os_show_version"]);
		_ = SyntheticVendors.WriteShared(directory, VendorFolderLayout.SHARED_DIRECTORY, ["linux"]);

		// Act
		IReadOnlyList<VendorTemplates> loaded = VendorFolders.LoadAll(directory.FullPath);
		string[] unserved = DefaultTemplatesServing.Unserved([.. loaded.Where(static vendor => !vendor.IsShared)], static templates => templates.AddDefaultTemplates());

		// Assert
		Assert.Equal(["shared", "Acme"], loaded.Select(static vendor => vendor.Name));
		Assert.Equal(["vendor Acme ships platform 'acme_os', which no pack added by the verb serves"], unserved);
	}

	private static string WriteProjectChain(TemporaryDirectory directory, string vendor)
	{
		_ = directory.WriteText(VendorFolderLayout.AGGREGATE_TEST_PROJECT, "<Project><ItemGroup><ProjectReference Include=\"..\\..\\..\\src\\nettiller\\Drivers\\NetTiller.Drivers.csproj\" /></ItemGroup></Project>");
		_ = directory.WriteText(VendorFolderLayout.VENDOR_ROOT + "/NetTiller.Drivers.csproj", "<Project><ItemGroup><ProjectReference Include=\"" + vendor + "\\NetTiller.Drivers." + vendor + ".csproj\" /></ItemGroup></Project>");
		_ = directory.WriteText(VendorFolderLayout.VENDOR_ROOT + "/" + vendor + "/NetTiller.Drivers." + vendor + ".csproj", "<Project />");
		return VendorFolderLayout.Combine(directory.FullPath, VendorFolderLayout.VENDOR_ROOT);
	}
}
