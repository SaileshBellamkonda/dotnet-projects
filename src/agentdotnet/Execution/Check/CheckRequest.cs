// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Diagnostics;

namespace GoldBull.AgentDotNet.Execution.Check;

/// <summary>
/// Represents what to check and how.
/// </summary>
public sealed record CheckRequest
{
	/// <summary>Gets the folder to check from; its git work tree is the workspace.</summary>
	/// <value>The folder path.</value>
	public required string Directory { get; init; }

	/// <summary>Gets the solution, solution filter or project to check.</summary>
	/// <value>A path, relative to <see cref="Directory"/> or full, or <see langword="null"/> to take the only solution of the folder or of a folder above it.</value>
	public string? SolutionPath { get; init; }

	/// <summary>Gets the commit, branch or tag to compare with.</summary>
	/// <value>The ref, or <see langword="null"/> for the uncommitted changes only.</value>
	public string? BaseRef { get; init; }

	/// <summary>Gets the command prefix, the parallelism cap and the configuration of the build.</summary>
	/// <value>The settings.</value>
	public ExecutionSettings Settings { get; init; } = new();

	/// <summary>Gets the size caps of the report.</summary>
	/// <value>The caps.</value>
	public AggregationLimits Limits { get; init; } = new();

	/// <summary>Gets the folder that holds the build records and the build log from one run to the next.</summary>
	/// <value>The folder path, or <see langword="null"/> for a folder of the user's application data.</value>
	public string? StateFolder { get; init; }
}
