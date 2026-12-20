// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Bundle;

/// <summary>
/// Tests that the vendor table of the sync script and the platform files of the repository say the same: the real table against the real files, and the rule itself against synthetic tables and files, so that a row that moved
/// without its folder, a moved vendor that the shared file still lists, and a platform that the table has and the shared file lacks each fail.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SyncScriptVendorTableTests
{
	// The platforms that belong to no vendor of the table and stay in the shared platform file, as literals: the five platforms without templates of the drivers that have no vendor row.
	private static readonly string[] _unowned = ["endpoint_only no-templates", "frr no-templates", "generic no-templates", "generic_termserver no-templates", "nokia_srl no-templates", "terminal_server no-templates"];

	private const string TABLE = """
		$vendors = @(
			[pscustomobject]@{ Name = 'Alpha'; Platforms = @('alpha_os'); Moved = $false },
			[pscustomobject]@{
				Name = 'Beta'; Moved = $true
				Platforms = @('beta_os', 'beta_ng no-templates')
			},
			[pscustomobject]@{ Name = 'Gamma'; Platforms = @('gamma_os', 'gamma_xr'); Moved = $false }
		);
		""";

	private static Dictionary<string, IReadOnlyList<string>> Files(params (string Vendor, string[] Lines)[] files) =>
		files.ToDictionary(static file => file.Vendor, static file => (IReadOnlyList<string>)file.Lines, StringComparer.Ordinal);

	/// <summary>Verifies that the real table of the real script holds the rows that the platform files of the repository imply (the files are found by scanning the folders of the vendors, so a vendor folder with a platform file and no row fails): the platforms of the vendors that have not moved are the shared file, with the unowned ones, and each moved vendor (Arista, Cisco, Fortinet, Huawei, Juniper, Linux, MikroTik, PaloAlto and Vyos, which is every vendor of the table) has a file of its own with its platforms.</summary>
	[Fact]
	public void TheVendorTableOfTheScript_AgreesWithThePlatformFilesOfTheRepository()
	{
		// Arrange
		string root = SharedPlatformExpectation.FindRepositoryRoot();
		IReadOnlyList<VendorTableRow> rows = SyncScriptVendorTable.Parse(File.ReadAllText(Path.Combine(root, SyncScriptVendorTable.SCRIPT_PATH.Replace('/', Path.DirectorySeparatorChar))));
		string[] shared = SyncScriptVendorTable.PlatformLines(File.ReadAllLines(Path.Combine(root, SyncScriptVendorTable.SHARED_PLATFORM_FILE.Replace('/', Path.DirectorySeparatorChar))));
		Dictionary<string, IReadOnlyList<string>> vendorFiles = [];
		foreach (string vendor in Directory.EnumerateDirectories(Path.Combine(root, SyncScriptVendorTable.VENDOR_ROOT.Replace('/', Path.DirectorySeparatorChar))))
		{
			string file = Path.Combine(vendor, "templates", BundlePlatformFile.FILE_NAME);
			if (File.Exists(file))
			{
				vendorFiles[Path.GetFileName(vendor)] = SyncScriptVendorTable.PlatformLines(File.ReadAllLines(file));
			}
		}

		// Act
		string[] violations = SyncScriptVendorTable.Violations(rows, shared, vendorFiles, _unowned);

		// Assert
		Assert.Empty(violations);
		Assert.Equal(["Arista", "Cisco", "Fortinet", "Huawei", "Juniper", "Linux", "MikroTik", "PaloAlto", "Vyos"], rows.Select(static row => row.Name));
		Assert.Equal(["Arista", "Cisco", "Fortinet", "Huawei", "Juniper", "Linux", "MikroTik", "PaloAlto", "Vyos"], rows.Where(static row => row.Moved).Select(static row => row.Name));
		Assert.Equal(["arista_eos"], vendorFiles["Arista"]);
		Assert.Equal(["cisco_asa", "cisco_ios", "cisco_nxos", "cisco_xr", "cisco_ioswlc no-templates", "cisco_xe no-templates"], vendorFiles["Cisco"]);
		Assert.Equal(["fortinet"], vendorFiles["Fortinet"]);
		Assert.Equal(["huawei_vrp", "huawei_vrpv8 no-templates"], vendorFiles["Huawei"]);
		Assert.Equal(["juniper_junos"], vendorFiles["Juniper"]);
		Assert.Equal(["linux"], vendorFiles["Linux"]);
		Assert.Equal(["mikrotik_routeros"], vendorFiles["MikroTik"]);
		Assert.Equal(["paloalto_panos"], vendorFiles["PaloAlto"]);
		Assert.Equal(["brocade_vyos", "vyatta_vyos", "vyos"], vendorFiles["Vyos"]);
		Assert.DoesNotContain("mikrotik_routeros", shared);
		Assert.DoesNotContain("paloalto_panos", shared);
		Assert.DoesNotContain("juniper_junos", shared);
		Assert.DoesNotContain("fortinet", shared);
		Assert.DoesNotContain("huawei_vrp", shared);
		Assert.DoesNotContain(shared, static line => line.StartsWith("huawei_vrpv8", StringComparison.Ordinal));
		Assert.DoesNotContain("linux", shared);
		Assert.DoesNotContain("vyos", shared);
		Assert.DoesNotContain("vyatta_vyos", shared);
		Assert.DoesNotContain("brocade_vyos", shared);
		Assert.DoesNotContain("arista_eos", shared);
		Assert.DoesNotContain("cisco_asa", shared);
		Assert.DoesNotContain("cisco_ios", shared);
		Assert.DoesNotContain("cisco_nxos", shared);
		Assert.DoesNotContain("cisco_xr", shared);
		Assert.DoesNotContain(shared, static line => line.StartsWith("cisco_ioswlc", StringComparison.Ordinal));
		Assert.DoesNotContain(shared, static line => line.StartsWith("cisco_xe", StringComparison.Ordinal));
	}

	/// <summary>Verifies that the reader takes the rows of a table in both layouts (a row on one line, and a row on several), with the platform lines and the marker, in the order of the table.</summary>
	[Fact]
	public void Parse_ATableOfOneLineAndSeveralLineRows_GivesTheRowsInOrder()
	{
		// Arrange & Act
		IReadOnlyList<VendorTableRow> rows = SyncScriptVendorTable.Parse(TABLE);

		// Assert
		Assert.Equal(["Alpha", "Beta", "Gamma"], rows.Select(static row => row.Name));
		Assert.Equal([false, true, false], rows.Select(static row => row.Moved));
		Assert.Equal(["alpha_os"], rows[0].Platforms);
		Assert.Equal(["beta_os", "beta_ng no-templates"], rows[1].Platforms);
		Assert.Equal(["gamma_os", "gamma_xr"], rows[2].Platforms);
	}

	/// <summary>Verifies that a script without a table, and a row without its name, platforms or flag, are refused, so that a change of the layout of the table cannot make the check pass over nothing.</summary>
	[Theory]
	[InlineData("# no table here")]
	[InlineData("$vendors = @(\n\t[pscustomobject]@{ Platforms = @('a'); Moved = $false }\n);")]
	[InlineData("$vendors = @(\n\t[pscustomobject]@{ Name = 'A'; Moved = $false }\n);")]
	[InlineData("$vendors = @(\n\t[pscustomobject]@{ Name = 'A'; Platforms = @('a') }\n);")]
	public void Parse_AScriptWithoutATableOrWithAnIncompleteRow_Throws(string script)
	{
		// Arrange & Act
		FormatException error = Assert.Throws<FormatException>(() => SyncScriptVendorTable.Parse(script));

		// Assert
		Assert.NotEmpty(error.Message);
	}

	/// <summary>Verifies that a table and files that agree have no difference: the vendor that moved has a file with its lines, and the shared file holds the others and the unowned platform.</summary>
	[Fact]
	public void Violations_TableAndFilesThatAgree_ReportNothing()
	{
		// Arrange
		IReadOnlyList<VendorTableRow> rows = SyncScriptVendorTable.Parse(TABLE);
		string[] shared = ["alpha_os", "gamma_os", "gamma_xr", "frr no-templates"];

		// Act
		string[] violations = SyncScriptVendorTable.Violations(rows, shared, Files(("Beta", ["beta_ng no-templates", "beta_os"])), ["frr no-templates"]);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>Verifies each way that the table and the files can differ, one at a time, with the message that names the vendor and the platform.</summary>
	/// <param name="case">The name of the difference.</param>
	/// <param name="expected">The one message that the difference gives.</param>
	[Theory]
	[InlineData("moved-without-folder", "vendor Beta is marked moved, and has no platform file inside its template folder")]
	[InlineData("moved-but-still-shared", "vendor Beta is marked moved, and the shared platform file still lists 'beta_os'")]
	[InlineData("moved-file-differs", "vendor Beta is marked moved, and the platform file of its folder lists beta_os where the table says beta_os, beta_ng no-templates")]
	[InlineData("unmoved-missing-from-shared", "vendor Gamma is not marked moved, and the shared platform file does not list 'gamma_xr'")]
	[InlineData("unmoved-with-folder", "vendor Alpha is not marked moved, and has a platform file inside its template folder")]
	[InlineData("shared-has-stranger", "the shared platform file lists 'stranger_os', which no unmoved vendor of the table and no unowned platform has")]
	[InlineData("folder-without-row", "vendor Delta has a platform file inside its template folder, and no row in the vendor table")]
	public void Violations_ATableAndFilesThatDiffer_NameTheVendorAndThePlatform(string @case, string expected)
	{
		// Arrange
		IReadOnlyList<VendorTableRow> rows = SyncScriptVendorTable.Parse(TABLE);
		string[] agreeingShared = ["alpha_os", "gamma_os", "gamma_xr", "frr no-templates"];
		string[] betaFile = ["beta_os", "beta_ng no-templates"];

		// Act
		string[] violations = @case switch
		{
			"moved-without-folder" => SyncScriptVendorTable.Violations(rows, agreeingShared, Files(), ["frr no-templates"]),
			"moved-but-still-shared" => SyncScriptVendorTable.Violations(rows, [.. agreeingShared, "beta_os"], Files(("Beta", betaFile)), ["frr no-templates", "beta_os"]),
			"moved-file-differs" => SyncScriptVendorTable.Violations(rows, agreeingShared, Files(("Beta", ["beta_os"])), ["frr no-templates"]),
			"unmoved-missing-from-shared" => SyncScriptVendorTable.Violations(rows, ["alpha_os", "gamma_os", "frr no-templates"], Files(("Beta", betaFile)), ["frr no-templates"]),
			"unmoved-with-folder" => SyncScriptVendorTable.Violations(rows, agreeingShared, Files(("Beta", betaFile), ("Alpha", ["alpha_os"])), ["frr no-templates"]),
			"shared-has-stranger" => SyncScriptVendorTable.Violations(rows, [.. agreeingShared, "stranger_os"], Files(("Beta", betaFile)), ["frr no-templates"]),
			"folder-without-row" => SyncScriptVendorTable.Violations(rows, agreeingShared, Files(("Beta", betaFile), ("Delta", ["delta_os"])), ["frr no-templates"]),
			_ => throw new InvalidOperationException("Unknown case."),
		};

		// Assert
		Assert.Equal([expected], violations);
	}

	/// <summary>Verifies that the lines of a platform file are reduced to the platform lines: comments are cut, blank lines dropped, the blanks inside a line collapsed.</summary>
	[Fact]
	public void PlatformLines_LinesWithCommentsAndBlanks_AreReducedToThePlatformLines()
	{
		// Arrange & Act
		string[] lines = SyncScriptVendorTable.PlatformLines(["# a header", string.Empty, "cisco_ios", "  cisco_xe \t no-templates   # falls back", "   ", "linux\r"]);

		// Assert
		Assert.Equal(["cisco_ios", "cisco_xe no-templates", "linux"], lines);
	}
}
