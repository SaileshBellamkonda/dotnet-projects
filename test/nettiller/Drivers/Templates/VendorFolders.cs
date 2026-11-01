// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// The folders of vendor templates that the aggregate tests run over: the template folder of every vendor project of the closure of the aggregate test project. The template engine holds no template, so the only thing of it that the tests read is the shared platform file, which lists the names that no vendor package serves.
/// </summary>
internal static class VendorFolders
{
	private static readonly Lazy<IReadOnlyList<VendorTemplates>> _real = new(static () => LoadVendors(VendorFolderLayout.FindRepositoryRoot()));
	private static readonly Lazy<IReadOnlyList<VendorTemplates>> _realWithShared = new(static () => [Shared(VendorFolderLayout.FindRepositoryRoot()), .. _real.Value]);

	/// <summary>Gets the content of the real vendor folders of this repository, which are the folders that hold templates, read once for the test process.</summary>
	internal static IReadOnlyList<VendorTemplates> Real => _real.Value;

	/// <summary>Gets the shared platform file of the template engine followed by the real vendor folders, read once for the test process: the platform files of all of them together are what the drivers of the default registry ask for.</summary>
	internal static IReadOnlyList<VendorTemplates> RealWithShared => _realWithShared.Value;

	/// <summary>Reads the shared platform file of the template engine, which lies in the folder of the engine project and sits beside no template.</summary>
	/// <param name="root">The root of the repository.</param>
	/// <returns>The platforms of the file as a folder with no row, no template, no version and no licence, which belongs to no vendor assembly.</returns>
	internal static VendorTemplates Shared(string root)
	{
		ArgumentNullException.ThrowIfNull(root);

		return VendorTemplates.LoadShared(VendorFolderLayout.PlatformFileOfShared(VendorFolderLayout.Combine(root, VendorFolderLayout.SHARED_DIRECTORY)));
	}

	/// <summary>Gets the locations of the template folders of vendor projects.</summary>
	/// <param name="vendors">The vendor projects.</param>
	/// <returns>One folder for each vendor project that has a <c>templates</c> folder, in the order of the projects; a project without the folder ships no templates and has none.</returns>
	/// <exception cref="InvalidOperationException">A <c>templates</c> folder has no platform file inside it.</exception>
	internal static IReadOnlyList<VendorTemplateFolder> ForVendors(IEnumerable<VendorProject> vendors)
	{
		ArgumentNullException.ThrowIfNull(vendors);

		List<VendorTemplateFolder> folders = [];
		foreach (VendorProject vendor in vendors)
		{
			string templates = Path.Combine(vendor.ProjectDirectory, VendorFolderLayout.TEMPLATES_FOLDER);
			if (Directory.Exists(templates))
			{
				folders.Add(new VendorTemplateFolder(vendor.Name, templates, VendorFolderLayout.PlatformFileOfVendor(vendor.Name, templates), VendorFolderLayout.ASSEMBLY_PREFIX + vendor.ProjectName));
			}
		}

		return folders;
	}

	/// <summary>Finds the vendor projects of the closure of the aggregate test project of a repository.</summary>
	/// <param name="root">The root of the repository.</param>
	/// <returns>The vendor projects.</returns>
	internal static IReadOnlyList<VendorProject> ReferencedVendors(string root)
	{
		ArgumentNullException.ThrowIfNull(root);

		return VendorProjects.InClosureOf(VendorFolderLayout.Combine(root, VendorFolderLayout.AGGREGATE_TEST_PROJECT), VendorFolderLayout.Combine(root, VendorFolderLayout.VENDOR_ROOT));
	}

	/// <summary>Reads the template folder of every vendor project of the closure of the aggregate test project, in a repository.</summary>
	/// <param name="root">The root of the repository.</param>
	/// <returns>The vendor folders in the order of the vendor names.</returns>
	internal static IReadOnlyList<VendorTemplates> LoadVendors(string root)
	{
		ArgumentNullException.ThrowIfNull(root);

		return [.. ForVendors(ReferencedVendors(root)).Select(VendorTemplates.Load)];
	}

	/// <summary>Reads the shared platform file and the template folder of every vendor project of the closure of the aggregate test project, in a repository.</summary>
	/// <param name="root">The root of the repository.</param>
	/// <returns>The shared platform file first, then the vendor folders in the order of the vendor names.</returns>
	internal static IReadOnlyList<VendorTemplates> LoadAll(string root)
	{
		ArgumentNullException.ThrowIfNull(root);

		return [Shared(root), .. LoadVendors(root)];
	}
}
