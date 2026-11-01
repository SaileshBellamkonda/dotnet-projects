// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// The checks that keep the template folders of the vendors apart: no platform, no template and no row belongs to two vendors, and every row is reached by a platform that its own vendor lists.
/// </summary>
/// <remarks>
/// Each check reads the folders it is given and returns one message for each offender; no message means the check holds.
/// </remarks>
internal static class VendorDisjointness
{
	/// <summary>Finds the platform names that the rows of two or more vendors match.</summary>
	/// <param name="vendors">The folders.</param>
	/// <returns>One message for each platform name, in the ordinal order of the names, listing the vendors.</returns>
	internal static string[] PlatformsMatchedByTwoVendors(IReadOnlyList<VendorTemplates> vendors)
	{
		ArgumentNullException.ThrowIfNull(vendors);

		string[] platforms = [.. vendors.SelectMany(static vendor => vendor.Platforms.Select(static platform => platform.Name)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
		return
		[
			.. platforms
				.Select(platform => (Platform: platform, Matching: vendors.Where(vendor => vendor.AnyRowReaches(platform)).Select(static vendor => vendor.Name).ToArray()))
				.Where(static match => match.Matching.Length > 1)
				.Select(static match => "platform '" + match.Platform + "' is matched by the rows of the vendors " + string.Join(", ", match.Matching)),
		];
	}

	/// <summary>Finds the template names that the folders of two or more vendors hold.</summary>
	/// <param name="vendors">The folders.</param>
	/// <returns>One message for each template name, in the ordinal order of the names, listing the vendors.</returns>
	internal static string[] TemplatesHeldByTwoVendors(IReadOnlyList<VendorTemplates> vendors)
	{
		ArgumentNullException.ThrowIfNull(vendors);

		return
		[
			.. vendors
				.SelectMany(static vendor => vendor.TemplateFiles.Select(file => (Template: file, Vendor: vendor.Name)))
				.GroupBy(static held => held.Template, StringComparer.Ordinal)
				.Where(static group => group.Count() > 1)
				.OrderBy(static group => group.Key, StringComparer.Ordinal)
				.Select(static group => "template '" + group.Key + "' is held by the vendors " + string.Join(", ", group.Select(static held => held.Vendor))),
		];
	}

	/// <summary>Finds the rows that name a template that the folder of another vendor holds.</summary>
	/// <param name="vendors">The folders.</param>
	/// <returns>One message for each such template name of a row.</returns>
	internal static string[] RowsMixingVendors(IReadOnlyList<VendorTemplates> vendors)
	{
		ArgumentNullException.ThrowIfNull(vendors);

		List<string> found = [];
		foreach (VendorTemplates vendor in vendors)
		{
			foreach (CatalogRow row in vendor.Rows)
			{
				foreach (string template in row.TemplateNames)
				{
					found.AddRange(
						vendors
							.Where(other => !ReferenceEquals(other, vendor) && other.TemplateFiles.Contains(template))
							.Select(other => "vendor " + vendor.Name + ": the row at line " + row.Line.ToString(CultureInfo.InvariantCulture) + " names template '" + template + "' that vendor " + other.Name + " holds"));
				}
			}
		}

		return [.. found];
	}

	/// <summary>Finds the rows whose platform pattern matches no platform that the vendor of the row lists.</summary>
	/// <param name="vendors">The folders.</param>
	/// <returns>One message for each such row.</returns>
	internal static string[] RowsNotReachedByTheirVendor(IReadOnlyList<VendorTemplates> vendors)
	{
		ArgumentNullException.ThrowIfNull(vendors);

		return
		[
			.. vendors.SelectMany(static vendor => vendor.Rows
				.Where(row => !vendor.Platforms.Any(platform => row.Reaches(platform.Name)))
				.Select(row => "vendor " + vendor.Name + ": the row at line " + row.Line.ToString(CultureInfo.InvariantCulture) + " has the platform pattern '" + row.PlatformPattern + "' that no platform listed by the vendor reaches")),
		];
	}
}
