// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Processes;

/// <summary>
/// Finds the file of a program without looking in the current folder, where a repository could supply its own.
/// </summary>
internal static class ProgramLocator
{
	/// <summary>
	/// Finds a program.
	/// </summary>
	/// <param name="name">A name, looked up in the folders of <c>PATH</c>, or a path with a separator.</param>
	/// <param name="basePath">The folder a relative path starts at.</param>
	/// <returns>The full path of the file, or <see langword="null"/> when there is none.</returns>
	public static string? Find(string name, string basePath)
	{
		if (name.Contains('/', StringComparison.Ordinal) || name.Contains(Path.DirectorySeparatorChar, StringComparison.Ordinal))
		{
			string path = Path.GetFullPath(name, basePath);
			return File.Exists(path) ? path : null;
		}

		string fileName = OperatingSystem.IsWindows() && !Path.HasExtension(name) ? name + ".exe" : name;
		return (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
			.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
			.Where(Path.IsPathFullyQualified)
			.Select(folder => Path.Join(folder, fileName))
			.FirstOrDefault(File.Exists);
	}
}
