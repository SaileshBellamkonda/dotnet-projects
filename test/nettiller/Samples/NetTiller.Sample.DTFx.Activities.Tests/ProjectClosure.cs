// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;

namespace GoldBull.NetTiller.Sample.DTFx.Activities;

/// <summary>
/// Reads the closure of a project from the project files: every project that it references directly or through another one, and every package that one of them references.
/// </summary>
/// <remarks>
/// The samples sit outside the project graph that the architecture suite reads, so the closure of a sample is read here from the <c>ProjectReference</c> and <c>PackageReference</c> items of the files themselves. Only the items that the files
/// declare count; the package versions and the references that a shared build file adds to every project are not followed.
/// </remarks>
internal static class ProjectClosure
{
	/// <summary>The projects and the packages that make up a closure.</summary>
	/// <param name="Projects">The names of the projects, the file name without the extension, the start project included, in the ordinal order.</param>
	/// <param name="Packages">The names of the packages that the projects reference, in the ordinal order.</param>
	internal sealed record Closure(IReadOnlyList<string> Projects, IReadOnlyList<string> Packages);

	/// <summary>Finds the root of the repository above the test binaries.</summary>
	/// <returns>The directory that holds the solution file.</returns>
	/// <exception cref="InvalidOperationException">No solution file is found above the binaries.</exception>
	internal static string FindRepositoryRoot()
	{
		for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			if (File.Exists(Path.Combine(directory.FullName, "dotnet-projects.slnx")))
			{
				return directory.FullName;
			}
		}

		throw new InvalidOperationException("The repository root (dotnet-projects.slnx) was not found above the test binaries.");
	}

	/// <summary>Reads the closure of a project.</summary>
	/// <param name="projectPath">The path of the project file.</param>
	/// <returns>The closure; each project and each package once, whatever the number of ways that reach it, so a cycle ends.</returns>
	/// <exception cref="FileNotFoundException">A project file of the closure does not exist.</exception>
	internal static Closure Of(string projectPath)
	{
		ArgumentNullException.ThrowIfNull(projectPath);

		HashSet<string> projects = new(StringComparer.Ordinal);
		HashSet<string> packages = new(StringComparer.Ordinal);
		HashSet<string> visited = new(StringComparer.Ordinal);
		Queue<string> pending = new();
		pending.Enqueue(Path.GetFullPath(projectPath));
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

			_ = projects.Add(Path.GetFileNameWithoutExtension(path));
			XDocument document = XDocument.Load(path);
			foreach (XElement package in document.Descendants("PackageReference"))
			{
				if (package.Attribute("Include")?.Value is { Length: > 0 } packageName)
				{
					_ = packages.Add(packageName);
				}
			}

			foreach (XElement reference in document.Descendants("ProjectReference"))
			{
				// An analyzer-only reference adds nothing to what the project ships or loads.
				if (reference.Attribute("ReferenceOutputAssembly")?.Value != "false" && reference.Attribute("Include")?.Value is { Length: > 0 } include)
				{
					pending.Enqueue(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, include.Replace('\\', '/'))));
				}
			}
		}

		return new Closure([.. projects.Order(StringComparer.Ordinal)], [.. packages.Order(StringComparer.Ordinal)]);
	}

	/// <summary>Gets the names of the projects of a closure that have a <c>Workflow</c> or a <c>DTFx</c> segment in their name.</summary>
	/// <param name="closure">The closure.</param>
	/// <param name="segment">The segment, compared as a whole segment of the dotted name, without regard to case.</param>
	/// <returns>The names, in the order of the closure.</returns>
	internal static string[] WithSegment(Closure closure, string segment)
	{
		ArgumentNullException.ThrowIfNull(closure);
		ArgumentNullException.ThrowIfNull(segment);

		return [.. closure.Projects.Where(name => name.Split('.').Contains(segment, StringComparer.OrdinalIgnoreCase))];
	}
}
