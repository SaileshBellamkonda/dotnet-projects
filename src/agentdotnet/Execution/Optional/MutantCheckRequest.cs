// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Optional;

/// <summary>
/// Represents which changed code to mutate, and how.
/// </summary>
public sealed record MutantCheckRequest
{
	/// <summary>Gets the folder to start from; its git work tree is the workspace.</summary>
	/// <value>The folder path.</value>
	public required string Directory { get; init; }

	/// <summary>Gets the solution, solution filter or project that holds the libraries and their tests.</summary>
	/// <value>A path, or <see langword="null"/> to take the only solution of the folder or of a folder above it.</value>
	public string? SolutionPath { get; init; }

	/// <summary>Gets the commit, branch or tag to compare with.</summary>
	/// <value>The ref, or <see langword="null"/> for the uncommitted changes only.</value>
	public string? BaseRef { get; init; }

	/// <summary>Gets the command prefix, the parallelism cap and the configuration.</summary>
	/// <value>The settings.</value>
	public ExecutionSettings Settings { get; init; } = new();

	/// <summary>Gets the folder of the logs and of the temporary output of the tool.</summary>
	/// <value>The folder path, or <see langword="null"/> for a folder of the user's application data.</value>
	public string? StateFolder { get; init; }
}
