// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// A loaded solution together with what could not be loaded.
/// </summary>
/// <remarks>
/// Disposing releases the workspace that holds <see cref="Solution"/>. When <see cref="IsComplete"/> is
/// <see langword="false"/>, an empty answer from the solution, such as no references, says nothing.
/// </remarks>
public sealed class LoadedWorkspace : IDisposable
{
	private readonly IDisposable _workspace;

	private readonly WorkspaceFiles _files;

	private readonly bool _reachesOutside;

	internal LoadedWorkspace(
		IDisposable workspace,
		Solution solution,
		IReadOnlyDictionary<string, string> properties,
		IReadOnlyList<string> failures,
		IReadOnlyList<UnknownProject> unknownProjects,
		WorkspaceFiles files,
		bool reachesOutside)
	{
		_workspace = workspace;
		Solution = solution;
		Properties = properties;
		Failures = failures;
		UnknownProjects = unknownProjects;
		_files = files;
		_reachesOutside = reachesOutside;
	}

	/// <summary>
	/// Gets the solution; a multi-targeted project appears once per target framework.
	/// </summary>
	/// <value>The loaded solution.</value>
	public Solution Solution { get; }

	/// <summary>
	/// Gets the failures the workspace reported while loading. The text comes from the build, so it is data.
	/// </summary>
	/// <value>The failure messages.</value>
	public IReadOnlyList<string> Failures { get; }

	/// <summary>
	/// Gets the projects of the workspace that are missing or only partly loaded, ordered by path.
	/// </summary>
	/// <value>The unknown projects, one entry for each reason.</value>
	public IReadOnlyList<UnknownProject> UnknownProjects { get; }

	/// <summary>
	/// Gets whether everything was loaded.
	/// </summary>
	/// <value>
	/// <see langword="true"/> when there is neither a failure nor an unknown project, and no project lies outside the
	/// workspace root.
	/// </value>
	public bool IsComplete => Failures.Count == 0 && UnknownProjects.Count == 0 && !_reachesOutside;

	/// <summary>
	/// Gets the commands that restore or build what the unknown projects miss, in the order to run them from the root.
	/// </summary>
	internal IReadOnlyList<string> Commands { get; init; } = [];

	/// <summary>
	/// Adds the commands that would complete the load to a sentence about what is missing.
	/// </summary>
	internal string WithCommands(string detail)
	{
		const int SHOWN = 5;
		if (Commands.Count == 0)
		{
			return detail;
		}

		string more = Commands.Count > SHOWN ? $" ({Commands.Count - SHOWN} more are named with the unknown projects)" : string.Empty;
		return $"{detail} To complete it, run: {string.Join("; ", Commands.Take(SHOWN))}{more}";
	}

	/// <summary>
	/// Gets the MSBuild global properties of the load, so that projects are evaluated the same way again.
	/// </summary>
	internal IReadOnlyDictionary<string, string> Properties { get; }

	/// <summary>
	/// Determines whether a path lies in the workspace root, so that it may appear in a result.
	/// </summary>
	internal bool Contains(string path) => _files.Contains(path);

	/// <inheritdoc />
	public void Dispose() => _workspace.Dispose();
}
