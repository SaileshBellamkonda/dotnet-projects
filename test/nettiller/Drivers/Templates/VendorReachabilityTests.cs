// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// Tests that the templates of every vendor are the ones a driver can reach, and nothing else, over all template folders. The platform files of all vendors and the shared platform file of the template engine
/// together list exactly the template platforms of the default driver registry, each platform file lists exactly the platforms of the drivers of its vendor, and the rows, platforms and templates of each folder agree.
/// </summary>
/// <remarks>
/// A row is reached by a platform when its platform pattern matches the whole platform name, as the engine matches it. The real folders prove the rules today, and seeded offences prove that each check can fail. The template engine holds no template, so the shared platform file
/// lists only names marked <c>no-templates</c>, and the checks that read platform files run over the shared platform file and the vendor folders while the checks that read rows and templates run over the vendor folders.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VendorReachabilityTests
{
	/// <summary>Verifies that every listed platform of the real folders and of the shared platform file that is not marked <c>no-templates</c> is reached by a row of its own vendor.</summary>
	[Fact]
	public void RealFolders_UnmarkedPlatforms_AreEachReachedByARowOfTheirVendor() =>
		Violations.AssertNone("Platforms listed without a marker that no row of their vendor reaches", VendorReachability.UnmarkedPlatformsWithoutRow(VendorFolders.RealWithShared));

	/// <summary>Verifies that no catalog row of any real folder reaches a platform that a platform file, the shared one included, marks <c>no-templates</c>.</summary>
	[Fact]
	public void RealFolders_MarkedPlatforms_AreReachedByNoRow() =>
		Violations.AssertNone("Platforms marked no-templates that a row reaches", VendorReachability.MarkedPlatformsWithRow(VendorFolders.RealWithShared));

	/// <summary>Verifies that every template file of the real folders is named by a row of the catalog of its own folder.</summary>
	[Fact]
	public void RealFolders_Templates_AreAllNamedByTheirCatalog() =>
		Violations.AssertNone("Templates that no row of their catalog names", VendorReachability.TemplatesNamedByNoRow(VendorFolders.Real));

	/// <summary>Verifies that every template that a row of the real folders names is a file of the folder of the row.</summary>
	[Fact]
	public void RealFolders_Rows_NameOnlyTemplatesTheirFolderHolds() =>
		Violations.AssertNone("Rows that name a template their folder does not hold", VendorReachability.RowsNamingMissingTemplates(VendorFolders.Real));

	/// <summary>Verifies that no platform is listed twice, in one platform file or in two, in the real folders and the shared platform file.</summary>
	[Fact]
	public void RealFolders_Platforms_AreListedOnce() => Violations.AssertNone("Platforms listed more than once", VendorReachability.PlatformsListedTwice(VendorFolders.RealWithShared));

	/// <summary>Verifies that the platform file of each real folder lists exactly the template platforms of its drivers: a vendor folder those of its assembly, the shared platform file those of the drivers whose assembly has no folder.</summary>
	[Fact]
	public void RealFolders_PlatformFile_EqualsThePlatformsOfItsDrivers() =>
		Violations.AssertNone("Platform files that differ from the platforms of their drivers", VendorReachability.PlatformFileVersusDrivers(VendorFolders.RealWithShared, DriverPlatformSets.Real));

	/// <summary>Verifies that the platform files of all real folders and the shared platform file together list exactly the template platforms of the default driver registry.</summary>
	[Fact]
	public void RealFolders_PlatformFiles_TogetherEqualThePlatformsOfTheDefaultRegistry() =>
		Violations.AssertNone("Platform files that differ from the platforms of the default registry", VendorReachability.UnionVersusDefaultRegistry(VendorFolders.RealWithShared, DriverPlatformSets.Real));

	/// <summary>Verifies that two clean vendors raise none of the seven checks, so that a report of the seeded offences below is the offence and not the setup.</summary>
	[Fact]
	public void CleanVendors_RaiseNoCheck()
	{
		// Arrange
		VendorTemplates[] vendors = [SyntheticVendors.Alpha(), SyntheticVendors.Beta()];
		DriverPlatformSets drivers = SyntheticVendors.Drivers(
			["generic", "acme_os", "acme_ng", "zeta_os"],
			new Dictionary<string, string[]>
			{
				[SyntheticVendors.CORE_ASSEMBLY] = ["generic"],
				[SyntheticVendors.AssemblyOf("alpha")] = ["acme_os", "acme_ng"],
				[SyntheticVendors.AssemblyOf("beta")] = ["zeta_os"],
			});

		// Act
		string[][] found =
		[
			VendorReachability.UnmarkedPlatformsWithoutRow(vendors),
			VendorReachability.MarkedPlatformsWithRow(vendors),
			VendorReachability.TemplatesNamedByNoRow(vendors),
			VendorReachability.RowsNamingMissingTemplates(vendors),
			VendorReachability.PlatformsListedTwice(vendors),
			VendorReachability.PlatformFileVersusDrivers(vendors, drivers),
			VendorReachability.UnionVersusDefaultRegistry([.. vendors, SyntheticVendors.Memory("shared", ["generic no-templates"], [], [], shared: true)], drivers),
		];

		// Assert
		Assert.All(found, static messages => Assert.Empty(messages));
	}

	/// <summary>Verifies that a listed platform without the marker that no row reaches is reported.</summary>
	[Fact]
	public void UnmarkedPlatformWithoutARow_IsReported()
	{
		// Arrange
		VendorTemplates alpha = SyntheticVendors.Memory("alpha", ["acme_os", "acme_xr"], [new SeedRow("acme_os", ["acme_os_show_version"])], ["acme_os_show_version"]);

		// Act
		string[] found = VendorReachability.UnmarkedPlatformsWithoutRow([alpha, SyntheticVendors.Beta()]);

		// Assert
		Assert.Equal(["vendor alpha lists platform 'acme_xr' without the marker no-templates, and no row of the vendor reaches it"], found);
	}

	/// <summary>Verifies that a platform that a row of another vendor reaches is not excused by the marker of the vendor that lists it, and is reported with the vendor of the row.</summary>
	[Fact]
	public void MarkedPlatformThatARowOfAnotherVendorReaches_IsReported()
	{
		// Arrange
		VendorTemplates alpha = SyntheticVendors.Memory("alpha", ["acme_os", "zeta_os no-templates"], [new SeedRow("acme_os", ["acme_os_show_version"])], ["acme_os_show_version"]);

		// Act
		string[] found = VendorReachability.MarkedPlatformsWithRow([alpha, SyntheticVendors.Beta()]);

		// Assert
		Assert.Equal(["vendor alpha marks platform 'zeta_os' no-templates, and a row of vendor beta reaches it"], found);
	}

	/// <summary>Verifies that a platform that a row of its own vendor reaches is reported when the vendor marks it <c>no-templates</c>.</summary>
	[Fact]
	public void MarkedPlatformThatARowOfTheSameVendorReaches_IsReported()
	{
		// Arrange
		VendorTemplates alpha = SyntheticVendors.Memory("alpha", ["acme_os no-templates"], [new SeedRow("acme_os", ["acme_os_show_version"])], ["acme_os_show_version"]);

		// Act
		string[] found = VendorReachability.MarkedPlatformsWithRow([alpha]);

		// Assert
		Assert.Equal(["vendor alpha marks platform 'acme_os' no-templates, and a row of vendor alpha reaches it"], found);
	}

	/// <summary>Verifies that a template file that no row of the catalog of its folder names is reported.</summary>
	[Fact]
	public void TemplateNamedByNoRow_IsReported()
	{
		// Arrange
		VendorTemplates alpha = SyntheticVendors.Memory("alpha", ["acme_os"], [new SeedRow("acme_os", ["acme_os_show_version"])], ["acme_os_show_version", "acme_os_old"]);

		// Act
		string[] found = VendorReachability.TemplatesNamedByNoRow([alpha, SyntheticVendors.Beta()]);

		// Assert
		Assert.Equal(["vendor alpha holds template 'acme_os_old' that no row of its catalog names"], found);
	}

	/// <summary>Verifies that a template that a row names and that the folder does not hold is reported with the line of the row.</summary>
	[Fact]
	public void RowNamingAMissingTemplate_IsReported()
	{
		// Arrange
		VendorTemplates alpha = SyntheticVendors.Memory("alpha", ["acme_os"], [new SeedRow("acme_os", ["acme_os_show_version", "acme_os_gone"])], ["acme_os_show_version"]);

		// Act
		string[] found = VendorReachability.RowsNamingMissingTemplates([alpha, SyntheticVendors.Beta()]);

		// Assert
		Assert.Equal(["vendor alpha: the row at line 3 names template 'acme_os_gone' that the vendor does not hold"], found);
	}

	/// <summary>Verifies that a template that a row names is a file of the folder of that row: the file of another vendor does not count.</summary>
	[Fact]
	public void RowNamingATemplateOfAnotherVendor_IsReportedAsMissing()
	{
		// Arrange
		VendorTemplates beta = SyntheticVendors.Memory("beta", ["zeta_os"], [new SeedRow("zeta_os", ["acme_os_show_version"])], ["zeta_os_show_version"]);

		// Act
		string[] found = VendorReachability.RowsNamingMissingTemplates([SyntheticVendors.Alpha(), beta]);

		// Assert
		Assert.Equal(["vendor beta: the row at line 3 names template 'acme_os_show_version' that the vendor does not hold"], found);
	}

	/// <summary>Verifies that a platform that two vendors list is reported once, naming both vendors.</summary>
	[Fact]
	public void PlatformListedByTwoVendors_IsReportedOnce()
	{
		// Arrange
		VendorTemplates beta = SyntheticVendors.Memory("beta", ["zeta_os", "acme_os no-templates"], [new SeedRow("zeta_os", ["zeta_os_show_version"])], ["zeta_os_show_version"]);

		// Act
		string[] found = VendorReachability.PlatformsListedTwice([SyntheticVendors.Alpha(), beta]);

		// Assert
		Assert.Equal(["platform 'acme_os' is listed 2 times, by the vendors alpha, beta"], found);
	}

	/// <summary>Verifies that a platform that one platform file lists twice is reported.</summary>
	[Fact]
	public void PlatformListedTwiceInOneFile_IsReported()
	{
		// Arrange
		VendorTemplates alpha = SyntheticVendors.Memory("alpha", ["acme_os", "acme_os"], [new SeedRow("acme_os", ["acme_os_show_version"])], ["acme_os_show_version"]);

		// Act
		string[] found = VendorReachability.PlatformsListedTwice([alpha]);

		// Assert
		Assert.Equal(["platform 'acme_os' is listed 2 times, by the vendors alpha, alpha"], found);
	}

	/// <summary>Verifies that a platform that a driver of the vendor asks for and the file does not list, and a listed platform that no driver of the vendor asks for, are both reported.</summary>
	[Fact]
	public void PlatformFileThatDiffersFromTheDriversOfItsVendor_IsReported()
	{
		// Arrange
		DriverPlatformSets drivers = SyntheticVendors.Drivers(["acme_os", "acme_xr"], new Dictionary<string, string[]> { [SyntheticVendors.AssemblyOf("alpha")] = ["acme_os", "acme_xr"] });

		// Act
		string[] found = VendorReachability.PlatformFileVersusDrivers([SyntheticVendors.Alpha()], drivers);

		// Assert
		Assert.Equal(
			["vendor alpha does not list platform 'acme_xr', which its drivers ask for", "vendor alpha lists platform 'acme_ng', which none of its drivers asks for"],
			found);
	}

	// The expectation for the shared platform file at each state of the move of a vendor: the platforms of the drivers of the default registry whose defining assembly has no folder of vendor templates.
	// Core defines the platforms linux and generic. The vendor alpha defines acme_os and acme_ng; the vendor nokia defines nokia_srl and never gets a templates folder.

	/// <summary>State 0, no vendor project: the shared file must list the platforms of all default drivers, and a driver platform that it omits is reported.</summary>
	[Fact]
	public void State0_NoVendorProject_TheSharedFileListsEveryDefaultDriverPlatform()
	{
		// Arrange
		DriverPlatformSets drivers = SyntheticVendors.Drivers(["linux", "generic"], new Dictionary<string, string[]> { [SyntheticVendors.CORE_ASSEMBLY] = ["linux", "generic"] });
		VendorTemplates complete = SyntheticVendors.Memory("shared", ["linux", "generic no-templates"], [new SeedRow("linux", ["linux_arp"])], ["linux_arp"], shared: true);
		VendorTemplates missing = SyntheticVendors.Memory("shared", ["linux"], [new SeedRow("linux", ["linux_arp"])], ["linux_arp"], shared: true);

		// Act
		string[] found = VendorReachability.PlatformFileVersusDrivers([complete], drivers);
		string[] foundMissing = VendorReachability.PlatformFileVersusDrivers([missing], drivers);

		// Assert
		Assert.Empty(found);
		Assert.Equal(["vendor shared does not list platform 'generic', which its drivers ask for"], foundMissing);
	}

	/// <summary>State 1, the driver of alpha has left the built-in registry and its templates have not moved into a folder of its own (alpha has no templates folder): the shared file must still list acme_os and acme_ng.</summary>
	[Fact]
	public void State1_TheDriverHasMovedButNotTheTemplates_TheSharedFileStillListsItsPlatforms()
	{
		// Arrange
		DriverPlatformSets drivers = SyntheticVendors.Drivers(
			["linux", "generic", "acme_os", "acme_ng"],
			new Dictionary<string, string[]> { [SyntheticVendors.CORE_ASSEMBLY] = ["linux", "generic"], [SyntheticVendors.AssemblyOf("alpha")] = ["acme_os", "acme_ng"] });
		VendorTemplates listing = SyntheticVendors.Memory("shared", ["linux", "generic no-templates", "acme_os", "acme_ng no-templates"], [new SeedRow("linux", ["linux_arp"]), new SeedRow("acme_os", ["acme_os_show_version"])], ["linux_arp", "acme_os_show_version"], shared: true);
		VendorTemplates omitting = SyntheticVendors.Memory("shared", ["linux", "generic no-templates"], [new SeedRow("linux", ["linux_arp"])], ["linux_arp"], shared: true);

		// Act
		string[] found = VendorReachability.PlatformFileVersusDrivers([listing], drivers);
		string[] foundOmitting = VendorReachability.PlatformFileVersusDrivers([omitting], drivers);

		// Assert
		Assert.Empty(found);
		Assert.Equal(
			["vendor shared does not list platform 'acme_ng', which its drivers ask for", "vendor shared does not list platform 'acme_os', which its drivers ask for"],
			foundOmitting);
	}

	/// <summary>State 2, the templates of alpha have moved (alpha has a templates folder and its own platform file): the shared file no longer lists acme_os and acme_ng, alpha lists exactly them, and each of the three checks holds.</summary>
	[Fact]
	public void State2_TheTemplatesHaveMoved_TheSharedFileExcludesThePlatformsAndTheVendorFileListsThem()
	{
		// Arrange
		DriverPlatformSets drivers = SyntheticVendors.Drivers(
			["linux", "generic", "acme_os", "acme_ng"],
			new Dictionary<string, string[]> { [SyntheticVendors.CORE_ASSEMBLY] = ["linux", "generic"], [SyntheticVendors.AssemblyOf("alpha")] = ["acme_os", "acme_ng"] });
		VendorTemplates shared = SyntheticVendors.Memory("shared", ["linux", "generic no-templates"], [new SeedRow("linux", ["linux_arp"])], ["linux_arp"], shared: true);
		VendorTemplates[] vendors = [shared, SyntheticVendors.Alpha()];

		// Act
		string[] versusDrivers = VendorReachability.PlatformFileVersusDrivers(vendors, drivers);
		string[] listedTwice = VendorReachability.PlatformsListedTwice(vendors);
		string[] union = VendorReachability.UnionVersusDefaultRegistry(vendors, drivers);

		// Assert
		Assert.Empty(versusDrivers);
		Assert.Empty(listedTwice);
		Assert.Empty(union);
	}

	/// <summary>State 2 with the shared file left as it was: a platform that stays listed in both the shared file and the vendor file is reported by the drivers check of the shared file and as listed twice.</summary>
	[Fact]
	public void State2_APlatformStillListedInTheSharedFileAndTheVendorFile_IsReported()
	{
		// Arrange
		DriverPlatformSets drivers = SyntheticVendors.Drivers(
			["linux", "generic", "acme_os", "acme_ng"],
			new Dictionary<string, string[]> { [SyntheticVendors.CORE_ASSEMBLY] = ["linux", "generic"], [SyntheticVendors.AssemblyOf("alpha")] = ["acme_os", "acme_ng"] });
		VendorTemplates shared = SyntheticVendors.Memory("shared", ["linux", "generic no-templates", "acme_os no-templates"], [new SeedRow("linux", ["linux_arp"])], ["linux_arp"], shared: true);
		VendorTemplates[] vendors = [shared, SyntheticVendors.Alpha()];

		// Act
		string[] versusDrivers = VendorReachability.PlatformFileVersusDrivers(vendors, drivers);
		string[] listedTwice = VendorReachability.PlatformsListedTwice(vendors);

		// Assert
		Assert.Equal(["vendor shared lists platform 'acme_os', which none of its drivers asks for"], versusDrivers);
		Assert.Equal(["platform 'acme_os' is listed 2 times, by the vendors shared, alpha"], listedTwice);
	}

	/// <summary>State 2 where the vendor file omits a platform of its drivers: the vendor is reported, not the shared file.</summary>
	[Fact]
	public void State2_AVendorFileThatOmitsAPlatformOfItsDrivers_IsReported()
	{
		// Arrange
		DriverPlatformSets drivers = SyntheticVendors.Drivers(
			["linux", "generic", "acme_os", "acme_ng"],
			new Dictionary<string, string[]> { [SyntheticVendors.CORE_ASSEMBLY] = ["linux", "generic"], [SyntheticVendors.AssemblyOf("alpha")] = ["acme_os", "acme_ng"] });
		VendorTemplates shared = SyntheticVendors.Memory("shared", ["linux", "generic no-templates"], [new SeedRow("linux", ["linux_arp"])], ["linux_arp"], shared: true);
		VendorTemplates alpha = SyntheticVendors.Memory("alpha", ["acme_os"], [new SeedRow("acme_os", ["acme_os_show_version"])], ["acme_os_show_version"]);

		// Act
		string[] found = VendorReachability.PlatformFileVersusDrivers([shared, alpha], drivers);

		// Assert
		Assert.Equal(["vendor alpha does not list platform 'acme_ng', which its drivers ask for"], found);
	}

	/// <summary>A vendor without a templates folder (nokia) keeps its platform in the shared file, while another vendor (alpha) has moved: the shared file lists linux and nokia_srl, not acme_os.</summary>
	[Fact]
	public void AVendorWithoutATemplatesFolder_KeepsItsPlatformInTheSharedFile()
	{
		// Arrange
		DriverPlatformSets drivers = SyntheticVendors.Drivers(
			["linux", "nokia_srl", "acme_os", "acme_ng"],
			new Dictionary<string, string[]>
			{
				[SyntheticVendors.CORE_ASSEMBLY] = ["linux"],
				[SyntheticVendors.AssemblyOf("nokia")] = ["nokia_srl"],
				[SyntheticVendors.AssemblyOf("alpha")] = ["acme_os", "acme_ng"],
			});
		VendorTemplates shared = SyntheticVendors.Memory("shared", ["linux", "nokia_srl no-templates"], [new SeedRow("linux", ["linux_arp"])], ["linux_arp"], shared: true);
		VendorTemplates withoutNokia = SyntheticVendors.Memory("shared", ["linux"], [new SeedRow("linux", ["linux_arp"])], ["linux_arp"], shared: true);

		// Act
		string[] found = VendorReachability.PlatformFileVersusDrivers([shared, SyntheticVendors.Alpha()], drivers);
		string[] foundWithout = VendorReachability.PlatformFileVersusDrivers([withoutNokia, SyntheticVendors.Alpha()], drivers);

		// Assert
		Assert.Empty(found);
		Assert.Equal(["vendor shared does not list platform 'nokia_srl', which its drivers ask for"], foundWithout);
	}

	/// <summary>Verifies that a vendor whose assembly defines no driver of the registry is compared with no platform at all.</summary>
	[Fact]
	public void VendorWhoseAssemblyDefinesNoDriver_ListsNoPlatformAsItsOwn()
	{
		// Arrange
		DriverPlatformSets drivers = SyntheticVendors.Drivers(["acme_os"], new Dictionary<string, string[]>());

		// Act
		string[] found = VendorReachability.PlatformFileVersusDrivers([SyntheticVendors.Alpha()], drivers);

		// Assert
		Assert.Equal(["vendor alpha lists platform 'acme_ng', which none of its drivers asks for", "vendor alpha lists platform 'acme_os', which none of its drivers asks for"], found);
	}

	/// <summary>Verifies that a platform that a driver of the default registry asks for and no platform file lists is reported.</summary>
	[Fact]
	public void PlatformOfTheRegistryThatNoFileLists_IsReported()
	{
		// Arrange
		DriverPlatformSets drivers = SyntheticVendors.Drivers(["acme_os", "acme_ng", "zeta_os", "nokia_srl"], new Dictionary<string, string[]>());

		// Act
		string[] found = VendorReachability.UnionVersusDefaultRegistry([SyntheticVendors.Alpha(), SyntheticVendors.Beta()], drivers);

		// Assert
		Assert.Equal(["no vendor lists platform 'nokia_srl', which a driver of the default registry asks for"], found);
	}

	/// <summary>Verifies that a platform that a file lists and no driver of the default registry asks for is reported.</summary>
	[Fact]
	public void ListedPlatformThatNoDriverOfTheRegistryAsksFor_IsReported()
	{
		// Arrange
		DriverPlatformSets drivers = SyntheticVendors.Drivers(["acme_os", "zeta_os"], new Dictionary<string, string[]>());

		// Act
		string[] found = VendorReachability.UnionVersusDefaultRegistry([SyntheticVendors.Alpha(), SyntheticVendors.Beta()], drivers);

		// Assert
		Assert.Equal(["platform 'acme_ng' is listed by a vendor, but no driver of the default registry asks for it"], found);
	}
}
