// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// Reads the rows and files that belong to one platform pattern of the catalogs, wherever the folders of the vendors keep them.
/// </summary>
internal static class CatalogPins
{
	/// <summary>Finds the folders whose catalog has a row with a platform pattern.</summary>
	/// <param name="vendors">The folders.</param>
	/// <param name="pattern">The platform pattern, compared as text.</param>
	/// <returns>The folders, in the order given.</returns>
	internal static VendorTemplates[] Holders(IReadOnlyList<VendorTemplates> vendors, string pattern)
	{
		ArgumentNullException.ThrowIfNull(vendors);
		ArgumentNullException.ThrowIfNull(pattern);

		return [.. vendors.Where(vendor => vendor.Rows.Any(row => string.Equals(row.PlatformPattern, pattern, StringComparison.Ordinal)))];
	}

	/// <summary>Gets the rows of a folder that have a platform pattern.</summary>
	/// <param name="vendor">The folder.</param>
	/// <param name="pattern">The platform pattern, compared as text.</param>
	/// <returns>The rows, in the order of the catalog.</returns>
	internal static CatalogRow[] RowsOf(VendorTemplates vendor, string pattern)
	{
		ArgumentNullException.ThrowIfNull(vendor);
		ArgumentNullException.ThrowIfNull(pattern);

		return [.. vendor.Rows.Where(row => string.Equals(row.PlatformPattern, pattern, StringComparison.Ordinal))];
	}

	/// <summary>Gets the names of the templates that the rows of a folder with a platform pattern use.</summary>
	/// <param name="vendor">The folder.</param>
	/// <param name="pattern">The platform pattern, compared as text.</param>
	/// <returns>The names, each once, in the ordinal order.</returns>
	internal static string[] FilesOf(VendorTemplates vendor, string pattern) =>
		[.. RowsOf(vendor, pattern).SelectMany(static row => row.TemplateNames).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

	/// <summary>Gets the listed platforms that the rows with a platform pattern reach.</summary>
	/// <param name="vendors">The folders.</param>
	/// <param name="pattern">The platform pattern, compared as text.</param>
	/// <returns>The names of the listed platforms of all folders that some row with the pattern reaches, each once, in the ordinal order.</returns>
	internal static string[] Reached(IReadOnlyList<VendorTemplates> vendors, string pattern)
	{
		ArgumentNullException.ThrowIfNull(vendors);

		CatalogRow[] rows = [.. vendors.SelectMany(vendor => RowsOf(vendor, pattern))];
		return
		[
			.. vendors.SelectMany(static vendor => vendor.Platforms.Select(static platform => platform.Name))
				.Distinct(StringComparer.Ordinal)
				.Where(platform => rows.Any(row => row.Reaches(platform)))
				.Order(StringComparer.Ordinal),
		];
	}

	/// <summary>Finds the platform patterns of the rows of any folder that are not among the pinned patterns.</summary>
	/// <param name="vendors">The folders.</param>
	/// <param name="pinned">The pinned platform patterns, compared as text.</param>
	/// <returns>One message for each folder and each pattern outside the pins, in the order of the folders and the ordinal order of the patterns.</returns>
	internal static string[] PatternsOutside(IReadOnlyList<VendorTemplates> vendors, IEnumerable<string> pinned)
	{
		ArgumentNullException.ThrowIfNull(vendors);
		ArgumentNullException.ThrowIfNull(pinned);

		HashSet<string> pins = new(pinned, StringComparer.Ordinal);
		return
		[
			.. vendors.SelectMany(vendor => vendor.Rows
				.Select(static row => row.PlatformPattern)
				.Distinct(StringComparer.Ordinal)
				.Where(pattern => !pins.Contains(pattern))
				.Order(StringComparer.Ordinal)
				.Select(pattern => "vendor " + vendor.Name + " has the platform pattern '" + pattern + "', which no pin names")),
		];
	}

	/// <summary>Counts the template files whose name starts with a prefix, in all folders.</summary>
	/// <param name="vendors">The folders.</param>
	/// <param name="prefix">The prefix, compared as text.</param>
	/// <returns>The number of files.</returns>
	internal static int FilesWithPrefix(IReadOnlyList<VendorTemplates> vendors, string prefix)
	{
		ArgumentNullException.ThrowIfNull(vendors);
		ArgumentNullException.ThrowIfNull(prefix);

		return vendors.Sum(vendor => vendor.TemplateFiles.Count(file => file.StartsWith(prefix, StringComparison.Ordinal)));
	}
}
