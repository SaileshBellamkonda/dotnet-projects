// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// Tests that the template folders of the vendors are disjoint: no platform name matches the rows of two vendors, no template name is held by two vendors, no row names the template of another vendor, and every row is reached
/// by a platform that its own vendor lists. The real folders prove the rules today, and seeded offences prove that each check can fail.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VendorDisjointnessTests
{
	/// <summary>Verifies that no platform name that a vendor lists matches the catalog rows of two vendors in the real folders.</summary>
	[Fact]
	public void RealFolders_NoPlatformIsMatchedByTheRowsOfTwoVendors() =>
		Violations.AssertNone("Platforms matched by the rows of two vendors", VendorDisjointness.PlatformsMatchedByTwoVendors(VendorFolders.Real));

	/// <summary>Verifies that no template name is held by the folders of two vendors in the real folders.</summary>
	[Fact]
	public void RealFolders_NoTemplateIsHeldByTwoVendors() => Violations.AssertNone("Templates held by two vendors", VendorDisjointness.TemplatesHeldByTwoVendors(VendorFolders.Real));

	/// <summary>Verifies that no catalog row of the real folders names a template that the folder of another vendor holds.</summary>
	[Fact]
	public void RealFolders_NoRowMixesVendors() => Violations.AssertNone("Rows that name the template of another vendor", VendorDisjointness.RowsMixingVendors(VendorFolders.Real));

	/// <summary>Verifies that every catalog row of the real folders is reached by a platform that its own vendor lists.</summary>
	[Fact]
	public void RealFolders_EveryRowIsReachedByAPlatformItsVendorLists() =>
		Violations.AssertNone("Rows that no platform of their vendor reaches", VendorDisjointness.RowsNotReachedByTheirVendor(VendorFolders.Real));

	/// <summary>Verifies that two clean vendors raise none of the four checks, so that a report of the seeded offences below is the offence and not the setup.</summary>
	[Fact]
	public void CleanVendors_RaiseNoCheck()
	{
		// Arrange
		VendorTemplates[] vendors = [SyntheticVendors.Alpha(), SyntheticVendors.Beta()];

		// Act
		string[][] found =
		[
			VendorDisjointness.PlatformsMatchedByTwoVendors(vendors),
			VendorDisjointness.TemplatesHeldByTwoVendors(vendors),
			VendorDisjointness.RowsMixingVendors(vendors),
			VendorDisjointness.RowsNotReachedByTheirVendor(vendors),
		];

		// Assert
		Assert.All(found, static messages => Assert.Empty(messages));
	}

	/// <summary>Verifies that a platform name that the rows of two vendors match is reported once, naming both vendors.</summary>
	[Fact]
	public void PlatformMatchedByTheRowsOfTwoVendors_IsReportedOnce()
	{
		// Arrange
		VendorTemplates beta = SyntheticVendors.Memory(
			"beta",
			["zeta_os"],
			[new SeedRow("zeta_os", ["zeta_os_show_version"]), new SeedRow(".*acme.*", ["zeta_os_show_acme"])],
			["zeta_os_show_version", "zeta_os_show_acme"]);

		// Act
		string[] found = VendorDisjointness.PlatformsMatchedByTwoVendors([SyntheticVendors.Alpha(), beta]);

		// Assert
		Assert.Equal(["platform 'acme_os' is matched by the rows of the vendors alpha, beta"], found);
	}

	/// <summary>Verifies that a template name in the folders of two vendors is reported, naming both vendors.</summary>
	[Fact]
	public void TemplateNameInTwoVendors_IsReported()
	{
		// Arrange
		VendorTemplates alpha = SyntheticVendors.Memory("alpha", ["acme_os"], [new SeedRow("acme_os", ["common_show"])], ["common_show"]);
		VendorTemplates beta = SyntheticVendors.Memory("beta", ["zeta_os"], [new SeedRow("zeta_os", ["common_show"])], ["common_show"]);

		// Act
		string[] found = VendorDisjointness.TemplatesHeldByTwoVendors([alpha, beta]);

		// Assert
		Assert.Equal(["template 'common_show' is held by the vendors alpha, beta"], found);
	}

	/// <summary>Verifies that a row that names the template of another vendor is reported with its line, naming both vendors.</summary>
	[Fact]
	public void RowNamingTheTemplateOfAnotherVendor_IsReported()
	{
		// Arrange
		VendorTemplates beta = SyntheticVendors.Memory("beta", ["zeta_os"], [new SeedRow("zeta_os", ["zeta_os_show_version", "acme_os_show_version"])], ["zeta_os_show_version"]);

		// Act
		string[] found = VendorDisjointness.RowsMixingVendors([SyntheticVendors.Alpha(), beta]);

		// Assert
		Assert.Equal(["vendor beta: the row at line 3 names template 'acme_os_show_version' that vendor alpha holds"], found);
	}

	/// <summary>Verifies that a row whose platform no listed platform of its vendor reaches is reported with its line and pattern.</summary>
	[Fact]
	public void RowWhosePlatformIsNotListed_IsReported()
	{
		// Arrange
		VendorTemplates alpha = SyntheticVendors.Memory(
			"alpha",
			["acme_os", "acme_ng no-templates"],
			[new SeedRow("acme_os", ["acme_os_show_version"]), new SeedRow("acme_xr", ["acme_xr_show_version"])],
			["acme_os_show_version", "acme_xr_show_version"]);

		// Act
		string[] found = VendorDisjointness.RowsNotReachedByTheirVendor([alpha, SyntheticVendors.Beta()]);

		// Assert
		Assert.Equal(["vendor alpha: the row at line 4 has the platform pattern 'acme_xr' that no platform listed by the vendor reaches"], found);
	}

	/// <summary>Verifies that a row is reached only by a platform that its own vendor lists: a platform that another vendor lists does not count.</summary>
	[Fact]
	public void RowReachedOnlyByAPlatformOfAnotherVendor_IsReported()
	{
		// Arrange
		VendorTemplates beta = SyntheticVendors.Memory("beta", ["zeta_os"], [new SeedRow("zeta_os", ["zeta_os_show_version"]), new SeedRow("acme_os", ["zeta_os_show_acme"])], ["zeta_os_show_version", "zeta_os_show_acme"]);

		// Act
		string[] found = VendorDisjointness.RowsNotReachedByTheirVendor([SyntheticVendors.Alpha(), beta]);

		// Assert
		Assert.Equal(["vendor beta: the row at line 4 has the platform pattern 'acme_os' that no platform listed by the vendor reaches"], found);
	}

	/// <summary>Verifies, through synthetic folders written to a temporary directory and read back by the loader, that a template name in the folders of two vendors is reported.</summary>
	[Fact]
	public void FoldersOnDisk_WithATemplateNameInTwoVendors_ReportTheName()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		VendorTemplates alpha = SyntheticVendors.Disk(directory, "alpha", ["acme_os"], [new SeedRow("acme_os", ["common_show"])], ["common_show"]);
		VendorTemplates beta = SyntheticVendors.Disk(directory, "beta", ["zeta_os"], [new SeedRow("zeta_os", ["common_show"])], ["common_show"]);

		// Act
		string[] found = VendorDisjointness.TemplatesHeldByTwoVendors([alpha, beta]);

		// Assert
		Assert.Equal(["template 'common_show' is held by the vendors alpha, beta"], found);
	}

	/// <summary>Verifies, through synthetic folders on disk, that a row whose platform the vendor does not list is reported.</summary>
	[Fact]
	public void FoldersOnDisk_WithAnUnlistedPlatform_ReportTheRow()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		VendorTemplates alpha = SyntheticVendors.Disk(directory, "alpha", ["acme_os"], [new SeedRow("acme_os", ["acme_os_show_version"]), new SeedRow("acme_xr", ["acme_xr_show_version"])], ["acme_os_show_version", "acme_xr_show_version"]);

		// Act
		string[] found = VendorDisjointness.RowsNotReachedByTheirVendor([alpha]);

		// Assert
		Assert.Equal(["vendor alpha: the row at line 4 has the platform pattern 'acme_xr' that no platform listed by the vendor reaches"], found);
	}
}
