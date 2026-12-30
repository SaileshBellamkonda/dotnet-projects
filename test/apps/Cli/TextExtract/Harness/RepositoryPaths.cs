// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.Apps.Cli.TextExtract.Harness;

/// <summary>
/// Moves a repository path that a build baked into a test assembly onto the checkout the test runs in.
/// </summary>
/// <remarks>
/// CI builds the tests once, on Linux, and runs the same assemblies on other machines, where the repository is in another
/// folder. <c>RepositoryPaths.props</c> bakes the root of the build beside the paths.
/// </remarks>
internal static class RepositoryPaths
{
	private const string BUILD_ROOT_KEY = "BuildRepositoryRoot";

	private const string SOLUTION_FILE = "dotnet-projects.slnx";

	/// <summary>Gets the path of this checkout for a path below the repository root of the build.</summary>
	/// <param name="assembly">The test assembly that carries the path.</param>
	/// <param name="baked">The path that the build wrote.</param>
	/// <returns>
	/// The same path below the root of this checkout; <paramref name="baked"/> unchanged when the assembly names no build
	/// root, the path is not below it, or no folder above the test binaries holds the solution file.
	/// </returns>
	public static string Rebase(Assembly assembly, string baked)
	{
		ArgumentNullException.ThrowIfNull(assembly);
		ArgumentNullException.ThrowIfNull(baked);

		string? buildRoot = assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(static attribute => attribute.Key == BUILD_ROOT_KEY)?.Value;
		if (string.IsNullOrEmpty(buildRoot) || !baked.StartsWith(buildRoot, StringComparison.Ordinal))
		{
			return baked;
		}

		for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
		{
			if (File.Exists(Path.Combine(folder.FullName, SOLUTION_FILE)))
			{
				return Path.GetFullPath(Path.Combine(folder.FullName, baked[buildRoot.Length..]));
			}
		}

		return baked;
	}
}
