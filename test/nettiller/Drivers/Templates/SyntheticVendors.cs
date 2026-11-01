// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// Makes small synthetic vendors, in memory or as folders in a temporary directory, for the tests that seed one offence and see a check report it.
/// </summary>
/// <remarks>
/// The first catalog row of a synthetic vendor lies at line 3, in memory and on disk alike: the catalog starts with its header line and a blank line.
/// </remarks>
internal static class SyntheticVendors
{
	/// <summary>The text of the version file of a clean synthetic vendor.</summary>
	internal const string VERSION = "v9.3.0\n";

	/// <summary>The text of the licence of a clean synthetic vendor.</summary>
	internal const string LICENSE = "synthetic licence text\n";

	/// <summary>The assembly that defines the drivers that the synthetic shared platform file stands for, an assembly that has no folder of vendor templates.</summary>
	internal const string CORE_ASSEMBLY = "Synthetic.Core";

	private const string DRIVER_ASSEMBLY_PREFIX = "Synthetic.Drivers.";
	private const int FIRST_ROW_LINE = 3;

	/// <summary>Gets the name of the assembly that defines the drivers of a synthetic vendor.</summary>
	/// <param name="name">The name of the vendor.</param>
	/// <returns>The simple assembly name.</returns>
	internal static string AssemblyOf(string name) => DRIVER_ASSEMBLY_PREFIX + name;

	/// <summary>Makes a vendor in memory.</summary>
	/// <param name="name">The name of the vendor.</param>
	/// <param name="platformLines">The lines of its platform file.</param>
	/// <param name="rows">The rows of its catalog.</param>
	/// <param name="templates">The names of its template files.</param>
	/// <param name="version">The text of its version file, or <see langword="null"/> for none.</param>
	/// <param name="license">The text of its licence, or <see langword="null"/> for none.</param>
	/// <param name="shared"><see langword="true"/> for a vendor that is the shared platform file of the template engine, which belongs to no vendor assembly.</param>
	/// <param name="driverAssembly">The assembly that defines the drivers of the vendor, or <see langword="null"/> for the synthetic assembly of the vendor; ignored for the shared platform file.</param>
	/// <returns>The vendor.</returns>
	internal static VendorTemplates Memory(
		string name,
		string[] platformLines,
		SeedRow[] rows,
		string[] templates,
		string? version = VERSION,
		string? license = LICENSE,
		bool shared = false,
		string? driverAssembly = null) =>
		new(
			name,
			shared ? null : driverAssembly ?? AssemblyOf(name),
			VendorPlatformFile.Parse(platformLines),
			[.. rows.Select(static (row, index) => new CatalogRow(FIRST_ROW_LINE + index, row.Pattern, row.Templates))],
			templates,
			version,
			license is null ? null : Encoding.UTF8.GetBytes(license));

	/// <summary>Makes the clean vendor <c>alpha</c>: one platform with one template and one platform without templates.</summary>
	/// <returns>The vendor.</returns>
	internal static VendorTemplates Alpha() => Memory("alpha", ["acme_os", "acme_ng no-templates"], [new SeedRow("acme_os", ["acme_os_show_version"])], ["acme_os_show_version"]);

	/// <summary>Makes the clean vendor <c>beta</c>: one platform with one template.</summary>
	/// <returns>The vendor.</returns>
	internal static VendorTemplates Beta() => Memory("beta", ["zeta_os"], [new SeedRow("zeta_os", ["zeta_os_show_version"])], ["zeta_os_show_version"]);

	/// <summary>Makes the sets of platforms that drivers ask for.</summary>
	/// <param name="defaults">The platforms of the default registry.</param>
	/// <param name="byAssembly">The platforms of the default registry, by the simple name of the assembly of the driver.</param>
	/// <returns>The sets.</returns>
	internal static DriverPlatformSets Drivers(string[] defaults, Dictionary<string, string[]> byAssembly) =>
		new(
			new HashSet<string>(defaults, StringComparer.Ordinal),
			byAssembly.ToDictionary(static pair => pair.Key, static pair => (IReadOnlySet<string>)new HashSet<string>(pair.Value, StringComparer.Ordinal), StringComparer.Ordinal));

