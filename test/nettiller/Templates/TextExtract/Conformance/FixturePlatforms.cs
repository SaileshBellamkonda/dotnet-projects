// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Bundle;

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// The platforms that the platform files list, as the conformance tests need them to pick the fixtures that run: the platforms of the platform file of the shared bundle (the platforms that no vendor serves, all marked as having no
/// templates) and the platforms of the platform file inside the templates folder of every vendor project (the platforms whose templates the vendor packs keep).
/// </summary>
internal static class FixturePlatforms
{
	private const string VENDOR_ROOT = "src/nettiller/Drivers";

	private const string TEMPLATES_FOLDER = "templates";

	/// <summary>Reads the names of the listed platforms of the shared bundle and of every vendor folder of the repository.</summary>
	/// <returns>The names as a set; the comparison is ordinal, as the folder names of the fixtures are compared.</returns>
	internal static HashSet<string> Names()
	{
		HashSet<string> names = BundlePlatformFile.Names();
		foreach (string file in VendorPlatformFiles())
		{
			names.UnionWith(BundlePlatformFile.Parse(File.ReadAllLines(file)).Select(static platform => platform.Name));
		}

		return names;
	}

	/// <summary>Finds the platform files that lie inside the templates folder of a vendor project below the vendor root.</summary>
	/// <returns>The full paths of the files, in the ordinal order of the vendor folders; none when the vendor root does not exist.</returns>
	internal static IReadOnlyList<string> VendorPlatformFiles()
	{
		string root = Path.Combine(SharedPlatformExpectation.FindRepositoryRoot(), VENDOR_ROOT.Replace('/', Path.DirectorySeparatorChar));
		if (!Directory.Exists(root))
		{
			return [];
		}

		return
		[
			.. Directory.EnumerateDirectories(root)
				.Order(StringComparer.Ordinal)
				.Select(static vendor => Path.Combine(vendor, TEMPLATES_FOLDER, BundlePlatformFile.FILE_NAME))
				.Where(File.Exists),
		];
	}
}
