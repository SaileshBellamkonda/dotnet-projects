// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// Tests that the template folders of the vendors are one collection: each holds a version file and a licence, the version files name one release, and the licences are the same bytes.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VendorParityTests
{
	/// <summary>Verifies that every real folder has a usable version file and that the version files of the real folders name one release.</summary>
	[Fact]
	public void RealFolders_HoldOneVersion() => Violations.AssertNone("Version files that are missing or differ", VendorParity.VersionDifferences(VendorFolders.Real));

	/// <summary>Verifies that every real folder has a licence and that the licences of the real folders are the same bytes.</summary>
	[Fact]
	public void RealFolders_HoldTheSameLicense() => Violations.AssertNone("Licences that are missing or differ", VendorParity.LicenseDifferences(VendorFolders.Real));

	/// <summary>Verifies that two vendors with the same version file and licence raise neither check.</summary>
	[Fact]
	public void CleanVendors_RaiseNeitherCheck()
	{
		// Arrange
		VendorTemplates[] vendors = [SyntheticVendors.Alpha(), SyntheticVendors.Beta()];

		// Act
		string[] versions = VendorParity.VersionDifferences(vendors);
		string[] licenses = VendorParity.LicenseDifferences(vendors);

		// Assert
		Assert.Empty(versions);
		Assert.Empty(licenses);
	}

	/// <summary>Verifies that version files that name two releases are reported once, with the text of each.</summary>
	[Fact]
	public void UnequalVersionFiles_AreReported()
	{
		// Arrange
		VendorTemplates alpha = SyntheticVendors.Alpha();
		VendorTemplates beta = SyntheticVendors.Memory("beta", ["zeta_os"], [new SeedRow("zeta_os", ["zeta_os_show_version"])], ["zeta_os_show_version"], version: "v9.4.0\n");

		// Act
		string[] found = VendorParity.VersionDifferences([alpha, beta]);

		// Assert
		Assert.Equal(["NTC_TEMPLATES_VERSION differs: alpha has 'v9.3.0', beta has 'v9.4.0'"], found);
	}

	/// <summary>Verifies that version files that differ only in the line break at the end name one release.</summary>
	[Fact]
	public void VersionFilesThatDifferOnlyInTheFinalLineBreak_AreNotReported()
	{
		// Arrange
		VendorTemplates beta = SyntheticVendors.Memory("beta", ["zeta_os"], [new SeedRow("zeta_os", ["zeta_os_show_version"])], ["zeta_os_show_version"], version: "v9.3.0\r\n");

		// Act
		string[] found = VendorParity.VersionDifferences([SyntheticVendors.Alpha(), beta]);

		// Assert
		Assert.Empty(found);
	}

	/// <summary>Verifies that a folder without a version file is reported.</summary>
	[Fact]
	public void FolderWithoutAVersionFile_IsReported()
	{
		// Arrange
		VendorTemplates beta = SyntheticVendors.Memory("beta", ["zeta_os"], [new SeedRow("zeta_os", ["zeta_os_show_version"])], ["zeta_os_show_version"], version: null);

		// Act
		string[] found = VendorParity.VersionDifferences([SyntheticVendors.Alpha(), beta]);

		// Assert
		Assert.Equal(["vendor beta has no usable NTC_TEMPLATES_VERSION file"], found);
	}

	/// <summary>Verifies that a folder whose version file holds only white space is reported.</summary>
	[Fact]
	public void FolderWithABlankVersionFile_IsReported()
	{
		// Arrange
		VendorTemplates beta = SyntheticVendors.Memory("beta", ["zeta_os"], [new SeedRow("zeta_os", ["zeta_os_show_version"])], ["zeta_os_show_version"], version: "  \n");

		// Act
		string[] found = VendorParity.VersionDifferences([SyntheticVendors.Alpha(), beta]);

		// Assert
		Assert.Equal(["vendor beta has no usable NTC_TEMPLATES_VERSION file"], found);
	}

	/// <summary>Verifies that licences that differ in one byte are reported, naming the vendor that differs from the first.</summary>
	[Fact]
	public void LicensesThatDifferInOneByte_AreReported()
	{
		// Arrange
		VendorTemplates beta = SyntheticVendors.Memory("beta", ["zeta_os"], [new SeedRow("zeta_os", ["zeta_os_show_version"])], ["zeta_os_show_version"], license: "synthetic licence tex7\n");

		// Act
		string[] found = VendorParity.LicenseDifferences([SyntheticVendors.Alpha(), beta]);

		// Assert
		Assert.Equal(["the LICENSE of vendor beta differs from the LICENSE of vendor alpha"], found);
	}

	/// <summary>Verifies that licences are compared byte for byte: a different line break at the end is a difference.</summary>
	[Fact]
	public void LicensesThatDifferOnlyInTheFinalLineBreak_AreReported()
	{
		// Arrange
		VendorTemplates beta = SyntheticVendors.Memory("beta", ["zeta_os"], [new SeedRow("zeta_os", ["zeta_os_show_version"])], ["zeta_os_show_version"], license: "synthetic licence text\r\n");

		// Act
		string[] found = VendorParity.LicenseDifferences([SyntheticVendors.Alpha(), beta]);

		// Assert
		Assert.Equal(["the LICENSE of vendor beta differs from the LICENSE of vendor alpha"], found);
	}

	/// <summary>Verifies that a folder without a licence is reported.</summary>
	[Fact]
	public void FolderWithoutALicense_IsReported()
	{
		// Arrange
		VendorTemplates beta = SyntheticVendors.Memory("beta", ["zeta_os"], [new SeedRow("zeta_os", ["zeta_os_show_version"])], ["zeta_os_show_version"], license: null);

		// Act
		string[] found = VendorParity.LicenseDifferences([SyntheticVendors.Alpha(), beta]);

		// Assert
		Assert.Equal(["vendor beta has no LICENSE file"], found);
	}

	/// <summary>Verifies, through synthetic folders written to a temporary directory and read back by the loader, that an unequal version file is reported.</summary>
	[Fact]
	public void FoldersOnDisk_WithUnequalVersionFiles_ReportThem()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		VendorTemplates alpha = SyntheticVendors.Disk(directory, "alpha", ["acme_os"], [new SeedRow("acme_os", ["acme_os_show_version"])], ["acme_os_show_version"]);
		VendorTemplates beta = SyntheticVendors.Disk(directory, "beta", ["zeta_os"], [new SeedRow("zeta_os", ["zeta_os_show_version"])], ["zeta_os_show_version"], version: "v9.4.0\n");

		// Act
		string[] found = VendorParity.VersionDifferences([alpha, beta]);

		// Assert
		Assert.Equal(["NTC_TEMPLATES_VERSION differs: alpha has 'v9.3.0', beta has 'v9.4.0'"], found);
	}

	/// <summary>Verifies, through synthetic folders on disk, that a licence that differs is reported.</summary>
	[Fact]
	public void FoldersOnDisk_WithUnequalLicenses_ReportThem()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		VendorTemplates alpha = SyntheticVendors.Disk(directory, "alpha", ["acme_os"], [new SeedRow("acme_os", ["acme_os_show_version"])], ["acme_os_show_version"]);
		VendorTemplates beta = SyntheticVendors.Disk(directory, "beta", ["zeta_os"], [new SeedRow("zeta_os", ["zeta_os_show_version"])], ["zeta_os_show_version"], license: "another licence\n");

		// Act
		string[] found = VendorParity.LicenseDifferences([alpha, beta]);

		// Assert
		Assert.Equal(["the LICENSE of vendor beta differs from the LICENSE of vendor alpha"], found);
	}
}