	/// <summary>Writes a template folder.</summary>
	/// <param name="directory">The temporary directory.</param>
	/// <param name="vendorDirectory">The folder of the vendor below the directory, with <c>/</c> as the separator; the template folder is its <c>templates</c> folder.</param>
	/// <param name="name">The name of the vendor.</param>
	/// <param name="platformLines">The lines of the platform file.</param>
	/// <param name="rows">The rows of the catalog.</param>
	/// <param name="templates">The names of the template files.</param>
	/// <param name="version">The text of the version file, or <see langword="null"/> to write none.</param>
	/// <param name="license">The text of the licence, or <see langword="null"/> to write none.</param>
	/// <returns>The location of the folder; the platform file lies inside it.</returns>
	internal static VendorTemplateFolder WriteFolder(
		TemporaryDirectory directory,
		string vendorDirectory,
		string name,
		string[] platformLines,
		SeedRow[] rows,
		string[] templates,
		string? version = VERSION,
		string? license = LICENSE)
	{
		string folder = vendorDirectory + "/" + VendorFolderLayout.TEMPLATES_FOLDER;
		StringBuilder catalog = new("catalog 1\n\n");
		foreach (SeedRow row in rows)
		{
			_ = catalog.Append("entry `").Append(row.Pattern).Append("` `sh(o(w)?)? ver` uses ").Append(string.Join(", ", row.Templates)).Append('\n');
		}

		_ = directory.WriteText(folder + "/" + VendorFolderLayout.CATALOG_FILE, catalog.ToString());
		foreach (string template in templates)
		{
			_ = directory.WriteText(folder + "/" + template + VendorFolderLayout.TEMPLATE_EXTENSION, "Value Version (\\S+)\n\nStart\n  ^${Version} -> Record\n");
		}

		if (version is not null)
		{
			_ = directory.WriteText(folder + "/" + VendorFolderLayout.VERSION_FILE, version);
		}

		if (license is not null)
		{
			_ = directory.WriteText(folder + "/" + VendorFolderLayout.LICENSE_FILE, license);
		}

		_ = directory.WriteText(folder + "/" + VendorPlatformFile.FILE_NAME, string.Join('\n', platformLines) + "\n");
		string templatesPath = VendorFolderLayout.Combine(directory.FullPath, folder);
		return new VendorTemplateFolder(name, templatesPath, VendorFolderLayout.PlatformFileOfVendor(name, templatesPath), AssemblyOf(name));
	}

	/// <summary>Writes the shared platform file of a template engine: a platform file directly in the folder of the engine project, which holds no template.</summary>
	/// <param name="directory">The temporary directory.</param>
	/// <param name="sharedDirectory">The folder of the engine project below the directory, with <c>/</c> as the separator.</param>
	/// <param name="platformLines">The lines of the platform file.</param>
	/// <returns>The full path of the folder of the engine project.</returns>
	internal static string WriteShared(TemporaryDirectory directory, string sharedDirectory, string[] platformLines)
	{
		_ = directory.WriteText(sharedDirectory + "/" + VendorPlatformFile.FILE_NAME, string.Join('\n', platformLines) + "\n");
		return VendorFolderLayout.Combine(directory.FullPath, sharedDirectory);
	}

	/// <summary>Writes a template folder and reads it back.</summary>
	/// <param name="directory">The temporary directory.</param>
	/// <param name="name">The name of the vendor; its folder is the folder of that name below the directory.</param>
	/// <param name="platformLines">The lines of the platform file.</param>
	/// <param name="rows">The rows of the catalog.</param>
	/// <param name="templates">The names of the template files.</param>
	/// <param name="version">The text of the version file, or <see langword="null"/> to write none.</param>
	/// <param name="license">The text of the licence, or <see langword="null"/> to write none.</param>
	/// <returns>The content of the folder as the loader reads it.</returns>
	internal static VendorTemplates Disk(TemporaryDirectory directory, string name, string[] platformLines, SeedRow[] rows, string[] templates, string? version = VERSION, string? license = LICENSE) =>
		VendorTemplates.Load(WriteFolder(directory, name, name, platformLines, rows, templates, version, license));
}
