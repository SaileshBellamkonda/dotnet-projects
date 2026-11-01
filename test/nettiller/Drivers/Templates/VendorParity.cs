// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// The checks that keep the template folders of the vendors one collection: each holds a version file and a licence, the version files name one release, and the licences are the same bytes.
/// </summary>
internal static class VendorParity
{
	/// <summary>Finds the folders that have no version file or an empty one, and tells whether the version files differ.</summary>
	/// <param name="vendors">The folders.</param>
	/// <returns>One message for each folder without a usable version file, and one message when the usable version texts, trimmed, are not all the same.</returns>
	internal static string[] VersionDifferences(IReadOnlyList<VendorTemplates> vendors)
	{
		ArgumentNullException.ThrowIfNull(vendors);

		List<string> found = [];
		List<(string Vendor, string Version)> usable = [];
		foreach (VendorTemplates vendor in vendors)
		{
			if (string.IsNullOrWhiteSpace(vendor.Version))
			{
				found.Add("vendor " + vendor.Name + " has no usable " + VendorFolderLayout.VERSION_FILE + " file");
			}
			else
			{
				usable.Add((vendor.Name, vendor.Version.Trim()));
			}
		}

		if (usable.Select(static entry => entry.Version).Distinct(StringComparer.Ordinal).Count() > 1)
		{
			found.Add(VendorFolderLayout.VERSION_FILE + " differs: " + string.Join(", ", usable.Select(static entry => entry.Vendor + " has '" + entry.Version + "'")));
		}

		return [.. found];
	}

	/// <summary>Finds the folders that have no licence, and the licences that are not byte for byte the licence of the first folder that has one.</summary>
	/// <param name="vendors">The folders.</param>
	/// <returns>One message for each folder without a licence, and one for each licence that differs.</returns>
	internal static string[] LicenseDifferences(IReadOnlyList<VendorTemplates> vendors)
	{
		ArgumentNullException.ThrowIfNull(vendors);

		List<string> found = [];
		byte[]? firstLicense = null;
		string firstName = string.Empty;
		foreach (VendorTemplates vendor in vendors)
		{
			if (vendor.License is null)
			{
				found.Add("vendor " + vendor.Name + " has no " + VendorFolderLayout.LICENSE_FILE + " file");
			}
			else if (firstLicense is null)
			{
				firstLicense = vendor.License;
				firstName = vendor.Name;
			}
			else if (!vendor.License.AsSpan().SequenceEqual(firstLicense))
			{
				found.Add("the " + VendorFolderLayout.LICENSE_FILE + " of vendor " + vendor.Name + " differs from the " + VendorFolderLayout.LICENSE_FILE + " of vendor " + firstName);
			}
		}

		return [.. found];
	}
}
