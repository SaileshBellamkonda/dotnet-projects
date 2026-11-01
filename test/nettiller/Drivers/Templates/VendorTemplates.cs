// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// The content of one folder of vendor templates as the aggregate tests read it: the platforms of its platform file, the rows of its catalog, the names of its template files, its version file and its licence. The shared platform file of the template engine,
/// which sits beside no templates, is read as one too, with no row, no template, no version and no licence.
/// </summary>
internal sealed class VendorTemplates
{
	/// <summary>Initializes a new instance of the <see cref="VendorTemplates"/> class.</summary>
	/// <param name="name">The name of the vendor.</param>
	/// <param name="driverAssembly">The simple name of the assembly that defines the drivers of the vendor, or <see langword="null"/> for the shared platform file.</param>
	/// <param name="platforms">The listed platforms, in the order of the platform file.</param>
	/// <param name="rows">The catalog rows, in the order of the catalog.</param>
	/// <param name="templateFiles">The names of the template files, without the extension.</param>
	/// <param name="version">The text of the version file, or <see langword="null"/> when the folder holds none.</param>
	/// <param name="license">The bytes of the licence file, or <see langword="null"/> when the folder holds none.</param>
	internal VendorTemplates(string name, string? driverAssembly, IReadOnlyList<ListedPlatform> platforms, IReadOnlyList<CatalogRow> rows, IEnumerable<string> templateFiles, string? version, byte[]? license)
	{
		ArgumentNullException.ThrowIfNull(name);
		ArgumentNullException.ThrowIfNull(platforms);
		ArgumentNullException.ThrowIfNull(rows);
		ArgumentNullException.ThrowIfNull(templateFiles);

		Name = name;
		DriverAssembly = driverAssembly;
		Platforms = platforms;
		Rows = rows;
		TemplateFiles = new HashSet<string>(templateFiles, StringComparer.Ordinal);
		Version = version;
		License = license;
	}

	/// <summary>Gets the name of the vendor.</summary>
	internal string Name { get; }

	/// <summary>Gets the simple name of the assembly that defines the drivers of the vendor, or <see langword="null"/> for the shared platform file.</summary>
	internal string? DriverAssembly { get; }

	/// <summary>Gets a value that tells whether this is the shared platform file of the template engine.</summary>
	internal bool IsShared => DriverAssembly is null;

	/// <summary>Gets the listed platforms, in the order of the platform file.</summary>
	internal IReadOnlyList<ListedPlatform> Platforms { get; }

	/// <summary>Gets the rows of the catalog, in the order of the catalog.</summary>
	internal IReadOnlyList<CatalogRow> Rows { get; }

	/// <summary>Gets the names of the template files, without the extension.</summary>
	internal IReadOnlySet<string> TemplateFiles { get; }

	/// <summary>Gets the text of the version file, or <see langword="null"/> when the folder holds none.</summary>
	internal string? Version { get; }

	/// <summary>Gets the bytes of the licence file, or <see langword="null"/> when the folder holds none.</summary>
	internal byte[]? License { get; }

	/// <summary>Tells whether some row of the catalog is reached by a platform name.</summary>
	/// <param name="platform">The platform name.</param>
	/// <returns><see langword="true"/> when at least one row reaches the name.</returns>
	internal bool AnyRowReaches(string platform) => Rows.Any(row => row.Reaches(platform));

	/// <summary>Reads a folder from the disk.</summary>
	/// <param name="folder">The location of the folder.</param>
	/// <returns>The content of the folder.</returns>
	/// <exception cref="Xunit.Sdk.XunitException">The catalog is missing or does not parse.</exception>
	/// <exception cref="FileNotFoundException">The platform file does not exist.</exception>
	/// <exception cref="FormatException">A line of the platform file is not a platform line; the message names the vendor and the file.</exception>
	internal static VendorTemplates Load(VendorTemplateFolder folder)
	{
		ArgumentNullException.ThrowIfNull(folder);

		string catalogPath = Path.Combine(folder.TemplatesDirectory, VendorFolderLayout.CATALOG_FILE);
		Assert.True(File.Exists(catalogPath), "The folder of vendor '" + folder.Name + "' holds no catalog file at '" + catalogPath + "'.");
		CatalogParseResult parsed = TemplateCatalog.Parse(File.ReadAllText(catalogPath, Encoding.UTF8));
		Assert.True(parsed.Succeeded && parsed.Catalog is not null, "The catalog of vendor '" + folder.Name + "' does not parse: " + string.Join("; ", parsed.Diagnostics));

		string[] templateFiles =
		[
			.. Directory.EnumerateFiles(folder.TemplatesDirectory)
				.Select(static path => Path.GetFileName(path))
				.Where(static name => name.EndsWith(VendorFolderLayout.TEMPLATE_EXTENSION, StringComparison.Ordinal))
				.Select(static name => name[..^VendorFolderLayout.TEMPLATE_EXTENSION.Length])
				.Order(StringComparer.Ordinal),
		];

		string versionPath = Path.Combine(folder.TemplatesDirectory, VendorFolderLayout.VERSION_FILE);
		string licensePath = Path.Combine(folder.TemplatesDirectory, VendorFolderLayout.LICENSE_FILE);
		return new VendorTemplates(
			folder.Name,
			folder.DriverAssembly,
			ReadPlatforms(folder.Name, folder.PlatformFile),
			[.. parsed.Catalog.Entries.Select(static entry => new CatalogRow(entry.Line, entry.PlatformPattern, entry.TemplateNames))],
			templateFiles,
			File.Exists(versionPath) ? File.ReadAllText(versionPath, Encoding.UTF8) : null,
			File.Exists(licensePath) ? File.ReadAllBytes(licensePath) : null);
	}

	/// <summary>Reads the shared platform file of the template engine, which lists the names that no vendor package serves and sits beside no template.</summary>
	/// <param name="platformFile">The location of the platform file.</param>
	/// <returns>The platforms of the file as a folder that holds no row, no template, no version and no licence; its name is <c>shared</c> and it belongs to no vendor assembly.</returns>
	/// <exception cref="FileNotFoundException">The platform file does not exist.</exception>
	/// <exception cref="FormatException">A line of the platform file is not a platform line; the message names the file.</exception>
	internal static VendorTemplates LoadShared(string platformFile)
	{
		ArgumentNullException.ThrowIfNull(platformFile);

		return new VendorTemplates(VendorFolderLayout.SHARED_NAME, null, ReadPlatforms(VendorFolderLayout.SHARED_NAME, platformFile), [], [], null, null);
	}

	private static IReadOnlyList<ListedPlatform> ReadPlatforms(string name, string platformFile)
	{
		try
		{
			return VendorPlatformFile.Read(platformFile);
		}
		catch (FormatException error)
		{
			throw new FormatException("Vendor '" + name + "': " + error.Message, error);
		}
	}
}
