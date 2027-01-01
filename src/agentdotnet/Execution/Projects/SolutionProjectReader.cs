// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Build.Construction;

namespace GoldBull.AgentDotNet.Execution.Projects;

/// <summary>
/// Reads the projects that a solution, a solution filter or a project path stands for.
/// </summary>
internal static class SolutionProjectReader
{
	public static IReadOnlyList<string> Read(string path)
	{
		if (path.EndsWith(".slnf", StringComparison.OrdinalIgnoreCase))
		{
			return ReadFilter(path);
		}

		if (path.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase))
		{
			return
			[
				.. SolutionFile.Parse(path).ProjectsInOrder
					.Where(static project => project.ProjectType != SolutionProjectType.SolutionFolder)
					.Select(static project => Path.GetFullPath(project.AbsolutePath)),
			];
		}

		return [path];
	}

	private static string[] ReadFilter(string path)
	{
		using JsonDocument filter = JsonDocument.Parse(File.ReadAllBytes(path));
		JsonElement solution = filter.RootElement.GetProperty("solution");

		// The filter writes Windows separators, and its projects are relative to the solution it filters.
		string folder = Path.GetDirectoryName(Path.GetFullPath(
			Normalize(solution.GetProperty("path").GetString()!), Path.GetDirectoryName(path)!))!;
		return
		[
			.. solution.GetProperty("projects").EnumerateArray()
				.Select(project => Path.GetFullPath(Normalize(project.GetString()!), folder)),
		];
	}

	private static string Normalize(string path) => path.Replace('\\', Path.DirectorySeparatorChar);
}
