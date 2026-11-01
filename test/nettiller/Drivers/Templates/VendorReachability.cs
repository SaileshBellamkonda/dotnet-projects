// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// The checks that keep the templates of every vendor reachable and nothing else, over all folders.
/// </summary>
internal static class VendorReachability
{
	/// <summary>Finds the listed platforms, not marked <c>no-templates</c>, that no row of their own vendor reaches.</summary>
	/// <param name="vendors">The folders.</param>
	/// <returns>One message for each such platform.</returns>
	internal static string[] UnmarkedPlatformsWithoutRow(IReadOnlyList<VendorTemplates> vendors)
	{
		ArgumentNullException.ThrowIfNull(vendors);

		return
		[
			.. vendors.SelectMany(static vendor => vendor.Platforms
				.Where(platform => !platform.NoTemplates && !vendor.AnyRowReaches(platform.Name))
				.Select(platform => "vendor " + vendor.Name + " lists platform '" + platform.Name + "' without the marker " + VendorPlatformFile.NO_TEMPLATES_MARKER + ", and no row of the vendor reaches it")),
		];
	}

	/// <summary>Finds the platforms marked <c>no-templates</c> that a row of any vendor reaches.</summary>
	/// <param name="vendors">The folders.</param>
	/// <returns>One message for each such platform and each vendor whose row reaches it.</returns>
	internal static string[] MarkedPlatformsWithRow(IReadOnlyList<VendorTemplates> vendors)
	{
		ArgumentNullException.ThrowIfNull(vendors);

		return
		[
			.. vendors.SelectMany(vendor => vendor.Platforms
				.Where(static platform => platform.NoTemplates)
				.SelectMany(platform => vendors
					.Where(other => other.AnyRowReaches(platform.Name))
					.Select(other => "vendor " + vendor.Name + " marks platform '" + platform.Name + "' " + VendorPlatformFile.NO_TEMPLATES_MARKER + ", and a row of vendor " + other.Name + " reaches it"))),
		];
	}

	/// <summary>Finds the template files that no row of the catalog of their own folder names.</summary>
	/// <param name="vendors">The folders.</param>
	/// <returns>One message for each such template.</returns>
	internal static string[] TemplatesNamedByNoRow(IReadOnlyList<VendorTemplates> vendors)
	{
		ArgumentNullException.ThrowIfNull(vendors);

		return
		[
			.. vendors.SelectMany(static vendor =>
			{
				HashSet<string> named = [.. vendor.Rows.SelectMany(static row => row.TemplateNames)];
				return vendor.TemplateFiles
					.Where(template => !named.Contains(template))
					.Order(StringComparer.Ordinal)
					.Select(template => "vendor " + vendor.Name + " holds template '" + template + "' that no row of its catalog names");
			}),
		];
	}

	/// <summary>Finds the template names of rows that the folder of the row does not hold.</summary>
	/// <param name="vendors">The folders.</param>
	/// <returns>One message for each such name of a row.</returns>
	internal static string[] RowsNamingMissingTemplates(IReadOnlyList<VendorTemplates> vendors)
	{
		ArgumentNullException.ThrowIfNull(vendors);

		return
		[
			.. vendors.SelectMany(static vendor => vendor.Rows.SelectMany(row => row.TemplateNames
				.Where(template => !vendor.TemplateFiles.Contains(template))
				.Select(template => "vendor " + vendor.Name + ": the row at line " + row.Line.ToString(CultureInfo.InvariantCulture) + " names template '" + template + "' that the vendor does not hold"))),
		];
	}

	/// <summary>Finds the platform names that are listed more than once, in one platform file or in several.</summary>
	/// <param name="vendors">The folders.</param>
	/// <returns>One message for each platform name, in the ordinal order of the names, listing the vendors of each listing.</returns>
	internal static string[] PlatformsListedTwice(IReadOnlyList<VendorTemplates> vendors)
	{
		ArgumentNullException.ThrowIfNull(vendors);

		return
		[
			.. vendors
				.SelectMany(static vendor => vendor.Platforms.Select(platform => (Platform: platform.Name, Vendor: vendor.Name)))
				.GroupBy(static listing => listing.Platform, StringComparer.Ordinal)
				.Where(static group => group.Count() > 1)
				.OrderBy(static group => group.Key, StringComparer.Ordinal)
				.Select(static group => "platform '" + group.Key + "' is listed " + group.Count().ToString(CultureInfo.InvariantCulture) + " times, by the vendors " + string.Join(", ", group.Select(static listing => listing.Vendor))),
		];
	}

	/// <summary>Compares the platform file of every folder with the template platforms of the drivers of the folder.</summary>
	/// <param name="vendors">The folders.</param>
	/// <param name="drivers">The platforms that drivers can ask for.</param>
	/// <returns>
	/// For each folder, one message for each platform that its drivers ask for and its file does not list, and one for each listed platform that none of its drivers asks for. The drivers of a vendor are those that its assembly defines;
	/// the drivers of the shared platform file are those whose defining assembly has no folder in <paramref name="vendors"/>.
	/// </returns>
	internal static string[] PlatformFileVersusDrivers(IReadOnlyList<VendorTemplates> vendors, DriverPlatformSets drivers)
	{
		ArgumentNullException.ThrowIfNull(vendors);
		ArgumentNullException.ThrowIfNull(drivers);

		return
		[
			.. vendors.SelectMany(vendor =>
			{
				IReadOnlySet<string> expected = drivers.Of(vendor, vendors);
				string[] listed = [.. vendor.Platforms.Select(static platform => platform.Name)];
				return expected.Except(listed, StringComparer.Ordinal).Order(StringComparer.Ordinal)
					.Select(platform => "vendor " + vendor.Name + " does not list platform '" + platform + "', which its drivers ask for")
					.Concat(listed.Distinct(StringComparer.Ordinal).Where(platform => !expected.Contains(platform)).Order(StringComparer.Ordinal)
						.Select(platform => "vendor " + vendor.Name + " lists platform '" + platform + "', which none of its drivers asks for"));
			}),
		];
	}

	/// <summary>Compares the union of the platform files of all vendors with the template platforms of the default registry.</summary>
	/// <param name="vendors">The folders.</param>
	/// <param name="drivers">The platforms that drivers can ask for.</param>
	/// <returns>One message for each platform of the registry that no file lists, and one for each listed platform that the registry does not ask for.</returns>
	internal static string[] UnionVersusDefaultRegistry(IReadOnlyList<VendorTemplates> vendors, DriverPlatformSets drivers)
	{
		ArgumentNullException.ThrowIfNull(vendors);
		ArgumentNullException.ThrowIfNull(drivers);

		string[] listed = [.. vendors.SelectMany(static vendor => vendor.Platforms.Select(static platform => platform.Name)).Distinct(StringComparer.Ordinal)];
		return
		[
			.. drivers.Default.Except(listed, StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(static platform => "no vendor lists platform '" + platform + "', which a driver of the default registry asks for"),
			.. listed.Where(platform => !drivers.Default.Contains(platform)).Order(StringComparer.Ordinal).Select(static platform => "platform '" + platform + "' is listed by a vendor, but no driver of the default registry asks for it"),
		];
	}
}
