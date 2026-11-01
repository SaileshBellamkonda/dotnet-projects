// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// Pins, as fixed literals, what each real folder of vendor templates holds (the number of template files and of catalog rows), what all folders hold together, and what the platform file and the version file of the Cisco folder say.
/// </summary>
/// <remarks>
/// <para>
/// The totals do not change when templates move from one folder to another: the nine folders (MikroTik, PaloAlto, Juniper, Fortinet, Huawei, Linux, Vyos, Arista and Cisco) hold 549 templates and 544 catalog rows together, the sum over all vendor folders, so a move that
/// loses or duplicates a template or a row fails the total even if every folder keeps its own count. The template engine holds no template, so there is no tenth folder. The per-folder counts are read from the folders on disk, and every number here is written out, never read from a constant
/// of the code under test.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RealFolderCountsTests
{
	/// <summary>Verifies that a real folder holds the pinned number of template files and of catalog rows.</summary>
	/// <param name="name">The name of the vendor whose folder it is.</param>
	/// <param name="templates">The pinned number of template files.</param>
	/// <param name="rows">The pinned number of catalog rows.</param>
	[Theory]
	[InlineData("MikroTik", 47, 47)]
	[InlineData("PaloAlto", 21, 21)]
	[InlineData("Juniper", 21, 21)]
	[InlineData("Fortinet", 20, 20)]
	[InlineData("Huawei", 38, 39)]
	[InlineData("Linux", 20, 20)]
	[InlineData("Vyos", 3, 3)]
	[InlineData("Arista", 47, 47)]
	[InlineData("Cisco", 332, 326)]
	public void RealFolder_HoldsItsPinnedTemplateFilesAndCatalogRows(string name, int templates, int rows)
	{
		// Arrange
		VendorTemplates folder = Assert.Single(VendorFolders.Real, vendor => string.Equals(vendor.Name, name, StringComparison.Ordinal));

		// Act
		int files = folder.TemplateFiles.Count;
		int entries = folder.Rows.Count;

		// Assert
		Assert.Equal(templates, files);
		Assert.Equal(rows, entries);
	}

	/// <summary>Verifies that the nine real folders together hold 549 template files and 544 catalog rows, the sum over all vendor folders.</summary>
	[Fact]
	public void RealFolders_HoldFiveHundredFortyNineTemplatesAndFiveHundredFortyFourRowsInAll()
	{
		// Act
		int templates = VendorFolders.Real.Sum(static vendor => vendor.TemplateFiles.Count);
		int rows = VendorFolders.Real.Sum(static vendor => vendor.Rows.Count);

		// Assert
		Assert.Equal(549, templates);
		Assert.Equal(544, rows);
	}

	/// <summary>
	/// Verifies that the Cisco folder is the folder of the Cisco drivers, that its platform file lists the four platforms that have templates and the two that fall back to the IOS templates and have none of their own, and that it carries the version of the collection that the
	/// templates came from.
	/// </summary>
	[Fact]
	public void CiscoFolder_ListsTheFourPlatformsAndTheTwoFallbacks_AndTheVersionOfTheCollection()
	{
		// Arrange
		VendorTemplates cisco = Assert.Single(VendorFolders.Real, static vendor => string.Equals(vendor.Name, "Cisco", StringComparison.Ordinal));

		// Act
		(string Name, bool NoTemplates)[] platforms = [.. cisco.Platforms.OrderBy(static platform => platform.Name, StringComparer.Ordinal).Select(static platform => (platform.Name, platform.NoTemplates))];

		// Assert
		Assert.False(cisco.IsShared);
		Assert.Equal("GoldBull.NetTiller.Drivers.Cisco", cisco.DriverAssembly);
		Assert.Equal([("cisco_asa", false), ("cisco_ios", false), ("cisco_ioswlc", true), ("cisco_nxos", false), ("cisco_xe", true), ("cisco_xr", false)], platforms);
		Assert.Equal("v9.3.0", cisco.Version?.Trim());
	}
}
