// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Settings;

namespace GoldBull.AgentDotNet.Execution.Init;

/// <summary>
/// What <see cref="InitService"/> adds to a workspace.
/// </summary>
public sealed record InitRequest
{
	/// <summary>Gets the folder to start from.</summary>
	/// <value>A full path inside a git work tree.</value>
	public required string Directory { get; init; }

	/// <summary>Gets the version of the packages that are referenced.</summary>
	/// <value>The version of the running tool, without build metadata.</value>
	public required string Version { get; init; }

	/// <summary>Gets the solution.</summary>
	/// <value>A solution, solution filter or project, relative to <see cref="Directory"/> or full; <see langword="null"/> takes the only solution of the folder or above it.</value>
	public string? SolutionPath { get; init; }

	/// <summary>Gets the projects that get the references.</summary>
	/// <value>Project files, relative to <see cref="Directory"/> or full; empty by default, which only lists the projects.</value>
	public IReadOnlyList<string> Projects { get; init; } = [];

	/// <summary>Gets a value indicating whether the annotations package is referenced too.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Annotations { get; init; }

	/// <summary>Gets a value indicating whether a Claude Code Stop hook that runs a check is written.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool ClaudeHooks { get; init; }

	/// <summary>Gets a value indicating whether a Claude Code skill is written.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool ClaudeSkill { get; init; }

	/// <summary>Gets a value indicating whether an existing skill with other content is replaced.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Force { get; init; }

	/// <summary>Gets the settings that the hook and the skill run checks with.</summary>
	/// <value>The command prefix, the parallelism cap and the configuration.</value>
	public ExecutionSettings Settings { get; init; } = new();
}
