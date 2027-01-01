// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Diagnostics;

namespace GoldBull.AgentDotNet.Mcp;

/// <summary>
/// Represents what the server fixes when it starts; no argument of a tool can change it.
/// </summary>
public sealed record McpToolSettings
{
	/// <summary>Gets the folder to start from; its git work tree is the workspace.</summary>
	/// <value>The folder path.</value>
	public required string Directory { get; init; }

	/// <summary>Gets the solution, solution filter or project.</summary>
	/// <value>A path, relative to <see cref="Directory"/> or full, or <see langword="null"/> to take the only solution of the folder or of a folder above it.</value>
	public string? SolutionPath { get; init; }

	/// <summary>Gets the command prefix, the parallelism cap, the configuration and the excluded traits of builds and tests.</summary>
	/// <value>The settings.</value>
	public ExecutionSettings Execution { get; init; } = new();

	/// <summary>Gets the size caps of the diagnostics.</summary>
	/// <value>The caps.</value>
	public AggregationLimits Limits { get; init; } = new();

	/// <summary>Gets the most entries of each list of a result; what is left out is counted.</summary>
	/// <value>A positive count; 20 unless set.</value>
	public int MaxResults { get; init; } = 20;

	/// <summary>Gets the folder of the build records, logs and test results.</summary>
	/// <value>The folder path, or <see langword="null"/> for a folder of the user's application data.</value>
	public string? StateFolder { get; init; }
}
