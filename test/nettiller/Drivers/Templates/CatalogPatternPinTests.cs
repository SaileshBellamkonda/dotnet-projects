// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// Pins the platform patterns of the template catalogs as fixed literals: the twelve patterns that the converter keeps for the platforms of the built-in drivers (<c>paloalto_panos</c>, <c>juniper_junos</c>, <c>fortinet</c>, <c>huawei_vrp</c>, <c>linux</c>, <c>.*vyos.*</c>, <c>arista_eos</c> and the five of Cisco, <c>cisco_ios</c>, <c>cisco_xr</c>, <c>cisco_nxos</c>, <c>cisco_asa</c> and <c>cisco_(asa|ftd)</c>), which all live in the folders of the nine vendor packages (MikroTik, PaloAlto, Juniper, Fortinet, Huawei, Linux, Vyos, Arista and Cisco), and the pattern of the MikroTik package, which keeps its templates in a folder of its own too.
/// </summary>
/// <remarks>
/// <para>
/// The pins are read over all vendor folders, so a pattern keeps its pinned rows and files wherever the folders hold it: when its templates move into the folder of a vendor, the same test holds without a change. A pinned pattern must live in
/// exactly one folder, and no folder holds a pattern outside the pins. The counts are literals, never read from the code under test.
/// </para>
/// <para>
/// A catalog row is kept when its platform pattern matches the whole name of a template platform of a built-in driver. The file name prefix of the templates gives the same files, a second way to count them.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CatalogPatternPinTests
{
	private const string MIKROTIK = "mikrotik_routeros";

	// Every pinned pattern: the rows that use it, the distinct template files those rows name, and the listed platforms it reaches (whole-name match, case-sensitive).
	private static readonly PatternPin[] _pins =
	[
		new("arista_eos", 47, 47, ["arista_eos"]),
		new("cisco_asa", 39, 41, ["cisco_asa"]),
		new("cisco_(asa|ftd)", 2, 2, ["cisco_asa"]),
		new("cisco_ios", 139, 143, ["cisco_ios"]),
		new("cisco_nxos", 82, 82, ["cisco_nxos"]),
		new("cisco_xr", 64, 64, ["cisco_xr"]),
		new("fortinet", 20, 20, ["fortinet"]),
		new("huawei_vrp", 39, 38, ["huawei_vrp"]),
		new("juniper_junos", 21, 21, ["juniper_junos"]),
		new("linux", 20, 20, ["linux"]),
		new("paloalto_panos", 21, 21, ["paloalto_panos"]),
		new(".*vyos.*", 3, 3, ["brocade_vyos", "vyatta_vyos", "vyos"]),
		new(MIKROTIK, 47, 47, [MIKROTIK]),
	];

	// The prefix of the template file names of each pinned pattern, and the number of files with it.
	private static readonly (string Prefix, int Files)[] _prefixes =
	[
		("arista_eos_", 47),
		("cisco_asa_", 43),
		("cisco_ios_", 143),
		("cisco_nxos_", 82),
		("cisco_xr_", 64),
		("fortinet_", 20),
		("huawei_vrp_", 38),
		("juniper_junos_", 21),
		("linux_", 20),
		("paloalto_panos_", 21),
		("vyatta_vyos_", 3),
		("mikrotik_routeros_", 47),
	];

	private sealed record PatternPin(string Pattern, int Rows, int Files, string[] Reaches);

	/// <summary>Gets the pins as theory data: the pattern, the rows and the files.</summary>
	public static TheoryData<string, int, int> RowAndFileCounts => new(_pins.Select(static pin => (pin.Pattern, pin.Rows, pin.Files)));

	/// <summary>Gets the pins as theory data: the pattern and the listed platforms it reaches, joined with commas.</summary>
	public static TheoryData<string, string> ReachedPlatforms => new(_pins.Select(static pin => (pin.Pattern, string.Join(',', pin.Reaches))));

	/// <summary>Gets the file name prefixes as theory data: the prefix and the number of files.</summary>
	public static TheoryData<string, int> PrefixCounts => new(_prefixes.Select(static prefix => (prefix.Prefix, prefix.Files)));

	/// <summary>Verifies that a pinned pattern lives in exactly one folder, and that the rows that use it and the files they name are as many as the pin says.</summary>
	/// <param name="pattern">The platform pattern.</param>
	/// <param name="rows">The pinned number of rows.</param>
	/// <param name="files">The pinned number of distinct template files.</param>
	[Theory]
	[MemberData(nameof(RowAndFileCounts))]
	public void PinnedPattern_LivesInOneFolder_WithItsRowsAndFiles(string pattern, int rows, int files)
	{
		// Arrange
		VendorTemplates[] holders = CatalogPins.Holders(VendorFolders.Real, pattern);

		// Act
		string[] holderNames = [.. holders.Select(static vendor => vendor.Name)];

		// Assert
		Assert.True(holders.Length == 1, "The pattern '" + pattern + "' lives in " + holders.Length.ToString(CultureInfo.InvariantCulture) + " folders: " + string.Join(", ", holderNames));
		Assert.Equal(rows, CatalogPins.RowsOf(holders[0], pattern).Length);
		Assert.Equal(files, CatalogPins.FilesOf(holders[0], pattern).Length);
	}

	/// <summary>Verifies that the pattern of each vendor lives in the folder of that vendor and in no other: one pattern for each of MikroTik, PaloAlto, Juniper, Fortinet, Huawei, Linux, Vyos and Arista, and the five patterns of Cisco.</summary>
	/// <param name="pattern">The platform pattern.</param>
	/// <param name="vendor">The name of the vendor whose folder holds it.</param>
	[Theory]
	[InlineData("mikrotik_routeros", "MikroTik")]
	[InlineData("paloalto_panos", "PaloAlto")]
	[InlineData("juniper_junos", "Juniper")]
	[InlineData("fortinet", "Fortinet")]
	[InlineData("huawei_vrp", "Huawei")]
	[InlineData("linux", "Linux")]
	[InlineData(".*vyos.*", "Vyos")]
	[InlineData("arista_eos", "Arista")]
	[InlineData("cisco_ios", "Cisco")]
	[InlineData("cisco_xr", "Cisco")]
	[InlineData("cisco_nxos", "Cisco")]
	[InlineData("cisco_asa", "Cisco")]
	[InlineData("cisco_(asa|ftd)", "Cisco")]
	public void MovedPattern_LivesInTheFolderOfItsVendorOnly(string pattern, string vendor)
	{
		// Act
		VendorTemplates holder = Assert.Single(CatalogPins.Holders(VendorFolders.Real, pattern));

		// Assert
		Assert.Equal(vendor, holder.Name);
		Assert.False(holder.IsShared);
	}

	/// <summary>Verifies that the listed platforms that a pinned pattern reaches are the ones of the pin: the match is over the whole name, so for example <c>cisco_ios</c> does not reach <c>cisco_ioswlc</c> or <c>cisco_xe</c>.</summary>
	/// <param name="pattern">The platform pattern.</param>
	/// <param name="expected">The platforms it reaches, joined with commas.</param>
	[Theory]
	[MemberData(nameof(ReachedPlatforms))]
	public void PinnedPattern_ReachesTheListedPlatformsOfItsPin(string pattern, string expected)
	{
		ArgumentNullException.ThrowIfNull(expected);

		// Act
		string[] reached = CatalogPins.Reached(VendorFolders.Real, pattern);

		// Assert
		Assert.Equal(expected.Split(','), reached);
	}

	/// <summary>Verifies that the template files whose names start with the prefix of a pinned pattern are as many as the pin says, a second count of the same files.</summary>
	/// <param name="prefix">The file name prefix.</param>
	/// <param name="files">The pinned number of files.</param>
	[Theory]
	[MemberData(nameof(PrefixCounts))]
	public void PinnedPrefix_HasItsFiles(string prefix, int files) => Assert.Equal(files, CatalogPins.FilesWithPrefix(VendorFolders.Real, prefix));

	/// <summary>Verifies that no vendor folder holds a catalog row whose platform pattern is outside the pins.</summary>
	[Fact]
	public void AllFolders_HoldNoPatternOutsideThePins() =>
		Violations.AssertNone("Platform patterns outside the pins", CatalogPins.PatternsOutside(VendorFolders.Real, _pins.Select(static pin => pin.Pattern)));

	/// <summary>Verifies that a pattern of a vendor folder that no pin names is reported with the vendor, and that pinned patterns of all folders are not.</summary>
	[Fact]
	public void PatternsOutside_ReportsAPatternOfAVendorFolderThatNoPinNames()
	{
		// Arrange
		VendorTemplates[] vendors = [SyntheticVendors.Alpha(), SyntheticVendors.Beta()];

		// Act
		string[] pinnedBoth = CatalogPins.PatternsOutside(vendors, ["acme_os", "zeta_os"]);
		string[] pinnedOne = CatalogPins.PatternsOutside(vendors, ["acme_os"]);

		// Assert
		Assert.Empty(pinnedBoth);
		Assert.Equal(["vendor beta has the platform pattern 'zeta_os', which no pin names"], pinnedOne);
	}

	/// <summary>Verifies that every template file of every vendor folder starts with the prefix of a pinned pattern, so no template lies outside the pinned platforms (this replaces the check of the folder of the template engine, which holds no template any more).</summary>
	[Fact]
	public void VendorFolders_TemplateFiles_AllStartWithAPinnedPrefix()
	{
		// Act
		string[] outside =
		[
			.. VendorFolders.Real.SelectMany(static vendor => vendor.TemplateFiles
				.Where(static file => !_prefixes.Any(prefix => file.StartsWith(prefix.Prefix, StringComparison.Ordinal)))
				.Order(StringComparer.Ordinal)
				.Select(file => vendor.Name + ": " + file)),
		];

		// Assert
		Assert.True(outside.Length == 0, "Template files of the vendor folders with no pinned prefix: " + string.Join(", ", outside));
	}

	/// <summary>Verifies that the twelve patterns that the converter keeps for the built-in drivers have 497 rows and 502 template files in all, wherever the folders hold them.</summary>
	[Fact]
	public void TheTwelveTrimmedPatterns_HaveTheirRowsAndFilesInAll()
	{
		// Arrange
		string[] twelve = [.. _pins.Select(static pin => pin.Pattern).Where(static pattern => !string.Equals(pattern, MIKROTIK, StringComparison.Ordinal))];

		// Act
		int rows = VendorFolders.Real.Sum(vendor => twelve.Sum(pattern => CatalogPins.RowsOf(vendor, pattern).Length));
		int files = VendorFolders.Real.Sum(vendor => twelve.SelectMany(pattern => CatalogPins.FilesOf(vendor, pattern)).Distinct(StringComparer.Ordinal).Count());

		// Assert
		Assert.Equal(12, twelve.Length);
		Assert.Equal(497, rows);
		Assert.Equal(502, files);
	}

	/// <summary>Verifies that a pattern used by rows of two synthetic folders is found in both, and that a folder without a row of that pattern is not.</summary>
	[Fact]
	public void Holders_OfAPatternInTwoFolders_ListsBothAndNotAThird()
	{
		// Arrange
		VendorTemplates beta = SyntheticVendors.Memory("beta", ["zeta_os"], [new SeedRow("zeta_os", ["zeta_os_show_version"]), new SeedRow("acme_os", ["zeta_os_show_acme"])], ["zeta_os_show_version", "zeta_os_show_acme"]);
		VendorTemplates gamma = SyntheticVendors.Memory("gamma", ["zeta_os"], [new SeedRow("zeta_os", ["gamma_show_version"])], ["gamma_show_version"]);

		// Act
		VendorTemplates[] holders = CatalogPins.Holders([SyntheticVendors.Alpha(), beta, gamma], "acme_os");

		// Assert
		Assert.Equal(["alpha", "beta"], holders.Select(static vendor => vendor.Name));
	}

	/// <summary>Verifies that the rows, the files and the reached platforms of a pattern in a synthetic folder are counted as they stand, with a template that two rows use counted once.</summary>
	[Fact]
	public void CatalogPins_OfASyntheticFolder_CountRowsFilesAndReachedPlatforms()
	{
		// Arrange
		VendorTemplates alpha = SyntheticVendors.Memory(
			"alpha",
			["acme_os", "acme_ng", "zeta_os"],
			[new SeedRow("acme_(os|ng)", ["acme_one", "acme_two"]), new SeedRow("acme_(os|ng)", ["acme_two"]), new SeedRow("zeta_os", ["zeta_one"])],
			["acme_one", "acme_two", "zeta_one"]);

		// Act
		int rows = CatalogPins.RowsOf(alpha, "acme_(os|ng)").Length;
		string[] files = CatalogPins.FilesOf(alpha, "acme_(os|ng)");
		string[] reached = CatalogPins.Reached([alpha], "acme_(os|ng)");
		int prefixed = CatalogPins.FilesWithPrefix([alpha], "acme_");

		// Assert
		Assert.Equal(2, rows);
		Assert.Equal(["acme_one", "acme_two"], files);
		Assert.Equal(["acme_ng", "acme_os"], reached);
		Assert.Equal(2, prefixed);
	}
}
