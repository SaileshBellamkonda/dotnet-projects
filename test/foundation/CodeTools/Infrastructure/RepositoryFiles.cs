// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools;

/// <summary>
/// Reads files of the repository the tests run from, found by walking up from the test output folder to the solution file.
/// </summary>
internal static class RepositoryFiles
{
	private const string SOLUTION_FILE = "dotnet-projects.slnx";

	/// <summary>
	/// Reads a file given relative to the repository root.
	/// </summary>
	/// <param name="relativePath">The path below the repository root, with forward slashes.</param>
	/// <returns>The content of the file.</returns>
	public static string ReadAllText(string relativePath)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

		return File.ReadAllText(Path.Combine(FindRoot(AppContext.BaseDirectory), relativePath));
	}

	/// <summary>
	/// Finds the repository root: the first folder, from the start folder upwards, that holds the solution file.
	/// </summary>
	/// <param name="startFolder">The folder the walk starts in.</param>
	/// <returns>The full path of the repository root.</returns>
	/// <exception cref="DirectoryNotFoundException">No folder from <paramref name="startFolder"/> upwards holds the solution file.</exception>
	internal static string FindRoot(string startFolder)
	{
		for (DirectoryInfo? directory = new(startFolder); directory is not null; directory = directory.Parent)
		{
			if (File.Exists(Path.Combine(directory.FullName, SOLUTION_FILE)))
			{
				return directory.FullName;
			}
		}

		throw new DirectoryNotFoundException($"No folder from '{startFolder}' upwards holds '{SOLUTION_FILE}', so the repository root is unknown.");
	}
}
