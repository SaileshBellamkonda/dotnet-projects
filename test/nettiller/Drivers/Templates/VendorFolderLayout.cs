// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// The names and places that make up a folder of vendor templates and the places in the repository where such folders lie.
/// </summary>
/// <remarks>
/// The names repeat on purpose the constants that the template engine keeps internal: the tests pin them as literals, so a rename of a file is a visible change in the tests too.
/// </remarks>
internal static class VendorFolderLayout
{
	/// <summary>The name of the catalog file of a template folder.</summary>
	internal const string CATALOG_FILE = "index.textextract-catalog";

	/// <summary>The extension of a template file, dot included.</summary>
	internal const string TEMPLATE_EXTENSION = ".textextract";

	/// <summary>The name of the file that holds the version of the ntc-templates release that the templates come from.</summary>
	internal const string VERSION_FILE = "NTC_TEMPLATES_VERSION";

	/// <summary>The name of the licence file of a template folder.</summary>
	internal const string LICENSE_FILE = "LICENSE";

	/// <summary>The name of the folder, below the directory of a vendor project, that holds the templates of the vendor.</summary>
	internal const string TEMPLATES_FOLDER = "templates";

	/// <summary>The name that the platform file of the template engine goes by: the file lists the names that no vendor package serves.</summary>
	internal const string SHARED_NAME = "shared";

	/// <summary>The prefix of the assembly name of every project of the repository.</summary>
	internal const string ASSEMBLY_PREFIX = "GoldBull.";

	/// <summary>The repository-relative path of the folder of the template engine project, which holds the shared platform file and no template.</summary>
	internal const string SHARED_DIRECTORY = "src/nettiller/Templates/TextExtract";

	/// <summary>The repository-relative path of the folder that holds the projects of the vendors.</summary>
	internal const string VENDOR_ROOT = "src/nettiller/Drivers";

	/// <summary>The repository-relative path of the aggregate test project, the start of the project closure that names the vendors.</summary>
	internal const string AGGREGATE_TEST_PROJECT = "test/nettiller/Drivers/NetTiller.Drivers.Tests.csproj";

	private const string SOLUTION_FILE = "dotnet-projects.slnx";

	/// <summary>Finds the root of the repository above the test binaries.</summary>
	/// <returns>The directory that holds the solution file.</returns>
	/// <exception cref="InvalidOperationException">No solution file is found above the binaries.</exception>
	internal static string FindRepositoryRoot()
	{
		for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			if (File.Exists(Path.Combine(directory.FullName, SOLUTION_FILE)))
			{
				return directory.FullName;
			}
		}

		throw new InvalidOperationException("The repository root (" + SOLUTION_FILE + ") was not found above the test binaries.");
	}

	/// <summary>Combines a repository-relative path, written with forward slashes, with the root.</summary>
	/// <param name="root">The root of the repository.</param>
	/// <param name="relative">The path below the root.</param>
	/// <returns>The full path.</returns>
	internal static string Combine(string root, string relative)
	{
		ArgumentNullException.ThrowIfNull(root);
		ArgumentNullException.ThrowIfNull(relative);

		return Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
	}

	/// <summary>Finds the shared platform file: it lies directly in the folder of the template engine project, which embeds no template and so embeds no file of its own.</summary>
	/// <param name="sharedDirectory">The folder of the template engine project.</param>
	/// <returns>The full path of the platform file.</returns>
	/// <exception cref="InvalidOperationException">The file does not exist in the folder; a file inside a <c>templates</c> folder below it is not read.</exception>
	internal static string PlatformFileOfShared(string sharedDirectory)
	{
		ArgumentNullException.ThrowIfNull(sharedDirectory);

		string full = Path.GetFullPath(sharedDirectory);
		string inside = Path.Combine(full, VendorPlatformFile.FILE_NAME);
		return File.Exists(inside) ? inside : throw new InvalidOperationException("The shared platform folder '" + full + "' has no " + VendorPlatformFile.FILE_NAME + " directly inside it.");
	}

	/// <summary>Finds the platform file of the template folder of a vendor: it lies inside the folder, which the package of the vendor embeds.</summary>
	/// <param name="vendor">The name of the vendor.</param>
	/// <param name="templatesDirectory">The template folder of the vendor.</param>
	/// <returns>The full path of the platform file.</returns>
	/// <exception cref="InvalidOperationException">The file does not exist inside the folder; a file beside the folder is not read.</exception>
	internal static string PlatformFileOfVendor(string vendor, string templatesDirectory)
	{
		ArgumentNullException.ThrowIfNull(vendor);
		ArgumentNullException.ThrowIfNull(templatesDirectory);

		string full = Path.GetFullPath(templatesDirectory);
		string inside = Path.Combine(full, VendorPlatformFile.FILE_NAME);
		return File.Exists(inside)
			? inside
			: throw new InvalidOperationException("Vendor '" + vendor + "': the template folder '" + full + "' has no " + VendorPlatformFile.FILE_NAME + " inside it; a platform file beside the folder is not read.");
	}
}
