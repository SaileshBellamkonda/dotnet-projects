// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The names of the files the converter reads from the source directory and writes to the bundle.
/// </summary>
internal static class BundleNames
{
	/// <summary>
	/// The extension of a legacy template file in the source directory.
	/// </summary>
	internal const string SOURCE_EXTENSION = ".textfsm";

	/// <summary>
	/// The extension of a converted template in the bundle.
	/// </summary>
	internal const string TEMPLATE_EXTENSION = ".textextract";

	/// <summary>
	/// The name of the legacy index file in the source directory.
	/// </summary>
	internal const string INDEX_FILE = "index";

	/// <summary>
	/// The name of the converted index (the catalog) in the bundle.
	/// </summary>
	internal const string CATALOG_FILE = "index.textextract-catalog";

	/// <summary>
	/// The name of the licence file, in the source directory and in the bundle.
	/// </summary>
	internal const string LICENSE_FILE = "LICENSE";

	/// <summary>
	/// The name of the version file, in the source directory and in the bundle.
	/// </summary>
	internal const string VERSION_FILE = "NTC_TEMPLATES_VERSION";

	/// <summary>
	/// The default text put before a legacy file name to form the source path of the change notice: the place of the
	/// template directory in a release of the collection.
	/// </summary>
	internal const string DEFAULT_SOURCE_PREFIX = "ntc_templates/templates/";

	/// <summary>
	/// Determines whether a file name is one that a previous run of the converter could have written to the output
	/// directory.
	/// </summary>
	/// <param name="fileName">The name of a file, without a directory.</param>
	/// <returns>
	/// <see langword="true"/> for a name that ends with <see cref="TEMPLATE_EXTENSION"/> and for <see cref="CATALOG_FILE"/>,
	/// <see cref="LICENSE_FILE"/> and <see cref="VERSION_FILE"/>; otherwise <see langword="false"/>. The comparison is
	/// ordinal.
	/// </returns>
	internal static bool IsBundleFile(string fileName)
	{
		ArgumentNullException.ThrowIfNull(fileName);

		return fileName.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal)
			|| string.Equals(fileName, CATALOG_FILE, StringComparison.Ordinal)
			|| string.Equals(fileName, LICENSE_FILE, StringComparison.Ordinal)
			|| string.Equals(fileName, VERSION_FILE, StringComparison.Ordinal);
	}
}
