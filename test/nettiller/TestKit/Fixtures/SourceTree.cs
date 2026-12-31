// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// Finds the source folders for the tests that scan sources, and fails with the reason when they are not where they should be.
/// </summary>
internal static class SourceTree
{
	private const string SOLUTION_FILE = "dotnet-projects.slnx";

	/// <summary>Gets the root of the repository: the first folder at or above the test binaries that holds the solution file.</summary>
	/// <value>An absolute directory path.</value>
	/// <exception cref="DirectoryNotFoundException">No folder above the test binaries holds the solution file.</exception>
	internal static string RepositoryRoot => FindRepositoryRoot(AppContext.BaseDirectory);

	/// <summary>Finds the first folder at or above a folder that holds the solution file.</summary>
	/// <param name="start">The folder to start at.</param>
	/// <returns>The folder that holds the solution file.</returns>
	/// <exception cref="DirectoryNotFoundException">No folder at or above <paramref name="start"/> holds the solution file.</exception>
	internal static string FindRepositoryRoot(string start)
	{
		for (DirectoryInfo? directory = new(start); directory is not null; directory = directory.Parent)
		{
			if (File.Exists(Path.Combine(directory.FullName, SOLUTION_FILE)))
			{
				return directory.FullName;
			}
		}

		throw new DirectoryNotFoundException($"The repository root was not found: no folder at or above '{start}' holds '{SOLUTION_FILE}'.");
	}

	/// <summary>Gets a source directory that the build baked into an assembly as assembly metadata.</summary>
	/// <param name="assembly">The assembly that carries the metadata.</param>
	/// <param name="key">The key of the metadata.</param>
	/// <returns>The absolute path of the directory, which exists.</returns>
	/// <exception cref="DirectoryNotFoundException">The assembly has no value under the key, or the directory does not exist (an assembly built from another checkout).</exception>
	internal static string FromAssemblyMetadata(Assembly assembly, string key)
	{
		ArgumentNullException.ThrowIfNull(assembly);
		ArgumentException.ThrowIfNullOrWhiteSpace(key);

		string? value = assembly.GetCustomAttributes<AssemblyMetadataAttribute>().SingleOrDefault(attribute => string.Equals(attribute.Key, key, StringComparison.Ordinal))?.Value;
		if (value is null)
		{
			throw new DirectoryNotFoundException($"The assembly '{assembly.GetName().Name}' carries no source directory under the metadata key '{key}'.");
		}

		string directory = Path.GetFullPath(RepositoryPaths.Rebase(assembly, value));
		return Directory.Exists(directory)
			? directory
			: throw new DirectoryNotFoundException($"The source directory of the metadata key '{key}' does not exist: '{directory}'. The tests that read sources need the checkout that the assembly was built from.");
	}

	/// <summary>Gets the C# sources of a folder and of the folders below it, those below <c>obj</c> and <c>bin</c> excluded.</summary>
	/// <param name="relativeFolder">The folder below the root of the repository, such as <c>src/nettiller</c>; an absolute path is used as it is.</param>
	/// <returns>The absolute paths of the files.</returns>
	/// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
	internal static IEnumerable<string> ProductFiles(string relativeFolder)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(relativeFolder);

		string folder = Path.GetFullPath(Path.IsPathRooted(relativeFolder) ? relativeFolder : Path.Combine(RepositoryRoot, relativeFolder));
		if (!Directory.Exists(folder))
		{
			throw new DirectoryNotFoundException($"The source folder does not exist: '{folder}'.");
		}

		return Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
			.Where(path => !Path.GetRelativePath(folder, path).Split(Path.DirectorySeparatorChar).Any(static segment => segment is "obj" or "bin"));
	}
}
