// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// Tells whether a path lies in a directory.
/// </summary>
internal static class PathScope
{
	/// <summary>
	/// Tells whether a path is the directory or lies below it.
	/// </summary>
	/// <param name="directory">The full path of the directory.</param>
	/// <param name="path">The full path to judge.</param>
	/// <returns><see langword="true"/> when the path does not leave the directory.</returns>
	public static bool Contains(string directory, string path)
	{
		string relative = Path.GetRelativePath(directory, path);
		return !Path.IsPathRooted(relative)
			&& relative != ".."
			&& !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
	}
}
