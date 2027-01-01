// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Diagnostics;

namespace GoldBull.AgentDotNet.Execution.Build;

/// <summary>
/// Represents the projects to build and where the build leaves its files.
/// </summary>
public sealed record BuildRequest
{
	/// <summary>Gets the projects to build; their references are built with them.</summary>
	/// <value>At least one project.</value>
	public required IReadOnlyList<ProjectInputs> Projects { get; init; }

	/// <summary>Gets the collector that records the SARIF logs of the build.</summary>
	/// <value>A collector whose record folder is kept between runs.</value>
	public required SarifCollector Collector { get; init; }

	/// <summary>Gets the folder of the build log and of the generated solution.</summary>
	/// <value>The folder path; it is created.</value>
	public required string OutputFolder { get; init; }

	/// <summary>Gets the folder that the projects see as <c>$(SolutionDir)</c> when several are built.</summary>
	/// <value>The folder of the real solution, or <see langword="null"/> when there is none.</value>
	public string? SolutionDirectory { get; init; }

	/// <summary>Gets how long the build may run.</summary>
	/// <value>The limit, or <see langword="null"/> for none.</value>
	public TimeSpan? Deadline { get; init; }
}
