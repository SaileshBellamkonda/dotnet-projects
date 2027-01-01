// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// Tells which paths belong to a workspace, asking the file system once for each path.
/// </summary>
/// <param name="root">The full path of the workspace root, links followed.</param>
internal sealed class WorkspaceFiles(string root)
{
	private readonly ConcurrentDictionary<string, bool> _known = new(SolutionLoader.PathComparer);

	/// <summary>
	/// Determines whether a path, with its links followed, lies in the workspace.
	/// </summary>
	public bool Contains(string path) => _known.GetOrAdd(path, IsInside);

	private bool IsInside(string path)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			return false;
		}

		try
		{
			return WorkspacePath.TryResolveWithin(root, path, out _);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// What cannot be followed cannot be shown to lie inside.
			return false;
		}
	}
}
