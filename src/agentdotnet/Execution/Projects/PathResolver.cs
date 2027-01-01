// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Projects;

/// <summary>
/// Spells paths the way git reports changed files: with the links of the folders followed.
/// </summary>
internal sealed class PathResolver
{
	private readonly Dictionary<string, string> _folders = new(Comparer);

	public static StringComparer Comparer { get; } = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
		? StringComparer.OrdinalIgnoreCase
		: StringComparer.Ordinal;

	public string Resolve(string fullPath)
	{
		if (Path.GetDirectoryName(fullPath) is not string folder)
		{
			return fullPath;
		}

		if (!_folders.TryGetValue(folder, out string? resolved))
		{
			resolved = WorkspacePath.Resolve(folder, folder);
			_folders.Add(folder, resolved);
		}

		return Path.Join(resolved, Path.GetFileName(fullPath));
	}
}
