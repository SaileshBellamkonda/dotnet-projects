// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// Finds the vendor projects of the umbrella package: in the project closure of a start project, and on the disk.
/// </summary>
/// <remarks>
/// The closure follows the <c>ProjectReference</c> items of the project files, so a vendor project that the umbrella project references is found through the aggregate test project that references the umbrella project, with no change to the test project.
/// A project is a vendor project when its file is named <c>NetTiller.Drivers.&lt;Vendor&gt;.csproj</c>, with exactly one segment for the vendor, and lies below the vendor root.
/// </remarks>
internal static class VendorProjects
{
	private const string PROJECT_PREFIX = "NetTiller.Drivers.";
	private const string PROJECT_EXTENSION = ".csproj";

	/// <summary>Finds the vendor projects in the closure of a project.</summary>
	/// <param name="startProject">The path of the project file that the closure starts from.</param>
	/// <param name="vendorRoot">The folder that holds the vendor projects.</param>
	/// <returns>The vendor projects of the closure, in the ordinal order of the vendor name; each one once.</returns>
	/// <exception cref="FileNotFoundException">A project file of the closure does not exist.</exception>
	internal static IReadOnlyList<VendorProject> InClosureOf(string startProject, string vendorRoot)
	{
		ArgumentNullException.ThrowIfNull(startProject);
		ArgumentNullException.ThrowIfNull(vendorRoot);

		HashSet<string> visited = new(StringComparer.Ordinal);
		Queue<string> pending = new();
		List<VendorProject> vendors = [];
		pending.Enqueue(Path.GetFullPath(startProject));
		while (pending.Count > 0)
		{
			string path = pending.Dequeue();
			if (!visited.Add(path))
			{
				continue;
			}

			if (!File.Exists(path))
			{
				throw new FileNotFoundException("A project file of the closure does not exist.", path);
			}

			if (TryRead(path, vendorRoot, out VendorProject? vendor))
			{
				vendors.Add(vendor);
			}

			foreach (XElement reference in XDocument.Load(path).Descendants("ProjectReference"))
			{
				if (reference.Attribute("Include")?.Value is { Length: > 0 } include)
				{
					pending.Enqueue(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, include.Replace('\\', '/'))));
				}
			}
		}

		return [.. vendors.OrderBy(static vendor => vendor.Name, StringComparer.Ordinal)];
	}

	/// <summary>Finds the vendor projects on the disk.</summary>
	/// <param name="vendorRoot">The folder that holds the vendor projects.</param>
	/// <returns>The vendor projects below the folder, in the ordinal order of the vendor name; none when the folder does not exist.</returns>
	internal static IReadOnlyList<VendorProject> OnDisk(string vendorRoot)
	{
		ArgumentNullException.ThrowIfNull(vendorRoot);

		if (!Directory.Exists(vendorRoot))
		{
			return [];
		}

		List<VendorProject> vendors = [];
		foreach (string path in Directory.EnumerateFiles(vendorRoot, "*" + PROJECT_EXTENSION, SearchOption.AllDirectories))
		{
			if (TryRead(Path.GetFullPath(path), vendorRoot, out VendorProject? vendor))
			{
				vendors.Add(vendor);
			}
		}

		return [.. vendors.OrderBy(static vendor => vendor.Name, StringComparer.Ordinal)];
	}

	/// <summary>Finds the vendor projects on the disk that the closure of a project does not reach.</summary>
	/// <param name="startProject">The path of the project file that the closure starts from.</param>
	/// <param name="vendorRoot">The folder that holds the vendor projects.</param>
	/// <returns>One message for each vendor project below the vendor root that the closure does not reach, in the ordinal order of the vendor name.</returns>
	/// <exception cref="FileNotFoundException">A project file of the closure does not exist.</exception>
	internal static string[] Unreferenced(string startProject, string vendorRoot)
	{
		ArgumentNullException.ThrowIfNull(startProject);
		ArgumentNullException.ThrowIfNull(vendorRoot);

		HashSet<string> reached = [.. InClosureOf(startProject, vendorRoot).Select(static vendor => vendor.ProjectPath)];
		return
		[
			.. OnDisk(vendorRoot)
				.Where(vendor => !reached.Contains(vendor.ProjectPath))
				.Select(static vendor => "vendor project '" + vendor.Name + "' lies below the vendor root, and the closure of the start project does not reach it"),
		];
	}

	private static bool TryRead(string projectPath, string vendorRoot, [NotNullWhen(true)] out VendorProject? vendor)
	{
		vendor = null;
		string root = Path.GetFullPath(vendorRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
		string fileName = Path.GetFileName(projectPath);
		if (!projectPath.StartsWith(root, StringComparison.Ordinal)
			|| !fileName.StartsWith(PROJECT_PREFIX, StringComparison.Ordinal)
			|| !fileName.EndsWith(PROJECT_EXTENSION, StringComparison.Ordinal))
		{
			return false;
		}

		if (fileName.Length <= PROJECT_PREFIX.Length + PROJECT_EXTENSION.Length)
		{
			return false;
		}

		string name = fileName[PROJECT_PREFIX.Length..^PROJECT_EXTENSION.Length];
		if (name.Contains('.', StringComparison.Ordinal))
		{
			return false;
		}

		vendor = new VendorProject(name, projectPath);
		return true;
	}
}
