// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Selection;

/// <summary>
/// Represents the files of a workspace that changed.
/// </summary>
public sealed class ChangeSet
{
	/// <summary>
	/// Initializes a new instance of the <see cref="ChangeSet"/> class.
	/// </summary>
	/// <param name="workspaceRoot">The root folder of the workspace.</param>
	/// <param name="changedPaths">The added, changed and deleted files.</param>
	/// <param name="renames">The renamed files; each counts under its old and its new path.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="changedPaths"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="workspaceRoot"/> or a path is blank.</exception>
	public ChangeSet(string workspaceRoot, IEnumerable<string> changedPaths, IEnumerable<FileRename>? renames = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(workspaceRoot);
		ArgumentNullException.ThrowIfNull(changedPaths);

		SortedSet<string> paths = new(StringComparer.Ordinal);
		foreach (string path in changedPaths)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(path, nameof(changedPaths));
			paths.Add(path);
		}

		foreach (FileRename rename in renames ?? [])
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(rename.OldPath, nameof(renames));
			ArgumentException.ThrowIfNullOrWhiteSpace(rename.NewPath, nameof(renames));
			paths.Add(rename.OldPath);
			paths.Add(rename.NewPath);
		}

		WorkspaceRoot = workspaceRoot;
		ChangedPaths = [.. paths];
	}

	/// <summary>Gets the root folder of the workspace.</summary>
	/// <value>The folder path.</value>
	public string WorkspaceRoot { get; }

	/// <summary>Gets the changed files.</summary>
	/// <value>The distinct paths in ordinal order, as they were given.</value>
	public IReadOnlyList<string> ChangedPaths { get; }
}
