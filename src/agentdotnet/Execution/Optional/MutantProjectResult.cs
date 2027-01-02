// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Optional;

/// <summary>
/// Represents the mutation run of the changed files of one project.
/// </summary>
public sealed record MutantProjectResult
{
	/// <summary>Gets the mutated project file.</summary>
	/// <value>The full path.</value>
	public required string Project { get; init; }

	/// <summary>Gets the outcome.</summary>
	/// <value>The outcome.</value>
	public required CheckOutcome Outcome { get; init; }

	/// <summary>Gets why the run has this outcome when it lists no survivor.</summary>
	/// <value>The explanation, or <see langword="null"/>.</value>
	public string? Detail { get; init; }

	/// <summary>Gets the number of mutants that were tested.</summary>
	/// <value>The count, or <see langword="null"/> when there is no report.</value>
	public int? Tested { get; init; }

	/// <summary>Gets the mutants that no test caught, as file, line, mutator and replacement.</summary>
	/// <value>The first survivors.</value>
	public IReadOnlyList<string> Survivors { get; init; } = [];

	/// <summary>Gets the number of survivors that <see cref="Survivors"/> leaves out.</summary>
	/// <value>The count.</value>
	public int OmittedSurvivors { get; init; }

	/// <summary>Gets the log of the run.</summary>
	/// <value>The full path, or <see langword="null"/> when nothing was run.</value>
	public string? LogPath { get; init; }
}
