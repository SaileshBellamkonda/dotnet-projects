// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Build.Construction;

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// Reads which projects a solution file names, so that a project the workspace leaves out is noticed.
/// </summary>
internal static class SolutionProjects
{
	/// <summary>
	/// Reads the project paths of a solution or solution filter.
	/// </summary>
	/// <param name="path">The full path of a <c>.sln</c>, <c>.slnx</c> or <c>.slnf</c> file.</param>
	/// <returns>The full paths of the projects.</returns>
	public static IReadOnlyList<string> Read(string path)
	{
		if (!path.EndsWith(".slnf", StringComparison.OrdinalIgnoreCase))
		{
			return
			[
				.. SolutionFile.Parse(path).ProjectsInOrder
					.Where(static project => project.ProjectType != SolutionProjectType.SolutionFolder)
					.Select(static project => Path.GetFullPath(project.AbsolutePath)),
			];
		}

		using JsonDocument filter = JsonDocument.Parse(File.ReadAllBytes(path));
		JsonElement solution = filter.RootElement.GetProperty("solution");

		string folder = Path.GetDirectoryName(ReadFilteredSolution(path))!;
		return
		[
			.. solution.GetProperty("projects").EnumerateArray()
				.Select(project => Path.GetFullPath(Normalize(project.GetString()!), folder)),
		];
	}

	/// <summary>
	/// Reads which solution a solution filter is of.
	/// </summary>
	/// <param name="path">The full path of a <c>.slnf</c> file.</param>
	/// <returns>The full path of the solution.</returns>
	public static string ReadFilteredSolution(string path)
	{
		using JsonDocument filter = JsonDocument.Parse(File.ReadAllBytes(path));
		string solution = filter.RootElement.GetProperty("solution").GetProperty("path").GetString()!;
		return Path.GetFullPath(Normalize(solution), Path.GetDirectoryName(path)!);
	}

	// The filter writes Windows separators, and its projects are relative to the solution it filters.
	private static string Normalize(string path) => path.Replace('\\', Path.DirectorySeparatorChar);
}
